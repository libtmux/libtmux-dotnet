"""Check that F# guides, index, and examples match the declared facade."""

from __future__ import annotations

import json
import re
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
BASELINE = ROOT / "src/LibTmux.FSharp/PublicAPI.json"
README = ROOT / "src/LibTmux.FSharp/README.md"
API_INDEX = ROOT / "docs/fsharp/api.md"
GUIDES = (README, *(p for p in sorted((ROOT / "docs/fsharp").glob("*.md")) if p != API_INDEX))
DOCUMENTS = (README, *sorted((ROOT / "docs/fsharp").glob("*.md")))
EXAMPLE_ROOTS = (
    ROOT / "examples/LibTmux.FSharp.Examples",
    ROOT / "examples/LibTmux.FSharp.Quickstart",
)

# A call written as `Module.function` outside a code block. Code blocks are
# compiled from examples/, so only prose and tables can name a call that
# does not exist.
CALL = re.compile(r"`([A-Z][A-Za-z]*)\.([a-z][A-Za-z]*)\b")
FENCE = re.compile(r"```.*?```", re.DOTALL)

URL = re.compile(r"https?://[^\s)>]+")
SECTION = re.compile(r"^## ([A-Za-z][A-Za-z0-9]*)$", re.MULTILINE)
ACTIVE_PATTERN = re.compile(r"^\(\|(.+?)\|\)$")
CORE_CALL = re.compile(r"\.([A-Z][A-Za-z0-9]*Async)\b")
BCL_ASYNC_METHODS = frozenset({"DisposeAsync", "GetAsyncEnumerator", "MoveNextAsync", "WaitAsync"})

# Intentional direct C# core calls inside the F# example projects, keyed by
# (relative path, method name) with the exact occurrence count and why the
# example calls the core handle directly.
ALLOWED_CORE_CALLS: dict[tuple[str, str], tuple[int, str]] = {
    ("examples/LibTmux.FSharp.Examples/Program.fs", "CreateHierarchyAsync"): (
        1,
        "test fixture helper from LibTmux.Testing",
    ),
    ("examples/LibTmux.FSharp.Examples/Program.fs", "CreateServerAsync"): (
        1,
        "test fixture helper from LibTmux.Testing",
    ),
    ("examples/LibTmux.FSharp.Examples/Program.fs", "KillAsync"): (
        1,
        "server teardown helper on the core Server handle",
    ),
    ("examples/LibTmux.FSharp.Examples/Programs/CreateWindowPane.fs", "CreateOwnedWindowAsync"): (
        1,
        "owned-window scope lives on core Session",
    ),
    ("examples/LibTmux.FSharp.Examples/Snippets/GuideSnippets.fs", "BuildAsync"): (
        1,
        "WorkspaceBuilder from LibTmux.Workspace has no F# wrapper",
    ),
    ("examples/LibTmux.FSharp.Examples/Snippets/GuideSnippets.fs", "CreateHierarchyAsync"): (
        1,
        "test fixture helper from LibTmux.Testing",
    ),
    ("examples/LibTmux.FSharp.Examples/Snippets/GuideSnippets.fs", "CreateWindowAsync"): (
        1,
        "core interop guide demonstrates NewWindowRequest(Attach = false)",
    ),
    ("examples/LibTmux.FSharp.Examples/Snippets/GuideSnippets.fs", "DeleteAsync"): (
        1,
        "core Buffers collection has no F# wrapper",
    ),
    ("examples/LibTmux.FSharp.Examples/Snippets/GuideSnippets.fs", "DisplayMessageAsync"): (
        1,
        "core DisplayMessageRequest has no F# wrapper",
    ),
    ("examples/LibTmux.FSharp.Examples/Snippets/GuideSnippets.fs", "EnterCopyModeAsync"): (
        2,
        "core copy-mode operation has no F# wrapper",
    ),
    ("examples/LibTmux.FSharp.Examples/Snippets/GuideSnippets.fs", "ExecuteAsync"): (
        1,
        "core TmuxChain.ExecuteAsync demonstrated alongside Chain.run",
    ),
    ("examples/LibTmux.FSharp.Examples/Snippets/GuideSnippets.fs", "GetAsync"): (
        4,
        "core interop guide reads IncludeInherited/array Options, Environment, and Buffers",
    ),
    ("examples/LibTmux.FSharp.Examples/Snippets/GuideSnippets.fs", "GetPanesAsync"): (
        1,
        "core interop guide reads panes directly after CreateWindowAsync",
    ),
    ("examples/LibTmux.FSharp.Examples/Snippets/GuideSnippets.fs", "GetSessionsAsync"): (
        1,
        "safe-retry guide shows retrying a core read",
    ),
    ("examples/LibTmux.FSharp.Examples/Snippets/GuideSnippets.fs", "GetWindowsAsync"): (
        2,
        "core interop guide reads linked placements after LinkAsync/UnlinkAsync",
    ),
    ("examples/LibTmux.FSharp.Examples/Snippets/GuideSnippets.fs", "LinkAsync"): (
        1,
        "core window linking has no F# wrapper",
    ),
    ("examples/LibTmux.FSharp.Examples/Snippets/GuideSnippets.fs", "MoveAsync"): (
        1,
        "core interop guide shows MoveWindowRequest beside LinkAsync/UnlinkAsync (Window.move wraps it)",
    ),
    ("examples/LibTmux.FSharp.Examples/Snippets/GuideSnippets.fs", "RefreshAsync"): (
        2,
        "core handle refresh after EnterCopyModeAsync",
    ),
    ("examples/LibTmux.FSharp.Examples/Snippets/GuideSnippets.fs", "SetAsync"): (
        6,
        "core interop guide writes Global/array Options, Hooks, Environment, and Buffers",
    ),
    ("examples/LibTmux.FSharp.Examples/Snippets/GuideSnippets.fs", "SplitPaneAsync"): (
        1,
        "core interop guide splits directly before Pane.resizeTo",
    ),
    ("examples/LibTmux.FSharp.Examples/Snippets/GuideSnippets.fs", "TerminateAsync"): (
        1,
        "OwnedProgram.terminate is tracked separately in issue 347",
    ),
    ("examples/LibTmux.FSharp.Examples/Snippets/GuideSnippets.fs", "UnlinkAsync"): (
        1,
        "core window unlinking has no F# wrapper",
    ),
    ("examples/LibTmux.FSharp.Examples/Snippets/GuideSnippets.fs", "UnsetAsync"): (
        1,
        "core interop guide shows UnsetOptionRequest beside SetOptionRequest (Options.unset wraps it)",
    ),
    ("examples/LibTmux.FSharp.Examples/Snippets/GuideSnippets.fs", "UseAsync"): (
        1,
        "local PaneGate.UseAsync helper defined in ServicePaneGate snippet",
    ),
    ("examples/LibTmux.FSharp.Examples/Snippets/GuideSnippets.fs", "WaitForTextAsync"): (
        1,
        "waits for owned program output before terminating it",
    ),
}


def strip_fsharp_comments_and_strings(source: str) -> str:
    """Replace F# comments and string literals with spaces, preserving newlines."""
    out: list[str] = []
    i = 0
    n = len(source)
    block_depth = 0
    while i < n:
        ch = source[i]
        nxt = source[i + 1] if i + 1 < n else ""
        if block_depth > 0:
            if ch == "(" and nxt == "*":
                block_depth += 1
                out.append("  ")
                i += 2
            elif ch == "*" and nxt == ")":
                block_depth -= 1
                out.append("  ")
                i += 2
            else:
                out.append("\n" if ch == "\n" else " ")
                i += 1
            continue
        if ch == "(" and nxt == "*":
            block_depth = 1
            out.append("  ")
            i += 2
            continue
        if ch == "/" and nxt == "/":
            while i < n and source[i] != "\n":
                out.append(" ")
                i += 1
            continue
        if source.startswith('"""', i):
            out.append("   ")
            i += 3
            while i < n and not source.startswith('"""', i):
                out.append("\n" if source[i] == "\n" else " ")
                i += 1
            if i < n:
                out.append("   ")
                i += 3
            continue
        if ch == "@" and nxt == '"':
            out.append("  ")
            i += 2
            while i < n:
                if source[i] == '"':
                    if i + 1 < n and source[i + 1] == '"':
                        out.append("  ")
                        i += 2
                        continue
                    out.append(" ")
                    i += 1
                    break
                out.append("\n" if source[i] == "\n" else " ")
                i += 1
            continue
        if ch == '"':
            out.append(" ")
            i += 1
            while i < n:
                if source[i] == "\\" and i + 1 < n:
                    out.append("\n" if source[i + 1] == "\n" else "  ")
                    i += 2
                    continue
                if source[i] == '"':
                    out.append(" ")
                    i += 1
                    break
                out.append("\n" if source[i] == "\n" else " ")
                i += 1
            continue
        out.append(ch)
        i += 1
    return "".join(out)


def api_sections(text: str) -> dict[str, str]:
    """Return markdown sections keyed by their `## Name` heading."""
    matches = list(SECTION.finditer(text))
    sections: dict[str, str] = {}
    for idx, match in enumerate(matches):
        end = matches[idx + 1].start() if idx + 1 < len(matches) else len(text)
        sections[match.group(1)] = text[match.start() : end]
    return sections


def declared() -> tuple[set[str], set[str]]:
    members = json.loads(BASELINE.read_text(encoding="utf-8"))["members"]
    modules: set[str] = set()
    calls: set[str] = set()
    for member in members:
        # F# compiles a module that shares a type's name, such as Query, as QueryModule.
        module = member["declaringType"].removeprefix("T:LibTmux.FSharp.").removesuffix("Module")
        modules.add(module)
        calls.add(f"{module}.{member['name']}")
    return modules, calls


def declared_functions() -> tuple[set[str], list[tuple[str, str, list[str]]]]:
    """Return public F# module names and (module, name, expected guide tokens)."""
    members = json.loads(BASELINE.read_text(encoding="utf-8"))["members"]
    module_ids = {member["id"] for member in members if member.get("kind") == "module"}
    modules: set[str] = set()
    functions: list[tuple[str, str, list[str]]] = []
    seen: set[tuple[str, str]] = set()
    for member in members:
        declaring = member.get("declaringType", "")
        if declaring not in module_ids:
            continue
        if not member.get("id", "").startswith("M:"):
            continue
        if member.get("accessor") or member.get("implicitDeclaration"):
            continue
        name = member["name"]
        if name.startswith((".ctor", "op_")) or name in (
            "ToString",
            "Equals",
            "GetHashCode",
            "CompareTo",
        ):
            continue
        module = declaring.removeprefix("T:LibTmux.FSharp.").removesuffix("Module")
        if (module, name) in seen:
            continue
        seen.add((module, name))
        modules.add(module)
        match = ACTIVE_PATTERN.match(name)
        if match:
            cases = [case for case in match.group(1).split("|") if case and case != "_"]
            expected = [f"{module}.{case}" for case in cases]
        else:
            expected = [f"{module}.{name}"]
        functions.append((module, name, expected))
    return modules, functions


def test_guides_name_only_declared_facade_functions():
    modules, calls = declared()
    unknown = sorted(
        f"{document.relative_to(ROOT)}: {module}.{function}"
        for document in DOCUMENTS
        for module, function in CALL.findall(FENCE.sub("", document.read_text(encoding="utf-8")))
        if module in modules and f"{module}.{function}" not in calls
    )
    assert unknown == []


def test_every_public_fsharp_function_is_named_in_guides():
    _, functions = declared_functions()
    guide_text = URL.sub("", "\n".join(doc.read_text(encoding="utf-8") for doc in GUIDES))
    missing = sorted(
        f"{module}.{name} (missing {token})"
        for module, name, expected in functions
        for token in expected
        if re.search(rf"(?<![A-Za-z0-9_.]){re.escape(token)}(?![A-Za-z0-9_])", guide_text) is None
    )
    assert missing == []


def test_every_public_fsharp_module_and_function_is_indexed():
    modules, functions = declared_functions()
    sections = api_sections(API_INDEX.read_text(encoding="utf-8"))
    missing_modules = sorted(module for module in modules if module not in sections)
    missing_functions = sorted(
        f"{module}.{name}"
        for module, name, _ in functions
        if module in sections
        and re.search(rf"`val {re.escape(name)}(?=\s*:)", sections[module]) is None
    )
    assert missing_modules == []
    assert missing_functions == []


def test_fsharp_examples_call_the_core_only_where_listed():
    counts: Counter[tuple[str, str]] = Counter()
    for root in EXAMPLE_ROOTS:
        for path in sorted(root.rglob("*.fs")):
            relative = path.relative_to(ROOT).as_posix()
            code = strip_fsharp_comments_and_strings(path.read_text(encoding="utf-8"))
            for match in CORE_CALL.finditer(code):
                name = match.group(1)
                if name in BCL_ASYNC_METHODS:
                    continue
                counts[(relative, name)] += 1
    expected = {key: count for key, (count, _) in ALLOWED_CORE_CALLS.items()}
    assert dict(sorted(counts.items())) == dict(sorted(expected.items()))
