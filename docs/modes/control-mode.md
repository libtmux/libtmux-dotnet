# Control mode: what tmux says unasked

A control session keeps one tmux client running for as long as you hold it.
That is what makes tmux willing to report things nobody asked for: panes
producing output, windows appearing, sessions changing.

<!-- snippet: WatchForWindowAdd -->
```csharp
await using IControlModeSession control =
    await server.EnterControlModeAsync(cancellationToken: ct);

await control.SendAsync(
    TmuxCommand.Create("new-window", "-d", "-n", "build"), ct);

await foreach (TmuxEvent observed in control.Events.WithCancellation(ct))
{
    if (observed is TmuxNotificationEvent { Name: "window-add" } added)
    {
        Console.WriteLine($"window-add {added.Arguments[0]}");
        break;
    }
}
```
<!-- endsnippet -->

Example output:

```
window-add @1
```

Pane output arrives as `TmuxOutputEvent`, already decoded — tmux escapes the
payload the same way it escapes an option value, and this undoes that:

```
%output %1 \033[1m\033[7m%\033[27m ...
```

becomes a `TmuxOutputEvent` whose `Data` holds the real control bytes.

## Wait for rendered text

`Pane.WaitForTextAsync` waits for text in a pane's rendered grid. Its shared
control client wakes the wait and is released when the call ends. The example
starts a server of its own and stops it on disposal. Its `printf` command
constructs the marker at execution time; the command's own echo cannot satisfy
the wait.

<!-- snippet: WaitForPaneText usings: LibTmux -->
```csharp
using LibTmux;

DirectoryInfo root = Directory.CreateTempSubdirectory();
try
{
    string? testTmux = Environment.GetEnvironmentVariable("LIBTMUX_TEST_TMUX");
    string? binary = !string.IsNullOrWhiteSpace(testTmux)
        ? testTmux
        : Environment.GetEnvironmentVariable("LIBTMUX_TMUX");
    await using OwnedServerScope owned = await Server.CreateOwnedAsync(
        new ServerConnectionOptions
        {
            SocketPath = Path.Combine(root.FullName, "tmux"),
            ConfigurationFile = "/dev/null",
            TmuxBinaryPath = string.IsNullOrWhiteSpace(binary) ? "tmux" : binary,
        });
    Session session = await owned.Value.CreateSessionAsync(
        new NewSessionRequest { Name = "text-wait", Command = "exec /bin/sh" });
    Window window = (await session.GetWindowsAsync()).Single();
    Pane pane = (await window.GetPanesAsync()).Single();

    Task<PaneWaitResult> waiting = pane.WaitForTextAsync(
        PaneWaitRequest.FromTextPatterns(["observer-ready"], simpleMatch: true)
            with
        { Timeout = TimeSpan.FromSeconds(5) });
    await pane.SendTextAsync("printf 'observer-%s\\n' ready");
    PaneWaitResult result = await waiting;
    if (result.Outcome is not (PaneWaitOutcome.Matched
        or PaneWaitOutcome.PresentAtEntry))
    {
        throw new InvalidOperationException($"Pane text wait ended: {result.Outcome}");
    }

    Console.WriteLine($"{result.Outcome}: {string.Join(' ', result.Tail)}");
}
finally
{
    root.Delete(recursive: true);
}
```
<!-- endsnippet -->

`PresentAtEntry` means the pattern was already on screen; `Matched` means it
appeared after the first read. A stop pattern yields `Stopped` and takes
priority over a wanted pattern on the same screen, including the first read.
No patterns yield `AnyOutput` on new text, and a dead pane yields `PaneExited`.
With no match, the wait reserves a final grid read and stays subscribed
until the effective timeout, so late output can still match. The result includes a bounded
`Tail` and reports `EventsDropped`, `LinesMissed`, `AnchorLost`, and
`PollingFallback` when observation loses information. Control loss is an error
unless the request sets `AllowPollingFallback = true`. Below tmux 3.7 the
library attaches no control client, so a wait polls without being asked.

A line the pane wrapped onto several rows is matched as one line, on the poll
and on the control path alike, so a pattern that crosses a wrap matches, spaces
a wrapped row held included; a real line break still ends a line. A line may
start with any number of spaces, a full pane width included, or hold rows of
only spaces. Each read takes two captures and pairs their lines by the
characters other than spaces. If the pane changed between them and they
disagree about one line, that line alone is matched row by row and every other
line is still joined. A server that stops during a wait ends it as
`PaneExited` with the output read so far, the same as a pane that died; a live
pane whose control stream is lost is the error above.

## Two things worth knowing

Entering control mode **attaches**. A control client that never attaches is
told about the hierarchy but not about pane output, so `%output` never arrives
and the stream looks mysteriously quiet.

The stream ends with `TmuxExitEvent` and then completes, so an `await foreach`
is released rather than hanging when the server goes away.

Notifications use a bounded, non-blocking buffer so a slow observer cannot
stall command replies or the control reader. `ControlModeEventBufferCapacity`
defaults to 512 events; `ControlModeEventBufferMaxBytes` defaults to 4 MiB of
decoded UTF-8 payload. Set either property on `ServerConnectionOptions` before
opening the control client. Payload counts output text, notification names and
arguments, and exit reasons. It is not a managed-heap measurement; the event
count and the separate protocol line limit bound object overhead.

The buffer discards oldest events until both ceilings hold. It rejects an
individually oversized event; an oversized final exit reason is omitted while
the terminal exit notification is retained. Discards are reported through
`TmuxEventsDroppedEvent`. The marker precedes the next delivered event, or
arrives alone when no event fits. It does not identify the panes or stream
positions lost. `Count` is the loss since the previous marker and
`TotalDropped` is the lifetime total.

Treat the marker as cache invalidation: re-read state derived from
notifications. `control.WatchAsync(pane)` forwards loss and rechecks whether
the pane still exists. Stopping that iterator leaves the borrowed control
client open. Command replies travel through a separate queue and are never
dropped by the event buffer.

<!-- snippet: NoticeDroppedEvents -->
```csharp
await using IControlModeSession control = await server.EnterControlModeAsync(cancellationToken: ct);

await control.SendAsync(TmuxCommand.Create("new-window", "-d", "-n", "build"), ct);

await foreach (TmuxEvent observed in control.Events.WithCancellation(ct))
{
    if (observed is TmuxEventsDroppedEvent dropped)
    {
        // Anything cached from this stream is now a guess, so the
        // marker is a signal to re-read rather than to log.
        Console.WriteLine($"missed {dropped.Count}, {dropped.TotalDropped} in total");
        continue;
    }

    if (observed is TmuxNotificationEvent { Name: "window-add" })
    {
        break;
    }
}
```
<!-- endsnippet -->

`SendAsync` is safe to call concurrently: tmux answers in the order it was
asked, and each caller gets its own answer.

`SendAsync` rejects direct foreground `run-shell`, its command-name prefixes,
and `run` with `NotSupportedException` before dispatch. tmux can write their
output outside the command's control block. A shell line such as `%exit`,
`%begin`, or `%window-add` can look like control protocol. Use
`Server.RunShellAsync` for foreground shell text where tmux returns it. A
nonzero shell exit raises `TmuxCommandException`; its `Result.ExitCode` gives
the shell's status. On tmux 3.3a and 3.4, `run-shell` writes text to pane view
mode, so the one-shot process can return an empty output list even when the shell
printed lines.

An explicit `run-shell -b` or `run -b` remains available for a direct background
shell command; it has no synchronous result. `run-shell -b -C` is rejected
because `-C` can run nested tmux commands. The check reads only the
`TmuxCommand` name and arguments. It cannot inspect `command-alias` definitions,
sourced configuration files, or nested tmux commands. Do not use those paths to
run foreground shell work through a control session.

Outstanding calls are bounded. If the session has reached its pending limit,
`SendAsync` throws `InvalidOperationException` before dispatching another
command. Cancellation stops that caller's wait, not the command; the session
discards that answer until tmux finishes the command, preserving later replies.

## Sending text and Enter

The typed control overload keeps a requested Enter as a separate command:

```csharp
await using IControlModeSession control = await server.EnterControlModeAsync(cancellationToken: ct);
IReadOnlyList<string> replies = await new SendKeysRequest { Text = "make", Literal = true }
    .ExecuteAsync(pane, control, ct);
```

The result concatenates reply lines in command order; it contains no separate
result envelope for each command. Other control callers can send between the
text and Enter requests. If text succeeds but Enter fails or its wait is
cancelled, `LibTmuxException.Dispatch` is `Unknown`: do not retry the whole
request. Enter can execute input in the pane's application.

## When this is not the right mode

For a single command it is more machinery than the job needs — use
[one-shot](one-shot.md). For many commands with nothing to observe, use
[chaining](chaining.md).

What each mode costs, measured for one command and for fifty, is in
[choosing a mode](matrix.md).
