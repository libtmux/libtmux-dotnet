#!/usr/bin/env -S uv run --script
# /// script
# requires-python = ">=3.10"
# dependencies = []
# ///
"""Write the tool reference from what the server advertises.

A hand-written tool table is wrong the first time somebody adds a tool and
forgets the table. This asks the server, so the document cannot describe a
surface that is not there.

Run it after changing the tool surface:

```console
$ uv run scripts/mcp-tools/dump_tools.py
```

``--check`` writes nothing and fails when the committed document no longer
matches the server, which is what makes the document a record rather than a
description:

```console
$ uv run scripts/mcp-tools/dump_tools.py --check
```
"""

from __future__ import annotations

import difflib
import json
import os
import pathlib
import queue
import re
import shutil
import subprocess
import sys
import threading
import time
import typing as t

REPO = pathlib.Path(__file__).resolve().parents[2]
OUTPUT = REPO / "docs" / "mcp" / "tools.md"

CAPABILITY_KEY = "com.git-pull.libtmux-mcp/capability"

#: How long the server has to answer every request before the run gives up.
DEADLINE_SECONDS = 30.0

#: How long the server has to exit once its input is closed.
EXIT_GRACE_SECONDS = 10.0

FRAMES = (
    {
        "jsonrpc": "2.0",
        "id": 1,
        "method": "initialize",
        "params": {
            "protocolVersion": "2025-06-18",
            "capabilities": {},
            "clientInfo": {"name": "dump_tools", "version": "1"},
        },
    },
    {"jsonrpc": "2.0", "method": "notifications/initialized"},
    {"jsonrpc": "2.0", "id": 2, "method": "tools/list"},
    {"jsonrpc": "2.0", "id": 3, "method": "resources/list"},
    {"jsonrpc": "2.0", "id": 4, "method": "resources/templates/list"},
    {"jsonrpc": "2.0", "id": 5, "method": "prompts/list"},
)


def _binary() -> pathlib.Path:
    for framework in ("net11.0", "net10.0"):
        candidate = REPO / "src" / "LibTmux.Mcp" / "bin" / "Release" / framework / "LibTmux.Mcp"
        if candidate.is_file():
            return candidate
    msg = "build LibTmux.Mcp in Release first"
    raise SystemExit(msg)


def _find_dotnet() -> str:
    """Locate the SDK an agent must launch, as an absolute path.

    ``dotnet`` is pinned by ``global.json`` and resolves through mise, so it
    is usually absent from a bare ``PATH``.
    """
    root = os.environ.get("DOTNET_ROOT")
    if root and pathlib.Path(root).is_absolute():
        rooted = pathlib.Path(root) / ("dotnet.exe" if os.name == "nt" else "dotnet")
        if rooted.is_file():
            return str(rooted)
    try:
        resolved = subprocess.run(
            ["mise", "which", "dotnet"],
            capture_output=True,
            text=True,
            check=True,
        ).stdout.strip()
    except (OSError, subprocess.CalledProcessError):
        resolved = ""
    if resolved:
        return str(pathlib.Path(resolved).absolute())
    found = shutil.which("dotnet")
    if found:
        return str(pathlib.Path(found).resolve())
    msg = "no dotnet on PATH and mise could not name one; install the SDK or run inside `mise exec`"
    raise RuntimeError(msg)


def _dotnet_environment() -> dict[str, str]:
    """Return the ``DOTNET_ROOT`` a framework-dependent apphost needs.

    The apphost finds its runtime through ``DOTNET_ROOT`` or ``PATH``, and a
    mise-installed SDK is in neither.
    """
    return {"DOTNET_ROOT": str(pathlib.Path(_find_dotnet()).parent)}


def _read_lines(stream: t.IO[str], lines: queue.Queue[str | None]) -> None:
    """Forward each line of ``stream`` to ``lines``, then ``None`` at end of file."""
    try:
        for line in stream:
            lines.put(line)
    finally:
        lines.put(None)


def _ask() -> dict[int, dict]:
    """Run one server with all four toolsets and collect answers by request id.

    A reader thread feeds the server's lines to a queue, so the deadline holds
    when the server goes quiet; a blocking ``readline`` would wait for it
    forever.
    """
    env = dict(os.environ)
    for name in (
        "LIBTMUX_SAFETY",
        "LIBTMUX_TOOLS",
        "LIBTMUX_EXCLUDE_TOOLS",
        "LIBTMUX_SOCKET_PATH",
        "LIBTMUX_TMUX_CONFIG",
    ):
        env.pop(name, None)
    env.update(
        {
            "LIBTMUX_SOCKET": "libtmux-mcp-docs",
            "LIBTMUX_TOOLSETS": "inspect,manage,execute,teardown",
        }
    )
    if "DOTNET_ROOT" not in env:
        env.update(_dotnet_environment())
    proc = subprocess.Popen(
        [str(_binary())],
        stdin=subprocess.PIPE,
        stdout=subprocess.PIPE,
        stderr=subprocess.DEVNULL,
        text=True,
        bufsize=1,
        # Keep runtime discovery from the ambient environment but make the
        # advertised capability surface deterministic.
        env=env,
    )
    if proc.stdin is None or proc.stdout is None:
        proc.kill()
        proc.wait()
        msg = "the server's standard streams were not opened"
        raise RuntimeError(msg)

    lines: queue.Queue[str | None] = queue.Queue()
    threading.Thread(target=_read_lines, args=(proc.stdout, lines), daemon=True).start()

    answers: dict[int, dict] = {}
    wanted = {frame["id"] for frame in FRAMES if "id" in frame}
    deadline = time.monotonic() + DEADLINE_SECONDS
    try:
        try:
            for frame in FRAMES:
                proc.stdin.write(json.dumps(frame) + "\n")
                proc.stdin.flush()
        except BrokenPipeError:
            pass  # the server exited; reading below reports what it answered
        while answers.keys() != wanted:
            try:
                line = lines.get(timeout=max(deadline - time.monotonic(), 0))
            except queue.Empty:
                break
            if line is None:
                break
            try:
                message = json.loads(line)
            except json.JSONDecodeError:
                continue
            if isinstance(message, dict) and "id" in message:
                answers[message["id"]] = message.get("result", {})
    finally:
        _stop(proc, graceful=answers.keys() == wanted)
    return answers


def _stop(proc: subprocess.Popen[str], *, graceful: bool) -> None:
    """End the server.

    After every answer it is asked to exit by closing its input and killed if
    it stays. A server that missed the deadline is killed at once.
    """
    try:
        if graceful:
            if proc.stdin is not None:
                proc.stdin.close()
            proc.wait(timeout=EXIT_GRACE_SECONDS)
            return
    except (OSError, subprocess.TimeoutExpired):
        pass
    proc.kill()
    proc.wait()


def _one_line(text: str) -> str:
    """Collapse a description to its first sentence, for a table cell."""
    flat = " ".join(text.split())
    stop = flat.find(". ")
    return flat if stop < 0 else flat[: stop + 1]


INT32 = (-(2**31), 2**31 - 1)


def _parameter(name: str, schema: dict) -> str:
    """Render one parameter as name: type, with its default and any bound narrower than int32."""
    types = schema.get("type", "object")
    types = types if isinstance(types, list) else [types]
    nullable = "null" in types
    kind = next((each for each in types if each != "null"), "object")
    if "enum" in schema:
        kind = " or ".join(f'"{value}"' for value in schema["enum"] if value is not None)
    elif kind == "array":
        item = (schema.get("items") or {}).get("type", "object")
        kind = f"{item if isinstance(item, str) else 'object'}[]"
    text = f"`{name}`: {kind}{'?' if nullable else ''}"
    low, high = schema.get("minimum"), schema.get("maximum")
    if (low, high) != INT32:
        if None not in (low, high):
            text += f" from {low} to {high}"
        elif low is not None:
            text += f" at least {low}"
        elif high is not None:
            text += f" at most {high}"
    shortest, longest = schema.get("minItems"), schema.get("maxItems")
    if None not in (shortest, longest):
        text += f" of {shortest} to {longest}"
    if schema.get("default") is not None:
        text += f" = {json.dumps(schema['default'])}"
    return text


def _parameters(schema: dict, names: list[str]) -> str:
    properties = schema.get("properties") or {}
    return ", ".join(_parameter(name, properties[name]) for name in names) or "none"


def _omitted(tools: list[dict]) -> list[tuple[str, str, list[str]]]:
    """Return what omitting each parameter means, from its "Omit for ..." sentence."""
    meanings: dict[tuple[str, str], list[str]] = {}
    for tool in tools:
        properties = (tool.get("inputSchema") or {}).get("properties") or {}
        for name, schema in properties.items():
            sentence = next(
                (
                    each
                    for each in _sentences(schema.get("description", ""))
                    if each.startswith("Omit ")
                ),
                None,
            )
            if sentence is not None:
                meaning = sentence.removeprefix("Omit ").removesuffix(".")
                # "Omit for the first session", "Omit to keep ...", "Omit and tmux ...":
                # the table's column already says "when omitted".
                for joiner in ("for ", "to ", "and "):
                    if meaning.startswith(joiner):
                        meaning = meaning.removeprefix(joiner)
                        break
                meanings.setdefault((name, meaning), []).append(tool["name"])
    return sorted((name, meaning, names) for (name, meaning), names in meanings.items())


def _fields(schema: dict) -> str:
    """Name a result's fields, and one level of the fields inside each object or list."""
    rendered = []
    for name, field in (schema.get("properties") or {}).items():
        inner = field.get("items", field) if field.get("type") == "array" else field
        children = list((inner.get("properties") or {}).keys())
        listed = "[]" if field.get("type") == "array" else ""
        rendered.append(
            f"`{name}`{listed}"
            + (f" ({', '.join(f'`{child}`' for child in children)})" if children else "")
        )
    if not rendered and isinstance(schema.get("additionalProperties"), dict):
        return "a map from each requested name to its value"
    return ", ".join(rendered) or "none"


def _batch_tools(tool: dict) -> list[str]:
    """Return the tools a batch tool's schema lets it run."""
    items = (((tool.get("inputSchema") or {}).get("properties") or {}).get("operations") or {}).get(
        "items"
    ) or {}
    return sorted(
        option["properties"]["tool"]["const"]
        for option in items.get("oneOf", [])
        if "const" in ((option.get("properties") or {}).get("tool") or {})
    )


def _sentences(text: str) -> list[str]:
    return [sentence for sentence in re.split(r"(?<=[.!?])\s+", " ".join(text.split())) if sentence]


def _does(description: str, shared: set[str]) -> str:
    """Return the first sentence that says what this tool does.

    Every description opens with a controlled sentence its tool shares with
    others of the same kind, so the first sentence alone would read the same
    on many rows.
    """
    sentences = _sentences(description)
    return next(
        (sentence for sentence in sentences if sentence not in shared),
        sentences[0] if sentences else "",
    )


def main() -> int:
    answers = _ask()
    if not answers.get(2):
        print("the server did not answer tools/list", file=sys.stderr)
        return 1

    tools = sorted(answers[2]["tools"], key=lambda tool: tool["name"])
    counts: dict[str, int] = {}
    for tool in tools:
        for sentence in set(_sentences(tool.get("description", ""))):
            counts[sentence] = counts.get(sentence, 0) + 1
    shared = {sentence for sentence, count in counts.items() if count > 1}
    resources = answers.get(3, {}).get("resources", [])
    templates = answers.get(4, {}).get("resourceTemplates", [])
    prompts = answers.get(5, {}).get("prompts", [])

    lines = [
        "# tmux MCP tools",
        "",
        "Generated from the server itself — a table nobody generates is wrong the",
        "first time somebody adds a tool. Regenerate after changing the surface:",
        "",
        "```console",
        "$ uv run scripts/mcp-tools/dump_tools.py",
        "```",
        "",
        f"{len(tools)} tools and {len(resources)} static resource. No dynamic resource",
        f"templates or prompts are registered ({len(templates)} templates, {len(prompts)} prompts).",
        "",
        "Every row is the capability object advertised with the tool under",
        f'`_meta["{CAPABILITY_KEY}"]`. Effects and output classes are sets.',
        "All protocol annotations are conservative: read-only false, destructive true,",
        "idempotent false, and open-world true. Per ADR CM-7, optimistic protocol hints",
        "are refused; classify read-only operations using",
        f'`_meta["{CAPABILITY_KEY}"].tmuxEffects` (`["observe"]`) and `toolset: "inspect"`.',
        "Earlier tier-era names and removed families are mapped in the",
        "[migration table](README.md#migrating-from-the-tiered-surface).",
        "",
        "| Tool | Toolset | Reach | Effects | Output classes | Does |",
        "|---|---|---|---|---|---|",
    ]
    for tool in tools:
        capability = (tool.get("_meta") or {}).get(CAPABILITY_KEY) or {}
        effects = ", ".join(capability.get("tmuxEffects", []))
        outputs = ", ".join(capability.get("outputClasses", [])) or "none"
        lines.append(
            f"| `{tool['name']}` | {capability.get('toolset', 'unknown')} "
            f"| {capability.get('processReach', 'unknown')} | {effects} | {outputs} "
            f"| {_does(tool.get('description', ''), shared)} |"
        )

    lines += [
        "",
        "## Parameters",
        "",
        "Each tool's input schema describes its parameters; `tools/list` returns it.",
        "A `?` marks a parameter that accepts null, and `=` gives its default.",
        "",
        "| Tool | Required | Optional |",
        "|---|---|---|",
    ]
    for tool in tools:
        schema = tool.get("inputSchema") or {}
        names = list((schema.get("properties") or {}).keys())
        required = [name for name in names if name in set(schema.get("required") or [])]
        optional = [name for name in names if name not in required]
        lines.append(
            f"| `{tool['name']}` | {_parameters(schema, required)} | {_parameters(schema, optional)} |"
        )
    lines += [
        "",
        "An omitted parameter means:",
        "",
        "| Parameter | When omitted | Tools |",
        "|---|---|---|",
    ]
    lines += [
        f"| `{name}` | {meaning} | {', '.join(f'`{tool}`' for tool in names)} |"
        for name, meaning, names in _omitted(tools)
    ]
    for tool in tools:
        if batched := _batch_tools(tool):
            lines += [
                "",
                f"`{tool['name']}` runs any of: "
                + ", ".join(f"`{name}`" for name in batched)
                + ".",
            ]

    lines += [
        "",
        "## Results",
        "",
        "Each tool's output schema describes its result; these are its fields.",
        "",
        "| Tool | Fields |",
        "|---|---|",
    ]
    lines += [f"| `{tool['name']}` | {_fields(tool.get('outputSchema') or {})} |" for tool in tools]

    for label, key, field, uri in (
        ("Resources", 3, "resources", "uri"),
        ("Resource templates", 4, "resourceTemplates", "uriTemplate"),
    ):
        entries = answers.get(key, {}).get(field, [])
        if not entries:
            continue
        lines += ["", f"## {label}", "", "| URI | Does |", "|---|---|"]
        lines += [
            f"| `{entry[uri]}` | {_one_line(entry.get('description', ''))} |"
            for entry in sorted(entries, key=lambda entry: entry[uri])
        ]

    if prompts:
        lines += ["", "## Prompts", "", "| Prompt | Does |", "|---|---|"]
        lines += [
            f"| `{prompt['name']}` | {_one_line(prompt.get('description', ''))} |"
            for prompt in sorted(prompts, key=lambda prompt: prompt["name"])
        ]

    rendered = "\n".join(lines) + "\n"
    if "--check" in sys.argv[1:]:
        current = OUTPUT.read_text() if OUTPUT.is_file() else ""
        if current == rendered:
            print(f"{OUTPUT.relative_to(REPO)} is current ({len(tools)} tools)")
            return 0
        print(
            f"{OUTPUT.relative_to(REPO)} is stale; run: uv run scripts/mcp-tools/dump_tools.py",
            file=sys.stderr,
        )
        for line in difflib.unified_diff(
            current.splitlines(),
            rendered.splitlines(),
            fromfile="committed",
            tofile="server",
            lineterm="",
        ):
            print(line, file=sys.stderr)
        return 1

    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    OUTPUT.write_text(rendered)
    print(f"wrote {OUTPUT.relative_to(REPO)} ({len(tools)} tools)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
