<!-- libtmux-logo -->
<div align="center">
  <picture>
    <source srcset="assets/logo.svg" type="image/svg+xml">
    <img src="assets/logo.png" width="128" height="128" alt="libtmux for .NET F#">
  </picture>
</div>
<!-- /libtmux-logo -->

# LibTmux.FSharp

[![LibTmux.FSharp](https://img.shields.io/nuget/v/LibTmux.FSharp?label=LibTmux.FSharp)](https://www.nuget.org/packages/LibTmux.FSharp)
[![libtmux.org](https://img.shields.io/badge/docs-libtmux.org-0b7285)](https://libtmux.org/fsharp/)

Drive tmux from F#: [list and filter][api-fs-query-list] sessions, windows,
panes and clients with typed filters, [type and wait][api-fs-pane-sendandwait]
for what a pane prints, and [run a command][api-fs-pane-run] to its exit status.
Every function works on the [LibTmux](https://www.nuget.org/packages/LibTmux)
core objects.

[![build](https://github.com/libtmux/libtmux-dotnet/actions/workflows/dotnet.yml/badge.svg)](https://github.com/libtmux/libtmux-dotnet/actions/workflows/dotnet.yml)
[![tmux matrix](https://github.com/libtmux/libtmux-dotnet/actions/workflows/dotnet-tmux.yml/badge.svg)](https://github.com/libtmux/libtmux-dotnet/actions/workflows/dotnet-tmux.yml)
[![license](https://img.shields.io/badge/license-MIT-blue)](https://github.com/libtmux/libtmux-dotnet/blob/master/LICENSE)

Add it to an F# project:

```console
$ dotnet add package LibTmux.FSharp
```

**Contents** — [Quick start](#quick-start) ·
[Find](#find-sessions-windows-and-panes) ·
[Type and wait](#type-into-a-pane-and-wait) ·
[Run](#run-a-command-and-read-its-status) · [Choose a call](#choose-a-call) ·
[Existing tmux](#connect-to-a-running-tmux) · [Leaves out](#what-it-leaves-out)
· [Support](#support-and-status)

## Quick start

Start a server of its own, create a session running a shell, list its active
panes with a filter, type a command, and wait for its output. This is the whole
program:

<!-- fsharp-snippet: Quickstart run -->
```fsharp run
open System
open System.IO
open System.Threading
open LibTmux
open LibTmux.FSharp

let runAsync () =
    task {
        use deadline = new CancellationTokenSource(TimeSpan.FromSeconds 30.)
        let token = deadline.Token

        // A server of its own on a private socket, without user configuration.
        let socketRoot = Directory.CreateTempSubdirectory "libtmux-example-"

        use _cleanup =
            { new IDisposable with
                member _.Dispose() = socketRoot.Delete true
            }

        let options =
            ServerConnectionOptions(
                SocketPath = Path.Combine(socketRoot.FullName, "tmux.sock"),
                ConfigurationFile = "/dev/null"
            )

        use! owned = options |> Server.createOwned token

        // One session whose window runs a plain shell.
        let! session =
            owned.Value |> Server.newSession token (SessionSpec.running "build" "/bin/sh")

        // Narrow the listing in tmux, then recheck every row.
        let! active =
            session
            |> Session.panes
            |> Query.where (PaneFields.active |> Filter.eq true)
            |> Query.list token

        printfn "active panes in build: %d" active.Count

        // Type a command and wait for what it prints, not for its echo.
        let! printed =
            active[0] |> Pane.sendAndWait token (TimeSpan.FromSeconds 10.) "echo ok" "ok"

        printfn "pane printed ok: %b" printed.Found
    }

runAsync().GetAwaiter().GetResult()
```
<!-- endfsharp-snippet -->

To run it, make an F# console project and replace `Program.fs` with the program,
with tmux on `PATH`:

```console
$ dotnet new console --language F# --framework net10.0 --output tmux-demo && \
    cd tmux-demo && \
    dotnet add package LibTmux.FSharp && \
    dotnet run
```

It prints:

<!-- fsharp-output: Quickstart -->
```text
active panes in build: 1
pane printed ok: true
```
<!-- endfsharp-output -->

- [`Server.createOwned`][api-fs-server-createowned] starts a server on a unique
  socket with the `tmux` on `PATH`; set `ServerConnectionOptions.TmuxBinaryPath`
  to use another. `use!` stops it when the task ends.
- The listing reaches tmux as a filter, so tmux returns only the panes that
  match, and every row is rechecked before returning.
- The wait discounts the shell's echo of the typed command, so it matches what
  the command prints rather than the line typed.
- To capture a command's exit status and output with
  [`Pane.run`][api-fs-pane-run] (tmux 3.4 or later; requires named buffers),
  see [Run a command](#panerun-the-exit-status-and-what-it-printed) below.

The program is
[published from a checkout](https://github.com/libtmux/libtmux-dotnet/blob/master/examples/LibTmux.FSharp.Quickstart/Program.fs):
`dotnet run --project examples/LibTmux.FSharp.Quickstart` runs it against the
source.

## Find sessions, windows, and panes

### [`Query.list`][api-fs-query-list]: the panes that match a filter

Describe the listing with [`Server.panes`][api-fs-server-panes] and
[`Query.where`][api-fs-query-where], then read it. Building a query reads
nothing; tmux narrows the listing where it can, and every row it returns is
rechecked:

<!-- fsharp-snippet: ListShellPanes run -->
```fsharp run
open System.Threading
open LibTmux
open LibTmux.FSharp

let shellPanesAsync (cancellationToken: CancellationToken) (server: Server) =
    server
    |> Server.panes
    |> Query.where (PaneFields.currentCommand |> Filter.oneOf [ "bash"; "sh"; "zsh" ])
    |> Query.list cancellationToken
```
<!-- endfsharp-snippet -->

Run it with a server from [`Server.createOwned`][api-fs-server-createowned]; it
returns the panes whose command is one of the three shells.

[`Query.exactlyOne`][api-fs-query-exactlyone] returns
`Result<'T, CardinalityError>` (match it directly under NativeAOT, without
`%A`/`printf`). [`Query.atMostOne`][api-fs-query-atmostone] returns an option
and raises on several matches;
[`Query.tryExactlyOne`][api-fs-query-tryexactlyone] returns `None` for both.

## Type into a pane and wait

### [`Pane.sendAndWait`][api-fs-pane-sendandwait]: type a line, wait for its answer

It types the line, then waits for a later line to contain the text. The screen
before it and the line's own echo do not count.

From tmux 3.7 it sleeps on the pane's output; earlier releases poll. It ends
early if the program exits while it waits. This example finds a shell, types
into it, and waits:

<!-- fsharp-contract: golden -->
<!-- fsharp-snippet: SendWaitList run -->
```fsharp run
open System
open System.Threading
open LibTmux
open LibTmux.FSharp

let runInShellAsync (cancellationToken: CancellationToken) (server: Server) =
    task {
        // List and filter: tmux narrows the listing, then every row is rechecked.
        let! shells =
            server
            |> Server.panes
            |> Query.where (PaneFields.currentCommand |> Filter.oneOf [ "bash"; "sh"; "zsh" ])
            |> Query.list cancellationToken

        match shells |> Seq.tryHead with
        | None -> return None
        | Some pane ->
            // Type a command and wait for what it prints, not for its echo.
            let! ready =
                pane
                |> Pane.sendAndWait cancellationToken (TimeSpan.FromSeconds 10.) "echo ready" "ready"

            // Run a command to its exit status and read what it printed.
            let! listing = pane |> Pane.run cancellationToken (TimeSpan.FromSeconds 30.) "ls /"

            match listing with
            | PaneRun.Exited status -> return Some(ready.Found, status, listing.Output)
            | PaneRun.Ended
            | PaneRun.NotStarted
            | PaneRun.TimedOut -> return None
    }
```
<!-- endfsharp-snippet -->

It returns `Some (true, 0, lines)` for the `ls /` listing, or `None` when no
shell pane exists, the shell exited, the wait timed out, or the start marker
was not observed.

- [`Pane.waitFor`][api-fs-pane-waitfor] waits for output you did not type, and
  [`Pane.sendAndWaitFor`][api-fs-pane-sendandwaitfor] takes keys and patterns.
- Every wait ends early when the program exits, and raises `TmuxPaneException`
  if it already had.
  [Which wait](https://github.com/libtmux/libtmux-dotnet/blob/master/docs/fsharp/getting-started.md#which-wait)
  compares them.
- The sample types into the first shell it finds. On a tmux that is already
  running, that may be the terminal you are reading.

## Run a command and read its status

### [`Pane.run`][api-fs-pane-run]: the exit status and what it printed

It returns the lines the command printed, and the `PaneRun` case says how it
ended: the command exited with a status, its shell exited first, no start
marker was observed, or it ran out of time:

<!-- fsharp-snippet: RunToExitStatus run -->
```fsharp run
open System
open System.Threading
open LibTmux
open LibTmux.FSharp

let exitStatusAsync (cancellationToken: CancellationToken) (pane: Pane) =
    task {
        // Run a command to its exit status and read what it printed.
        let! run =
            pane
            |> Pane.run cancellationToken (TimeSpan.FromSeconds 10.) "printf 'ok\\n'; exit 3"

        match run with
        | PaneRun.Exited status -> return Some(status, List.ofSeq run.Output)
        | PaneRun.Ended
        | PaneRun.NotStarted
        | PaneRun.TimedOut -> return None
    }
```
<!-- endfsharp-snippet -->

Against the quick-start server it returns `Some (3, ["ok"])`.

[`Pane.run`][api-fs-pane-run] needs a POSIX shell prompt and refuses fish,
PowerShell, and a REPL.

### [`OwnedProgram.run`][api-fs-ownedprogram-run]: a program from its arguments

It starts a program in a session of its own, waits for its exit, and removes
the program. No shell reads the arguments, and the `ProgramRun` case says
whether the program exited or a signal ended it. It needs tmux 3.6 or newer:

<!-- fsharp-snippet: RunProgramToExit run -->
```fsharp run
open System
open System.Threading
open LibTmux
open LibTmux.FSharp

let programExitAsync (cancellationToken: CancellationToken) (server: Server) =
    task {
        // Run a program from its arguments; no shell reads them.
        let options = ProgramOptions("sh", [ "-c"; "exit 3" ])
        let timeout = TimeSpan.FromSeconds 10.
        let! result = server |> OwnedProgram.run cancellationToken timeout options

        match result with
        | ProgramRun.Exited status -> return Some status
        | ProgramRun.Signaled _ -> return None
    }
```
<!-- endfsharp-snippet -->

Against the quick-start server it returns `Some 3`.

`result.Output` can lack the end of what a program wrote just before it
exited, on every tmux release measured (3.8 included) and more often before
3.7. The exit status and signal are exact.

`OwnedProgram.spawn` gives the caller the owner to `use!`, and
`OwnedProgram.wait` awaits its exit. `OwnedProgram.withProgram` removes the
program when its work returns or raises.

- Tested on Linux only (macOS and BSD are untested; Windows is excluded with
  no ConPTY support). Requires `/bin/sh`, and `/usr/bin/env` when no arguments
  are given or a tmux-set variable such as `PATH` or `SHELL` is overridden.
- On the process transport, `ProgramOptions.Environment` values travel in the
  tmux client's argv (`-e NAME=VALUE`, or via `/usr/bin/env`).

Options, output bounds, and termination:

<!-- fsharp-snippet: RunProgramWithOptionsAndTerminate -->
```fsharp
open System
open System.Collections.Generic
open System.Threading
open LibTmux
open LibTmux.FSharp

let programOptionsAndTerminateAsync (cancellationToken: CancellationToken) (server: Server) =
    task {
        let env = Dictionary<string, string>()
        env["GREETING"] <- "hi"

        let options =
            ProgramOptions(
                "sh",
                [ "-c"; "printf '%s\\n' \"$GREETING\"; sleep 60" ],
                Environment = env,
                MaxOutputLines = 2
            )

        use! program = server |> OwnedProgram.spawn cancellationToken options

        let! _ =
            program.Pane.WaitForTextAsync("hi", TimeSpan.FromSeconds 10., cancellationToken)

        do! program.TerminateAsync cancellationToken

        let! result =
            program |> OwnedProgram.wait cancellationToken (TimeSpan.FromSeconds 10.)

        match result with
        | ProgramRun.Signaled signal -> return signal, List.ofSeq result.Output
        | ProgramRun.Exited status -> return $"exit:{status}", List.ofSeq result.Output
    }
```
<!-- endfsharp-snippet -->

## Choose a call

### Connect

| Need | F# call | Returns |
| --- | --- | --- |
| Start a server you own | `options \|> Server.createOwned ct` | `OwnedServerScope` to `use!` |
| Attach to a running server | `options \|> Server.connect ct` | `Server` |
| Bound every command's time | `Server.within timeout server` | `Server` |

### Find

| Need | F# call | Returns |
| --- | --- | --- |
| List and filter | `Server.panes server \|> Query.where filter \|> Query.list ct` | `IReadOnlyList<Pane>` |
| One session's or window's panes | [`Session.panes`][api-fs-session-panes]` session \|> Query.list ct`; [`Window.panes`][api-fs-window-panes] alike | `IReadOnlyList<Pane>` |
| Panes showing some text | `Server.panes server \|> `[`Query.showing`][api-fs-query-showing]` search \|> Query.list ct` | `IReadOnlyList<Pane>` |
| Exactly one match | `Query.exactlyOne ct query`, [`Query.tryExactlyOne`][api-fs-query-tryexactlyone], `Selection.exactlyOne`, `Selection.tryExactlyOne`, `Selection.atMostOne` | `Result<'T, CardinalityError>`; `'T option` |
| Find, or create when absent | `Query.atMostOne ct query` | `'T option`; several raise |
| One object by ID or name | [`Server.tryFindPane`][api-fs-server-tryfindpane]` ct id server`, `Server.tryFindSessionByName ct name server`, `Window.placementKey window` | `Pane option`; `Session option`; `WindowPlacementKey` |
| Read captured relations | `Snapshot.relation rel`, `Snapshot.value val`, `Pane.currentPath pane`, `Pane.currentCommand pane` | `CaptureState<'T>`; `string option` |
| The pane a session or window shows | [`Session.activePane`][api-fs-session-activepane]` ct session`, [`Window.activePane`][api-fs-window-activepane]` ct window` | `Pane` |

### Type, wait and run

| Need | F# call | Returns |
| --- | --- | --- |
| Type a line, text, Enter, or press a key | [`Pane.sendLine`][api-fs-pane-sendline]` ct line pane`, `Pane.sendText ct text pane`, `Pane.sendEnter ct pane`, [`Pane.pressKey`][api-fs-pane-presskey]` ct (Key.Ctrl 'c') pane` | `Task` (`sendEnter` returns `Pane`) |
| Type a line, wait for its output | `Pane.sendAndWait ct timeout line text pane`; [`Pane.sendAndWaitFor`][api-fs-pane-sendandwaitfor] for keys and patterns | `PaneWaitResult`; `.Found`, or match `PaneWait` |
| Wait for output you did not type | [`Pane.waitForText`][api-fs-pane-waitfortext]` ct timeout text pane`; [`Pane.waitFor`][api-fs-pane-waitfor] for patterns | `PaneWaitResult` |
| Wait for a screen condition | [`Pane.waitUntil`][api-fs-pane-waituntil]` ct timeout condition pane` | `PaneWaitResult` |
| Many waits on one session | `use! _ = `[`Session.holdWaitClient`][api-fs-session-holdwaitclient]` ct session` | `IAsyncDisposable`; each wait skips attaching a client, about 5 ms |
| Run a command to its exit status | `Pane.run ct timeout command pane` | `PaneRunResult`; match `PaneRun` |
| Run a program from its arguments (tmux 3.6 or later) | `OwnedProgram.run ct timeout options server`; `OwnedProgram.spawn`, `OwnedProgram.withProgram` to keep it | `ProgramResult`; match `ProgramRun` |
| Read the screen | [`Pane.capture`][api-fs-pane-capture]` ct request pane`, `Pane.captureVisible ct pane` | `IReadOnlyList<string>` |
| What a pane printed since last time | [`Pane.readSince`][api-fs-pane-readsince]` ct position pane` | `PaneOutputSince`; pass its `Position` next time |
| Find text on one screen | [`Pane.findOnScreen`][api-fs-pane-findonscreen]` ct search pane` | row `int option` |

### Build

| Need | F# call | Returns |
| --- | --- | --- |
| Split a pane | [`Pane.split`][api-fs-pane-split]` ct request pane`, `Pane.splitWith ct spec pane` | the new `Pane` |
| Rename a session or window | `Session.rename ct name session`, [`Window.rename`][api-fs-window-rename]` ct name window` | a handle with the new name |
| Make a window or pane current | [`Window.select`][api-fs-window-select]` ct window`, [`Pane.select`][api-fs-pane-select]` ct pane` | a handle with the state afterwards |
| Kill a session, window or pane | `Session.kill ct session`, `Window.kill ct window`, [`Pane.kill`][api-fs-pane-kill]` ct pane` | `Task` |
| Arrange, resize or move a window | [`Window.setLayout`][api-fs-window-setlayout]` ct layout window`, [`Window.resize`][api-fs-window-resize]` ct request window`, `Window.resizeTo ct width height window`, [`Window.move`][api-fs-window-move]` ct request window` | a handle with the state afterwards |
| Title, resize, swap, respawn or clear a pane | [`Pane.setTitle`][api-fs-pane-settitle]` ct title pane`, [`Pane.resize`][api-fs-pane-resize], `Pane.resizeTo ct width height pane`, [`Pane.swap`][api-fs-pane-swap], [`Pane.respawn`][api-fs-pane-respawn], [`Pane.clearHistory`][api-fs-pane-clearhistory] | the handle, or `Task` |
| Add a window to a session | [`Session.newWindow`][api-fs-session-newwindow]` ct request session`, `Session.newWindowNamed ct name session`, `Session.newWindowWith ct spec session` | the new `Window` |
| Create a session running one command | [`Server.newSession`][api-fs-server-newsession]` ct (`[`SessionSpec.running`][api-fs-sessionspec-running]` name command) server`, `Server.newOwnedSession ct spec server` | `Session`; `OwnedSessionScope` |
| Create a session with windows | `Server.newSession ct spec server` (use `WindowSpec.running name command` for a command window) | `Session` |
| Several commands, one tmux call | [`Chain.start`][api-fs-chain-start]`  server \|> … \|>  `[`Chain.run`][api-fs-chain-run]` ct` | `TmuxCommandResult` |
| Read, set or unset an option | [`Options.get`][api-fs-options-get]` ct key options`, `Options.set ct key value options`, `Options.tryGetRaw ct name options`, `Options.setRaw ct name value options`, `Options.unset ct name options` | the key's value type, `TmuxOption option`, `TmuxOptionValue`, or `Task` |

### Observe

| Need | F# call | Returns |
| --- | --- | --- |
| A whole object graph | [`Server.capture`][api-fs-server-capture]` ct depth server` | snapshot `Server` |
| Live server state | `Mirror.start ct session`, `Mirror.current mirror` | `ServerMirror`; `ServerMirrorView` |
| Events as they happen | `Control.withSession ct work server`, `Control.tryParseNotification evt` | cold `IAsyncEnumerable` streams; `TmuxNotification option` |
| One pane's output as it prints | `Control.watchPane pane client`; [`Control.watchPanes`][api-fs-control-watchpanes] for several | events; match `PaneWatch` |

### Recover

| Need | F# call | Returns |
| --- | --- | --- |
| Tell failures apart | `TmuxFailure.NotSent`, `Ran`, `MayHaveRun` | active patterns |
| Retry only unsent work | [`Retry.ifNotSent`][api-fs-retry-ifnotsent]` ct retries operation`, [`Retry.ifNotSentAfter`][api-fs-retry-ifnotsentafter]` ct delays operation`, `Retry.ifNotSentUnit`, `Retry.ifNotSentUnitAfter` | the operation's result, or `Task` |
| Await a call in an `async` workflow | [`TmuxAsync.awaitTask`][api-fs-tmuxasync-awaittask]` task`, [`TmuxAsync.awaitUnitTask`][api-fs-tmuxasync-awaitunittask]` task` | `Async`; keeps what `MayHaveRun` matches |

### Caveats

- **Queries:** tmux narrows each listing where it can, and every row is
  rechecked.
- **Bounds:** a handle from [`Server.within`][api-fs-server-within] shares its
  bound with the sessions, windows and panes taken from it.
- **Live state:** [`Mirror.start`][api-fs-mirror-start] returns a mirror to
  `use!`. [`Mirror.waitUntil`][api-fs-mirror-waituntil] raises when no view
  matches in time; [`Mirror.tryWaitUntil`][api-fs-mirror-trywaituntil] returns
  `None`.
- **Events:** inside [`Control.withSession`][api-fs-control-withsession],
  [`Control.events`][api-fs-control-events],
  [`Control.watchPane`][api-fs-control-watchpane] and
  [`Control.watchPanes`][api-fs-control-watchpanes] read the client it opens,
  one reader at a time.

## Connect to a running tmux

### [`Server.connect`][api-fs-server-connect]: a server your program did not start

`options |> Server.connect ct` attaches to the server already running on the
socket the options name. It never starts tmux.

Default options choose no socket, so tmux picks the server;
[socket selection](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux/README.md#serverconnectasync-which-server-it-reaches)
gives the order. Code running inside a tmux pane can use
`Server.FromEnvironment()` to find that pane's server.

## What it leaves out

- **Its own handle types.** Captured sessions, windows, panes, and IDs are the
  core .NET types. A window linked into more than one session has a placement in
  each; filtering keeps their order and multiplicity.
- **Implicit starts.** [`Server.connect`][api-fs-server-connect] never starts
  tmux; [`Server.createOwned`][api-fs-server-createowned] does, and stops it.
- **Control-mode waits on older releases.** Waits use pane output from tmux
  3.7; earlier releases poll.
- **Other shells for [`Pane.run`][api-fs-pane-run].** It needs a POSIX shell
  prompt.
- **Empty answers for missing data.** An uncaptured relationship raises
  `IncompleteSnapshotException`.

## Support and status

- **Pre-1.0.** Any release may change or remove an exported identifier. The
  changelog marks each break, so pin an exact version.
- **.NET.** .NET 10 and .NET 11, using the matching `LibTmux` package version.
- **F#.** FSharp.Core 10.0.100 or newer, so an application keeps its SDK's
  FSharp.Core.
- **tmux.** 3.3a or newer, tested in CI through 3.8.
- **Systems.** Linux, including WSL. macOS is best effort. Native Windows is
  unsupported: the core marks its tmux calls
  `[UnsupportedOSPlatform("windows")]`.
- **NativeAOT and trimming.** Portable filters avoid reflection. Direct matches
  on `Result<_, CardinalityError>` from
  [`Selection.exactlyOne`][api-fs-selection-exactlyone] and
  [`Query.exactlyOne`][api-fs-query-exactlyone] publish with zero warnings on
  `FSharp.Core 11.0.102`.
- **Avoid reflective `printf`/`%A`** on structured F# values (`Result`, lists,
  options): `printfn "%A"` triggers `IL3050` and `IL2060` inside
  `FSharp.Core/printf.fs`.
- **`FSharp.Core 10.0.100` consumer floor.** Verified via `LibTmux.FSharp.Sdk10Consumer`
  on SDK `10.0.405`.
- **Option alternatives.** Use
  [`Query.atMostOne`][api-fs-query-atmostone] or
  [`Query.tryExactlyOne`][api-fs-query-tryexactlyone] when option semantics
  are preferred.

## Documentation

- [API reference](https://libtmux.org/fsharp/reference/) and
  [guides](https://libtmux.org/fsharp/guides/) on libtmux.org: every
  public symbol, and task-oriented walkthroughs.
- [Source](https://github.com/libtmux/libtmux-dotnet/tree/master/src/LibTmux.FSharp):
  the package directory on GitHub.
- [Send, wait and read; split panes](https://github.com/libtmux/libtmux-dotnet/blob/master/docs/fsharp/getting-started.md):
  owned scopes, waits, runs and live mutation.
- [Query tmux](https://github.com/libtmux/libtmux-dotnet/blob/master/docs/fsharp/queries.md),
  [filter captured objects](https://github.com/libtmux/libtmux-dotnet/blob/master/docs/fsharp/filters.md)
  and
  [supported fields](https://github.com/libtmux/libtmux-dotnet/blob/master/docs/fsharp/supported-query-fields.md):
  every level, pushdown, screen search, relations and capture depth.
- [Choose an execution mode](https://github.com/libtmux/libtmux-dotnet/blob/master/docs/fsharp/modes.md)
  and
  [stream events](https://github.com/libtmux/libtmux-dotnet/blob/master/docs/fsharp/streams.md):
  scoped clients, cold streams, pane watches, cancellation, and command chains.
- [Test code that drives tmux](https://github.com/libtmux/libtmux-dotnet/blob/master/docs/fsharp/testing.md):
  a private server per test, waits on state, and CI setup.
- [Share one server across tasks](https://github.com/libtmux/libtmux-dotnet/blob/master/docs/fsharp/concurrency.md):
  what handles, waits, runs, control clients and mirrors share.
- [Run tmux work in a service](https://github.com/libtmux/libtmux-dotnet/blob/master/docs/fsharp/service.md):
  one bounded handle, stopping, retries, one writer per pane, and telemetry.
- [Call the core from F#](https://github.com/libtmux/libtmux-dotnet/blob/master/docs/fsharp/interop.md)
  and
  [browse signatures](https://github.com/libtmux/libtmux-dotnet/blob/master/docs/fsharp/api.md).
- [Read benchmark records](https://github.com/libtmux/libtmux-dotnet/blob/master/docs/benchmarks/README.md):
  measured core execution modes and benchmark methods.
- [Changelog](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/CHANGELOG.md):
  what each release of this package changed

[api-fs-chain-run]: https://libtmux.org/fsharp/reference/libtmux-fsharp-chain-run/
[api-fs-chain-start]: https://libtmux.org/fsharp/reference/libtmux-fsharp-chain-start/
[api-fs-control-events]: https://libtmux.org/fsharp/reference/libtmux-fsharp-control-events/
[api-fs-control-watchpane]: https://libtmux.org/fsharp/reference/libtmux-fsharp-control-watchpane/
[api-fs-control-watchpanes]: https://libtmux.org/fsharp/reference/libtmux-fsharp-control-watchpanes/
[api-fs-control-withsession]: https://libtmux.org/fsharp/reference/libtmux-fsharp-control-withsession/
[api-fs-mirror-start]: https://libtmux.org/fsharp/reference/libtmux-fsharp-mirror-start/
[api-fs-mirror-trywaituntil]: https://libtmux.org/fsharp/reference/libtmux-fsharp-mirror-trywaituntil/
[api-fs-mirror-waituntil]: https://libtmux.org/fsharp/reference/libtmux-fsharp-mirror-waituntil/
[api-fs-options-get]: https://libtmux.org/fsharp/reference/libtmux-fsharp-options-get/
[api-fs-ownedprogram-run]: https://libtmux.org/fsharp/reference/libtmux-fsharp-ownedprogram-run/
[api-fs-pane-capture]: https://libtmux.org/fsharp/reference/libtmux-fsharp-pane-capture/
[api-fs-pane-clearhistory]: https://libtmux.org/fsharp/reference/libtmux-fsharp-pane-clearhistory/
[api-fs-pane-findonscreen]: https://libtmux.org/fsharp/reference/libtmux-fsharp-pane-findonscreen/
[api-fs-pane-kill]: https://libtmux.org/fsharp/reference/libtmux-fsharp-pane-kill/
[api-fs-pane-presskey]: https://libtmux.org/fsharp/reference/libtmux-fsharp-pane-presskey/
[api-fs-pane-readsince]: https://libtmux.org/fsharp/reference/libtmux-fsharp-pane-readsince/
[api-fs-pane-resize]: https://libtmux.org/fsharp/reference/libtmux-fsharp-pane-resize/
[api-fs-pane-respawn]: https://libtmux.org/fsharp/reference/libtmux-fsharp-pane-respawn/
[api-fs-pane-run]: https://libtmux.org/fsharp/reference/libtmux-fsharp-pane-run/
[api-fs-pane-select]: https://libtmux.org/fsharp/reference/libtmux-fsharp-pane-select/
[api-fs-pane-sendandwait]: https://libtmux.org/fsharp/reference/libtmux-fsharp-pane-sendandwait/
[api-fs-pane-sendandwaitfor]: https://libtmux.org/fsharp/reference/libtmux-fsharp-pane-sendandwaitfor/
[api-fs-pane-sendline]: https://libtmux.org/fsharp/reference/libtmux-fsharp-pane-sendline/
[api-fs-pane-settitle]: https://libtmux.org/fsharp/reference/libtmux-fsharp-pane-settitle/
[api-fs-pane-split]: https://libtmux.org/fsharp/reference/libtmux-fsharp-pane-split/
[api-fs-pane-swap]: https://libtmux.org/fsharp/reference/libtmux-fsharp-pane-swap/
[api-fs-pane-waitfor]: https://libtmux.org/fsharp/reference/libtmux-fsharp-pane-waitfor/
[api-fs-pane-waitfortext]: https://libtmux.org/fsharp/reference/libtmux-fsharp-pane-waitfortext/
[api-fs-pane-waituntil]: https://libtmux.org/fsharp/reference/libtmux-fsharp-pane-waituntil/
[api-fs-query-atmostone]: https://libtmux.org/fsharp/reference/libtmux-fsharp-query-atmostone/
[api-fs-query-exactlyone]: https://libtmux.org/fsharp/reference/libtmux-fsharp-query-exactlyone/
[api-fs-query-list]: https://libtmux.org/fsharp/reference/libtmux-fsharp-query-list/
[api-fs-query-showing]: https://libtmux.org/fsharp/reference/libtmux-fsharp-query-showing/
[api-fs-query-tryexactlyone]: https://libtmux.org/fsharp/reference/libtmux-fsharp-query-tryexactlyone/
[api-fs-query-where]: https://libtmux.org/fsharp/reference/libtmux-fsharp-query-where/
[api-fs-retry-ifnotsent]: https://libtmux.org/fsharp/reference/libtmux-fsharp-retry-ifnotsent/
[api-fs-retry-ifnotsentafter]: https://libtmux.org/fsharp/reference/libtmux-fsharp-retry-ifnotsentafter/
[api-fs-selection-exactlyone]: https://libtmux.org/fsharp/reference/libtmux-fsharp-selection-exactlyone/
[api-fs-server-capture]: https://libtmux.org/fsharp/reference/libtmux-fsharp-server-capture/
[api-fs-server-connect]: https://libtmux.org/fsharp/reference/libtmux-fsharp-server-connect/
[api-fs-server-createowned]: https://libtmux.org/fsharp/reference/libtmux-fsharp-server-createowned/
[api-fs-server-newsession]: https://libtmux.org/fsharp/reference/libtmux-fsharp-server-newsession/
[api-fs-server-panes]: https://libtmux.org/fsharp/reference/libtmux-fsharp-server-panes/
[api-fs-server-tryfindpane]: https://libtmux.org/fsharp/reference/libtmux-fsharp-server-tryfindpane/
[api-fs-server-within]: https://libtmux.org/fsharp/reference/libtmux-fsharp-server-within/
[api-fs-session-activepane]: https://libtmux.org/fsharp/reference/libtmux-fsharp-session-activepane/
[api-fs-session-holdwaitclient]: https://libtmux.org/fsharp/reference/libtmux-fsharp-session-holdwaitclient/
[api-fs-session-newwindow]: https://libtmux.org/fsharp/reference/libtmux-fsharp-session-newwindow/
[api-fs-session-panes]: https://libtmux.org/fsharp/reference/libtmux-fsharp-session-panes/
[api-fs-sessionspec-running]: https://libtmux.org/fsharp/reference/libtmux-fsharp-sessionspec-running/
[api-fs-tmuxasync-awaittask]: https://libtmux.org/fsharp/reference/libtmux-fsharp-tmuxasync-awaittask/
[api-fs-tmuxasync-awaitunittask]: https://libtmux.org/fsharp/reference/libtmux-fsharp-tmuxasync-awaitunittask/
[api-fs-window-activepane]: https://libtmux.org/fsharp/reference/libtmux-fsharp-window-activepane/
[api-fs-window-move]: https://libtmux.org/fsharp/reference/libtmux-fsharp-window-move/
[api-fs-window-panes]: https://libtmux.org/fsharp/reference/libtmux-fsharp-window-panes/
[api-fs-window-rename]: https://libtmux.org/fsharp/reference/libtmux-fsharp-window-rename/
[api-fs-window-resize]: https://libtmux.org/fsharp/reference/libtmux-fsharp-window-resize/
[api-fs-window-select]: https://libtmux.org/fsharp/reference/libtmux-fsharp-window-select/
[api-fs-window-setlayout]: https://libtmux.org/fsharp/reference/libtmux-fsharp-window-setlayout/
