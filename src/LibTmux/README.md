<!-- libtmux-logo -->
<div align="center">
  <picture>
    <source srcset="assets/logo.svg" type="image/svg+xml">
    <img src="assets/logo.png" width="128" height="128" alt="libtmux for .NET">
  </picture>
</div>
<!-- /libtmux-logo -->

<!-- libtmux-logo -->
<div align="center">
<!-- /libtmux-logo -->

# LibTmux

[![LibTmux](https://img.shields.io/nuget/v/LibTmux?label=LibTmux)](https://www.nuget.org/packages/LibTmux)
[![libtmux.org](https://img.shields.io/badge/docs-libtmux.org-0b7285)](https://libtmux.org/csharp/)

A typed, async-first [tmux](https://github.com/tmux/tmux) client for .NET:
[servers][api-server], [sessions][api-session], [windows][api-window],
[panes][api-pane], [clients][api-client], [options][api-tmuxoptions],
[hooks][api-tmuxhooks] and buffers, for tmux **3.3a and newer** on **net10.0** and
**net11.0**.

<!-- libtmux-logo -->
</div>
<!-- /libtmux-logo -->

[Run a command][api-pane-runasync] and read its exit status,
[find][api-session-getwindowsasync] and
[filter][api-query-queryextensions-matching] what a server holds,
[type into a pane and wait][api-pane-sendtextandwaitasync] for the answer, and choose
[how a call reaches tmux][api-server-entercontrolmodeasync].

It suits tools that drive a terminal program, test suites that need a real tmux,
and agents that share a terminal.

Add it to your project:

```console
$ dotnet add package LibTmux
```

**Contents** — [Quick start](#quick-start) ·
[Find things](#find-sessions-windows-and-panes) ·
[Run a command](#run-a-command-and-read-what-it-printed) ·
[Change tmux](#change-windows-panes-and-options) ·
[Filter](#filter-what-you-read) · [Choose a path](#choose-how-to-reach-tmux) ·
[Retries](#know-when-a-retry-is-safe) · [Observe](#see-what-the-library-does) ·
[Testing](#testing-your-own-code) · [Packages](#related-packages) ·
[Leaves out](#what-it-leaves-out) · [Support](#support-and-status)

## Quick start

Start a tmux server of your own, make a session, a window, and a pane, and type
into the pane:

<!-- snippet: ConnectAndBuild usings: LibTmux -->
```csharp
using LibTmux;

// A tmux server of its own on the socket "quickstart". Disposing the
// scope stops it, so nothing is left running.
await using OwnedServerScope owned = await Server.CreateOwnedAsync(
    new ServerConnectionOptions { SocketName = "quickstart" });
Server server = owned.Value;
Session session = await server.CreateSessionAsync(
    new NewSessionRequest { Name = "build" });
Window window = await session.CreateWindowAsync(
    new NewWindowRequest { Name = "tests" });
Pane pane = (await window.GetPanesAsync())[0];

await pane.SendTextAsync("dotnet test");
Console.WriteLine($"{session.Name}:{window.Name}");
```
<!-- endsnippet -->

Make a console project, then paste the program into `Program.cs`:

```console
$ dotnet new console --output demo && \
    cd demo && \
    dotnet add package LibTmux
```

Run it with tmux 3.3a or newer on `PATH`:

```console
$ dotnet run
```

It prints `build:tests`. [`Server.CreateOwnedAsync`][api-server-createownedasync]
starts the server on its own socket and stops it when the scope is disposed;
[`Server.ConnectAsync`][api-server-connectasync] attaches to one that is already
running and never starts one.

Every call that reaches tmux is asynchronous and takes a `CancellationToken`.
The `csharp run` blocks below continue from this program: `server`, `session`,
`window`, and `pane` are its variables, and `ct` is a `CancellationToken`.

## Find sessions, windows, and panes

### [`Session.GetWindowsAsync`][api-session-getwindowsasync]: the windows of a session

One call reads the windows; [`Window.GetPanesAsync`][api-window-getpanesasync]
reads a window's panes, and
[`Server.GetSessionsAsync`][api-server-getsessionsasync] reads the sessions.
They return `IReadOnlyList<T>` and never run tmux while you enumerate them:

```csharp run
using LibTmux;

foreach (Window each in await session.GetWindowsAsync(ct))
{
    foreach (Pane every in await each.GetPanesAsync(ct))
    {
        Console.WriteLine($"{each.Name} {every.Index} {every.Width}x{every.Height}");
    }
}
```

It prints one line per pane: the window name, the pane index, and its size.

A listing that tmux rejects throws
[`TmuxCommandException`][api-tmuxcommandexception]. A live server with no
sessions returns an empty list. [`Server.IsAliveAsync`][api-server-isaliveasync]
returns `false` when the server cannot be reached.

### [`Server.CaptureSnapshotAsync`][api-server-capturesnapshotasync]: the whole hierarchy in one read

A snapshot walks sessions, windows, and panes once, to the
[`SnapshotDepth`][api-snapshotdepth] you ask for, and records how it went in
[`SnapshotMetadata`][api-snapshotmetadata]:

```csharp run
Server snapshot = await server.CaptureSnapshotAsync(SnapshotDepth.Panes, ct);
SnapshotMetadata acquired = snapshot.SnapshotMetadata!;
Console.WriteLine($"{acquired.Depth}: {acquired.Elapsed} on {acquired.Generation}");
foreach (Pane member in snapshot.Panes)
{
    Console.WriteLine($"{member.Session.Name}/{member.Window.Index}: {member.CurrentCommand}");
}
```

It prints the depth, how long the read took, and one line per pane.

- The read takes time and tmux can change while it runs. Contradictory
  placements throw
  [`InconsistentSnapshotException`][api-inconsistentsnapshotexception].
- Reading a relation the depth did not capture throws
  [`IncompleteSnapshotException`][api-incompletesnapshotexception].
- Recapturing builds a separate graph.
  [`Pane.RefreshAsync`][api-pane-refreshasync] replaces only one entity's
  fields.

### [`Session.FindWindowAsync`][api-session-findwindowasync]: look one up

[`Server.GetWindowAsync`][api-server-getwindowasync] throws
[`TmuxObjectNotFoundException`][api-tmuxobjectnotfoundexception] for an absent
window; `FindWindowAsync` returns `null` after a successful lookup that finds
none:

<!-- snippet: ReadCapturedState -->
```csharp
Window created = await session.CreateWindowAsync(new NewWindowRequest { Name = "lookup" }, ct);
Server connected = await server.ConnectAsync(ct);
Window read = await connected.GetWindowAsync(created.Id, ct);
Console.WriteLine($"{read.Name} {read.Width}x{read.Height}");

Window? missing = await session.FindWindowAsync("not-created", ct);
Console.WriteLine($"missing {missing is null}");

Session current = await session.RefreshAsync(ct);
if (current.ActiveWindow.IsCaptured)
{
    Window active = current.ActiveWindow.Value;
    Console.WriteLine($"active {active.Name}");
}
```
<!-- endsnippet -->

It prints the window's name and size, `missing True`, and the active window's
name.

[`Session.ActiveWindow`][api-session-activewindow],
[`Session.ActivePane`][api-session-activepane], and
[`Window.ActivePane`][api-window-activepane] hold at most one captured child.
Read `Value`, or `TryGetValue` when absence is expected; reading `Value` on an
uncaptured child throws, and no property read runs tmux.

## Run a command and read what it printed

### [`Pane.RunAsync`][api-pane-runasync]: a command's real exit status

It runs a POSIX shell command in a pane and returns
[`PaneRunResult`][api-panerunresult]: the exit status and the rendered pane
output. A command that exits nonzero returns normally with that status:

```csharp run tmux-3.4
using LibTmux;

PaneRunResult run = await pane.RunAsync(
    "printf 'hello-from-libtmux\\n'",
    TimeSpan.FromSeconds(10),
    cancellationToken: ct);
if (run.ExitStatus != 0)
{
    throw new InvalidOperationException($"Command exited {run.ExitStatus}.");
}

if (!run.Output.Contains("hello-from-libtmux"))
{
    throw new InvalidOperationException("Command output was not observed in the pane.");
}
```

It prints nothing and throws if the status or the line is wrong.

- A timeout returns `TimedOut = true` and `ExitStatus = null`; the command may
  still be running.
- [`PaneRunResult.Output`][api-panerunresult-output] is the rendered pane text,
  so it can differ from the command's stdout and stderr bytes. Check
  [`PaneRunResult.LinesMissed`][api-panerunresult-linesmissed] and
  [`PaneRunResult.AnchorLost`][api-panerunresult-anchorlost] before relying on
  it.
- A second run in the same pane is refused until the first can be authenticated
  as complete.

### [`Server.RunProgramAsync`][api-server-runprogramasync]: a program from its arguments

It starts a program in a session of its own and removes the program on
disposal. No shell reads the arguments, and the program's pane takes its
input. It needs tmux 3.6 or newer:

```csharp run tmux-3.6
await using var program = await server.RunProgramAsync(
    new ProgramOptions("sh", ["-c", "echo ready; read reply; exit 3"]), ct);
await program.Pane.WaitForTextAsync("ready", TimeSpan.FromSeconds(10), ct);
await program.Pane.SendEnterAsync(ct);
ProgramResult result = await program.WaitAsync(TimeSpan.FromSeconds(10), ct);
if (result.ExitStatus != 3 || !result.Output.Contains("ready"))
{
    throw new InvalidOperationException(
        "Expected exit status 3 and the line the program printed.");
}
```

It prints nothing and throws if the status or the line is wrong.

- Below tmux 3.6 the start throws `TmuxVersionTooLowException` with the
  `CapabilityId` `program-owned`, before a session is created.
- Tested on Linux only (macOS and BSD are untested; Windows is excluded with
  no ConPTY support). Requires `/bin/sh`, and `/usr/bin/env` when no arguments
  are given or a tmux-set variable such as `PATH` or `SHELL` is overridden.
- On the process transport, `ProgramOptions.Environment` values travel in the
  tmux client's argv (`-e NAME=VALUE`, or via `/usr/bin/env`).
- [`ProgramResult.Signal`][api-programresult-signal] names the signal that
  ended a program, and `ExitStatus` is null then.
- `Output` can lack the end of what a program wrote just before it exited, on
  every tmux release measured (3.8 included) and more often before 3.7. The
  exit status and signal are exact.
- More: [a program's output](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux/docs/contracts.md#running-a-program).
- [`OwnedProgram.WaitAsync`][api-ownedprogram-waitasync] only observes: a
  timeout throws and leaves the program running.
- [`Server.WithProgramAsync`][api-server-withprogramasync] removes the program
  when its work returns or throws. Panes and windows somebody else opened in
  its session stay.

Scoped run with directory, environment, terminal size, and output bounds:

<!-- snippet: WithProgramWithOptions -->
```csharp
DirectoryInfo work = Directory.CreateTempSubdirectory("lt-example-");
try
{
    ProgramOptions options = new(
        "/bin/sh",
        ["-c", "printf '%s\\n' \"$GREETING\" \"$(pwd -P)\"; echo old-line; echo last-line; read reply; exit 0"])
    {
        StartDirectory = work.FullName,
        Environment = new Dictionary<string, string> { ["GREETING"] = "hello world" },
        Width = 100,
        Height = 20,
        MaxOutputLines = 2,
        MaxOutputBytes = 64,
    };

    ProgramResult result = await server.WithProgramAsync(
        options,
        async (program, token) =>
        {
            await program.Pane.WaitForTextAsync("last-line", TimeSpan.FromSeconds(10), token);
            await program.Pane.SendEnterAsync(token);
            return await program.WaitAsync(TimeSpan.FromSeconds(10), token);
        },
        ct);

    if (!result.Succeeded || !result.OutputTruncated || result.Output[^1] != "last-line")
    {
        throw new InvalidOperationException("Unexpected program result.");
    }
}
finally
{
    work.Delete(recursive: true);
}
```
<!-- endsnippet -->

Terminate a running program and check its signal:

<!-- snippet: TerminateRunningProgram -->
```csharp
await using OwnedProgram program = await server.RunProgramAsync(
    new ProgramOptions("sleep", ["60"]), ct);

await program.TerminateAsync(ct);
ProgramResult result = await program.WaitAsync(TimeSpan.FromSeconds(10), ct);

if (result.ExitStatus is not null || result.Signal != "TERM")
{
    throw new InvalidOperationException($"Expected TERM signal, got exit={result.ExitStatus}, signal={result.Signal}.");
}
```
<!-- endsnippet -->

### [`Pane.SendTextAndWaitAsync`][api-pane-sendtextandwaitasync]: type and wait for output

Type a line, press Enter once, and wait for output printed after the send:

```csharp run
PaneWaitResult waited = await pane.SendTextAndWaitAsync(
    "echo $((6 * 7))", "42", TimeSpan.FromSeconds(10), ct);
Console.WriteLine(waited.Outcome);
```

It returns once a new line contains `42`. For arbitrary conditions, use
[`TmuxWait.UntilAsync`][api-tmuxwait-untilasync].

Text goes in as input: leading dashes, semicolons, and newlines are typed, and
NUL is rejected before dispatch.

For readiness text a pane prints,
[`Pane.WaitForTextAsync`][api-pane-waitfortextasync] returns a typed outcome
with a bounded rendered tail; the
[executed example](https://github.com/libtmux/libtmux-dotnet/blob/master/docs/modes/control-mode.md#wait-for-rendered-text)
shows setup and cleanup.

## Change windows, panes, and options

### [`Window.RenameAsync`][api-window-renameasync]: a changed copy

A handle says what it read, and that stays true. An operation that changes what
an object is hands back a replacement:

```csharp run
using LibTmux;

Window renamed = await window.RenameAsync("integration", ct);
```

It prints nothing; `renamed` has the new name and `window` keeps the old one.

[`Window.MoveAsync`][api-window-moveasync],
[`Window.LinkAsync`][api-window-linkasync], and
[`Window.UnlinkAsync`][api-window-unlinkasync] check that the captured session
and index still name the window before they change it.

If topology changes leave the result unknown, the call throws with unknown
dispatch state: do not retry it.

### [`Pane.SplitAsync`][api-pane-splitasync]: add a pane

```csharp run
Pane split = await pane.SplitAsync(new SplitPaneRequest { Direction = PaneDirection.Below }, ct);
await split.SetHeightAsync(10, ct);
```

It adds a pane below the first and sets its height to ten rows.

### [`TmuxOptions`][api-tmuxoptions] and [`TmuxHooks`][api-tmuxhooks]: settings and callbacks

tmux has no types, so an option value carries the text tmux reported alongside
the readings that text supports. An option the window does not hold reads as
the inherited value:

```csharp run
await window.Options.SetAsync("automatic-rename", "off", ct);
TmuxOption? option = await window.Options.GetAsync("automatic-rename", ct);

Console.WriteLine($"{option?.Value.Raw} flag={option?.Value.Boolean}");
```

It prints the raw value and whether tmux reads it as a flag.

Hooks are arrays even with one entry:

```csharp run
TmuxHook hook = await server.Hooks.SetAsync(
    new SetHookRequest("alert-bell", "set-option -g @rang yes"), ct);
```

## Filter what you read

### Plain LINQ

To filter what you already read, use LINQ:

```csharp run
using LibTmux;

IReadOnlyList<Window> windows = await session.GetWindowsAsync(ct);
IEnumerable<Window> building = windows.Where(
    each => each.Name.StartsWith("build", StringComparison.Ordinal));
```

### [`QueryExtensions.Matching`][api-query-queryextensions-matching]: portable, AOT-safe filters

The concrete `Session`, `Window`, `Pane`, and `Client` overloads of `Matching`
and `Compile*` are reflection-free and NativeAOT-safe; unsupported expressions
throw instead of falling back to filtering in memory:

```csharp run
using LibTmux;
using LibTmux.Query;

IReadOnlyList<Session> sessions = await server.GetSessionsAsync(ct);
IReadOnlyList<Session> building = sessions.Matching(
    session => session.Name.StartsWith("build", StringComparison.Ordinal)
        && session.Attached);
```

### Live `-f` row-narrowing queries

`QuerySessionsAsync`, `QueryWindowsAsync`, `QueryPanesAsync`, and
`QueryClientsAsync` push supported predicates to tmux's `-f` flag without
capturing a full server snapshot:

```csharp run
using LibTmux;

IReadOnlyList<Session> live = await server.QuerySessionsAsync(
    s => s.Name.StartsWith("build", StringComparison.Ordinal), ct);
Console.WriteLine(live.Count);
```

Relations quantify over captured snapshots:

```csharp run
Server captured = await server.CaptureSnapshotAsync(SnapshotDepth.Windows, ct);
IReadOnlyList<Session> withBuild = captured.Sessions.Matching(
    session => session.Windows.Any(
        each => each.Name.StartsWith("build", StringComparison.Ordinal)));
```

### [`QueryExtensions.Translate`][api-query-queryextensions-translate]: the same filter as a document

The expression is also a document, written here and answered somewhere else.
[LibTmux.Query.Json][pkg-query-json] puts it on the wire:

```csharp run
QueryDocument document = QueryExtensions.Translate<Session>(
    session => session.Name.StartsWith("build", StringComparison.Ordinal)
        && session.Attached);
```

The document uses stable wire names: [`Session.Name`][api-session-name] is
`session_name` and [`Client.IsControlClient`][api-client-iscontrolclient] is
`client_control_mode`.

A field outside the catalog throws
[`UnsupportedQueryExpressionException`][api-unsupportedqueryexpressionexception].
[`UnsafeTmuxFilter`][api-unsafetmuxfilter] is the separate opt-in for native
tmux `-f` filters.

### [`QueryPlan<T>`][api-query-queryplan]: full-snapshot query planning

Unlike live `-f` `Query*Async` calls, `QueryPlan<T>.ExecuteAsync` retains the
complete snapshot payload. Prepare a reusable plan from an inspected daemon
version with [`Server.InspectAsync`][api-server-inspectasync]:

```csharp run
Server inspected = await server.InspectAsync(ct)
    ?? throw new InvalidOperationException("The tmux daemon is absent.");
QueryDocument predicate = QueryExtensions.Translate<Window>(
    candidate => candidate.Active && candidate.Name.StartsWith("build", StringComparison.Ordinal));
QueryPlan<Window> plan = predicate.Plan<Window>(inspected.DaemonVersion!.Value);
QueryResult<Window> result = await plan.ExecuteAsync(inspected, ct);

Console.WriteLine($"{result.Count} matches from {result.Snapshot.Windows.Count} placements");
foreach (string reason in plan.FallbackReasons)
{
    Console.WriteLine(reason);
}
```

It prints the match count and why anything stayed local.

- [`QueryPushdown.Auto`][api-query-querypushdown-auto] evaluates an exact
  leading predicate in tmux and the rest locally;
  [`QueryPushdown.Never`][api-query-querypushdown-never] evaluates everything
  locally; [`QueryPushdown.Require`][api-query-querypushdown-require] rejects a
  plan that needs local evaluation.
- The pushed predicate moves work into tmux **without reducing rows or
  payload**.
- Execution never initializes or starts an absent daemon.

### [`QueryFieldCatalog`][api-query-queryfieldcatalog]: which fields can be filtered

```csharp run
foreach (QueryFieldDescriptor field in QueryFieldCatalog.GetFields(QueryTarget.Pane))
{
    Console.WriteLine($"{field.WireName}: {string.Join(", ", field.Operators)}");
}
```

It prints each pane field's wire name and the operators it supports.

## Choose how to reach tmux

### [`Server.ConnectAsync`][api-server-connectasync]: which server it reaches

With no arguments it takes the first of these that says anything:

| Source | What it decides |
|---|---|
| [`ServerConnectionOptions`][api-serverconnectionoptions] | an explicit `socketPath`, `socketName`, or `socketNameFactory` |
| `LIBTMUX_SOCKET_PATH` | the socket, by path |
| `LIBTMUX_SOCKET` | the socket, by name, under the root below |
| — | no socket: tmux is given neither `-L` nor `-S` and picks the server itself |

When nothing above chooses a socket, tmux follows `TMUX` to the server a pane
belongs to, and without it uses the socket named `default` under `TMUX_TMPDIR`,
which is `/tmp` when unset. A name resolves under the same root.

- Options always win, so exporting a variable for a whole process cannot
  redirect a call that named a socket. When both variables are set, the path
  wins.
- `LIBTMUX_SOCKET_NAME` was this variable's earlier name and selects nothing
  now.
- [`Server.FromEnvironment`][api-server-fromenvironment] reads the socket out of
  the `TMUX` variable inside a pane and passes it as a path. With no socket
  chosen,
  [`Server.ConnectAsync`][api-server-connectasync] passes none and leaves the
  choice to tmux, which follows the `TMUX` it is handed.

### Three ways to send a command

Which one a call uses is visible where the call starts. One-shot calls and
chains work on every supported tmux; explicit control mode needs tmux 3.7+.

| Mode | Flip it on | Dispatch | What one more command costs |
|---|---|---|---|
| One-shot | [`session.CreateWindowAsync(…)`][api-session-createwindowasync] | one command, awaited | another round trip on a shared client — **~0.26 ms** (tmux 3.7+) |
| Control | [`server.EnterControlModeAsync(ct)`][api-server-entercontrolmodeasync] | one client, streamed | another round trip — **~0.20 ms** |
| Chained | [`server.Chain()…ExecuteAsync(ct)`][api-server-chain] | N batched, one invocation | more bytes on one command line — **~0.01 ms** |

Each figure is the marginal cost of one more command. Timings move with the
machine: the
[recorded runs](https://github.com/libtmux/libtmux-dotnet/blob/master/docs/benchmarks/README.md)
have the distribution and the host.

### [`Session.CreateWindowAsync`][api-session-createwindowasync]: one command, a typed object back

```csharp run
using LibTmux;

// One command, a typed object back.
Window built = await session.CreateWindowAsync("build", ct);
```

### [`Server.EnterControlModeAsync`][api-server-entercontrolmodeasync]: one client, held open

```csharp run tmux-3.7
// One client, held open, streaming what tmux does on its own.
await using IControlModeSession control = await server.EnterControlModeAsync(cancellationToken: ct);
IReadOnlyList<string> reply = await control.SendAsync(
    TmuxCommand.Create("list-windows"),
    ct);
```

[`IControlModeSession.SendAsync`][api-icontrolmodesession-sendasync] is safe to
call concurrently.

### [`Server.Chain`][api-server-chain]: many commands, one invocation

```csharp run
// Many commands, one invocation, one process cost.
await server.Chain()
    .Then("new-window", "-d", "-n", "one")
    .Then("new-window", "-d", "-n", "two")
    .ExecuteAsync(ct);
```

A chain pays one round trip for the whole sequence, so it wins for a batch.

## Know when a retry is safe

### [`LibTmuxException.Dispatch`][api-libtmuxexception-dispatch]: did tmux get the command?

Retrying is sound only when the command never reached tmux, and every failure
says which it was, so the decision is an exception filter:

```csharp run
using LibTmux;

try
{
    await server.CreateSessionAsync(new NewSessionRequest { Name = "build" }, ct);
}
catch (LibTmuxException error) when (error.Dispatch == TmuxDispatchState.NotDispatched)
{
    // tmux was never started, so nothing happened and this can be sent again.
    Console.WriteLine($"safe to retry: {error.Dispatch}");
}
```

It prints `safe to retry: NotDispatched` when no tmux process ran.

- [`TmuxDispatchState.NotDispatched`][api-tmuxdispatchstate-notdispatched] is
  claimed only where no tmux process ran: a missing binary, or a command
  rejected before launch.
- [`TmuxDispatchState.Unknown`][api-tmuxdispatchstate-unknown] is the default,
  for a client that started and then died.
- [`TmuxCommandException`][api-tmuxcommandexception] is always
  [`TmuxDispatchState.Dispatched`][api-tmuxdispatchstate-dispatched]: it exists
  because tmux answered.

## See what the library does

### [`ServerConnectionOptions.Logger`][api-serverconnectionoptions-logger]: log each command

Pass an `ILogger` when connecting. Every command the handle runs as a tmux
process is recorded once, at `Debug`, and failures at `Error`; commands sent
through a control-mode client are not:

```csharp
using LibTmux;

Server logged = await Server.ConnectAsync(new ServerConnectionOptions { Logger = logger });
```

### [`TmuxDiagnostics`][api-tmuxdiagnostics]: spans and metrics

Each command is also a span and a measurement. Subscribe by name, so the library
keeps its single dependency: pass `TmuxDiagnostics.ActivitySourceName` to
OpenTelemetry's `AddSource` and `TmuxDiagnostics.MeterName` to `AddMeter`.

Both cost nothing when nothing listens.

### [`ServerConnectionOptions.Interceptor`][api-serverconnectionoptions-interceptor]: wrap every command

A policy that belongs to your application, such as an audit trail, a retry, or a
stand-in answer in a test, lives outside the library:

```csharp
Server audited = await Server.ConnectAsync(
    new ServerConnectionOptions
    {
        Interceptor = async (invocation, next, token) =>
        {
            TmuxCommandResult result = await next(token);
            Console.WriteLine($"{string.Join(' ', invocation.Arguments)} → {result.ExitCode}");
            return result;
        },
    },
    ct);
```

Call `next` once to pass through, again to retry, or not at all to answer in
tmux's place. Commands sent through a control-mode client skip the interceptor.

## Share handles across threads

- [`Server`][api-server], [`Window`][api-window], [`Pane`][api-pane],
  [`Client`][api-client], [`TmuxOptions`][api-tmuxoptions],
  [`TmuxHooks`][api-tmuxhooks], and [`TmuxChain`][api-tmuxchain] are immutable
  and safe to share, including as a DI singleton.
- A handle from [`Server.ConnectAsync`][api-server-connectasync] pins the server
  generation it found, so after tmux restarts its entities throw
  [`StaleServerGenerationException`][api-staleservergenerationexception];
  [`Server.Open`][api-server-open] defers discovery to each call instead.
- Nothing serializes tmux itself: concurrent callers reach one server, which
  applies commands in the order it receives them.

## Testing your own code

[LibTmux.Testing][pkg-testing] gives a test a tmux server of its own, on its own
socket, killed deterministically. It is a separate package, so test scaffolding
stays out of an application's output:

```console
$ dotnet add package LibTmux.Testing
```

Scope disposal attempts to stop the owned server even when the test body throws.
[`TmuxTestFactory`][api-testing-tmuxtestfactory] hands
out the scopes:

```csharp run
using LibTmux;
using LibTmux.Testing;

TmuxTestFactory factory = new();
await using TemporaryHierarchyScope scope = await factory.CreateHierarchyAsync(cancellationToken: ct);

PaneWaitResult waited = await scope.Pane.SendTextAndWaitAsync(
    "echo $((6 * 7))", "42", TimeSpan.FromSeconds(10), ct);
Console.WriteLine(waited.Outcome);
```

## Related packages

| Package | Adds |
|---|---|
| [LibTmux.FSharp](https://www.nuget.org/packages/LibTmux.FSharp) | Curried task helpers, native F# sequences, and portable snapshot filters over `LibTmux` |
| [LibTmux.Psmux](https://www.nuget.org/packages/LibTmux.Psmux) | Bounded query-only Windows and WSL preview for audited `psmux.exe` |
| [LibTmux.Query.Json](https://www.nuget.org/packages/LibTmux.Query.Json) | JSON for query documents |
| [LibTmux.Workspace](https://www.nuget.org/packages/LibTmux.Workspace) | Sessions from tmuxp YAML |
| [LibTmux.Mcp](https://www.nuget.org/packages/LibTmux.Mcp) | A Model Context Protocol server, as a .NET tool |
| [LibTmux.Testing](https://www.nuget.org/packages/LibTmux.Testing) | Scoped tmux servers, sessions and windows for tests |
| [LibTmux.Extensions.DependencyInjection](https://www.nuget.org/packages/LibTmux.Extensions.DependencyInjection) | A [`Server`][api-server] handle for `Microsoft.Extensions.DependencyInjection` |
| [LibTmux.Workspace.Cli](https://www.nuget.org/packages/LibTmux.Workspace.Cli) | `tmux-workspace`, a tmuxp-compatible command, as a .NET tool |

## Packages

### [`LibTmux`](https://github.com/libtmux/libtmux-dotnet/tree/master/src/LibTmux): the client

This package. [Quick start](#quick-start) shows the first calls.

Reference: [libtmux.org](https://libtmux.org/csharp/reference/) and
[NuGet](https://www.nuget.org/packages/LibTmux).
Changelog: [`CHANGELOG.md`](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux/CHANGELOG.md).

### [`LibTmux.FSharp`](https://github.com/libtmux/libtmux-dotnet/tree/master/src/LibTmux.FSharp): F# helpers over the core

Curried task helpers, `seq` queries, and typed portable filters over
the core handles.

Reference: [libtmux.org](https://libtmux.org/fsharp/reference/),
[guides](https://libtmux.org/fsharp/guides/), and
[NuGet](https://www.nuget.org/packages/LibTmux.FSharp).
Changelog: [`CHANGELOG.md`](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/CHANGELOG.md).

### [`LibTmux.Psmux`](https://github.com/libtmux/libtmux-dotnet/tree/master/src/LibTmux.Psmux): query-only Windows psmux preview

Isolated, hash-pinned read-only queries for the audited Windows `psmux.exe`
build, kept out of core `LibTmux`.

Reference: [libtmux.org](https://libtmux.org/csharp/reference/),
[psmux preview](https://github.com/libtmux/libtmux-dotnet/blob/master/docs/psmux.md),
and [NuGet](https://www.nuget.org/packages/LibTmux.Psmux).
Changelog: [`CHANGELOG.md`](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.Psmux/CHANGELOG.md).

### [`LibTmux.Query.Json`](https://github.com/libtmux/libtmux-dotnet/tree/master/src/LibTmux.Query.Json): query documents as JSON

A filter written in one process can be evaluated in another; the core does not
reference `System.Text.Json`.

Reference: [`QueryJson`][api-query-json-queryjson] and
[NuGet](https://www.nuget.org/packages/LibTmux.Query.Json).
Changelog: [`CHANGELOG.md`](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.Query.Json/CHANGELOG.md).

### [`LibTmux.Testing`](https://github.com/libtmux/libtmux-dotnet/tree/master/src/LibTmux.Testing): a tmux server for each test

Scoped servers, sessions, and windows that clean up after themselves.

Reference: [`TmuxTestFactory`][api-testing-tmuxtestfactory], the
[testing guide][api-guide-testing], and
[NuGet](https://www.nuget.org/packages/LibTmux.Testing).
Changelog: [`CHANGELOG.md`](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.Testing/CHANGELOG.md).

### [`LibTmux.Extensions.DependencyInjection`](https://github.com/libtmux/libtmux-dotnet/tree/master/src/LibTmux.Extensions.DependencyInjection): a Server for dependency injection

`AddLibTmux` registers a [`Server`][api-server] as a singleton and binds
[`ServerConnectionOptions`][api-serverconnectionoptions] through `IOptions<T>`.

Reference: [`Server`][api-server], the
[package README](https://github.com/libtmux/libtmux-dotnet/tree/master/src/LibTmux.Extensions.DependencyInjection#registering),
and
[NuGet](https://www.nuget.org/packages/LibTmux.Extensions.DependencyInjection).
Changelog: [`CHANGELOG.md`](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.Extensions.DependencyInjection/CHANGELOG.md).

### [`LibTmux.Workspace`](https://github.com/libtmux/libtmux-dotnet/tree/master/src/LibTmux.Workspace): sessions from tmuxp files

Parses [tmuxp](https://github.com/tmux-python/tmuxp) YAML or JSON and builds
sessions, in one call or from a plan you review first.

Reference: [`WorkspaceBuilder`][api-ws-workspace-workspacebuilder], the
[reference index][api-ws-reference], and
[NuGet](https://www.nuget.org/packages/LibTmux.Workspace).
Changelog: [`CHANGELOG.md`](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.Workspace/CHANGELOG.md).

### [`LibTmux.Workspace.Cli`](https://github.com/libtmux/libtmux-dotnet/tree/master/src/LibTmux.Workspace.Cli): the `tmux-workspace` command

Loads, captures, and converts tmuxp workspace files from a shell.

Reference: the [command reference][api-workspace-cli] and
[NuGet](https://www.nuget.org/packages/LibTmux.Workspace.Cli).
Changelog: [`CHANGELOG.md`](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.Workspace.Cli/CHANGELOG.md).

### [`LibTmux.Mcp`](https://github.com/libtmux/libtmux-dotnet/tree/master/src/LibTmux.Mcp): a tmux server for assistants

A
[Model Context Protocol](https://modelcontextprotocol.io/specification/2025-06-18)
server that gives an assistant hands on tmux; it installs as a .NET tool.

Reference: the [MCP guide][api-mcp-guide], the [tool reference][api-mcp-tools],
and [NuGet](https://www.nuget.org/packages/LibTmux.Mcp).
Changelog: [`CHANGELOG.md`](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.Mcp/CHANGELOG.md).

## What it leaves out

- **Live objects.** A handle holds what tmux said when you asked.
  [`Pane.RefreshAsync`][api-pane-refreshasync] asks again.
- **Synchronous calls.** Every call that reaches tmux is asynchronous.
- **Silent fallbacks.** Declarative filtering throws on an expression it cannot
  translate. A flag the running tmux lacks is left off, and a warning names it.
- **A logging or telemetry implementation.** The one dependency is the logging
  abstractions; [`TmuxDiagnostics`][api-tmuxdiagnostics] names the sources so
  your pipeline subscribes.
- **YAML, JSON, and MCP.** Workspace files, query documents on the wire, and the
  MCP server are separate packages, so a caller who does not want them never
  sees their dependencies.
- **Native Windows.** [`PsmuxServer`][api-psmuxserver] and its siblings read one
  [psmux](https://github.com/psmux/psmux) session and cannot create or change
  anything; see
  [the preview contract](https://github.com/libtmux/libtmux-dotnet/blob/master/docs/psmux.md).

## Support and status

- **Pre-1.0.** Any release may change or remove an exported identifier. The
  changelog marks each break, so pin an exact version.
- **tmux.** 3.3a or newer, tested through 3.8.
- **.NET.** net10.0 and net11.0, with one dependency:
  `Microsoft.Extensions.Logging.Abstractions`.
- **Systems.** Linux, including WSL. macOS is best effort. Native Windows is
  unsupported: [`Server`][api-server], [`Session`][api-session],
  [`Window`][api-window], and [`Pane`][api-pane] are annotated for it.
- **Trimming and NativeAOT.** Concrete `Compile*`, concrete `Matching`, and
  live `Query*Async` are NativeAOT-safe. Only generic
  [`Compile<T>`][api-query-queryextensions-compile] and
  [`Matching<T>`][api-query-queryextensions-matching] warn trimmed callers.

## Documentation

- [The full contracts](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux/docs/contracts.md):
  connect order, snapshot rules, run cleanup, program output, query planning,
  retries, and thread safety
- [API reference][api-reference] and [guides][api-guide-getting-started] on
  libtmux.org
- [Source, docs and issues](https://github.com/libtmux/libtmux-dotnet) and the
  [changelog](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux/CHANGELOG.md)

## License

[MIT](https://github.com/libtmux/libtmux-dotnet/blob/master/LICENSE)

[pkg-query-json]: https://www.nuget.org/packages/LibTmux.Query.Json
[pkg-testing]: https://www.nuget.org/packages/LibTmux.Testing

[api-client]: https://libtmux.org/csharp/reference/libtmux-client/
[api-client-iscontrolclient]: https://libtmux.org/csharp/reference/libtmux-client-iscontrolclient/
[api-guide-getting-started]: https://libtmux.org/csharp/guides/getting-started/
[api-guide-testing]: https://libtmux.org/csharp/guides/testing-with-libtmux/
[api-icontrolmodesession-sendasync]: https://libtmux.org/csharp/reference/libtmux-icontrolmodesession-sendasync/
[api-incompletesnapshotexception]: https://libtmux.org/csharp/reference/libtmux-incompletesnapshotexception/
[api-inconsistentsnapshotexception]: https://libtmux.org/csharp/reference/libtmux-inconsistentsnapshotexception/
[api-libtmuxexception-dispatch]: https://libtmux.org/csharp/reference/libtmux-libtmuxexception-dispatch/
[api-mcp-guide]: https://libtmux.org/csharp/mcp/
[api-mcp-tools]: https://libtmux.org/csharp/mcp/tools/
[api-ownedprogram-waitasync]: https://libtmux.org/csharp/reference/libtmux-ownedprogram-waitasync/
[api-pane]: https://libtmux.org/csharp/reference/libtmux-pane/
[api-pane-refreshasync]: https://libtmux.org/csharp/reference/libtmux-pane-refreshasync/
[api-pane-runasync]: https://libtmux.org/csharp/reference/libtmux-pane-runasync/
[api-pane-sendtextandwaitasync]: https://libtmux.org/csharp/reference/libtmux-pane-sendtextandwaitasync/
[api-pane-splitasync]: https://libtmux.org/csharp/reference/libtmux-pane-splitasync/
[api-pane-waitfortextasync]: https://libtmux.org/csharp/reference/libtmux-pane-waitfortextasync/
[api-panerunresult]: https://libtmux.org/csharp/reference/libtmux-panerunresult/
[api-panerunresult-anchorlost]: https://libtmux.org/csharp/reference/libtmux-panerunresult-anchorlost/
[api-panerunresult-linesmissed]: https://libtmux.org/csharp/reference/libtmux-panerunresult-linesmissed/
[api-panerunresult-output]: https://libtmux.org/csharp/reference/libtmux-panerunresult-output/
[api-programresult-signal]: https://libtmux.org/csharp/reference/libtmux-programresult-signal/
[api-psmuxserver]: https://github.com/libtmux/libtmux-dotnet/blob/master/docs/psmux.md
[api-query-json-queryjson]: https://libtmux.org/csharp/reference/libtmux-query-json-queryjson/
[api-query-queryextensions-compile]: https://libtmux.org/csharp/reference/libtmux-query-queryextensions-compile/
[api-query-queryextensions-matching]: https://libtmux.org/csharp/reference/libtmux-query-queryextensions-matching/
[api-query-queryextensions-translate]: https://libtmux.org/csharp/reference/libtmux-query-queryextensions-translate/
[api-query-queryfieldcatalog]: https://libtmux.org/csharp/reference/libtmux-query-queryfieldcatalog/
[api-query-queryplan]: https://libtmux.org/csharp/reference/libtmux-query-queryplan/
[api-query-querypushdown-auto]: https://libtmux.org/csharp/reference/libtmux-query-querypushdown-auto/
[api-query-querypushdown-never]: https://libtmux.org/csharp/reference/libtmux-query-querypushdown-never/
[api-query-querypushdown-require]: https://libtmux.org/csharp/reference/libtmux-query-querypushdown-require/
[api-reference]: https://libtmux.org/csharp/reference/
[api-server]: https://libtmux.org/csharp/reference/libtmux-server/
[api-server-capturesnapshotasync]: https://libtmux.org/csharp/reference/libtmux-server-capturesnapshotasync/
[api-server-chain]: https://libtmux.org/csharp/reference/libtmux-server-chain/
[api-server-connectasync]: https://libtmux.org/csharp/reference/libtmux-server-connectasync/
[api-server-createownedasync]: https://libtmux.org/csharp/reference/libtmux-server-createownedasync/
[api-server-entercontrolmodeasync]: https://libtmux.org/csharp/reference/libtmux-server-entercontrolmodeasync/
[api-server-fromenvironment]: https://libtmux.org/csharp/reference/libtmux-server-fromenvironment/
[api-server-getsessionsasync]: https://libtmux.org/csharp/reference/libtmux-server-getsessionsasync/
[api-server-getwindowasync]: https://libtmux.org/csharp/reference/libtmux-server-getwindowasync/
[api-server-inspectasync]: https://libtmux.org/csharp/reference/libtmux-server-inspectasync/
[api-server-isaliveasync]: https://libtmux.org/csharp/reference/libtmux-server-isaliveasync/
[api-server-open]: https://libtmux.org/csharp/reference/libtmux-server-open/
[api-server-runprogramasync]: https://libtmux.org/csharp/reference/libtmux-server-runprogramasync/
[api-server-withprogramasync]: https://libtmux.org/csharp/reference/libtmux-server-withprogramasync/
[api-serverconnectionoptions]: https://libtmux.org/csharp/reference/libtmux-serverconnectionoptions/
[api-serverconnectionoptions-interceptor]: https://libtmux.org/csharp/reference/libtmux-serverconnectionoptions-interceptor/
[api-serverconnectionoptions-logger]: https://libtmux.org/csharp/reference/libtmux-serverconnectionoptions-logger/
[api-session]: https://libtmux.org/csharp/reference/libtmux-session/
[api-session-activepane]: https://libtmux.org/csharp/reference/libtmux-session-activepane/
[api-session-activewindow]: https://libtmux.org/csharp/reference/libtmux-session-activewindow/
[api-session-createwindowasync]: https://libtmux.org/csharp/reference/libtmux-session-createwindowasync/
[api-session-findwindowasync]: https://libtmux.org/csharp/reference/libtmux-session-findwindowasync/
[api-session-getwindowsasync]: https://libtmux.org/csharp/reference/libtmux-session-getwindowsasync/
[api-session-name]: https://libtmux.org/csharp/reference/libtmux-session-name/
[api-snapshotdepth]: https://libtmux.org/csharp/reference/libtmux-snapshotdepth/
[api-snapshotmetadata]: https://libtmux.org/csharp/reference/libtmux-snapshotmetadata/
[api-staleservergenerationexception]: https://libtmux.org/csharp/reference/libtmux-staleservergenerationexception/
[api-testing-tmuxtestfactory]: https://libtmux.org/csharp/reference/libtmux-testing-tmuxtestfactory/
[api-tmuxchain]: https://libtmux.org/csharp/reference/libtmux-tmuxchain/
[api-tmuxcommandexception]: https://libtmux.org/csharp/reference/libtmux-tmuxcommandexception/
[api-tmuxdiagnostics]: https://libtmux.org/csharp/reference/libtmux-tmuxdiagnostics/
[api-tmuxdispatchstate-dispatched]: https://libtmux.org/csharp/reference/libtmux-tmuxdispatchstate-dispatched/
[api-tmuxdispatchstate-notdispatched]: https://libtmux.org/csharp/reference/libtmux-tmuxdispatchstate-notdispatched/
[api-tmuxdispatchstate-unknown]: https://libtmux.org/csharp/reference/libtmux-tmuxdispatchstate-unknown/
[api-tmuxhooks]: https://libtmux.org/csharp/reference/libtmux-tmuxhooks/
[api-tmuxobjectnotfoundexception]: https://libtmux.org/csharp/reference/libtmux-tmuxobjectnotfoundexception/
[api-tmuxoptions]: https://libtmux.org/csharp/reference/libtmux-tmuxoptions/
[api-tmuxwait-untilasync]: https://libtmux.org/csharp/reference/libtmux-tmuxwait-untilasync/
[api-unsafetmuxfilter]: https://libtmux.org/csharp/reference/libtmux-unsafetmuxfilter/
[api-unsupportedqueryexpressionexception]: https://libtmux.org/csharp/reference/libtmux-unsupportedqueryexpressionexception/
[api-window]: https://libtmux.org/csharp/reference/libtmux-window/
[api-window-activepane]: https://libtmux.org/csharp/reference/libtmux-window-activepane/
[api-window-getpanesasync]: https://libtmux.org/csharp/reference/libtmux-window-getpanesasync/
[api-window-linkasync]: https://libtmux.org/csharp/reference/libtmux-window-linkasync/
[api-window-moveasync]: https://libtmux.org/csharp/reference/libtmux-window-moveasync/
[api-window-renameasync]: https://libtmux.org/csharp/reference/libtmux-window-renameasync/
[api-window-unlinkasync]: https://libtmux.org/csharp/reference/libtmux-window-unlinkasync/
[api-workspace-cli]: https://libtmux.org/csharp/workspace/cli/
[api-ws-reference]: https://libtmux.org/csharp/workspace/reference/
[api-ws-workspace-workspacebuilder]: https://libtmux.org/csharp/workspace/reference/libtmux-workspace-workspacebuilder/
