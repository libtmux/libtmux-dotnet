"""Render public source declarations from the Roslyn API inventory."""

from __future__ import annotations

import argparse
import json
import pathlib
import re
import sys
import typing as t
from xml.etree import ElementTree

CSHARP_ROOT = pathlib.Path(__file__).parents[2]
INVENTORY_PATH = CSHARP_ROOT / "artifacts/api-inventory.json"
OUTPUT_PATH = CSHARP_ROOT / "docs" / "api" / "README.md"
FSHARP_OUTPUT_PATH = CSHARP_ROOT / "docs" / "fsharp" / "api.md"
KIND_TITLES = {
    "T": "Types",
    "M": "Methods",
    "P": "Properties",
    "F": "Fields",
    "E": "Events",
}


def public_member_ids(path: pathlib.Path = INVENTORY_PATH) -> frozenset[str]:
    """Read externally visible, explicitly declared core symbols from Roslyn."""
    return frozenset(
        member["id"]
        for member in json.loads(path.read_text())["members"]
        if member["package"] == "LibTmux"
        and member["visibility"] == "public"
        and not member["implicitDeclaration"]
        and not member["accessor"]
    )


def flatten(node: ElementTree.Element | None) -> str:
    """Return one documentation node as a single line of text."""
    if node is None:
        return ""

    return " ".join("".join(node.itertext()).split())


def read_members(
    path: pathlib.Path | ElementTree.Element,
    approved_members: frozenset[str],
) -> dict[str, str]:
    """Return each documented member identifier and its summary."""
    root = path if isinstance(path, ElementTree.Element) else ElementTree.parse(path).getroot()
    members: dict[str, str] = {}
    for member in root.findall("./members/member"):
        name = member.get("name")
        if name is None or name not in approved_members:
            continue

        summary = flatten(member.find("summary"))
        if summary or member.find("inheritdoc") is not None:
            members[name] = summary or "Inherits the base member contract."

    missing = approved_members - members.keys()
    if missing:
        raise ValueError("Missing documentation: " + ", ".join(sorted(missing)))
    return members


def render(members: dict[str, str]) -> str:
    """Return the reference page for every documented member."""
    grouped: dict[str, list[tuple[str, str]]] = {}
    for name, summary in sorted(members.items()):
        grouped.setdefault(name[:1], []).append((name, summary))

    lines = [
        "# API reference",
        "",
        "Generated from compiler symbols and their XML summaries. Only public",
        "source declarations render. Regenerate with",
        "`uv run python scripts/docs/render_api_reference.py`.",
        "",
        "See [choosing a mode](../modes/matrix.md) for how the three execution",
        "modes differ.",
    ]
    for kind, title in KIND_TITLES.items():
        entries = grouped.get(kind)
        if not entries:
            continue

        lines.extend(["", f"## {title}", "", "| Member | Summary |", "|---|---|"])
        for name, summary in entries:
            escaped = summary.replace("|", "\\|")
            lines.append(f"| {code_span(name[2:])} | {escaped} |")

    return "\n".join(lines) + "\n"


def fsharp_members(path: pathlib.Path = INVENTORY_PATH) -> list[dict[str, str]]:
    """Read explicitly declared public F# members with compiler signatures."""
    members: list[dict[str, str]] = []
    for member in json.loads(path.read_text())["members"]:
        if (
            member["package"] != "LibTmux.FSharp"
            or member["visibility"] != "public"
            or member["implicitDeclaration"]
            or member["accessor"]
        ):
            continue

        documentation = ElementTree.fromstring(member["documentation"])
        members.append(
            {
                "id": member["id"],
                "declaringType": member["declaringType"],
                "kind": member["kind"],
                "signature": member["signature"],
                "summary": flatten(documentation.find("summary")),
            }
        )
    return members


def fsharp_group(member: dict[str, str]) -> str:
    """Return the source-facing F# module or type that owns an entry."""
    declaring_type = member["declaringType"]
    if declaring_type:
        return declaring_type.removeprefix("T:LibTmux.FSharp.").split("`", 1)[0]
    return member["id"].split(":", 1)[1].split(".")[-1].split("`")[0]


# Namespaces an F# reader writes `open` for.
OPENED_NAMESPACE = re.compile(
    r"\b(?:Microsoft\.FSharp\.(?:Core|Collections|Control)|System\.Threading\.Tasks"
    r"|System\.Threading|System\.Collections\.Generic|LibTmux\.FSharp)\.(?=[A-Za-z_])"
    # Bare System only before a type, so System.Reflection.X keeps its namespace.
    r"|\bSystem\.(?=[A-Za-z_]\w*(?![\w.]))"
)


# A type directly in the LibTmux namespace, not one in a namespace below it.
CORE_TYPE = re.compile(r"\bLibTmux\.(?P<name>[A-Za-z_]\w*)\b(?!\.)")


def short_names(signature: str, modules: t.AbstractSet[str] = frozenset()) -> str:
    """Return a signature as F# source spells it after the usual opens.

    A core type named like a facade module keeps its namespace: LibTmux.Pane
    and the facade's Pane module are different things.
    """
    return CORE_TYPE.sub(
        lambda match: match.group(0) if match.group("name") in modules else match.group("name"),
        OPENED_NAMESPACE.sub("", signature),
    )


# Where each module or type sits in the page's index, after the calls a task
# starts with. A module or type not listed here fails the render, so a new one
# is placed before it ships; so does a listed call the facade does not have.
FSHARP_TASKS: tuple[tuple[str, tuple[str, ...], tuple[str, ...]], ...] = (
    (
        "List and filter",
        ("Server.panes", "Query.where", "Query.list"),
        ("Query", "Filter", "Field", "Relation"),
    ),
    (
        "Fields to filter on",
        ("PaneFields.currentCommand", "WindowFields.name", "SessionFields.name"),
        ("PaneFields", "WindowFields", "SessionFields", "ClientFields"),
    ),
    (
        "Pick one match, or panes showing text",
        ("Query.exactlyOne", "Query.atMostOne", "Query.showing", "Server.tryFindPane"),
        ("Selection", "CardinalityError", "ScreenSearch"),
    ),
    (
        "Start or attach to a server",
        ("Server.createOwned", "Server.connect", "Server.within"),
        ("Server", "Options"),
    ),
    (
        "Describe sessions, windows and splits",
        (
            "Server.newSession",
            "Server.newOwnedSession",
            "SessionSpec.named",
            "WindowSpec.named",
            "WindowSpec.running",
            "SplitSpec.empty",
        ),
        ("SessionSpec", "WindowSpec", "SplitSpec", "PaneSize"),
    ),
    (
        "Split panes and find the active one",
        ("Pane.split", "Session.activePane", "Window.activePane", "Window.setLayout"),
        ("Session", "Window", "WindowPlacementKey", "Layout"),
    ),
    (
        "Type into a pane",
        ("Pane.sendLine", "Pane.sendKeys", "Pane.pressKey"),
        ("Pane", "Chain", "Key"),
    ),
    (
        "Wait, run and read results",
        ("Pane.sendAndWait", "Pane.waitForText", "Pane.run", "Pane.capture", "OwnedProgram.run"),
        ("PaneWait", "PaneRun", "OwnedProgram", "ProgramRun"),
    ),
    (
        "Stream events",
        ("Control.withSession", "Control.watchPane", "Control.watchPanes", "Control.foldWhile"),
        ("Control", "StreamStep", "PaneWatch"),
    ),
    (
        "Live state and snapshots",
        ("Mirror.start", "Mirror.tryWaitUntil", "Server.capture"),
        ("Mirror", "Snapshot", "CaptureState"),
    ),
    (
        "Failures and retries",
        (
            "Retry.ifNotSent",
            "Retry.ifNotSentAfter",
            "Retry.ifNotSentUnit",
            "Retry.ifNotSentUnitAfter",
        ),
        ("TmuxFailure", "Retry"),
    ),
    ("Async workflows", ("TmuxAsync.awaitTask", "TmuxAsync.awaitUnitTask"), ("TmuxAsync",)),
)


def fsharp_section(member: dict[str, str], types: set[str]) -> str:
    """Return the section an entry belongs to, folding Name and NameModule together.

    F# compiles a module that shares its name with a type as NameModule; a
    reader writes Name for both.
    """
    group = fsharp_group(member)
    base = group.removesuffix("Module")
    return base if group != base and base in types else group


def fsharp_signature(member: dict[str, str]) -> str:
    """Return the signature a reader writes, naming a record field before its type."""
    signature = member["signature"]
    if member.get("kind") == "field":
        return f"{member['id'].rsplit('.', 1)[-1]}: {signature}"
    if member.get("kind") == "module":
        return f"module {signature.removesuffix('Module')}"
    return signature


def render_fsharp(members: list[dict[str, str]]) -> str:
    """Render the F# companion reference from compiler inventory entries."""
    types = {fsharp_group(member) for member in members}
    grouped: dict[str, list[dict[str, str]]] = {}
    for member in members:
        grouped.setdefault(fsharp_section(member, types), []).append(member)

    placed = {name for _, _, names in FSHARP_TASKS for name in names}
    if unplaced := sorted(grouped.keys() - placed):
        raise ValueError(f"F# API sections missing from FSHARP_TASKS: {', '.join(unplaced)}")
    calls = {
        f"{section}.{member['id'].split('(', 1)[0].rsplit('.', 1)[-1].split('``', 1)[0]}"
        for section, entries in grouped.items()
        for member in entries
    }
    # A call is checked only where its section renders, so a partial inventory
    # still renders the sections it has.
    if missing := sorted(
        call
        for _, starts, _ in FSHARP_TASKS
        for call in starts
        if call.split(".", 1)[0] in grouped and call not in calls
    ):
        raise ValueError(f"FSHARP_TASKS names calls the facade lacks: {', '.join(missing)}")

    lines = [
        "# F# API reference",
        "",
        "Generated from compiled F# signatures and XML summaries. Regenerate with",
        "`uv run python scripts/docs/render_api_reference.py --fsharp`.",
        "",
        "This page is the map: a task table, then every signature with its summary.",
        "The [member reference](../fsharp-reference/reference/index.md) is the",
        "detail, with a page per module giving each member's parameters, returns,",
        "remarks, exceptions and source link.",
        "Core handles and request types appear in the",
        "[LibTmux API reference](../api/README.md).",
        "Signatures assume `open System`, `open System.Threading`,",
        "`open System.Threading.Tasks`, `open System.Collections.Generic`,",
        "`open LibTmux` and `open LibTmux.FSharp`. A core type that shares its name",
        "with a module here, such as `LibTmux.Pane`, keeps its prefix.",
        "",
        "## By task",
        "",
        "| Task | Start with | Sections |",
        "|---|---|---|",
    ]
    for task, starts, names in FSHARP_TASKS:
        if not (sections := [name for name in names if name in grouped]):
            continue
        start = ", ".join(
            f"[`{call}`](#{call.split('.', 1)[0].lower()})"
            for call in starts
            if call.split(".", 1)[0] in grouped
        )
        links = ", ".join(f"[{name}](#{name.lower()})" for name in sections)
        lines.append(f"| {task} | {start} | {links} |")
    for group, entries in sorted(grouped.items()):
        lines.extend(["", f"## {group}", "", "| Signature | Summary |", "|---|---|"])
        for entry in sorted(entries, key=fsharp_signature):
            signature = code_span(short_names(fsharp_signature(entry), grouped.keys()))
            summary = entry["summary"].replace("|", "\\|")
            lines.append(f"| {signature} | {summary} |")

    return "\n".join(lines) + "\n"


def code_span(value: str) -> str:
    """Render metadata names containing generic-arity backticks as valid Markdown."""
    longest_run = 0
    current_run = 0
    for character in value:
        current_run = current_run + 1 if character == "`" else 0
        longest_run = max(longest_run, current_run)
    delimiter = "`" * (longest_run + 1)
    return f"{delimiter}{value}{delimiter}"


def main(arguments: t.Sequence[str] | None = None) -> int:
    """Write the reference, or check the written one is current."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true")
    parser.add_argument("--fsharp", action="store_true")
    parsed = parser.parse_args(arguments)

    if parsed.fsharp:
        rendered = render_fsharp(fsharp_members(INVENTORY_PATH))
        if parsed.check:
            current = (
                FSHARP_OUTPUT_PATH.read_text(encoding="utf-8")
                if FSHARP_OUTPUT_PATH.exists()
                else ""
            )
            if current != rendered:
                print(
                    "F# API reference differs from the compiler inventory",
                    file=sys.stderr,
                )
                return 1
            return 0

        FSHARP_OUTPUT_PATH.parent.mkdir(parents=True, exist_ok=True)
        FSHARP_OUTPUT_PATH.write_text(rendered, encoding="utf-8")
        return 0

    inventory = json.loads(INVENTORY_PATH.read_text())
    root = ElementTree.Element("doc")
    nodes = ElementTree.SubElement(root, "members")
    for member in inventory["members"]:
        if member["documentation"]:
            nodes.append(ElementTree.fromstring(member["documentation"]))
    rendered = render(read_members(root, public_member_ids(INVENTORY_PATH)))
    if parsed.check:
        current = OUTPUT_PATH.read_text(encoding="utf-8") if OUTPUT_PATH.exists() else ""
        if current != rendered:
            print(
                "api reference differs from the built XML documentation",
                file=sys.stderr,
            )
            return 1

        return 0

    OUTPUT_PATH.parent.mkdir(parents=True, exist_ok=True)
    OUTPUT_PATH.write_text(rendered, encoding="utf-8")
    return 0


if __name__ == "__main__":
    sys.exit(main())
