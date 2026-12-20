# /// script
# requires-python = ">=3.10"
# dependencies = ["PyYAML>=6,<7"]
# [tool.uv]
# exclude-newer = "3 days"
# ///
"""Validate the required CI dependency graph, permissions and coverage.

Actionlint owns workflow syntax and expressions. This checker owns the release
policy, using YAML values so comments cannot satisfy required dependencies.
"""

from __future__ import annotations

import argparse
import json
import pathlib
import re
import runpy
import sys
import typing as t

import yaml

TARGET_FRAMEWORKS = {"net10.0", "net11.0"}

TMATE_ACTION = "mxschmitt/action-tmate"

# The shared actions every workflow takes apt-get and tmux builds from. A tag
# or branch can move under a job, so each is pinned to a full commit.
SHARED_ACTIONS = "libtmux/.github/actions/"
PINNED_SHARED_ACTION = re.compile(r"libtmux/\.github/actions/[a-z-]+@[0-9a-f]{40}")

# apt or apt-get as a command: first on a line, after a shell separator, or
# after sudo. A word like "the apt tmux" in an echo does not match.
RAW_APT = re.compile(r"(?:^|[;&|(`]\s*|\bsudo\s+(?:-\S+\s+)*)apt(?:-get)?(?=\s|$)")

# The lanes that run beside the supported matrix, each with the plan output
# that puts it in scope. The aggregate requires a planned lane to succeed and
# an unplanned one to be skipped.
PLANNED_LANES = {
    "exact_3_7": "needs.build.outputs.exact_3_7 == 'true'",
    "matrix": "needs.build.outputs.run_matrix == 'true'",
    "rejected": "needs.build.outputs.rejected != '[]'",
}


if t.TYPE_CHECKING:
    from yaml import BaseLoader as _BaseLoader
else:
    try:
        from yaml import CBaseLoader as _BaseLoader
    except ImportError:  # PyYAML built without libyaml
        from yaml import BaseLoader as _BaseLoader


class WorkflowLoader(_BaseLoader):
    """Read scalars literally, including GitHub's YAML 1.2 `on` key."""

    def construct_mapping(self, node: yaml.MappingNode, deep: bool = False) -> dict:
        """Reject duplicate keys instead of silently replacing policy."""
        result = {}
        for key_node, value_node in node.value:
            key = self.construct_object(key_node, deep=deep)
            if key in result:
                raise ValueError(f"duplicate YAML key: {key}")
            result[key] = self.construct_object(value_node, deep=deep)
        return result


def misread_as_booleans(source: str) -> list[str]:
    """Name each dispatch input with a default or option YAML reads as a boolean.

    GitHub reads a workflow as YAML 1.1, where an unquoted off is false. The
    loader above reads scalars literally and cannot see it, so this one does.
    """
    document = yaml.safe_load(source)
    triggers = document.get("on", document.get(True, {}))
    inputs = triggers.get("workflow_dispatch", {}).get("inputs", {})
    return [
        name
        for name, spec in inputs.items()
        if any(isinstance(value, bool) for value in [spec.get("default"), *spec.get("options", [])])
    ]


def names(value: object) -> set[str]:
    """Normalize a literal GitHub dependency or event list."""
    if isinstance(value, str):
        return {value}
    if isinstance(value, (list, dict)):
        return set(value)
    return set()


def raw_apt_calls(root: pathlib.Path) -> list[str]:
    """Name each workflow or action step that runs apt-get or apt directly.

    The libtmux apt-get action bounds apt-get with a timeout and rotates the
    mirror on a hang (actions/runner-images#15040), which protects a job only
    while every call goes through it.
    """
    errors: list[str] = []
    github = root / ".github"
    paths = [
        path
        for suffix in ("yml", "yaml")
        for path in [
            *sorted((github / "workflows").glob(f"*.{suffix}")),
            *sorted((github / "actions").glob(f"*/action.{suffix}")),
        ]
    ]
    for path in paths:
        where = path.relative_to(root).as_posix()
        try:
            document = yaml.load(path.read_text(encoding="utf-8"), Loader=WorkflowLoader)
        except (OSError, ValueError, yaml.YAMLError) as error:
            errors.append(f"{where}: {error}")
            continue
        if not isinstance(document, dict):
            continue
        jobs, runs = document.get("jobs"), document.get("runs")
        scopes = {
            f"job {name}": value.get("steps")
            for name, value in (jobs if isinstance(jobs, dict) else {}).items()
            if isinstance(value, dict)
        }
        scopes["composite action"] = runs.get("steps") if isinstance(runs, dict) else None
        for scope, steps in scopes.items():
            for index, step in enumerate(steps if isinstance(steps, list) else [], 1):
                if not isinstance(step, dict) or not isinstance(step.get("run"), str):
                    continue
                label = step.get("name") or step.get("id") or f"#{index}"
                for line in step["run"].splitlines():
                    command = line.strip()
                    if not command.startswith("#") and RAW_APT.search(command):
                        errors.append(
                            f"{where}: {scope}, step {label!r}: calls `{command}` "
                            "directly; run it through the libtmux/.github apt-get action"
                        )
    return errors


def unpinned_shared_actions(root: pathlib.Path) -> list[str]:
    """Name each step that takes a libtmux shared action by anything but a full commit."""
    errors: list[str] = []
    for path in sorted((root / ".github/workflows").glob("*.yml")):
        where = path.relative_to(root).as_posix()
        try:
            document = yaml.load(path.read_text(encoding="utf-8"), Loader=WorkflowLoader)
        except (OSError, ValueError, yaml.YAMLError) as error:
            errors.append(f"{where}: {error}")
            continue
        jobs = document.get("jobs") if isinstance(document, dict) else None
        for name, value in (jobs if isinstance(jobs, dict) else {}).items():
            steps = value.get("steps") if isinstance(value, dict) else None
            for index, step in enumerate(steps if isinstance(steps, list) else [], 1):
                uses = step.get("uses") if isinstance(step, dict) else None
                if (
                    isinstance(uses, str)
                    and uses.startswith(SHARED_ACTIONS)
                    and PINNED_SHARED_ACTION.fullmatch(uses) is None
                ):
                    label = step.get("name") or step.get("id") or f"#{index}"
                    errors.append(
                        f"{where}: job {name}, step {label!r}: pin {uses.split('@')[0]} "
                        "to a full commit SHA"
                    )
    return errors


def verify(root: pathlib.Path) -> list[str]:
    """Return violations of the repository's required workflow policy."""
    errors: list[str] = []
    documents: dict[str, dict[str, t.Any]] = {}
    sources: dict[str, str] = {}
    for name in ("dotnet", "dotnet-tmux", "release"):
        try:
            source = (root / f".github/workflows/{name}.yml").read_text(encoding="utf-8")
            document = yaml.load(source, Loader=WorkflowLoader)
            if not isinstance(document, dict) or not isinstance(document.get("jobs"), dict):
                raise TypeError("expected a workflow with jobs")
            documents[name] = document
            sources[name] = source
        except (OSError, TypeError, ValueError, yaml.YAMLError) as error:
            errors.append(f"{name}.yml: {error}")
    if errors:
        return errors

    def require(condition: bool, message: str) -> None:
        if not condition:
            errors.append(message)

    def job(workflow: str, name: str) -> dict[str, t.Any]:
        value = documents[workflow]["jobs"].get(name)
        if not isinstance(value, dict):
            errors.append(f"{workflow}.{name}: missing required job")
            return {}
        require(
            value.get("continue-on-error", "false") == "false",
            f"{workflow}.{name}.continue-on-error must be false",
        )
        return value

    def needs(workflow: str, name: str, expected: set[str]) -> dict[str, t.Any]:
        value = job(workflow, name)
        require(
            expected <= names(value.get("needs")),
            f"{workflow}.{name}.needs must include {', '.join(sorted(expected))}",
        )
        return value

    def required_step(
        workflow: str,
        name: str,
        identifier: str,
        condition: str | None = None,
    ) -> dict[str, t.Any]:
        steps = [
            step for step in job(workflow, name).get("steps", []) if step.get("id") == identifier
        ]
        label = f"{workflow}.{name}.{identifier}"
        require(len(steps) == 1, f"{label}: missing required step")
        if len(steps) != 1:
            return {}
        step = steps[0]
        require(bool(step.get("run")), f"{label}: must execute a command")
        require(
            step.get("continue-on-error", "false") == "false",
            f"{label}.continue-on-error must be false",
        )
        if condition is None:
            require("if" not in step, f"{label}.if may not skip required execution")
        else:
            require(
                "".join(str(step.get("if", "")).split()) == "".join(condition.split()),
                f"{label}.if must reject every unsuccessful dependency",
            )
        return step

    def runs(workflow: str, name: str, prefix: str) -> str:
        """Join the commands of the steps in a job whose name starts with `prefix`.

        A group of steps stands in for one required step, so none of them may
        skip or forgive a failure.
        """
        commands = []
        for step in job(workflow, name).get("steps", []):
            if not isinstance(step.get("run"), str) or not str(step.get("name", "")).startswith(
                prefix
            ):
                continue
            require(
                "if" not in step and step.get("continue-on-error", "false") == "false",
                f"{workflow}.{name}: step {step.get('name')!r} may not set if or continue-on-error",
            )
            commands.append(step["run"])
        return "\n".join(commands)

    def aggregate(
        workflow: str,
        name: str,
        dependencies: set[str],
        planned: dict[str, str] | None = None,
    ) -> None:
        planned = planned or {}
        value = needs(workflow, name, dependencies | set(planned))
        require(
            value.get("if") in {"always()", "${{ always() }}"},
            f"{workflow}.{name}.if must be always()",
        )
        checks = " || ".join(
            f"needs.{dependency}.result != ({planned[dependency]} && 'success' || 'skipped')"
            if dependency in planned
            else f"needs.{dependency}.result != 'success'"
            for dependency in sorted(names(value.get("needs")))
        )
        condition = "${{ always() && (" + checks + ") }}"
        step = required_step(workflow, name, "require-success", condition)
        require(
            step.get("run", "").strip() == "exit 1",
            f"{workflow}.{name}.require-success must fail the job",
        )

    sdk = json.loads((root / "global.json").read_text(encoding="utf-8"))["sdk"]["version"]
    pins = (root / ".tool-versions").read_text(encoding="utf-8")
    dotnet = re.search(r"^[ \t]*dotnet[ \t]+([^\s#]+)", pins, re.MULTILINE)
    require(
        dotnet is not None and dotnet[1] == sdk,
        f".tool-versions must list the .NET SDK {sdk} from global.json first",
    )

    for name, document in documents.items():
        require(
            document.get("permissions") == {"contents": "read"},
            f"{name}.permissions must default to contents: read",
        )
        for job_name, value in document["jobs"].items():
            if name == "release" and job_name == "publish":
                continue
            require(
                "permissions" not in value or value["permissions"] == {"contents": "read"},
                f"{name}.{job_name}.permissions may not elevate the workflow default",
            )

    for name in ("dotnet", "dotnet-tmux"):
        require(
            "workflow_call" in names(documents[name].get("on")),
            f"{name} must expose workflow_call",
        )
        concurrency = documents[name].get("concurrency", {})
        require(
            "".join(str(concurrency.get("group", "")).split())
            == f"{name}-${{{{github.ref}}}}${{{{github.event_name=='workflow_dispatch'"
            "&&format('-{0}',github.run_id)||''}}",
            f"{name}.concurrency must add github.run_id to a dispatch run's group",
        )
        require(
            concurrency.get("cancel-in-progress") == "true",
            f"{name}.concurrency must still cancel a superseded push",
        )

    aggregate("dotnet", "gate", {"build", "windows"})
    for name in ("build", "windows"):
        required = job("dotnet", name)
        require("if" not in required, f"dotnet.{name}.if may not skip a required build")
    for identifier in (
        "fsharp-format",
        "fsharp-unit-net10",
        "fsharp-unit-net11",
        "fsharp-package-consumer",
        "fsharp-sdk10-consumer",
        "fsharp-readme-quickstart",
        "fsharp-aot-smoke",
        "fsharp-examples",
        "fsharp-packed-examples",
        "fsharp-trimmed-smoke",
        "fsharp-fsdocs",
    ):
        required_step("dotnet", "build", identifier)
    # Each of these is a restore, a run per framework, and the step that carries
    # the id; none of the steps may skip or forgive a failure.
    for group in ("F# package consumer", "F# ahead-of-time smoke test", "F# example console"):
        runs("dotnet", "build", group)

    required_step("dotnet", "build", "fsharp-packed-examples")
    examples_run = runs("dotnet", "build", "F# packed example console")
    require(
        all(f"--framework {framework}" in examples_run for framework in sorted(TARGET_FRAMEWORKS))
        and "uv run scripts/docs/verify_api_examples.py" in examples_run
        and "--packages artifacts/packages" in examples_run
        and '--output "${RUNNER_TEMP}/libtmux-api-examples"' in examples_run
        and examples_run.count("-p:UsePackageReferences=true") >= 3,
        "dotnet.build.fsharp-packed-examples must execute every complete program on both packed frameworks",
    )

    quickstart = required_step("dotnet", "build", "fsharp-readme-quickstart")
    quickstart_setup = runs("dotnet", "build", "F# README quickstart:")
    require(
        quickstart.get("run", "").startswith(
            "uv run scripts/example-programs/example_programs.py quickstart"
        )
        and all(
            f"--framework {framework}" in quickstart.get("run", "")
            for framework in sorted(TARGET_FRAMEWORKS)
        )
        and quickstart_setup.count("-p:UsePackageReferences=true") >= 2,
        "dotnet.build.fsharp-readme-quickstart must compare the packed program's output with the README",
    )

    sdk10 = required_step("dotnet", "build", "fsharp-sdk10-consumer")
    sdk10_run = runs("dotnet", "build", "F# SDK 10 consumer")
    require(
        sdk10.get("env", {}).get("NUGET_PACKAGES")
        == "${{ runner.temp }}/libtmux-fsharp-sdk10-consumer"
        and sdk10.get("working-directory") == "tests/LibTmux.FSharp.Sdk10Consumer"
        and "dotnet --version | grep --quiet '^10\\.0\\.4'" in sdk10_run
        and "dotnet restore" in sdk10_run
        and "dotnet run" in sdk10_run,
        "dotnet.build.fsharp-sdk10-consumer must build and run with the .NET 10 SDK",
    )

    trimmed = required_step("dotnet", "build", "fsharp-trimmed-smoke")
    trimmed_run = runs("dotnet", "build", "F# trimmed smoke test")
    trimmed_project = "tests/LibTmux.FSharp.AotSmoke/LibTmux.FSharp.AotSmoke.fsproj"
    trimmed_lines = {line.strip() for line in trimmed_run.splitlines()}
    require(
        trimmed.get("env", {}).get("NUGET_PACKAGES")
        == "${{ runner.temp }}/libtmux-fsharp-trimmed-smoke"
        and f"dotnet restore {trimmed_project}" in trimmed_run
        and trimmed_run.count(f"dotnet publish {trimmed_project}") == len(TARGET_FRAMEWORKS)
        and "--configfile tests/NuGet.config" in trimmed_run
        and trimmed_run.count("--runtime linux-x64") >= 3
        and trimmed_run.count("--no-restore") >= len(TARGET_FRAMEWORKS)
        and trimmed_run.count("-p:PublishAot=false") >= 3
        and trimmed_run.count("-p:PublishTrimmed=true") >= 3
        and all(
            f"--framework {framework}" in trimmed_run
            and f'--output "${{RUNNER_TEMP}}/libtmux-fsharp-trimmed/{framework}"' in trimmed_run
            and f'"${{RUNNER_TEMP}}/libtmux-fsharp-trimmed/{framework}/LibTmux.FSharp.AotSmoke"'
            in trimmed_lines
            for framework in sorted(TARGET_FRAMEWORKS)
        ),
        "dotnet.build.fsharp-trimmed-smoke must publish and run both packed trimmed frameworks",
    )

    fsdocs = required_step("dotnet", "build", "fsharp-fsdocs")
    require(
        "uv run scripts/docs/sync_fsdocs_reference.py --check" in fsdocs.get("run", ""),
        "dotnet.build.fsharp-fsdocs must check the generated member reference",
    )

    fsharp_format = required_step("dotnet", "build", "fsharp-format")
    require(
        "examples" in fsharp_format.get("run", "").split(),
        "dotnet.build.fsharp-format must check F# examples",
    )
    document_runs = {step.get("run") for step in job("dotnet", "build").get("steps", [])}
    require(
        "uv run python scripts/docs/render_api_reference.py --fsharp --check" in document_runs,
        "dotnet.build must check the F# API reference",
    )
    require(
        "uv run python scripts/docs/sync_fsharp_snippets.py --check" in document_runs,
        "dotnet.build must check F# snippets",
    )

    plan_script = runpy.run_path(str(root / "scripts/tmux-plan/plan.py"))
    require(
        set(plan_script["FRAMEWORKS"]) == TARGET_FRAMEWORKS,
        "supported framework matrix differs",
    )
    tmux_workflow = documents["dotnet-tmux"]
    triggers = tmux_workflow.get("on", {})
    call_inputs = triggers.get("workflow_call", {}).get("inputs", {})
    require(
        call_inputs.get("scope", {}).get("required") == "true",
        "dotnet-tmux.workflow_call must require the scope input",
    )
    dispatch_inputs = triggers.get("workflow_dispatch", {}).get("inputs", {})
    for input_name in misread_as_booleans(sources["dotnet-tmux"]):
        errors.append(
            f"dotnet-tmux.workflow_dispatch.{input_name}: quote the values, "
            "which YAML reads as booleans and GitHub offers as true or false"
        )
    for name in ("scope", "tmux-ref", "dotnet", "tmate"):
        require(
            name in dispatch_inputs,
            f"dotnet-tmux.workflow_dispatch must offer the {name} input",
        )
    require(
        dispatch_inputs.get("scope", {}).get("default") == "edges"
        and names(dispatch_inputs.get("scope", {}).get("options")) == set(plan_script["SCOPES"]),
        "dotnet-tmux.workflow_dispatch scope must default to edges and offer every scope",
    )
    for job_name, value in tmux_workflow["jobs"].items():
        for step in value.get("steps", []):
            run = step.get("run", "")
            require(
                "${{ inputs." not in run and "${{ github.event.inputs." not in run,
                f"dotnet-tmux.{job_name}: pass inputs to a run step through env",
            )

    producer = job("dotnet-tmux", "build")
    require("if" not in producer, "dotnet-tmux.build.if may not skip the producer")
    plan_step = required_step("dotnet-tmux", "build", "plan")
    require(
        "scripts/tmux-plan/plan.py" in plan_step.get("run", ""),
        "dotnet-tmux.build.plan must run the plan script",
    )
    plan_env = plan_step.get("env", {})
    require(
        plan_env.get("EVENT") == "${{ github.event_name }}"
        and plan_env.get("SCOPE") == "${{ inputs.scope }}"
        and plan_env.get("TMUX_REF") == "${{ inputs.tmux-ref }}"
        and plan_env.get("DOTNET") == "${{ inputs.dotnet }}"
        and plan_env.get("TMATE") == "${{ inputs.tmate }}",
        "dotnet-tmux.build.plan must read the event and every input through env",
    )
    for output in (
        "matrix",
        "run_matrix",
        "rejected",
        "rejected_0",
        "rejected_1",
        "rejected_2",
        "rejected_3",
        "exact_3_7",
        "advisory",
    ):
        require(
            producer.get("outputs", {}).get(output) == "${{ steps.plan.outputs." + output + " }}",
            f"dotnet-tmux.build must publish the {output} output",
        )
    edge_step = required_step("dotnet-tmux", "build", "edge-matrix")
    edge_run = edge_step.get("run", "")
    edge_env = edge_step.get("env", {})
    require(
        "scripts/tmux-plan/plan.py --run-edges" in edge_run
        and "tar -xzf artifacts/integration.tar.gz" in edge_run
        and edge_env.get("RUN_MATRIX") == "${{ steps.plan.outputs.run_matrix }}"
        and edge_env.get("MATRIX_JSON") == "${{ steps.plan.outputs.matrix }}"
        and edge_env.get("EDGE_OLDEST") == "${{ steps.plan.outputs.edge_oldest }}"
        and edge_env.get("EDGE_NEWEST") == "${{ steps.plan.outputs.edge_newest }}"
        and edge_env.get("EDGE_OLDEST_BINARY") == "${{ steps.edge-oldest.outputs.binary }}"
        and edge_env.get("EDGE_NEWEST_BINARY") == "${{ steps.edge-newest.outputs.binary }}"
        and edge_env.get("TMUX_WORKSPACE_PYTHON")
        == "${{ runner.temp }}/workspace-python/bin/python",
        "dotnet-tmux.build.edge-matrix must unpack the archived assemblies and run plan.py --run-edges",
    )

    matrix = needs("dotnet-tmux", "matrix", {"build"})
    require(
        "".join(str(matrix.get("timeout-minutes", "")).split())
        == "${{matrix.tmate=='off'&&30||60}}",
        "dotnet-tmux.matrix must cap the job and give the debugging leg 60 minutes",
    )
    debug_sessions = [
        (workflow, job_name, step)
        for workflow, document in documents.items()
        for job_name, value in document["jobs"].items()
        for step in value.get("steps", [])
        if str(step.get("uses", "")).startswith(TMATE_ACTION + "@")
    ]
    for workflow, job_name, step in debug_sessions:
        label = f"{workflow}.{job_name}"
        require(
            (workflow, job_name) == ("dotnet-tmux", "matrix"),
            f"{label}: a debugging session belongs only in the tmux matrix",
        )
        require(
            re.fullmatch(TMATE_ACTION + "@[0-9a-f]{40}", step["uses"]) is not None,
            f"{label}: the debugging action must be pinned to a full commit SHA",
        )
        require(
            step.get("with", {}).get("limit-access-to-actor") == "true",
            f"{label}: a debugging session must be limited to the actor",
        )
        require(
            bool(step.get("timeout-minutes")),
            f"{label}: a debugging session needs its own time limit",
        )
        require(
            "github.event_name=='workflow_dispatch'" in "".join(str(step.get("if", "")).split())
            and "matrix.tmate==" in "".join(str(step.get("if", "")).split()),
            f"{label}: a debugging session runs only on a dispatch, on the leg the plan chose",
        )
    for path in sorted((root / ".github/workflows").glob("*.yml")):
        if path.name != "dotnet-tmux.yml" and TMATE_ACTION in path.read_text(encoding="utf-8"):
            errors.append(f"{path.name}: a debugging session belongs only in the tmux matrix")
    require(
        len(debug_sessions) == 2,
        "dotnet-tmux.matrix must offer a debugging session before the tests and after a failure",
    )
    strategy = matrix.get("strategy", {})
    require(
        "".join(str(strategy.get("matrix", "")).split())
        == "${{fromJSON(needs.build.outputs.matrix)}}",
        "dotnet-tmux.matrix must take its legs from the plan",
    )
    require(strategy.get("fail-fast") == "false", "supported matrix fail-fast must be false")
    for lane, condition in PLANNED_LANES.items():
        planned_lane = needs("dotnet-tmux", lane, {"build"})
        require(
            "".join(str(planned_lane.get("if", "")).split()) == "".join(condition.split()),
            f"dotnet-tmux.{lane}.if must be the plan's {lane} output",
        )
    rejected_job = job("dotnet-tmux", "rejected")
    rejected_step = required_step("dotnet-tmux", "rejected", "run-rejected")
    rejected_env = rejected_step.get("env", {})
    require(
        "scripts/tmux-plan/plan.py --run-rejected" in rejected_step.get("run", "")
        and rejected_env.get("REJECTED_JSON") == "${{ needs.build.outputs.rejected }}"
        and rejected_env.get("LIBTMUX_FLOOR_TMUX") == "${{ steps.floor.outputs.binary }}"
        and all(
            rejected_env.get(f"REJECTED_{i}") == f"${{{{ needs.build.outputs.rejected_{i} }}}}"
            for i in range(4)
        )
        and "matrix" not in rejected_job.get("strategy", {}),
        "dotnet-tmux.rejected must take its versions from the plan",
    )
    advisory = documents["dotnet-tmux"]["jobs"].get("advisory", {})
    require(
        "".join(str(advisory.get("if", "")).split()) == "needs.build.outputs.advisory=='true'"
        and {"build"} <= names(advisory.get("needs")),
        "dotnet-tmux.advisory must run when the plan's advisory output says so",
    )
    fsharp_build = required_step("dotnet-tmux", "build", "fsharp-examples-build")
    fsharp_project = "examples/LibTmux.FSharp.Examples/LibTmux.FSharp.Examples.fsproj"
    build_runs = runs("dotnet-tmux", "build", "")
    require(
        f"dotnet restore {fsharp_project}" in build_runs
        and f"dotnet build {fsharp_project}" in build_runs,
        "dotnet-tmux.build must restore and build the F# example",
    )
    require(
        fsharp_build.get("run", "").strip()
        == "uv run scripts/example-programs/example_programs.py build fsharp",
        "dotnet-tmux.build must compile every F# query program",
    )
    archives = [
        step
        for step in producer.get("steps", [])
        if step.get("name") == "Archive runnable assemblies"
    ]
    require(len(archives) == 1, "dotnet-tmux.build must archive runnable assemblies")
    if len(archives) == 1:
        archive_command = archives[0].get("run", "")
        require(
            "examples/LibTmux.FSharp.Examples/bin/Release/programs" in archive_command,
            "dotnet-tmux.build must archive every F# query program",
        )
        for framework in sorted(TARGET_FRAMEWORKS):
            require(
                f"examples/LibTmux.FSharp.Examples/bin/Release/{framework}" in archive_command,
                f"dotnet-tmux.build must archive the F# example for {framework}",
            )
    integration = required_step("dotnet-tmux", "matrix", "integration-tests")
    require(
        {**matrix.get("env", {}), **integration.get("env", {})}.get("LIBTMUX_INTEGRATION_REQUIRED")
        == "1",
        "supported matrix must require integration execution",
    )
    fsharp_example = required_step("dotnet-tmux", "matrix", "fsharp-examples")
    example_env = {**matrix.get("env", {}), **fsharp_example.get("env", {})}
    require(
        example_env.get("LIBTMUX_TEST_TMUX") == "${{ steps.tmux.outputs.binary }}"
        and example_env.get("LIBTMUX_EXPECTED_TMUX_VERSION") == "${{ matrix.expected }}"
        and example_env.get("MATRIX_FRAMEWORK") == "${{ matrix.framework }}",
        "dotnet-tmux.matrix.fsharp-examples must use the selected tmux and framework",
    )
    # A release lane must run the release it names; a ref has no version to match.
    version_checks = [
        step
        for step in job("dotnet-tmux", "matrix").get("steps", [])
        if isinstance(step.get("run"), str)
        and '"${LIBTMUX_TEST_TMUX}" -V' in step["run"]
        and "LIBTMUX_EXPECTED_TMUX_VERSION" in step["run"]
    ]
    require(
        len(version_checks) == 1
        and "".join(str(version_checks[0].get("if", "")).split()) == "${{matrix.expected!=''}}",
        "dotnet-tmux.matrix must verify the selected tmux release before the examples",
    )
    require(
        fsharp_example.get("run", "").strip()
        == 'uv run scripts/example-programs/example_programs.py run fsharp --framework "${MATRIX_FRAMEWORK}"',
        "dotnet-tmux.matrix must execute every F# query program and compare its output with its guide",
    )
    csharp_build = required_step("dotnet-tmux", "build", "csharp-examples-build")
    csharp_project = "examples/LibTmux.Examples/LibTmux.Examples.csproj"
    require(
        f"dotnet restore {csharp_project}" in build_runs
        and csharp_build.get("run", "").strip()
        == "uv run scripts/example-programs/example_programs.py build csharp",
        "dotnet-tmux.build must restore and compile every complete C# program",
    )
    if len(archives) == 1:
        require(
            "examples/LibTmux.Examples/bin/Release/programs" in archives[0].get("run", ""),
            "dotnet-tmux.build must archive every complete C# program",
        )
    csharp_example = required_step("dotnet-tmux", "matrix", "csharp-examples")
    csharp_env = {**matrix.get("env", {}), **csharp_example.get("env", {})}
    require(
        csharp_env.get("LIBTMUX_TEST_TMUX") == "${{ steps.tmux.outputs.binary }}"
        and csharp_env.get("LIBTMUX_EXPECTED_TMUX_VERSION") == "${{ matrix.expected }}"
        and csharp_env.get("MATRIX_FRAMEWORK") == "${{ matrix.framework }}",
        "dotnet-tmux.matrix.csharp-examples must use the selected tmux and framework",
    )
    require(
        csharp_example.get("run", "").strip()
        == 'uv run scripts/example-programs/example_programs.py run csharp --framework "${MATRIX_FRAMEWORK}"',
        "dotnet-tmux.matrix must execute every complete C# program",
    )
    aggregate("dotnet-tmux", "compatibility", {"build"}, PLANNED_LANES)

    release = documents["release"]
    triggers = release.get("on", {})
    require(
        isinstance(triggers, dict) and triggers.get("push", {}).get("tags") == ["v*"],
        "release must trigger on v* tags",
    )
    require(
        release.get("concurrency", {}).get("cancel-in-progress") == "false",
        "release must not cancel publication in progress",
    )
    for name in (
        "validate",
        "dotnet",
        "compatibility",
        "publish",
    ):
        required = job("release", name)
        require(
            "if" not in required,
            f"release.{name}.if may not bypass prerequisite success",
        )
    required_step("release", "validate", "validate-tag")
    for name, workflow in (("dotnet", "dotnet"), ("compatibility", "dotnet-tmux")):
        required = needs("release", name, {"validate"})
        require(
            required.get("uses") == f"./.github/workflows/{workflow}.yml",
            f"release.{name}.uses must run the same-commit {workflow} workflow",
        )
    require(
        job("release", "compatibility").get("with", {}).get("scope") == "full",
        "release.compatibility must run the tmux workflow at full scope",
    )
    publish = needs("release", "publish", {"dotnet", "compatibility"})
    require(
        publish.get("environment") == "nuget",
        "release.publish must use the nuget environment",
    )
    require(
        publish.get("permissions")
        == {
            "contents": "read",
            "id-token": "write",
            "attestations": "write",
        },
        "release.publish.permissions must grant only publication and attestation access",
    )
    errors.extend(raw_apt_calls(root))
    errors.extend(unpinned_shared_actions(root))
    return errors


def main(argv: list[str] | None = None) -> int:
    """Check release policy; actionlint separately checks workflow syntax."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--root", type=pathlib.Path, default=pathlib.Path(__file__).resolve().parents[2]
    )
    errors = verify(parser.parse_args(argv).root)
    for error in errors:
        print(error, file=sys.stderr)
    return int(bool(errors))


if __name__ == "__main__":
    raise SystemExit(main())
