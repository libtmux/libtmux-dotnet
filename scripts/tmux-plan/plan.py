#!/usr/bin/env python3
"""Plan which tmux versions, frameworks and lanes a dotnet-tmux run covers.

Every pull request and push used to run the whole version table on both
frameworks, plus the refusal lanes, which is slow and mostly repeats itself:
the oldest and newest release bracket what the rest of the table does. This
script is the one place that decides what a run covers, so the workflow
carries no version list of its own and `eng/tmux/versions.json` stays the
source of truth.

Scopes:

- `edges`: diagonal oldest/newest supported endpoints (`--run-edges` runs them
  inline inside `build`).
- `full`: endpoints on both frameworks, non-retired intermediates on
  `net11.0`, consolidated refusal lane (`--run-rejected`), exact 3.7, and tmux
  master where the event allows it. Scheduled runs, tag refs, `release.yml`,
  and a dispatch that asks.
- `custom`: only the tmux versions, tags, branches or commits a dispatch names.

A scope input wins over the event, because a workflow called by
`release.yml` sees the caller's event (a tag push) and the caller passes
`scope: full`.
"""

from __future__ import annotations

import argparse
import json
import os
import pathlib
import re
import subprocess
import sys
import typing as t

MANIFEST = pathlib.Path(__file__).parents[2] / "eng" / "tmux" / "versions.json"

# The frameworks the integration assemblies are built for. The job that builds
# them compiles both whatever is selected here.
FRAMEWORKS = ("net10.0", "net11.0")

SCOPES = ("edges", "full", "custom")
TMATE_MODES = ("off", "before-tests", "on-failure")

# Every item of `tmux-ref` is checked against this before it reaches a shell
# or a git command.
REF_PATTERN = re.compile(r"^[A-Za-z0-9._/-]{1,64}$")
FULL_SHA = re.compile(r"^[0-9a-f]{40}$")
ABBREVIATED_SHA = re.compile(r"^[0-9a-f]{7,39}$")

# A mistyped list should fail rather than fan out into a huge matrix.
MAX_REFS = 8

# Jobs every run has besides the downstream matrix/lanes: the producer/edges
# build job and the aggregate that gates on the rest.
FIXED_JOBS = 2


class PlanError(ValueError):
    """The inputs name a run that cannot or must not happen."""


def load_manifest(path: pathlib.Path = MANIFEST) -> dict[str, t.Any]:
    """Read the version manifest the plan is measured against."""
    with path.open(encoding="utf-8") as handle:
        return t.cast(dict[str, t.Any], json.load(handle))


def split_list(value: str) -> list[str]:
    """Split a comma-separated input, dropping blanks and repeats."""
    items: list[str] = []
    for each in value.split(","):
        item = each.strip()
        if item and item not in items:
            items.append(item)
    return items


def resolve_scope(event: str, ref: str, scope: str) -> str:
    """Decide how much of the table a run covers."""
    if scope:
        if scope not in SCOPES:
            raise PlanError(f"scope must be one of {', '.join(SCOPES)}, not {scope!r}")
        return scope
    if event == "schedule":
        return "full"
    if ref.startswith("refs/tags/"):
        return "full"
    if event in ("push", "pull_request", "workflow_dispatch"):
        return "edges"
    raise PlanError(f"no scope is defined for the {event!r} event")


def edge_versions(supported: list[str]) -> list[str]:
    """Pick the oldest and the newest supported release."""
    return list(dict.fromkeys([*supported[:1], *supported[-1:]]))


def check_scope_inputs(scope: str, tmux_ref: str) -> None:
    """Refuse a list of refs that the scope would silently ignore."""
    if tmux_ref and scope != "custom":
        raise PlanError("tmux-ref is only used with scope custom")


def require_cells(cells: list[dict[str, str]]) -> None:
    """Refuse a plan with no test leg, which GitHub would reject anyway."""
    if not cells:
        raise PlanError("the plan has no test leg")


def select_frameworks(requested: str) -> list[str]:
    """Narrow the target frameworks, or keep both when none is asked for."""
    chosen = split_list(requested)
    for framework in chosen:
        if framework not in FRAMEWORKS:
            raise PlanError(
                f"dotnet must name target frameworks from {', '.join(FRAMEWORKS)}, "
                f"not {framework!r}"
            )
    return chosen or list(FRAMEWORKS)


def check_ref(item: str) -> str:
    """Refuse a tmux ref that is malformed or could be read as an option."""
    if not REF_PATTERN.fullmatch(item):
        raise PlanError(f"tmux-ref item {item!r} must match {REF_PATTERN.pattern}")
    if item.startswith("-") or ".." in item or item.endswith((".lock", "/")):
        raise PlanError(f"tmux-ref item {item!r} is not a usable git ref")
    if ABBREVIATED_SHA.fullmatch(item):
        raise PlanError(
            f"tmux-ref item {item!r} looks like an abbreviated commit; give the full 40-hex SHA"
        )
    return item


def custom_refs(tmux_ref: str) -> list[str]:
    """Validate the refs a custom run was asked to build."""
    items = split_list(tmux_ref)
    if not items:
        raise PlanError("scope custom needs tmux-ref, a comma-separated list of tmux refs")
    if len(items) > MAX_REFS:
        raise PlanError(f"tmux-ref names {len(items)} refs; at most {MAX_REFS} fit one run")
    return [check_ref(item) for item in items]


def cell(tmux: str, framework: str, release: bool) -> dict[str, str]:
    """Describe one test leg.

    A release in the manifest must report its own `tmux -V`. Anything else is
    resolved to a commit and built from source, and has no version to assert.
    """
    return {
        "tmux": tmux,
        "framework": framework,
        "kind": "release" if release else "ref",
        "expected": tmux if release else "",
        # Artifact names cannot hold a slash, which a branch name can.
        "slug": tmux.replace("/", "-"),
        "tmate": "off",
    }


def select_lanes(scope: str, event: str, rejected: list[str]) -> dict[str, t.Any]:
    """Pick the lanes that run beside the matrix."""
    full = scope == "full"
    return {
        "rejected": list(rejected) if full else [],
        "exact_3_7": full,
        # tmux master moves independently of this library, so it is tracked on
        # a schedule or by hand and never on a push or pull request. A release
        # reaches this workflow as a call whose event is the tag push.
        "advisory": full and event not in ("push", "pull_request"),
    }


def assign_tmate(
    event: str, mode: str, cells: list[dict[str, str]], lanes: dict[str, t.Any]
) -> None:
    """Give exactly one leg the debug session, or fail."""
    if mode not in TMATE_MODES:
        raise PlanError(f"tmate must be one of {', '.join(TMATE_MODES)}, not {mode!r}")
    if mode == "off":
        return
    if event != "workflow_dispatch":
        raise PlanError("tmate is only available on a workflow_dispatch run")
    others = len(lanes["rejected"]) + int(lanes["exact_3_7"]) + int(lanes["advisory"])
    if len(cells) + others != 1:
        raise PlanError(
            f"tmate needs exactly one leg and this run has {len(cells) + others}; "
            "use scope custom with one tmux-ref and one dotnet framework"
        )
    cells[0]["tmate"] = mode


def matrix_job_planned(scope: str, cells: list[dict[str, str]]) -> bool:
    """Run edges inline inside the build job unless a debug session needs a leg."""
    return scope != "edges" or any(each["tmate"] != "off" for each in cells)


def edge_targets(run_matrix: bool, cells: list[dict[str, str]]) -> tuple[str, str]:
    """Return up to two distinct tmux builds needed for inline edge execution."""
    if run_matrix:
        return ("", "")
    seen = list(dict.fromkeys(each["tmux"] for each in cells))
    return (seen[0] if len(seen) > 0 else "", seen[1] if len(seen) > 1 else "")


def check_full_retired(supported: list[str], retired: set[str], edges: list[str]) -> None:
    """Refuse fullRetired entries outside `supported` or naming an endpoint."""
    unknown = sorted(retired - set(supported))
    if unknown:
        raise PlanError(f"fullRetired names unknown version(s): {', '.join(unknown)}")
    retired_edges = sorted(retired & set(edges))
    if retired_edges:
        raise PlanError(f"fullRetired may not retire endpoint(s): {', '.join(retired_edges)}")


def full_cells(supported: list[str], retired: set[str], dotnet: str) -> list[dict[str, str]]:
    """Return full-scope matrix cells: endpoints on both TFMs, intermediates on primary."""
    edges = edge_versions(supported)
    check_full_retired(supported, retired, edges)
    edge_set = set(edges)
    active = [version for version in supported if version not in retired]
    if split_list(dotnet):
        frameworks = select_frameworks(dotnet)
        return [cell(version, framework, True) for version in active for framework in frameworks]
    primary = FRAMEWORKS[-1]
    cells: list[dict[str, str]] = []
    for version in active:
        target_frameworks = FRAMEWORKS if version in edge_set else (primary,)
        for framework in target_frameworks:
            cells.append(cell(version, framework, True))
    return cells


def edge_cells(supported: list[str], dotnet: str) -> list[dict[str, str]]:
    """Return diagonal PR edge cells unless an explicit framework narrows them."""
    edges = edge_versions(supported)
    if split_list(dotnet) or len(edges) != 2 or len(FRAMEWORKS) < 2:
        frameworks = select_frameworks(dotnet)
        return [cell(version, framework, True) for version in edges for framework in frameworks]
    return [
        cell(edges[0], FRAMEWORKS[0], True),
        cell(edges[-1], FRAMEWORKS[-1], True),
    ]


def plan(
    manifest: dict[str, t.Any],
    *,
    event: str,
    ref: str = "",
    scope: str = "",
    tmux_ref: str = "",
    dotnet: str = "",
    tmate: str = "",
) -> dict[str, t.Any]:
    """Return the matrix, the lanes and the job count for one run."""
    supported: list[str] = manifest["supported"]
    retired = set(manifest.get("fullRetired", []))
    edges = edge_versions(supported)
    chosen = resolve_scope(event, ref, scope)
    check_scope_inputs(chosen, tmux_ref)

    if chosen == "custom":
        frameworks = select_frameworks(dotnet)
        versions = custom_refs(tmux_ref)
        cells = [
            cell(version, framework, version in supported)
            for version in versions
            for framework in frameworks
        ]
    elif chosen == "full":
        cells = full_cells(supported, retired, dotnet)
    else:
        cells = edge_cells(supported, dotnet)

    require_cells(cells)
    if chosen != "custom" and len(edges) == 2:
        oldest, newest = edges
        for each in cells:
            if (each["tmux"], each["framework"]) == (newest, FRAMEWORKS[-1]):
                each["stop_floor"] = oldest

    lanes = select_lanes(chosen, event, manifest["rejected"])
    assign_tmate(event, tmate or "off", cells, lanes)

    run_matrix = matrix_job_planned(chosen, cells)
    edge_oldest, edge_newest = edge_targets(run_matrix, cells)
    expected = (
        FIXED_JOBS
        + (len(cells) if run_matrix else 0)
        + int(bool(lanes["rejected"]))
        + int(lanes["exact_3_7"])
        + int(lanes["advisory"])
    )
    return {
        "scope": chosen,
        "matrix": {"include": cells},
        "run_matrix": run_matrix,
        "edge_oldest": edge_oldest,
        "edge_newest": edge_newest,
        "rejected": lanes["rejected"],
        "exact_3_7": lanes["exact_3_7"],
        "advisory": lanes["advisory"],
        "expected_jobs": expected,
    }


def summary(result: dict[str, t.Any]) -> str:
    """Describe a plan for the job summary."""
    cells = result["matrix"]["include"]
    mode = "job" if result.get("run_matrix", True) else "inline in build job"
    lines = [
        f"### tmux plan: {result['scope']}",
        "",
        f"Expected jobs in this workflow: {result['expected_jobs']}",
        "",
    ]
    lines += [
        f"- tmux {each['tmux']} on {each['framework']} ({each['kind']}, {mode})" for each in cells
    ]
    lines += [f"- tmux {each} is refused" for each in result["rejected"]]
    if result["exact_3_7"]:
        lines.append("- tmux 3.7 exactly")
    if result["advisory"]:
        lines.append("- tmux master (advisory)")
    return "\n".join(lines) + "\n"


def outputs(result: dict[str, t.Any]) -> dict[str, str]:
    """Flatten a plan into single-line workflow outputs."""
    separators = (",", ":")
    rejected = list(result["rejected"])
    rejected_slots = {
        f"rejected_{index}": (rejected[index] if index < len(rejected) else "")
        for index in range(4)
    }
    return {
        "scope": result["scope"],
        "matrix": json.dumps(result["matrix"], separators=separators),
        "run_matrix": "true" if result["run_matrix"] else "false",
        "edge_oldest": result["edge_oldest"],
        "edge_newest": result["edge_newest"],
        "rejected": json.dumps(rejected, separators=separators),
        **rejected_slots,
        "exact_3_7": "true" if result["exact_3_7"] else "false",
        "advisory": "true" if result["advisory"] else "false",
        "expected_jobs": str(result["expected_jobs"]),
    }


def _verify_tmux_version(
    binary: str,
    expected: str,
    *,
    env: dict[str, str] | None = None,
    label: str = "tmux",
) -> None:
    """Run `binary -V` and require an exact `tmux <expected>` match."""
    try:
        reported = subprocess.check_output([binary, "-V"], env=env, text=True).strip()
    except (subprocess.CalledProcessError, OSError) as error:
        raise PlanError(f"{label} -V failed: {error}") from error
    if reported != f"tmux {expected}":
        raise PlanError(f"expected {label} 'tmux {expected}', got {reported!r}")


def run_edges(
    cells: list[dict[str, str]],
    tmux_map: dict[str, str],
    *,
    results_root: pathlib.Path,
    runner: t.Callable[[list[str], dict[str, str]], subprocess.CompletedProcess[str] | int]
    | None = None,
) -> None:
    """Execute planned edge legs sequentially against unpacked release assemblies."""
    base_path = os.environ.get("PATH", "")
    failures: list[str] = []

    def invoke(command: list[str], env: dict[str, str], label: str) -> None:
        try:
            if runner is not None:
                outcome = runner(command, env)
                code = (
                    outcome.returncode
                    if isinstance(outcome, subprocess.CompletedProcess)
                    else outcome
                )
            else:
                code = subprocess.run(command, env=env, check=False).returncode
        except OSError as error:
            raise PlanError(f"{label} failed to start: {error}") from error
        if code != 0:
            raise PlanError(f"{label} exited with {code}")

    for cell_entry in cells:
        tmux_name = cell_entry["tmux"]
        framework = cell_entry["framework"]
        expected = cell_entry.get("expected", "")
        slug = cell_entry.get("slug", tmux_name.replace("/", "-"))
        stop_floor = cell_entry.get("stop_floor", "")
        print(f"=== Edge leg: tmux {tmux_name} on {framework} ===", flush=True)
        binary = tmux_map.get(tmux_name, "")
        if not binary:
            failures.append(f"tmux {tmux_name} on {framework}: missing tmux binary path")
            continue
        floor_binary = tmux_map.get(stop_floor, "") if stop_floor else ""
        if stop_floor and not floor_binary:
            failures.append(
                f"tmux {tmux_name} on {framework}: missing stop_floor binary for {stop_floor}"
            )
            continue

        cell_env = dict(os.environ)
        cell_env["PATH"] = f"{pathlib.Path(binary).parent}{os.pathsep}{base_path}"
        cell_env["LIBTMUX_TEST_TMUX"] = binary
        cell_env["LIBTMUX_FLOOR_TMUX"] = floor_binary
        cell_env["LIBTMUX_EXPECTED_TMUX_VERSION"] = expected
        cell_env["LIBTMUX_INTEGRATION_REQUIRED"] = "1"
        cell_env["LIBTMUX_TEST_FRAMEWORK"] = framework
        cell_env["MATRIX_FRAMEWORK"] = framework
        results_dir = results_root / f"{slug}-{framework}"
        results_dir.mkdir(parents=True, exist_ok=True)

        try:
            if expected:
                if runner is None:
                    _verify_tmux_version(binary, expected, env=cell_env)
                else:
                    invoke([binary, "-V"], cell_env, "tmux -V")
            invoke(
                [
                    "dotnet",
                    "test",
                    "--test-modules",
                    f"tests/LibTmux.Workspace.Cli.Tests/bin/Release/{framework}/LibTmux.Workspace.Cli.Tests.dll",
                    "--fail-skips",
                    "on",
                    "--minimum-expected-tests",
                    "80",
                ],
                cell_env,
                "Workspace CLI tests",
            )
            try:
                invoke(
                    [
                        "dotnet",
                        "test",
                        "--test-modules",
                        f"tests/LibTmux.IntegrationTests/bin/Release/{framework}/LibTmux.IntegrationTests.dll",
                        "--filter-not-class",
                        "LibTmux.IntegrationTests.Documentation.ReadmeExampleTests",
                        "--filter-not-method",
                        "*Stopping_a_server_uses_the_version_read_at_stop_entry",
                        "--minimum-expected-tests",
                        "800",
                        "--hangdump",
                        "--hangdump-timeout",
                        "5m",
                        "--hangdump-type",
                        "Mini",
                        "--results-directory",
                        str(results_dir),
                    ],
                    cell_env,
                    "Integration tests",
                )
            except PlanError:
                for hang_log in sorted(results_dir.glob("dotnet_*_hang.log")):
                    print(hang_log.read_text(encoding="utf-8", errors="replace"), flush=True)
                raise
            if stop_floor:
                if runner is None:
                    _verify_tmux_version(floor_binary, stop_floor, env=cell_env, label="floor")
                else:
                    invoke([floor_binary, "-V"], cell_env, "floor tmux -V")
                invoke(
                    [
                        "dotnet",
                        "test",
                        "--test-modules",
                        f"tests/LibTmux.IntegrationTests/bin/Release/{framework}/LibTmux.IntegrationTests.dll",
                        "--filter-method",
                        "*Stopping_a_server_uses_the_version_read_at_stop_entry",
                        "--fail-skips",
                        "on",
                        "--minimum-expected-tests",
                        "2",
                    ],
                    cell_env,
                    "Mixed-version stop tests",
                )
            invoke(
                [
                    "uv",
                    "run",
                    "scripts/example-programs/example_programs.py",
                    "run",
                    "fsharp",
                    "--framework",
                    framework,
                ],
                cell_env,
                "F# example",
            )
            invoke(
                [
                    "uv",
                    "run",
                    "scripts/example-programs/example_programs.py",
                    "run",
                    "csharp",
                    "--framework",
                    framework,
                ],
                cell_env,
                "C# complete programs",
            )
            print(f"PASS edge leg: tmux {tmux_name} on {framework}", flush=True)
        except PlanError as error:
            print(
                f"::error::Edge leg failed (tmux {tmux_name} on {framework}): {error}", flush=True
            )
            failures.append(f"tmux {tmux_name} on {framework}: {error}")

    if failures:
        raise PlanError(f"edge matrix failed ({len(failures)} leg(s)): {'; '.join(failures)}")


def run_rejected(
    versions: list[str],
    floor_binary: str,
    rejected_map: dict[str, str],
    floor_version: str = "3.3a",
    *,
    runner: t.Callable[[list[str], dict[str, str]], subprocess.CompletedProcess[str] | int]
    | None = None,
) -> None:
    """Verify every refused tmux daemon sequentially behind the supported floor client."""
    if not versions:
        raise PlanError("no rejected tmux versions configured")
    if not floor_binary:
        raise PlanError("missing floor tmux binary path")
    if runner is None:
        _verify_tmux_version(floor_binary, floor_version, label="floor client")
    failures: list[str] = []
    for version in versions:
        rejected_binary = rejected_map.get(version, "")
        if not rejected_binary:
            failures.append(f"tmux {version}: missing rejected binary path")
            continue
        lane_env = dict(os.environ)
        lane_env["LIBTMUX_TEST_TMUX"] = floor_binary
        lane_env["LIBTMUX_FLOOR_TMUX"] = floor_binary
        lane_env["LIBTMUX_REJECTED_TMUX"] = rejected_binary
        lane_env["LIBTMUX_REJECTED_REQUIRED"] = "1"
        lane_env.setdefault("TMUX_TMPDIR", "/tmp/libtmux-dotnet-test")
        try:
            if runner is None:
                _verify_tmux_version(rejected_binary, version, label="rejected")
                try:
                    code = subprocess.run(
                        [
                            "uv",
                            "run",
                            "scripts/rejected-lane/rejected_lane.py",
                            "--version",
                            version,
                        ],
                        env=lane_env,
                        check=False,
                    ).returncode
                except OSError as error:
                    raise PlanError(f"rejected_lane failed to start: {error}") from error
            else:
                outcome = runner(
                    ["uv", "run", "scripts/rejected-lane/rejected_lane.py", "--version", version],
                    lane_env,
                )
                code = (
                    outcome.returncode
                    if isinstance(outcome, subprocess.CompletedProcess)
                    else outcome
                )
            if code != 0:
                raise PlanError(f"rejected_lane exited with {code}")
        except PlanError as error:
            print(f"::error::Rejected daemon failed (tmux {version}): {error}", flush=True)
            failures.append(f"tmux {version}: {error}")
    if failures:
        raise PlanError(f"rejected lane failed ({len(failures)}): {'; '.join(failures)}")


def main(argv: list[str] | None = None) -> int:
    """Print the plan, and write it where a workflow can read it."""
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--manifest", type=pathlib.Path, default=MANIFEST)
    parser.add_argument("--event", default="", help="github.event_name")
    parser.add_argument("--ref", default="", help="github.ref")
    parser.add_argument("--scope", default="", help="edges, full or custom")
    parser.add_argument("--tmux-ref", default="", help="comma-separated tmux refs")
    parser.add_argument("--dotnet", default="", help="comma-separated target frameworks")
    parser.add_argument("--tmate", default="", help="off, before-tests or on-failure")
    parser.add_argument("--github-output", type=pathlib.Path, help="the GITHUB_OUTPUT file")
    parser.add_argument("--summary", type=pathlib.Path, help="the GITHUB_STEP_SUMMARY file")
    parser.add_argument(
        "--run-edges",
        action="store_true",
        help="execute planned edge legs inline from MATRIX_JSON and EDGE_* env",
    )
    parser.add_argument(
        "--run-rejected",
        action="store_true",
        help="execute planned unsupported daemon refusal checks from REJECTED_* env",
    )
    parser.add_argument("--results-dir", type=pathlib.Path, help="directory for edge hang dumps")
    arguments = parser.parse_args(argv)

    if arguments.run_edges:
        try:
            matrix_payload = json.loads(os.environ.get("MATRIX_JSON", '{"include":[]}'))
            edge_cells = t.cast(list[dict[str, str]], matrix_payload["include"])
            tmux_map: dict[str, str] = {}
            for key_name, bin_name in (
                ("EDGE_OLDEST", "EDGE_OLDEST_BINARY"),
                ("EDGE_NEWEST", "EDGE_NEWEST_BINARY"),
            ):
                ver = os.environ.get(key_name, "")
                binary = os.environ.get(bin_name, "")
                if ver:
                    tmux_map[ver] = binary
            results_root = arguments.results_dir or (
                pathlib.Path(os.environ.get("RUNNER_TEMP", "/tmp")) / "integration-results"
            )
            run_edges(edge_cells, tmux_map, results_root=results_root)
        except (PlanError, KeyError, json.JSONDecodeError) as error:
            print(f"edges: {error}", file=sys.stderr)
            return 1
        return 0

    if arguments.run_rejected:
        try:
            manifest = load_manifest(arguments.manifest)
            floor_version = str(manifest["minimum"])
            versions = t.cast(list[str], json.loads(os.environ.get("REJECTED_JSON", "[]")))
            floor_binary = os.environ.get("LIBTMUX_FLOOR_TMUX", "")
            rejected_map: dict[str, str] = {}
            for index in range(4):
                ver = os.environ.get(f"REJECTED_{index}", "")
                binary = os.environ.get(f"REJECTED_{index}_BINARY", "")
                if ver:
                    rejected_map[ver] = binary
            run_rejected(versions, floor_binary, rejected_map, floor_version=floor_version)
        except (PlanError, KeyError, json.JSONDecodeError, OSError) as error:
            print(f"rejected: {error}", file=sys.stderr)
            return 1
        return 0

    if not arguments.event:
        parser.error("--event is required unless --run-edges or --run-rejected is set")

    try:
        result = plan(
            load_manifest(arguments.manifest),
            event=arguments.event,
            ref=arguments.ref,
            scope=arguments.scope,
            tmux_ref=arguments.tmux_ref,
            dotnet=arguments.dotnet,
            tmate=arguments.tmate,
        )
    except PlanError as error:
        print(f"plan: {error}", file=sys.stderr)
        return 1

    print(json.dumps(result, indent=2))
    if arguments.github_output:
        with arguments.github_output.open("a", encoding="utf-8") as handle:
            for key, value in outputs(result).items():
                handle.write(f"{key}={value}\n")
    if arguments.summary:
        with arguments.summary.open("a", encoding="utf-8") as handle:
            handle.write(summary(result))
    return 0


if __name__ == "__main__":
    sys.exit(main())
