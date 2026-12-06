"""Check every list of supported tmux versions against the one manifest.

The same eight versions were written out in the workflow matrix, two shell
scripts, two validators, the runtime constants and six documents. Adding one
meant finding all of them, and the version that got missed was invisible until
a lane that never ran let a regression through.

`eng/tmux/versions.json` is now the only place the list is decided. Nothing
here rewrites a consumer: a build script that had to parse JSON before it could
build tmux would be worse than one that repeats a list a gate checks.
"""

from __future__ import annotations

import argparse
import json
import pathlib
import runpy
import sys
import typing as t

MANIFEST = pathlib.Path("eng/tmux/versions.json")


def load(root: pathlib.Path) -> dict[str, t.Any]:
    """Read the manifest every other list is measured against."""
    with (root / MANIFEST).open(encoding="utf-8") as handle:
        return t.cast(dict[str, t.Any], json.load(handle))


def verify_plan(root: pathlib.Path, manifest: dict[str, t.Any]) -> list[str]:
    """Check that the plan, not a list of its own, decides what CI covers.

    A push covers the diagonal endpoints, a full run covers the active table,
    exact 3.7 and every refusal lane, and both are read from the manifest.
    """
    relative = "scripts/tmux-plan/plan.py"
    path = root / relative
    if not path.is_file():
        return [f"{relative}: missing, so what CI covers cannot be checked"]
    plan = runpy.run_path(str(path))
    found: list[str] = []

    def covered(result: dict[str, t.Any]) -> list[str]:
        include = result["matrix"]["include"]
        return list(dict.fromkeys(each["tmux"] for each in include))

    def covered_pairs(result: dict[str, t.Any]) -> list[tuple[str, str]]:
        return [(each["tmux"], each["framework"]) for each in result["matrix"]["include"]]

    supported = list(manifest["supported"])
    retired = set(manifest.get("fullRetired", []))
    frameworks = tuple(plan["FRAMEWORKS"])
    edges = plan["plan"](manifest, event="push", ref="refs/heads/master")
    edge_expected = list(dict.fromkeys([manifest["minimum"], manifest["maximumTested"]]))
    if covered(edges) != edge_expected:
        found.append(
            f"{relative}: a push covers {', '.join(covered(edges))}, "
            f"not the floor and the newest tested release, {', '.join(edge_expected)}"
        )
    if len(edge_expected) >= 2 and len(frameworks) >= 2:
        expected_edge_pairs = [
            (edge_expected[0], frameworks[0]),
            (edge_expected[-1], frameworks[-1]),
        ]
        if covered_pairs(edges) != expected_edge_pairs:
            found.append(
                f"{relative}: a push covers {covered_pairs(edges)}, "
                f"not diagonal edges {expected_edge_pairs}"
            )
    try:
        full = plan["plan"](manifest, event="schedule", ref="refs/heads/master")
    except ValueError as error:
        found.append(f"{relative}: {error}")
        return found
    expected_full_versions = [version for version in supported if version not in retired]
    if covered(full) != expected_full_versions:
        found.append(
            f"{relative}: the full scope covers {', '.join(covered(full))}, "
            f"not the active table {', '.join(expected_full_versions)}"
        )
    expected_full_pairs = [
        (version, fw)
        for version in expected_full_versions
        for fw in (frameworks if version in edge_expected else (frameworks[-1],))
    ]
    if covered_pairs(full) != expected_full_pairs:
        found.append(
            f"{relative}: the full scope pairs {covered_pairs(full)}, not {expected_full_pairs}"
        )
    if full["rejected"] != manifest["rejected"]:
        found.append(
            f"{relative}: the full scope refuses {', '.join(full['rejected'])}, "
            f"not the manifest's {', '.join(manifest['rejected'])}"
        )
    return found


def verify(root: pathlib.Path) -> list[str]:
    """Report every list that disagrees with the manifest."""
    manifest = load(root)
    supported: list[str] = manifest["supported"]
    minimum: str = manifest["minimum"]
    newest: str = manifest["maximumTested"]
    rejected: list[str] = manifest["rejected"]
    violations: list[str] = []

    if supported[0] != minimum:
        violations.append(f"{MANIFEST}: minimum {minimum} is not the first supported")
    if any(each in supported for each in rejected):
        violations.append(f"{MANIFEST}: a rejected version is also supported")
    if len(rejected) > 4:
        violations.append(
            f"{MANIFEST}: rejected has {len(rejected)} entries; workflow provides 4 slots"
        )
    if supported[-1] != newest:
        violations.append(f"{MANIFEST}: maximumTested {newest} is not the last supported")
    retired_raw = manifest.get("fullRetired", [])
    if not isinstance(retired_raw, list) or not all(isinstance(item, str) for item in retired_raw):
        violations.append(f"{MANIFEST}: fullRetired must be a list of version strings")
    else:
        for version in retired_raw:
            if version not in supported:
                violations.append(f"{MANIFEST}: fullRetired entry {version} is not in supported")
            if version in (minimum, newest):
                violations.append(f"{MANIFEST}: fullRetired may not retire endpoint {version}")
            if manifest.get("transition") == "3.7" and version == "3.7a":
                violations.append(
                    f"{MANIFEST}: fullRetired may not retire 3.7a while transition is 3.7"
                )

    def read(relative: str) -> str | None:
        path = root / relative
        if not path.is_file():
            violations.append(f"{relative}: missing, so its versions cannot be checked")
            return None
        return path.read_text(encoding="utf-8")

    # Lists written out in full. Each is a literal a person edits, so the check
    # is that the exact rendering the file uses is present and complete.
    renderings: tuple[tuple[str, str], ...] = (
        # The workflow lists no version. It takes its legs and its refusal
        # lanes from the plan, which reads the manifest and is checked below.
        (".github/workflows/dotnet-tmux.yml", "fromJSON(needs.build.outputs.matrix)"),
        (".github/workflows/dotnet-tmux.yml", "REJECTED_JSON: ${{ needs.build.outputs.rejected }}"),
    )
    for relative, rendering in renderings:
        text = read(relative)
        if text is not None and rendering not in text:
            violations.append(f"{relative}: does not carry {rendering}")

    violations.extend(verify_plan(root, manifest))

    # The floor and the newest tested version are what the prose and the
    # runtime promise. A document naming a different one is a false claim.
    claims: tuple[tuple[str, tuple[str, ...]], ...] = (
        ("src/LibTmux/Constants/TmuxConstants.cs", (minimum, newest)),
        ("README.md", (minimum, newest)),
        ("src/LibTmux/README.md", (minimum, newest)),
        ("src/LibTmux.Mcp/README.md", (minimum, newest)),
        ("docs/README.md", (minimum, newest)),
        (".github/CONTRIBUTING.md", (minimum,)),
        (".github/ISSUE_TEMPLATE/bug_report.yml", (newest,)),
    )
    for relative, expected in claims:
        text = read(relative)
        if text is None:
            continue
        for version in expected:
            if version not in text:
                violations.append(f"{relative}: does not name tmux {version}")

    return violations


def main(argv: list[str] | None = None) -> int:
    """Report whether every version list agrees with the manifest."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--root",
        type=pathlib.Path,
        default=pathlib.Path(__file__).resolve().parents[2],
        help="the repository root holding eng/tmux/versions.json",
    )
    arguments = parser.parse_args(argv)
    violations = verify(arguments.root)
    for violation in violations:
        print(violation)

    return 1 if violations else 0


if __name__ == "__main__":
    sys.exit(main())
