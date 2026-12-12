# Contributing

Thanks for looking. This repository is `libtmux` for C#: a typed,
asynchronous client for tmux, plus a query layer, a workspace builder, and an
MCP server. The gates below are what a change has to pass.

This file is how we work. For how we write — README prose, `CHANGELOG.md`,
release notes, commit messages, XML documentation, source comments, and error
messages — follow [WRITING.md](WRITING.md). Read it before changing any of
them. For layer ownership, boundaries, and review rules, read
[`REVIEW.md`](../REVIEW.md).

## Getting set up

[`global.json`](../global.json) selects the exact SDK for the solution.
[`.tool-versions`](../.tool-versions) lists it first for
[mise](https://mise.jdx.dev), followed by the .NET 8 SDK for the F# consumer.
Build with mise from the repository root.

```console
$ mise exec -- dotnet build LibTmux.slnx --configuration Release --warnaserror
```

CI does not use mise. It installs the same SDK with `actions/setup-dotnet`
from `global-json-file` and calls `dotnet` directly, so a workflow file never
carries the prefix.

Compiler inventory and package inspection run through `eng/LibTmux.Engineering`.
The support scripts live under [`scripts/`](../scripts/README.md), follow
[SCRIPTS.md](SCRIPTS.md), and run through [uv](https://docs.astral.sh/uv/).
There is no Python project file: each script carries its own PEP 723 header,
and `scripts/run_checks.py` carries a `.lock` beside it so the gate resolves the
same versions every run:

```console
$ uv lock --script scripts/run_checks.py
```

Run the four script checks through that locked runner rather than naming pytest
or ruff on the command line, which resolves whatever released that morning.
Check formatting, lint and types:

```console
$ uv run --locked --python 3.10 --script scripts/run_checks.py format
```

```console
$ uv run --locked --python 3.10 --script scripts/run_checks.py lint
```

```console
$ uv run --locked --python 3.10 --script scripts/run_checks.py types
```

Run the tests and doctests:

```console
$ uv run --locked --python 3.10 --script scripts/run_checks.py tests
```

You also need a real `tmux`, version 3.3a or newer. The suite drives one
rather than mocking it, because this library's job is being right about tmux
and only tmux can say whether it is.

Name that tmux explicitly when the machine has more than one:

```console
$ export LIBTMUX_TEST_TMUX=/usr/local/bin/tmux
```

Test, example, and benchmark harnesses read `LIBTMUX_TEST_TMUX` first, fall back
to `LIBTMUX_TMUX` when `LIBTMUX_TEST_TMUX` is unset or blank, and otherwise
resolve `tmux` on `PATH`. Published tools (`tmux-workspace` and `libtmux-mcp`)
continue to read `LIBTMUX_TMUX` at runtime and never read `LIBTMUX_TEST_TMUX`.

Without it the tests spawn whatever `tmux` their own `PATH` resolves, while a
command they send into a pane resolves it again through that pane's
interactive shell. A version-matrix install earlier on the interactive `PATH`
makes those two different binaries, and a client cannot talk to a server of
another version. What you see is `run_shell_command` timing out with no exit
status, which reads as a library bug rather than as two tmuxes.

The workspace shell tests need a Python interpreter with `tmuxp==1.74.0`.
Create the same environment as the tmux matrix before running those tests.

```console
$ uv venv --python 3.13 artifacts/workspace-python
```

```console
$ uv pip install --python artifacts/workspace-python/bin/python tmuxp==1.74.0
```

```console
$ export TMUX_WORKSPACE_PYTHON="$PWD/artifacts/workspace-python/bin/python"
```

## Native tmux in CI

The `dotnet-tmux` and benchmark workflows build the tmux versions their plan
names with the shared
[build-tmux action](https://github.com/libtmux/.github/tree/main/actions/build-tmux),
and install packages with the shared
[apt-get action](https://github.com/libtmux/.github/tree/main/actions/apt-get).
Both are pinned to a full commit, which `verify_workflows.py` enforces, and a
workflow never calls `apt-get` directly.

A release the action pins is built from its official archive and checked
against the SHA256 the action records. `master` and any other tag, branch or
commit resolve once to a commit and build from that exact commit. Only the
installed prefix is cached, under a key that names the source, the runner image,
the toolchain and the build recipe. The action validates a restored build
before using it and rebuilds one it rejects; its README has the details.
Never add a broad restore-key fallback for native binaries.

`add-to-path: 'true'` puts the build's `bin` directory on `PATH` for the later
steps of the job. Some tests run tmux from inside tmux, the way a user's
configuration does, which finds it by name, so the build under test has to be
the one on `PATH`. Adding a version to `eng/tmux/versions.json` needs that
release in the action's `tmux-releases.json` first.

## Own your tmux socket root

Give this repository a socket root of its own before running anything:

- Tests: `TMUX_TMPDIR=/tmp/libtmux-dotnet-test`
- Servers you start by hand: `TMUX_TMPDIR=/tmp/libtmux-dotnet-dev`

A connection that names no socket passes tmux none, so tmux picks the server:
the one in `TMUX` from inside a pane, otherwise the default socket under
`TMUX_TMPDIR`. An example, `tmux-workspace` or `libtmux-mcp` started by hand
therefore reaches the tmux you are using unless the shell it starts from has
moved it. Export the root above, or `LIBTMUX_SOCKET` or `LIBTMUX_SOCKET_PATH`
for a socket of its own, and clear `TMUX`.

This matters more than it looks. Several libtmux ports live on this machine
and run real tmux at the same time. A socket in the default root is reachable
by all of them, so one port's cleanup sweep kills another port's servers
mid-run — and the failure surfaces in whichever suite noticed first, which is
rarely the one that caused it. That misattribution is what turns socket
sharing into a debugging loop.

tmux reads `TMUX_TMPDIR` when it execs and puts a `-L name` socket in
`$TMUX_TMPDIR/tmux-$UID/name`, so exporting it before the run is enough. A
`-S path` socket ignores it and needs a path under the root instead.

The test projects claim a root themselves before the first test, whatever the
shell exports. Each run makes a directory of its own, `rXXXXXXXX` under
`/tmp/libtmux-dotnet-test`, owner-only and 39 bytes or less, so two test
assemblies started together never meet at `tmux-$UID/default`. They set
`TMUX_TMPDIR` and `TMPDIR` to it, clear `TMUX`, `TMUX_PANE` and every
`LIBTMUX_SOCKET*` variable, and stop with an error that names the variable when
one survives. A suite started from inside a tmux pane cannot reach that pane's
server, and a `LIBTMUX_SOCKET_PATH` left in your shell cannot move a bare
`Server.Open()`.

When the process exits, every server left anywhere under the run's directory is
stopped through its `-S` path, and the run fails with exit code 78 even when
every test passed. A server counts when connecting to its socket succeeds, so
one started with `-S <directory>/custom.sock` is found as well as one on
`tmux-$UID/default`; a socket nothing answers on is no leak, except that the
default socket counts while its file is there. Each stop is checked: the server
has stopped when a connect to it fails, retried for about three seconds.
Nothing outside the directory is stopped, no link is followed, and the sockets
the .NET runtime keeps in the temporary directory are not servers.

A run's directory goes when the run ends, once no server in it answers. tmux
leaves the socket file of a server it stopped, so a socket counts as dead when
connecting to it fails. A directory with a server still answering, or one that
did not stop when asked, stays, and the run says so. A process that refuses to
run removes its directory before it stops. A run that was killed leaves its
directory, and the next run removes it when nothing holds it, it is over a
minute old, and no server answers in it.

To keep the runs somewhere else, set `LIBTMUX_TEST_SOCKET_ROOT` to the
directory that holds them. It is refused, before any test runs, unless it is an
absolute path of 29 bytes or less in UTF-8, owner-only, not already a tmux root,
and empty of anything but earlier runs, so a directory like `/run/user/1000`
cannot be named by mistake. 29 is the longest parent at which every suite's own
socket paths fit, measured with a four-digit uid: at 30 the example namespace
has to trim a socket name, at 31 two MCP tests fail with "File name too long",
and at 50 fifty-eight more tests do. A uid of more digits leaves less room.

The claim covers the test projects. These entry points do not carry it, and each
names its own socket while clearing `TMUX`, `TMUX_PANE` and `LIBTMUX_SOCKET*`:
the F# `AotSmoke`, `Sdk8Consumer` and `PackageConsumer` programs, and the F#
`Examples` harness, which moves `TMUX_TMPDIR` into a directory of its own. The
complete C# and F# programs, including the F# `Quickstart`, make a temporary
directory, put their socket in it with `ServerConnectionOptions.SocketPath`, and
delete it after their server stops, so they need no shell setup.
`scripts/docs/verify_api_examples.py` proves that: it runs every program with
`TMUX`, `TMUX_PANE`, `TMUX_TMPDIR` and `LIBTMUX_SOCKET*` pointing at servers and
directories that do not exist, in a `TMPDIR` of its own, and fails a program
that leaves a process running or a file behind.

Two things are never safe here, because the processes and directories belong
to other workspaces:

- `pkill tmux`, or any kill by a pattern matching more than your own root
- deleting `/tmp/tmux-$UID/` or another port's root

To find what this repository left behind, list its root rather than matching
process names:

```console
$ ls /tmp/libtmux-dotnet-test/*/tmux-$(id -u)
```

A socket file outlives the server that made it, so read that listing as
candidates and confirm each with `has-session` before deciding it is alive.

## Building

Restore against the lock files, check formatting, then build with warnings as
errors:

```console
$ mise exec -- dotnet restore LibTmux.slnx --locked-mode
```

Build the benchmark's Debug references before formatting. `dotnet format`
needs the compiled F# reference used by its C# benchmarks:

```console
$ mise exec -- dotnet build \
    benchmarks/LibTmux.Benchmarks/LibTmux.Benchmarks.csproj \
    --configuration Debug \
    --no-restore \
    --warnaserror
```

```console
$ mise exec -- dotnet format LibTmux.slnx --verify-no-changes --no-restore
```

```console
$ mise exec -- dotnet build \
    LibTmux.slnx \
    --configuration Release \
    --no-restore \
    --warnaserror
```

The build is the style guide. `TreatWarningsAsErrors`, `Nullable`,
`EnforceCodeStyleInBuild`, and analyzers at `10-recommended` are set
repository-wide, and `CS1591` is unsuppressed in every shipped project. The
separate format check owns formatting. A clean build verifies analyzer rules
and the presence of public XML comments.

## Running the tests

Unit tests run on both target frameworks:

```console
$ mise exec -- dotnet test \
    --project tests/LibTmux.UnitTests/LibTmux.UnitTests.csproj \
    --configuration Release \
    --framework net8.0 \
    --no-build \
    --minimum-expected-tests 1
```

The integration suite drives a real tmux and needs the socket root above:

```console
$ mise exec -- dotnet test \
    --project tests/LibTmux.IntegrationTests/LibTmux.IntegrationTests.csproj \
    --configuration Release \
    --framework net10.0 \
    --no-build \
    --minimum-expected-tests 1
```

One-shot commands travel over a control client the library keeps on each
server. A test that needs every command to be a process of its own, such as one
that reads the arguments an executable standing in for tmux receives, sets the
internal `ServerConnectionOptions.ForceProcessTransport` and says why in a
comment. To run a whole suite against the process transport, set
`LIBTMUX_CONTROL_TRANSPORT=0`.

## Checks that must pass

[dotnet.yml](workflows/dotnet.yml) owns the primary Linux checks and the
Windows build lane. Its `gate` job requires `build` and `windows`.
Aggregate jobs reject failed, cancelled, or skipped prerequisites.

| Guarantee | Owner |
| --- | --- |
| C# public declarations and nullability | PublicApiAnalyzers and shared `PublicAPI.*.txt` baselines |
| F# public signatures and argument groups | Compiled F# inventory and `LibTmux.FSharp/PublicAPI.json` |
| F# formatting | Pinned Fantomas local tool |
| Public XML comments and documentation identities | Roslyn and F# compiler inventories |
| Ownership, platform and I/O policies | `verify_public_api.py` over compiler metadata |
| Current package asset compatibility | SDK Package Validation; no historical baseline |
| Workflow syntax and repository policy | Pinned actionlint and `verify_workflows.py` |
| Package contents, dependency versions and source identity | Native `packages` command |
| Runtime behavior | Unit, integration, example, packed-consumer and AOT owners |

### Packages and standalone consumers

Integration tests need a build and tmux. Package checks run separately. Build
with normalized source paths before packing locally; GitHub sets this through
`CI=true`:

```console
$ mise exec -- dotnet build \
    LibTmux.slnx \
    --configuration Release \
    --no-restore \
    --warnaserror \
    -p:ContinuousIntegrationBuild=true
```

Generate compiler inventory at the same revision as the build:

```console
$ mise exec -- dotnet run \
    --project eng/LibTmux.Engineering \
    --configuration Release \
    --no-build \
    -- api-inventory . artifacts/api-inventory.json
```

Use an empty package output directory for a new version. The inspector rejects
extra versions and unexpected packages:

```console
$ mise exec -- dotnet pack \
    LibTmux.slnx \
    --configuration Release \
    --no-build \
    --output artifacts/packages
```

```console
$ mise exec -- dotnet eng/LibTmux.Engineering/bin/Release/net10.0/LibTmux.Engineering.dll \
    packages . artifacts/packages artifacts/api-inventory.json
```

The inspector evaluates package IDs, frameworks and dependency versions with
MSBuild. It reads NuGet archives and compares public XML content. A package
README is its source without the centered logo block, because nuget.org shows
HTML elements as text; the inspector compares those bytes and refuses an HTML
line or a link nuget.org cannot resolve. Each package ships its own
`CHANGELOG.md` byte for byte, and its release notes link it; the inspector
refuses a package that does not. It also checks portable PDB identity
and SourceLink against `HEAD`. The compiler inventory travels with the packages
so the publisher repeats this inspection without rebuilding the libraries.

For a downstream review, `scripts/package-review/package_review.py` runs the same restore, build,
inventory, pack and inspection commands with a distinct prerelease identity.
Use a clean, committed checkout with no concurrent builds or edits. Set
`CORE_REVISION` to its full reviewed commit SHA and choose a version that has
never been used for other bytes. Run each phase separately with the same SDK,
environment, version and output directory:

```console
$ mise exec -- python3 scripts/package-review/package_review.py \
    --phase restore \
    --revision "$CORE_REVISION" \
    --version 0.0.0-review.1 \
    --output artifacts/review-packages
```

```console
$ mise exec -- python3 scripts/package-review/package_review.py \
    --phase build \
    --revision "$CORE_REVISION" \
    --version 0.0.0-review.1 \
    --output artifacts/review-packages
```

```console
$ mise exec -- python3 scripts/package-review/package_review.py \
    --phase pack \
    --revision "$CORE_REVISION" \
    --version 0.0.0-review.1 \
    --output artifacts/review-packages
```

Omit `--phase` to run the complete recipe in one invocation. The output
directory must not exist before restore. Build and pack require the preceding
phase's receipt; they reject changed source, SDK, environment, override props,
configuration, restored inputs or build outputs. Pack runs the compiler
inventory and native package inspector and refuses existing archives.
Tool packing can create publish copies and `DotnetToolSettings.xml`; these
SDK outputs are excluded from the compiler-input hashes. Compiled DLL, PDB
and XML inputs remain guarded, and the inspector checks the final archives.

The recipe leaves the checkout's declared version unchanged, records command
timings and archive hashes, and writes `provenance.json` only after inspection
and a final integrity check. Failed outputs are diagnostic artifacts; choose
a new identity for changed source. Use an ignored artifact directory or a
location outside the checkout.

The output also contains a portable `NuGet.config`, which maps `LibTmux*`
exclusively to the directory containing that file. Pin the reviewed version
in a standalone consumer's package references, restore with this configuration
and use a fresh `NUGET_PACKAGES` directory. The repository's PackageConsumer
and AotSmoke projects accept `-p:LibTmuxPackageVersion="$REVIEW_VERSION"` on
restore and run or publish. `inputs/Directory.Build.props` belongs only to the
producer build. A PowerShell consumer can use the directory as its local
package feed. These local packages are not published to NuGet.org.

The F# inventory uses the compiler service bundled with the pinned SDK. It
reads both compiled target frameworks, including curried argument groups,
generic constraints and union cases, and requires matching XML summaries.
It also type-checks every F# fence in the package README and rejects invalid
portable-filter field, target, relation, constructor and unsupported-field
uses.
The package inspector binds each F# DLL and XML file to that inventory by
SHA-256. `verify_public_api.py` compares its declarations with the reviewed
F# baseline; changing `.fsi` alone does not update that baseline.

Restore the pinned formatter during setup:

```console
$ mise exec -- dotnet tool restore
```

Check F# source, signatures and scripts:

```console
$ mise exec -- dotnet fantomas check src examples tests eng
```

The F# formatting, unit and packed-consumer steps run in `dotnet.build`, a
required predecessor of `dotnet.gate`. Workflow policy rejects skipped or
non-failing versions of those steps.

The outer-loop regression suite mutates real packages:

```console
$ LIBTMUX_PACKAGE_ARTIFACTS=artifacts/packages mise exec -- \
    uv run --locked --python 3.10 --script scripts/run_checks.py tests --quiet -m packaging
```

Use a fresh package cache for each standalone consumer run. Source mapping in
`tests/NuGet.config` makes repository packages resolve from the local pack:

```console
$ NUGET_PACKAGES="$(mktemp -d)" mise exec -- bash -euc '
    dotnet restore \
        tests/LibTmux.PackageConsumer/LibTmux.PackageConsumer.csproj \
        --configfile tests/NuGet.config
    for framework in net8.0 net10.0; do
        dotnet run \
            --project tests/LibTmux.PackageConsumer/LibTmux.PackageConsumer.csproj \
            --configuration Release \
            --framework "$framework" \
            --no-restore
    done'
```

The AOT owner publishes and executes each native binary once:

```console
$ NUGET_PACKAGES="$(mktemp -d)" mise exec -- bash -euc '
    dotnet restore \
        tests/LibTmux.AotSmoke/LibTmux.AotSmoke.csproj \
        --runtime linux-x64 \
        --configfile tests/NuGet.config
    for framework in net8.0 net10.0; do
        dotnet publish \
            tests/LibTmux.AotSmoke/LibTmux.AotSmoke.csproj \
            --configuration Release \
            --framework "$framework" \
            --runtime linux-x64 \
            --no-restore
        "tests/LibTmux.AotSmoke/bin/Release/$framework/linux-x64/native/LibTmux.AotSmoke"
    done'
```

Both commands fail when their executable fails. Keep diagnostic output and
socket isolation in the executables; do not add integration wrappers that run
the same payload again. `LibTmux.PackageConsumer` and `LibTmux.AotSmoke` stay
outside `LibTmux.slnx` because they restore packed artifacts.

Run `LibTmux.FSharp.PackageConsumer.fsproj` from
`tests/LibTmux.FSharp.PackageConsumer` with the same restore/run sequence and a
separate empty cache. It also stays outside the solution. Its executable
checks the loaded F# package version and bytes before exercising the task
helpers, captured state and cleanup against an owned tmux server.

`LibTmux.FSharp.Sdk8Consumer` is the oldest supported F# application: its own
`global.json` selects the .NET 8 SDK, and its empty `Directory.*` files keep
this repository's language version and package pins out, so it compiles with
F# 8 and the SDK's implicit FSharp.Core. Run it from its directory, which is
where the SDK reads `global.json`:

```console
$ cd tests/LibTmux.FSharp.Sdk8Consumer && \
    NUGET_PACKAGES="$(mktemp -d)" mise exec dotnet@8.0 -- bash -euc '
        dotnet restore --configfile ../NuGet.config
        dotnet run --configuration Release --no-restore'
```

`examples/LibTmux.FSharp.Quickstart/Program.fs` is the F# package README's
complete owned-server example. From a checkout it builds against the source on
.NET 10. The CI package step passes `-p:UsePackageReferences=true`, restores
only `LibTmux.FSharp` into a separate cache, and runs the exact program on .NET
8 and 10 against real tmux. Keep it outside the solution.

`LibTmux.FSharp.AotSmoke` restores from the same mapped feed and publishes its
native binary for both target frameworks. It covers the static snapshot and
native sequence route, and a tmux query read with `Query.tryExactlyOne` and
`Query.atMostOne`.

It runs an owned terminal program on tmux 3.7 and newer and checks that older
versions refuse the program before dispatch.

For a NativeAOT build that expects one match, use `Seq.tryExactlyOne` on a
captured sequence or `Query.tryExactlyOne` on a live query.

The required F# trimmed smoke step publishes and runs the same program with
NativeAOT disabled. Use a fresh local pack to reproduce it on Linux.

```console
$ env -u TMUX -u TMUX_PANE -u LIBTMUX_SOCKET -u LIBTMUX_SOCKET_PATH \
    -u LIBTMUX_SOCKET_NAME NUGET_PACKAGES="$(mktemp -d)" \
    mise exec -- bash -euc '
    output=$(mktemp -d)
    dotnet restore \
        tests/LibTmux.FSharp.AotSmoke/LibTmux.FSharp.AotSmoke.fsproj \
        --runtime linux-x64 \
        --configfile tests/NuGet.config \
        -p:PublishAot=false \
        -p:PublishTrimmed=true
    for framework in net8.0 net10.0; do
        dotnet publish \
            tests/LibTmux.FSharp.AotSmoke/LibTmux.FSharp.AotSmoke.fsproj \
            --configuration Release \
            --framework "$framework" \
            --runtime linux-x64 \
            --no-restore \
            --output "$output/$framework" \
            -p:PublishAot=false \
            -p:PublishTrimmed=true
        "$output/$framework/LibTmux.FSharp.AotSmoke"
    done'
```

Both F# deployment checks use packed assets and name a runtime identifier.
Their restores are separate from the portable library graph. Their package
inputs retain the development version between builds, so a new cache is
required even when the version has not changed. Historical package
compatibility is not a release gate.

### Compiler inventory, policy and documents

After building, regenerate `artifacts/api-inventory.json` with the command
above. It contains exact compiler XML IDs, effective visibility and source
comments; no handwritten declaration inventory is maintained.

```console
$ uv run python scripts/checks/verify_public_api.py
```

```console
$ uv run python scripts/checks/verify_capabilities.py
```

```console
$ uv run python scripts/checks/verify_version_literals.py
```

```console
$ mise exec -- actionlint
```

```console
$ uv run --locked --script scripts/checks/verify_workflows.py
```

```console
$ uv run python scripts/checks/verify_tmux_versions.py
```

```console
$ uv run python scripts/docs/render_api_reference.py --check
```

After a Release build with `ContinuousIntegrationBuild=true`, check the F#
member pages generated from compiler XML documentation by the pinned
`fsdocs-tool`. A local build without normalized source paths can put absolute
paths in the generated pages and fail this check:

```console
$ mise exec -- uv run python scripts/docs/sync_fsdocs_reference.py --check
```

```console
$ uv run python scripts/docs/sync_snippets.py --check
```

```console
$ uv run scripts/mcp-tools/dump_tools.py --check
```

The API renderer matches exact compiler identities, including overloads and
generic members. Missing documentation and stale Markdown fail independently
of analyzer baseline checks. The fsdocs check also rejects broken internal
links and local paths in the F# member pages. `sync_snippets.py` checks
published blocks against their source regions; regenerate them with the same
command without `--check`.

`ExampleSuite` runs the complete ordinary example set once. The console
`--smoke` selects one example to check the entrypoint. `ReadmeExampleTests`
compiles its snippet set once, then executes the runnable blocks from that
assembly. The Linux workflow runs this owner once per framework and excludes
it from general integration and tmux-version lanes. [examples/README.md](../examples/README.md)
describes the snippet markers.

The locked runner owns the script checks. Package mutations are tagged
`packaging` and require the explicit artifact environment variable above;
ordinary script tests do not build or pack.

### Test loops

Time whole commands, including startup. Keep focused tests below five seconds
and the unit/engineering loop below thirty seconds. Builds, restores, README
compilation, real-tmux integration, package mutations and AOT belong to the
outer loop. Run focused checks after edits and the relevant complete gates
before committing. Benchmarks are separate. Add permanent tests for critical
behavior, and prove changed gates reject a deliberate break.

### Other workflows

[dotnet-tmux.yml](workflows/dotnet-tmux.yml) builds the integration dependency
graph once for both frameworks. An archive named for the source SHA and Release
configuration supplies every supported tmux lane; consumers check the revision
stamp and execute test modules and the F# example without restore or build.
Missing artifacts and empty test selections fail. A push and a pull request
run the diagonal endpoints inline inside `build` (`3.3a` on `net8.0` and `3.8`
on `net10.0`). The weekly schedule, a dispatch with `scope=full` and the release
workflow, which passes `scope: full`, run the endpoints on both frameworks,
non-retired intermediate minors (`3.4`, `3.5`, `3.6`, `3.7a`) on `net10.0`, the
consolidated refusal job for `3.0a`, `3.1c`, `3.2a`, and `3.3`, and the lane for
exactly tmux 3.7 (`3.7b` and `3.7c` share the `3.7a+` capability rules and
remain runnable through `scope: custom`). `scripts/tmux-plan/plan.py` decides
this from the manifest and the event, so the workflow lists no version.

The `compatibility` job requires the producer, the matrix and every lane the
plan put in scope; a lane the plan left out must be skipped. Checks
independent of tmux versions, including packaging and README compilation, run
outside that matrix. The tmux-master lane runs on the schedule and on a full
dispatch, and remains advisory.

### Running CI against any tmux

A dispatch runs the compatibility checks on any branch against a tmux that is
not in the table, or against one release on one framework. The workflow file
has to be on the default branch before `gh workflow run` finds it. This builds
tmux 3.6b and tmux master from source and runs both on net10.0:

```console
$ gh workflow run dotnet-tmux.yml --ref my-branch -f scope=custom -f tmux-ref=3.6b,master -f dotnet=net10.0
```

`tmux-ref` takes versions, tags, branches and full 40-character commits from
[github.com/tmux/tmux](https://github.com/tmux/tmux), separated by commas, and
needs `scope=custom`. A table version such as `3.8` is checked against
`tmux -V`; anything else is built from the commit it resolves to. `scope=full`
runs everything the release workflow does, plus the master lane. `dotnet`
takes `net8.0`, `net10.0` or both, and an empty value runs both.

To look at the runner, add `tmate`. The session opens for the person who
started the run, who needs an SSH key on their GitHub profile, and it needs
exactly one leg, so give `tmux-ref` one ref and `dotnet` one framework.
`before-tests` opens it before the tests and `on-failure` opens it only after
a failure. The connection command is in the step log, and the step ends after
30 minutes.

```console
$ gh workflow run dotnet-tmux.yml --ref my-branch -f scope=custom -f tmux-ref=3.7c -f dotnet=net8.0 -f tmate=on-failure
```

The plan refuses a run that cannot happen, such as `tmux-ref` without
`scope=custom` or a session that would land on several legs, before any
runner builds anything.

macOS is supported at best effort, and CI coverage for it is highly limited:
CI does not run macOS. [MACOS_CI.md](MACOS_CI.md) lists what a test needs to
pass there. Text captured from a pane may wrap with the host's prompt width;
assertions about typed text use `joinWrappedLines`.

Action references are pinned to commits. CodeQL also runs on pull requests;
Scorecard runs on its configured schedule. These workflows do not replace the
package or runtime gates.

## Testing the MCP server means running a real agent

`src/LibTmux.Mcp` is a stdio server, so the only honest test of its tool
descriptions is whether a model picks the right tool without being told which.
The private [native MCP config swapper](../eng/mcp-swap/README.md) points every
installed agent CLI at a local build, and `revert` puts their configs back from
the timestamped backup it took:

```console
$ mise exec -- dotnet run --project eng/mcp-swap/LibTmux.McpSwap.csproj -- use \
    --source release \
    --env TMUX_TMPDIR=/tmp/libtmux-dotnet-dev
```

Pass `--env TMUX_TMPDIR=...` whenever the sockets under test are not in the
default root. An agent spawns the server with its own environment, so a socket
this shell can see is one the server cannot.

That same gap is why the swap writes `DOTNET_ROOT` into each config. A
framework-dependent apphost finds its runtime through `DOTNET_ROOT` or `PATH`,
mise puts the SDK in neither, and the failure is silent from the agent's side:
the binary exits before the handshake and the agent reports only that the
server has no tools.

The tool reference is generated rather than written, so it cannot describe a
surface that is not there:

```console
$ uv run scripts/mcp-tools/dump_tools.py
```

A wait takes a control-mode client, which is a real attached client: it shows
up in the user's `list-clients` for as long as the wait runs. It attaches with
`ignore-size` so it never drags the window down to its own size, and the watch
is reference counted per session so it exists only while a wait does. Changing
either of those changes what a user sees on their own screen.

## What a change is expected to carry

**A behaviour change needs a test against a real tmux.** This library's job is
being right about tmux, and only tmux can say whether it is.

**A new tmux version starts in the manifest.**
[`eng/tmux/versions.json`](../eng/tmux/versions.json) decides which versions
this repository supports. The workflow reads it through `scripts/tmux-plan/plan.py`;
both build scripts, the runtime constants and every README repeat it, and
`scripts/checks/verify_tmux_versions.py` names each one that has not caught up:

```console
$ uv run python scripts/checks/verify_tmux_versions.py
```

**A version-dependent behaviour needs a row in the ledger.** Anything that
differs between 3.3a and 3.8 goes through the capability model, and each
difference names the test that proves it in
[`docs/parity/version-deltas.json`](../docs/parity/version-deltas.json). A
gate on a raw `TmuxVersion.Parse("...")` comparison anywhere else in
`src/LibTmux`, instead of `TmuxCapabilities.IsSupported` or `Supports(...)`,
fails `verify_version_literals.py`: it re-derives an answer the table already
has, and the two can disagree without either side noticing. A handful of
exceptions are named by exact text in that script, each with the tag evidence
that makes it not a capability.

**A public API addition updates one declaration baseline.** Update the
packable library's `PublicAPI.Unshipped.txt`; RS0016, RS0017 and RS0036 enforce
new, stale and incorrectly annotated declarations. Add policy metadata to
[`docs/public-api.json`](../docs/public-api.json) only when the API introduces
ownership, I/O, platform or package-placement rules. Regenerate compiler
inventory and API Markdown after changing source comments or declarations.

**A documented example is compiled, and a `csharp run` block is executed
against a live tmux.** `ReadmeExampleTests` compiles every C# block in the
shipped READMEs and `docs/modes/` against the real assemblies, and runs the
ones tagged to run against a tmux server of their own. If it does not compile,
it is not documentation. Anchoring a block to a snippet region adds drift
protection on top of that; [`examples/README.md`](../examples/README.md) says
how. Add examples to the READMEs or `docs/modes/`, not to the decision records
— those quote what was run at the time and are not edited to keep compiling.

**A change a caller can observe has a changelog entry.** It goes under
`## [Unreleased]` in the `CHANGELOG.md` of the package it changes, or in the
root file when it spans packages; [WRITING.md](WRITING.md#changelog) says which.
`scripts/checks/verify_changelogs.py` fails when a published package loses its
changelog or its `## [Unreleased]` section, not when an entry is missing.

**A performance claim needs a recorded run.** See
[`docs/benchmarks`](../docs/benchmarks/README.md). Absolute milliseconds move
by a factor of five on one host, so a claim is stated as a marginal cost or a
ratio, with the tmux, host and date that produced it.

## Flaky, or broken?

Some real-tmux tests are load-sensitive. A single failure is worth re-running
in isolation before blaming a change, and worth investigating rather than
shrugging at. Three signs it is the machine and not the code: the failing test
moves between runs, the failure reads as a missing server or an expired wait
rather than a wrong value, and the file it is in is not one the change touched.

## Pull requests

Keep the change narrowly scoped. Unrelated cleanup belongs in its own commit,
or its own pull request.

A passing gate is evidence only once it has been shown capable of failing, so
pair a new test with a deliberate break that proves it bites.

For bug fixes and behavioral changes (against `origin/master`, or
`<pre_fix_head>` when fixing a defect introduced earlier in the same pull
request), temporarily restore modified non-test `.cs`/`.fs` files and remove
newly added production files while keeping `tests/` and `LibTmux.Testing`
intact:

```console
$ : "${BITE_TEST:?set BITE_TEST to the regression test}" && \
  wt=$(mktemp -d) && \
  git worktree add --quiet --detach "$wt" HEAD && \
  ( cd "$wt" && \
    base=${BITE_BASE:-origin/master} && \
    git diff --name-only --no-renames "$base" HEAD | \
    grep -E '^(src|eng)/.*\.(cs|fs|fsi)$' | \
    grep -Ev '^src/LibTmux\.Testing/|(^|/)tests/|Tests\.cs$' \
      > bite.files && \
    git restore --source="$base" --worktree \
      --pathspec-from-file=bite.files && \
    { { mise exec -- dotnet test \
          --solution LibTmux.slnx \
          --configuration Release; } 2>&1 | \
      tee bite.log; \
      grep -E '^ *[Ff]ailed ' bite.log | \
        grep -F -- "$BITE_TEST"; } ); \
  bite=$?; \
  git worktree remove --force "$wt"; \
  test "$bite" -eq 0
```

This runs in a disposable `git worktree` at `HEAD`, so the checkout and any
uncommitted edit stay untouched; commit the change first. Set `BITE_TEST` to
the test method's name. `BITE_BASE` defaults to `origin/master`; set it to the
pre-fix commit when the defect was introduced earlier in the same pull request.
The command succeeds only when the runner reports that test as failed, and it
prints the failure line. A missing runner, a build error or an import error
prints no such line, so it is not a bite. Check that the printed failure is the
assertion that describes the defect.

Commit format is in [WRITING.md](WRITING.md).

## Review

A reviewer checks [`REVIEW.md`](../REVIEW.md) plus two things beyond
correctness: that the change carries what the section above requires, and that
anything a reader will see follows [WRITING.md](WRITING.md). A comment that
restates its code, a changelog entry that describes effort rather than impact,
or a public member without a `<summary>` are all review findings, not nits.

## Releases

Releases are cut by the owner, in two commits.

Releases are numbered `0.1.N`: `0.1.0`, then `0.1.1`, `0.1.2` and so on. No
release carries an `-alpha` or other prerelease tag unless the owner asks for
one.

First, `chore(release[version]): Bump to 0.1.N` edits
[`Directory.Build.props`](../Directory.Build.props) — `VersionPrefix`, an empty
`VersionSuffix` and `PackageReleaseNotes` — and renames `## [Unreleased]` in
the root `CHANGELOG.md` and in each package's `CHANGELOG.md` to the dated
version heading, gives the new heading its reference-link definition and opens
a fresh `## [Unreleased]` above it. A package with nothing under the new heading
says ``No entries for `<package>`.`` Versioning is manual, and one version
covers every shipped package.

Second, a `Tag v0.1.N` commit, then the tag itself.

**Never create tags. Never push tags.** A tag matching `v*` triggers
[`release.yml`](workflows/release.yml), which verifies the tag matches the
built `Version` property, packs, proves the package installs and runs on both
target frameworks, generates an SBOM and a provenance attestation, and pushes
to NuGet through trusted publishing. Renaming that workflow file breaks the
trusted-publishing policy registered on nuget.org, so change the policy first.

### The psmux preview

The psmux preview is supported at best effort, and CI coverage for it is highly
limited: CI does not run psmux, and `release.yml` does not wait for it. To
check the preview, run `scripts/psmux-smoke/psmux_smoke.py` by hand on a Windows
x64 machine with WSL, as
[`docs/psmux.md`](../docs/psmux.md#native-windows-and-wsl-smoke) describes.

### Recorded evidence is a release artifact

A capability row is `pending` until a matrix run records evidence for it, and
`verified` after. What `verified` claims is exact: these tmux versions, on
these frameworks, at *this tree* — the fingerprint covers every tracked file
outside the evidence directory. Any commit changes it, so a verified row is
true at one commit and stale at the next.

That is why recording belongs at a release boundary rather than in the gate,
and why `reconcile_versions.py` is not in `dotnet.yml`. Between releases every
row is `pending`, which is the honest state: nobody has run the matrix against
this tree.

The `workspace` cohort combines the protocol proofs from `0001`, the public
wrapper policy proofs from `closure`, and native layout validation. Its matrix
runs every stable version on both frameworks and the source-bound 3.7/3.7a
transition proof. The older cohort memberships remain fixed.

`run_matrix.py` runs one lane per supported version and framework, and needs a
tmux build for each version at `<root>/<version>/bin/tmux`, plus 3.7 for the
transition proof. `--tmux-root` names that directory, and each lane's commit is
the one its release tag names. Build each version with the shared
[build-tmux action](https://github.com/libtmux/.github/tree/main/actions/build-tmux)'s
`build_tmux.py` and `--prefix`, or with any build that reports its own version.

To record against a clean committed source tree, select a new evidence
directory -- the next unused number under `docs/parity/evidence/`:

```console
$ uv run scripts/matrix-evidence/run_matrix.py \
    --tmux-root artifacts/tmux \
    --evidence-dir docs/parity/evidence/0014 \
    --capability-cohort workspace \
    tests/LibTmux.IntegrationTests/LibTmux.IntegrationTests.csproj
```

```console
$ uv run python scripts/matrix-evidence/reconcile_versions.py \
    --evidence docs/parity/evidence/0014/results.ndjson \
    --write
```

Commit the bundle and the rewritten `version-deltas.json` together, because the
fingerprint is of the tree that commit produces. The matrix runs the suite
sixteen times, so budget half an hour.

## Compatibility

Stable tmux **3.3a and newer**, on **net8.0** and **net10.0**. The Linux
full matrix a release runs covers endpoints 3.3a and 3.8 on both frameworks,
intermediate supported minors (3.4, 3.5, 3.6, 3.7a, plus exact 3.7) on net10.0,
and a push runs 3.3a on net8.0 and 3.8 on net10.0; 3.7b and 3.7c remain runnable
through `scope: custom`. macOS is supported at best effort, with
no CI coverage. Windows is unsupported. The `LibTmux` core package and the
snapshot, query, and owned program routes in `LibTmux.FSharp` have Linux
NativeAOT execution smoke tests. Optional packages make narrower compatibility
claims in their project files and package READMEs.

The API is not settled: on the `0.1.N` line the public API can change in any
release with no deprecation period, so a consumer pins an exact version. Widening the supported range means
a row in the ledger, an entry in the tmux matrix, and a README that says so.

### Removing a public member

The `0.1.N` line decides the notice period, not the mechanism. The mechanism
is `[Obsolete]`:

- Mark the member `[Obsolete("Use X instead.")]` in the release that replaces
  it, and say so in `CHANGELOG.md` under `### Changed` using the four-part
  frame in [WRITING.md](WRITING.md).
- Delete it no earlier than the next release, in an entry under
  `### Removed`.
- `[Obsolete(error: true)]` is for a member that cannot work as documented —
  a wrong answer is worse than a build failure.

A rename is a removal and an addition. Renaming without the obsolete step is
what an unsettled API buys, and the entry still names both spellings so a reader can
follow it: `Server.RaiseIfDeadAsync` became `Server.ThrowIfDeadAsync` that way
during the alpha releases.

Until then, carry every call site in the repository with the change. A member
that no longer exists must not exist in the examples, the tests, the READMEs,
policy metadata or the API baselines either.

## Reporting a vulnerability

Report privately through GitHub's
[security advisories](https://github.com/libtmux/libtmux-dotnet/security/advisories/new)
rather than in a public issue.
