# Complete API programs

These programs run as standalone package consumers. Each file contains its
imports, entry point, owned tmux server, cancellation deadline and cleanup. The
F# programs print what they observe, and the manifest records that output, so a
program that observes something else fails its check. The manifest identifies
whole files, including their final newline, for API pages to publish from a
recorded source revision. Every import and helper is present in the displayed
file.

The F# programs start a server of their own with `Server.createOwned` and work
through `owned.Value`. A program that lays out windows and panes up front
describes them for `Server.newSession`, and one running a single command
names it with `SessionSpec.running`. A program that needs a request option
no spec carries, such as a window name, calls the core `CreateSessionAsync`
([ADR 0009](../../docs/decisions/0009-fsharp-covers-idioms.md)). The F# facade supplies the query, wait,
run, mirror, option and snapshot helpers.

| Program | Task |
| --- | --- |
| [ServerListings.fs](../LibTmux.FSharp.Examples/Programs/ServerListings.fs) | Read sessions, windows, panes and clients |
| [ServerLookups.fs](../LibTmux.FSharp.Examples/Programs/ServerLookups.fs) | Find live entities and handle `None` |
| [ServerFilters.fs](../LibTmux.FSharp.Examples/Programs/ServerFilters.fs) | Use native sequences, portable filters and captured relations |
| [SnapshotAccess.fs](../LibTmux.FSharp.Examples/Programs/SnapshotAccess.fs) | Distinguish uncaptured, captured and empty state |
| [SelectionResults.fs](../LibTmux.FSharp.Examples/Programs/SelectionResults.fs) | Match all `Selection.exactlyOne` results |
| [LookupFailures.fs](../LibTmux.FSharp.Examples/Programs/LookupFailures.fs) | Keep cancellation, invalid input and failed reads distinct from absence |
| [CreateWindowPane.fs](../LibTmux.FSharp.Examples/Programs/CreateWindowPane.fs) | Own a session and window, then split a pane |
| [InputCapture.fs](../LibTmux.FSharp.Examples/Programs/InputCapture.fs) | Type literal text, press Enter by name, then capture printed output |
| [Queries.fs](../LibTmux.FSharp.Examples/Programs/Queries.fs) | Query every level and let tmux narrow the listing |
| [SendWaitRead.fs](../LibTmux.FSharp.Examples/Programs/SendWaitRead.fs) | Send a command, wait for its output and run to an exit status |
| [LiveState.fs](../LibTmux.FSharp.Examples/Programs/LiveState.fs) | Follow live server state |
| [WatchPanes.fs](../LibTmux.FSharp.Examples/Programs/WatchPanes.fs) | Watch several panes through one control client |
| [BuildSession.fs](../LibTmux.FSharp.Examples/Programs/BuildSession.fs) | Describe a session, add a window with a chain, and bound every command |

## Run a complete F# program

Use Linux or macOS with Git, tmux 3.3a or newer, the .NET 11 SDK and the .NET 10
runtime. From a checkout containing these files, make a separate
consumer directory. This clone selects the current committed revision. An API
page must supply an HTTPS clone and an exact checkout revision.

Programs that open a control client or a mirror require tmux 3.7 or newer.

```console
$ consumer=$(mktemp -d)
$ git clone --no-hardlinks . "$consumer/libtmux-source"
$ git -C "$consumer/libtmux-source" checkout --detach "$(git rev-parse HEAD)"
$ cd "$consumer"
$ cp libtmux-source/global.json .
$ cp libtmux-source/examples/api/NuGet.config .
$ cp libtmux-source/examples/api/fsharp/Example.fsproj .
$ cp libtmux-source/examples/LibTmux.FSharp.Examples/Programs/InputCapture.fs Program.fs
$ export NUGET_PACKAGES="$consumer/packages"
$ dotnet restore libtmux-source/src/LibTmux.FSharp/LibTmux.FSharp.fsproj --locked-mode
$ dotnet pack libtmux-source/src/LibTmux/LibTmux.csproj \
    --configuration Release --no-restore -p:ContinuousIntegrationBuild=true \
    --output "$consumer/libtmux-source/artifacts/api-example-packages"
$ dotnet pack libtmux-source/src/LibTmux.FSharp/LibTmux.FSharp.fsproj \
    --configuration Release --no-restore -p:ContinuousIntegrationBuild=true \
    --output "$consumer/libtmux-source/artifacts/api-example-packages"
$ dotnet restore Example.fsproj --configfile NuGet.config
$ dotnet build Example.fsproj --configuration Release --no-restore --warnaserror
$ dotnet bin/Release/net10.0/Example.dll
api capture ready
$ dotnet bin/Release/net11.0/Example.dll
api capture ready
```

Copy another complete program to `Program.fs` to run it with the same setup.
The project references only `LibTmux.FSharp` and its FSharp.Core dependency;
it receives the core `LibTmux` package transitively. The NuGet configuration
maps library packages to the local source build so an unrelated published
package with the same version cannot satisfy the restore.

The programs place their socket in a temporary directory of their own with
`ServerConnectionOptions.SocketPath`, so nothing needs to be exported or
created before they run, and they delete that directory last. `use!` disposes
their ownership scopes in reverse order, including after cancellation or an
exception. Scope cleanup uses its own bounded token. Cancellation stops waiting for an
operation; it does not undo input or mutations already sent to tmux. An
unhandled error exits the program unsuccessfully after cleanup.

`InputCapture.fs` waits with `Pane.waitFor` for the line the pane's shell
prints. A pattern that anchors the whole line cannot match the echoed command,
and the capture looks for the same whole line after removing terminal padding.
`SnapshotAccess.fs` turns off `exit-empty` on its own server to show
an empty captured relation after disposing the last session; the outer server
scope still stops that daemon.

## Select a linked window

One tmux window can appear at several indexes in the same session.
The linked-window programs find `beta:4` and `beta:7` in the session's
window list and confirm they share a window ID.

`beta.SelectWindowAsync("7", token)` selects index 7 in `beta`.
A fresh window list shows which placement is active.

[C# program](../LibTmux.Examples/Programs/LinkedWindowSelection.cs) ·
[F# program](../LibTmux.FSharp.Examples/Programs/LinkedWindowSelection.fs)

## Run a complete C# program

The C# programs use the same Linux/macOS, tmux and .NET prerequisites as the
F# setup. They contain explicit `using` directives and a top-level async entry
point. Each file rejects Windows before calling the Unix tmux APIs.

| Program | Task |
| --- | --- |
| [ServerConstruction.cs](../LibTmux.Examples/Programs/ServerConstruction.cs) | Open an endpoint and discover its live server |
| [ServerListings.cs](../LibTmux.Examples/Programs/ServerListings.cs) | Read sessions, windows, panes and clients |
| [CreateWindowPane.cs](../LibTmux.Examples/Programs/CreateWindowPane.cs) | Create a session and window, then split a pane |
| [ServerQueries.cs](../LibTmux.Examples/Programs/ServerQueries.cs) | Compare LINQ, portable predicates and captured hierarchy queries |
| [EntityLookups.cs](../LibTmux.Examples/Programs/EntityLookups.cs) | Distinguish nullable absence, required lookup, cancellation and failed reads |
| [SnapshotAccess.cs](../LibTmux.Examples/Programs/SnapshotAccess.cs) | Distinguish uncaptured, captured and empty state |
| [InputCapture.cs](../LibTmux.Examples/Programs/InputCapture.cs) | Send literal text and Enter, then capture printed output |

From a checkout containing these files, create an external consumer:

```console
$ consumer=$(mktemp -d)
$ git clone --no-hardlinks . "$consumer/libtmux-source"
$ git -C "$consumer/libtmux-source" checkout --detach "$(git rev-parse HEAD)"
$ cd "$consumer"
$ cp libtmux-source/global.json .
$ cp libtmux-source/examples/api/NuGet.config .
$ cp libtmux-source/examples/api/csharp/Example.csproj .
$ cp libtmux-source/examples/LibTmux.Examples/Programs/InputCapture.cs Program.cs
$ export NUGET_PACKAGES="$consumer/packages"
$ dotnet restore libtmux-source/src/LibTmux/LibTmux.csproj --locked-mode
$ dotnet pack libtmux-source/src/LibTmux/LibTmux.csproj \
    --configuration Release --no-restore -p:ContinuousIntegrationBuild=true \
    --output "$consumer/libtmux-source/artifacts/api-example-packages"
$ dotnet restore Example.csproj --configfile NuGet.config
$ dotnet build Example.csproj --configuration Release --no-restore --warnaserror
$ dotnet bin/Release/net10.0/Example.dll
api capture ready
$ dotnet bin/Release/net11.0/Example.dll
api capture ready
```

Copy another complete program to `Program.cs` and rebuild to run it with the
same setup. This project compiles only that file, disables implicit imports,
and references only the source-built `LibTmux` package. API pages must provide
an HTTPS clone and exact checkout revision in place of the local clone above.

`await using` disposes ownership scopes after success, cancellation or an
exception. The directly created entities in `CreateWindowPane.cs` belong to
its outer private server scope; disposing it stops the daemon and those
entities. `InputCapture.cs` waits for the printed line with
`Pane.WaitForTextAsync`, and its whole-line assertion uses the same semantics
as the F# capture program.

`ServerQueries.cs` runs predicates on already read rows. Translating an
expression does no tmux I/O. Predicates that traverse children need an
explicitly captured hierarchy. Portable query evaluation uses reflection and
is not presented as a trimmed or Native AOT example; the repository's separate
AOT programs cover that deployment mode.

## Check the programs

[manifest.json](manifest.json) binds each complete program to its public C# and
F# compiler IDs, with its description and expected output. Validate it after the
ordinary build:

```console
$ uv run scripts/docs/verify_api_examples.py
```

Run every displayed file as an external consumer, from the packed packages, on
both target frameworks, comparing exact stdout. Each program must leave no owned
server running:

```console
$ uv run scripts/docs/verify_api_examples.py \
    --packages artifacts/packages \
    --output /tmp/libtmux-dotnet-api-consumers
```

Choose an output directory that does not exist. `receipt.json` records the
source revision, file and package hashes, commands, output and cleanup.
