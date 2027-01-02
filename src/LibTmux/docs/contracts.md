# LibTmux contracts

The rules behind the
[`LibTmux` README](https://github.com/libtmux/libtmux-dotnet/tree/master/src/LibTmux#readme),
in full. The README keeps what a caller acts on; this page keeps the exact
behavior, so a reader who needs the edge cases can find them without reading
them on the first screen.

## Which server a connect reaches

Options always win. A call that named a socket is never redirected by a
variable, which is what makes the variables safe to export for a whole process
— a test harness, a sandbox, a container — without auditing the call sites in
between. This library's own examples use exactly that: each one exports a
socket name of its own, so the connect above stays one line and still cannot
reach the server you are sitting in.

A pane's own server is a different question, and a different call:
[`Server.FromEnvironment()`][api-server-fromenvironment] reads the socket path
out of the `TMUX` variable tmux exports into every pane. `ConnectAsync` never
consults it.

Every call that reaches tmux is asynchronous and takes a `CancellationToken`.
There are no synchronous twins to choose between.

## Reading what is there

Live listings throw when the read fails, including when the daemon has stopped
or the socket is inaccessible. An empty list means the read succeeded and
matched nothing. Catch the relevant exception when absence is acceptable;
[`IsAliveAsync`][api-server-isaliveasync] is the explicit convenience that
returns `false` on library failures. Raw
[`ExecuteCommandAsync`][api-server-executecommandasync] keeps completed nonzero
exit codes in its [`TmuxCommandResult`][api-tmuxcommandresult].

### Inspecting without starting a server

`Server.Open(options).InspectAsync(ct)` reads an endpoint without running
`InitializeAsync` or starting a daemon. It returns null only for verified daemon
absence; permission and transport failures remain errors. The returned handle
exposes the observed [`DaemonVersion`][api-server-daemonversion] separately from
the client executable's `Version`. Its relationships remain uncaptured until an
explicit listing or snapshot. Inspecting a materialized handle rejects a
replacement daemon instead of adopting it.

Set
[`NewSessionRequest.ExpectedGeneration`][api-newsessionrequest-expectedgeneration]
to the inspected handle's [`Generation`][api-server-generation] when creation
must use that daemon. Direct creation and `ToCommand()` both refuse a
replacement; direct creation also verifies the generation during readback. A
missing daemon stays stopped, without loading its configuration. A failure after
creation reports that state may already have changed. The default remains
endpoint-scoped creation. `ExpectedGeneration` cannot be combined with
`ReplaceExisting`.

### Moving and linking windows

[`Window.MoveAsync`][api-window-moveasync], `LinkAsync` and `UnlinkAsync` verify
that the captured session/index still names the expected window immediately
before mutation in tmux's command queue. Reassigning that index cannot redirect
the operation to another window. Typed move and link commands retain this check
in chains and control mode; extracting raw argv with `ToArguments` does not
retain guards.

`Window.MoveAsync` returns the moved placement, including detached moves and
repeated links to the same window. A renumber request returns the original
placement at its new index while preserving link order. Renumbering another
session leaves the source placement unchanged. Move readback checks the
destination's index and window-ID map. If topology changes prevent a consistent
result after the mutation, the operation throws with unknown dispatch state; do
not retry it. These observations are separate tmux calls, so a concurrent change
can fall between them.

### Snapshots

Every depth performs a guarded read, including
[`SnapshotDepth.Server`][api-snapshotdepth-server] on an already connected
handle. [`SnapshotMetadata`][api-snapshotmetadata] records depth, daemon
generation, UTC start/end readings and monotonic elapsed time. A clock
adjustment can move the UTC end before the start; use `Elapsed` for duration.
Ordinary connected handles have no snapshot metadata.

Capture reads the hierarchy over an interval. Contradictory parent placements or
child counts throw
[`InconsistentSnapshotException`][api-inconsistentsnapshotexception] without
returning a partial graph or retrying. Equal-count changes can escape detection;
this is not an atomic snapshot. Unacquired relations remain unavailable, while
captured relations and metadata can be read without tmux I/O.

Captured children retain the same root through [`Server`][api-server]. Parent
and active-child properties return the captured instances when their depth was
acquired. A pane reached through a repeated window link returns that exact
window placement; filtering panes does not prune its parent's siblings or linked
sessions. Active children follow the IDs recorded in the corresponding parent
row, so selection changes during acquisition need not agree across separate
reads. An active ID missing from the acquired placement fails the capture
explicitly.

Recapturing creates a separate graph. `RefreshAsync` replaces just one entity's
fields; its child relations and materialized parents are not attached to an
older graph, even when its `Server` is an earlier captured root.

### Lookups and captured relations

[`GetSessionAsync`][api-server-getsessionasync], `GetWindowAsync`, and
`GetPaneAsync` return materialized objects. Their names, dimensions, indexes and
other scalar properties are local reads. `Get…Async` throws
[`TmuxObjectNotFoundException`][api-tmuxobjectnotfoundexception] for an absent
entity; `Find…Async` returns `null` only after a successful lookup finds no
match. Both preserve command, transport, cancellation and stale-generation
failures. Session and window lookups stay within their owner.

[`Session.ActiveWindow`][api-session-activewindow],
[`Session.ActivePane`][api-session-activepane] and
[`Window.ActivePane`][api-window-activepane] expose `CapturedValue<T>`, which
holds at most one child. Read `Value`, or `TryGetValue` when absence is
expected; `OrNull` answers null instead of throwing. A session reached through
an inactive window has that window's row, so its own active window may be
uncaptured, and reading `Value` then throws
[`IncompleteSnapshotException`][api-incompletesnapshotexception] rather than
reporting that there is none. `RefreshAsync` captures the entity's current
active child. `CaptureSnapshotAsync(SnapshotDepth.Panes)` also preserves the
captured parent and child graph. Reading any of these properties performs no
I/O.

### Migrating from identity-only lookups

- Remove a `RefreshAsync` used only to make a lookup's scalar properties
  readable. Keep it when current state is needed later.
- Replace a nullable [`Session.GetWindowAsync`][api-session-getwindowasync] or
  [`Window.GetPaneAsync`][api-window-getpaneasync] call with
  [`FindWindowAsync`][api-session-findwindowasync] or
  [`FindPaneAsync`][api-window-findpaneasync]. Required `Get…Async` calls throw
  on absence.
- Replace `session.ActiveWindow.Name` with
  `session.ActiveWindow.Value.Name` when the capture is known. Use
  `IsCaptured` when walking a partial hierarchy.
- Replace `RaiseIfDeadAsync` with `ThrowIfDeadAsync`. The failure behavior is
  unchanged; the old name is removed with no deprecation period, as in any release
  while the API is unsettled.
- Catch listing failures where earlier releases returned an empty inventory.
  A stopped daemon is an error; an empty successful read remains an empty list.

## Running a command

`Output` is the pane's rendered text. It does not keep the command's stdout and
stderr byte for byte. Check `LinesMissed`, `AnchorLost`, and the omitted-output
counts before treating it as complete. For interactive programs,
[`SendTextAsync`][api-pane-sendtextasync] types input without assuming a shell
command ended.

If a completed run's private files cannot be deleted, `RunAsync` throws
[`LibTmuxException`][api-libtmuxexception]. Its
`Data["LibTmux.CompletedRunResult"]` retains the bounded
[`PaneRunResult`][api-panerunresult], and
`Data["LibTmux.RunDirectoryCleanupDirectory"]` names the owned directory to
inspect and remove. The command has already completed; do not run it again. A
cleanup failure during an earlier refusal stays on the original exception in
`Data["LibTmux.RunDirectoryCleanupFailure"]`. Failed temporary-buffer deletion
similarly preserves the original error and names the owned buffer in
`Data["LibTmux.PasteBufferCleanupBuffer"]`.

`SendTextAsync` types leading dashes, semicolons and newlines as input. NUL
is rejected before dispatch. Setting `enter: false` omits the extra Enter
key; it does not remove newlines already present in the text.

## Running a program

[`Server.RunProgramAsync`][api-server-runprogramasync] gives the program a
session of its own, and disposing the owner removes the program's pane alone.
It requires tmux 3.6 or newer, Linux (macOS and BSD are untested; Windows is
excluded with `[UnsupportedOSPlatform("windows")]` and has no ConPTY support),
`/bin/sh`, and `/usr/bin/env` when no arguments are given or a tmux-set
variable such as `PATH` or `SHELL` is overridden.

| Setting / bound | Default / limit | Notes |
| --- | --- | --- |
| `ProgramOptions.Width` / `Height` | 80 x 24 (1 to 10000) | Initial pane size in cells |
| `ProgramOptions.MaxOutputLines` | 1000 (1 to 1000) | Newest rendered lines kept |
| `ProgramOptions.MaxOutputBytes` | 65536 (1 to 1048576) | UTF-8 bytes including 1-byte line separators |
| Command payload | ~16 KiB | Executable, arguments and environment travel in one tmux command ([`MAX_IMSGSIZE`](https://github.com/tmux/tmux/blob/3.8/compat/imsg.h#L30) is 16384 bytes) |
| Poll interval | 50 ms | One tmux client process per poll |
| Close grace after known exit | 500 ms | Bounded by remaining wait timeout; stops early when remaining time shrinks below the last read |
| Pipe drain grace (`pane_pipe = 1`, `pane_dead = 0`) | 30 s | Stops early when remaining time shrinks below the last read |
| Cleanup / unanswered wait grace | 5 s | Added on wait timeout; two 5 s attempts on disposal |

| Exception | When thrown |
| --- | --- |
| `TmuxVersionTooLowException` | Server is older than tmux 3.6 (`CapabilityId` is `program-owned`) |
| `TmuxWaitTimeoutException` | Program still ran at timeout, or tmux did not answer 5 s after timeout |
| `TmuxObjectNotFoundException` | The program's pane is gone |
| `TmuxPaneException` | The pane was respawned or replaced after confirmation |
| `TmuxCommandException` | Start receipt was unconfirmed (no foreign pane ID is named), or tmux failed / stopped |
| `StaleServerGenerationException` | Another tmux server took the socket |
| `ObjectDisposedException` | A call ran after `DisposeAsync` |
| `ArgumentOutOfRangeException` | Option value or wait timeout is out of range |

The session ends with its last pane, and a server with no other session then
exits unless its `exit-empty` option is off. A window or pane that somebody
else, or a hook, opened in the session or moved there stays, and keeps the
session. The program's pane is removed wherever it was moved to; a session
that shows nothing but the program's window, through `link-window` or
`new-session -t`, ends with it. A failed start and a cancelled run remove the
same. What they cannot remove is a session that tmux created without naming
it: when a busy server
[cuts its reply short](https://github.com/tmux/tmux/blob/3.8/format.c#L139-L140),
or takes longer than five seconds to answer a start that was cancelled. The
same is true when a user's hook prints the library's own line for a second
pane. Such a session runs `sleep 2147483647` in place of the program.

Before anything reads, changes, names or removes the pane tmux returned, the
library confirms in `if-shell -F` that `#{pane_start_command}` holds this
start's random mark. If a refused start's `command-error` hook prints another
pane's receipt (even with exit status 0), that pane is untouched and
`RunProgramAsync` throws `TmuxCommandException` without naming it. Once
confirmed, the program replaces that `sleep`, and only that: in the same
request, tmux first compares the pane's whole command. A pane replaced after
confirmation is left as it is, and the start fails with `TmuxPaneException`.

A program that cannot be executed is reported as an exit, not as a
failed start: exit status 1 with no output when it was given arguments, and
exit status 127 or 126 with a message from `env` when `/usr/bin/env` starts
it. That is the case for a program without arguments, since tmux hands a
single word to a shell. It is also the case when `ProgramOptions.Environment`
has a variable that tmux sets for every pane, such as `PATH` or `SHELL`, since
tmux
[puts its own over it](https://github.com/tmux/tmux/blob/3.8/spawn.c#L407-L434).
Nothing else writes to the program's terminal before it. A name without a
slash is looked up on the `PATH` in `ProgramOptions.Environment`, or else on
that of the process that calls the library. On the process transport,
environment values travel in the tmux client's argv (`-e NAME=VALUE`, or
through `/usr/bin/env` for tmux-set variables).

`RunProgramAsync` and `WithProgramAsync` check the server's version on each
start, so a handle that outlived its server does not let an older one
through.

A hook the user set on a command that the library sends here, such as
`after-new-session`, `after-set-option` or `after-display-message`, can print,
fail, or add a window or pane without changing how the program is reported.
The exception is `after-capture-pane`: what it prints, or tmux's message that
it failed, ends up at the end of the program's output.

Through 3.7c tmux stops, with every session, when a hook's `run-shell` prints
after the tmux process that set the hook off was ended. So when a call of
`OwnedProgram` is cancelled or runs out of time, its tmux process is left to
finish, and so is the one that creates the session. A hook can still stop the
server when the caller is killed together with its tmux processes, or when a
start is cancelled while it reads the server's version.

### Output encoding and byte bounds

`ProgramResult.Output` and `CaptureAsync` read `capture-pane -p -J`:

- Wrapped lines are joined, ANSI CSI and OSC escape sequences are stripped, and
  blank lines below the last output are removed.
- Wide characters (CJK, emoji) and combining marks are preserved as UTF-8 text.
- Invalid or incomplete UTF-8 byte sequences written to the terminal are
  replaced with U+FFFD by tmux
  ([`input_stop_utf8`](https://github.com/tmux/tmux/blob/3.8/input.c#L783-L793),
  [`input_top_bit_set`](https://github.com/tmux/tmux/blob/3.8/input.c#L2868-L2879)).
- Strings in `ProgramOptions` (`Executable`, `Arguments`, `Environment`) are
  encoded as UTF-8; unpaired UTF-16 surrogates become U+FFFD and do not arrive
  verbatim.
- `MaxOutputLines` keeps the newest lines first. `MaxOutputBytes` then walks
  backwards, counting each newline separator between retained lines as 1 byte.
  When the oldest kept line exceeds the remaining byte budget, its **tail** is
  kept on a UTF-8 scalar boundary (never splitting a valid UTF-16 surrogate
  pair, but able to split a multi-scalar grapheme cluster such as a base letter
  and combining mark).

`OutputTruncated` is false only while nothing says that lines are missing. It
is true when:

- an output limit left lines out;
- tmux dropped the oldest rows, because the history reached its
  `history-limit`, or the history was cleared;
- the history cannot show that, with a `history-limit` of 0 or
  `scroll-on-clear` off;
- the program ended on the alternate screen, which then stands in the place
  of the last lines before it;
- a child the program left behind still had its terminal open when the output
  was read;
- a wait or a capture found the pane lower than before, since tmux then
  [deletes the rows below the cursor](https://github.com/tmux/tmux/blob/3.8/screen.c#L433-L444).
  A pane that got lower and higher again between two looks is not noticed.

The omitted counts are lower bounds: they count only lines that were read.

tmux before 3.8 does not count the rows it drops, so the library puts one
blank row at the start of the pane's history before the program starts. While
that row is the oldest, tmux has dropped none. It is not in `Output`, but a
capture of the whole history through `OwnedProgram.Pane` begins with it.

The end of what a program writes can be missing from `Output` when the program
exits right after writing, on every tmux release measured (3.8 included) and
more often before 3.7. `OutputTruncated` does not cover that. Output that was
on the screen before the exit is kept, and the exit status and signal are
exact. A caller that needs the last lines has the program stay until they are
on the screen, as the README example does by reading a line.

`WaitAsync` throws `TmuxWaitTimeoutException` when the program is still running
after the timeout, or when tmux has not answered five seconds after it. When
the exit was read and then tmux does not answer, or the pane or the server is
gone before the output was read, the exception's `Data["LibTmux.ProgramResult"]`
holds a `ProgramResult` with the exit and no output.

A program has exited once tmux has its status. tmux can keep the pane open
after that for as long as a child the program left behind has the terminal
and there is output to read. `WaitAsync` gives the terminal up to half a
second of its timeout to close, and then reports the exit with the output the
pane has. A child that goes on writing can make that a second longer.

tmux also keeps the pane open
[until a pipe on it has taken all of the output](https://github.com/tmux/tmux/blob/3.8/window.c#L499-L500).
A user's `pipe-pane` with a slow command can need seconds for that, so
`WaitAsync` gives it up to 30 seconds of its timeout. Removing the pane earlier,
by disposing without a wait, cuts what the pipe has not taken yet.

tmux
[closes a pane's terminal](https://github.com/tmux/tmux/blob/3.6/server-fn.c#L320-L329)
once it
[collects the program](https://github.com/tmux/tmux/blob/3.6/server.c#L486-L507).
Through 3.6b it
[waits for unread output](https://github.com/tmux/tmux/blob/3.6b/window.c#L370-L384)
only on a pane with a pipe open, and
[3.7 waits on every pane](https://github.com/tmux/tmux/blob/3.7/window.c#L372-L384)
([`CHANGES`](https://github.com/tmux/tmux/blob/3.7/CHANGES?plain=1#L50)). The
library opens a pipe on the program's pane that discards what it is given.
That makes the loss rarer before 3.7; neither it nor 3.7 ends the loss.

`TerminateAsync` sends `SIGTERM` to the process tmux started and to no other.
Disposal sends the same signal to a program that is still running and then
removes the pane, which closes the program's terminal and hangs up what
still has it open. A program that closed its terminal and kept running is
signalled like any other. Neither signal is forced: a program that ignores
both outlives its owner, and so does a process it started that ignores the
hangup or has left the terminal. From 3.7 a tmux that needs more than
[a tenth of a second](https://github.com/tmux/tmux/blob/3.8/format.c#L139-L140)
to compare the process sends nothing and does not say so; a caller that waits
for the exit afterwards notices, and can ask again.

The owner acts only on the process it started. It reads that process's ID in
the invocation that starts the program and compares it on every read and
inside the request that signals it. Once another client respawns the pane,
`WaitAsync`, `CaptureAsync`, `TerminateAsync` and disposal throw
`TmuxPaneException`, and the new process and its pane are left alone.

From tmux 3.8 a pane
[reports no process ID](https://github.com/tmux/tmux/blob/3.8/format.c#L2580-L2585)
once its terminal is closed. The library also compares the pane's command and
the name of its terminal with those recorded at the start. Before it sends a
signal, it checks that the process is still a child of the tmux server, since
the ID of a process that has ended can pass to another one.

A respawn that names the same command, or none, can keep both, and on tmux 3.8
itself `respawn-pane -E` always does; from 3.8a that
[clears the terminal's name](https://github.com/tmux/tmux/blob/3.8a/spawn.c#L460-L462).
From tmux 3.8 the library therefore also sets the
[`pane-created`](https://github.com/tmux/tmux/blob/3.8/options-table.c#L2006-L2007)
hook on the program's pane, where it takes the place of a `pane-created` hook
set for every pane, and tmux records the respawn in the pane option
`@lt_respawned`. That record comes late while another hook holds up tmux's
queue, as one with a slow foreground `run-shell` does. Until then such a
respawn is not seen: the end of the same command run again can be reported as
the program's, and on 3.8 an emptied pane can be read and removed as the
program's. A respawn from a hook on an event, such as the user's `pane-died`,
leaves no record at all, since tmux
[runs no hook for what a hook does](https://github.com/tmux/tmux/blob/3.8/hooks.c#L208-L209).
It is seen only while the new process runs, or by another command or terminal.
Once an owner has found its pane respawned, it does not take it back.

The session has the user option `@lt_owned_program`, set to the process ID of
the caller that created it, until the program's pane is removed. A session
whose owner ended without disposing it is listed by
`tmux list-sessions -f '#{@lt_owned_program}' -F '#{session_id} #{@lt_owned_program}'`.

When the server has stopped, `WaitAsync`, `CaptureAsync` and `TerminateAsync`
throw `TmuxCommandException` with tmux's message, and disposal completes. A
call the server was answering as it stopped can throw
`TmuxObjectNotFoundException` instead. The program run is tested on Linux.

Once the program's pane is gone, `WaitAsync`, `CaptureAsync` and
`TerminateAsync` throw `TmuxObjectNotFoundException`. tmux accepts a target
that is gone for
[`display-message`](https://github.com/tmux/tmux/blob/3.6/cmd-display-message.c#L46)
and
[`run-shell`](https://github.com/tmux/tmux/blob/3.6/cmd-run-shell.c#L51):
the first answers with empty fields, and the second
[reads the active pane of an attached client](https://github.com/tmux/tmux/blob/3.6/format.c#L5791-L5796).
The library compares `#{pane_id}` in both, so it reads no status from another
pane and sends it no signal.

Only the first `DisposeAsync` removes the pane and reports a failure to do so;
a later call waits for it. Besides `TmuxPaneException` and other
`LibTmuxException`s it can throw `StaleServerGenerationException` when another
tmux server has taken the socket, and `OperationCanceledException` when tmux
does not answer within five seconds, nor within five more when it is asked
again. A hook that holds up the answer is no failure once the pane is gone.

If removing the pane fails after the start or the work already failed, the
first failure is the one thrown, and its `Data["LibTmux.CleanupFailure"]`
holds the second. If it fails after the work returned, the exception's
`Data["LibTmux.WorkResult"]` holds what the work returned.

## Filtering

`Auto` evaluates an exact leading predicate in tmux and the remainder locally.
`Never` evaluates everything locally; `Require` rejects a plan needing local
predicate evaluation. Inspect `PushedPredicate`, `ResidualPredicate`,
`RequiredFields` and `RequiredSnapshotDepth` without I/O. Execution checks the
actual daemon version and generation before acquisition, and never initializes
or starts an absent daemon.

Source evaluation currently supports canonical ID equality,
[`Session.Attached`][api-session-attached] and
[`Window.Active`][api-window-active] on stable tmux 3.3a through 3.8. Text,
numbers and graph predicates use the local interpreter. Ordered conjunctions
preserve earlier local errors; partial disjunctions and negations stay local.

The source predicate travels in a private projection marker. It moves predicate
work into tmux, **without reducing rows or payload**. `result.Snapshot` retains
the complete graph at the required depth, even when the result is empty.
Repeated window placements remain separate, and acquisition is several tmux
calls, so a concurrent change can fall between them. Plans execute native
sessions, windows or panes; clients and projection DTOs remain local filtering
inputs.

Descriptors distinguish scalar paths such as `Panes.Count` from relation paths
such as `Panes` and `ActiveWindow.Value`. They report related targets,
cardinality, scalar nullability and minimum capture depth. Nested predicates use
[`QueryDocument.RequiredSnapshotDepth`][api-query-querydocument-requiredsnapshotdepth]
for the complete requirement. An uncaptured relation remains an error; it is not
empty or null. Clients have no hierarchy snapshot depth, and the schema-only
`client_id` has no entity binding.

A field outside the catalog throws
[`UnsupportedQueryExpressionException`][api-unsupportedqueryexpressionexception]
rather than falling back. Typed queries evaluate locally over captured objects
and are never assembled into tmux's executable format language.
[`UnsafeTmuxFilter`][api-unsafetmuxfilter] is the separate opt-in for native
tmux `-f` behavior.

## Failures and retries

`NotDispatched` is claimed only where the library can see that no tmux process
ran — a missing binary, or a command rejected before launch. A client that
started and then died is `Unknown`, because tmux may have acted before the pipe
broke, and `Unknown` is the default for exactly that reason. A
`TmuxCommandException` is always `Dispatched`: it exists because tmux answered.

## Tracing and metrics

The span is named for the subcommand and tagged `tmux.subcommand`,
`tmux.socket` and `tmux.exit_code`; a failure carries `error.type` and an error
status. `TmuxDiagnostics.CommandDurationInstrumentName` records elapsed seconds
under the same tags. Both cost nothing when nothing is listening.

## Wrapping every command

Call `next` once to pass through, again to retry, or not at all to answer in
tmux's place. It sees every client the connection starts for a command,
including the version probe, but not a control-mode client, which is one
long-lived process. A command against a pane or window arrives inside its
generation guard, so a stand-in has to answer that check too. Unset, nothing
wraps anything and dispatch is what it was; set, it is one delegate call around
each invocation.

## Sharing handles across threads

`Server`, [`Window`][api-window], [`Pane`][api-pane], [`Client`][api-client],
[`TmuxOptions`][api-tmuxoptions], [`TmuxHooks`][api-tmuxhooks],
[`TmuxEnvironment`][api-tmuxenvironment], [`TmuxChain`][api-tmuxchain] and
`CapturedRelation<T>` are immutable once constructed and safe to share freely,
including as a DI singleton. No public method mutates the handle it was called
on: `RefreshAsync`, [`RenameAsync`][api-window-renameasync], `ConnectAsync` and
`CaptureSnapshotAsync` each answer a new handle, and a stale handle stays a
correct record of what was read.

[`Session`][api-session] is safe to share on the same terms.
[`IControlModeSession.SendAsync`][api-icontrolmodesession-sendasync] is safe to
call concurrently — tmux answers in the order it received, and each caller gets
its own reply — while `Events` is a single-consumer stream and `DisposeAsync` is
idempotent from any thread.

Two limits are worth knowing before registering a singleton. A handle from
`ConnectAsync` pins the server generation it discovered, so after tmux restarts
its derived entities throw
[`StaleServerGenerationException`][api-staleservergenerationexception] rather
than silently addressing the new server; [`Server.Open`][api-server-open] defers
discovery to each call instead. And nothing serializes tmux itself: concurrent
callers reach one tmux server, which applies commands in the order it receives
them.

[api-client]: https://libtmux.org/csharp/reference/libtmux-client/
[api-icontrolmodesession-sendasync]: https://libtmux.org/csharp/reference/libtmux-icontrolmodesession-sendasync/
[api-incompletesnapshotexception]: https://libtmux.org/csharp/reference/libtmux-incompletesnapshotexception/
[api-inconsistentsnapshotexception]: https://libtmux.org/csharp/reference/libtmux-inconsistentsnapshotexception/
[api-libtmuxexception]: https://libtmux.org/csharp/reference/libtmux-libtmuxexception/
[api-newsessionrequest-expectedgeneration]: https://libtmux.org/csharp/reference/libtmux-newsessionrequest-expectedgeneration/
[api-pane]: https://libtmux.org/csharp/reference/libtmux-pane/
[api-pane-sendtextasync]: https://libtmux.org/csharp/reference/libtmux-pane-sendtextasync/
[api-panerunresult]: https://libtmux.org/csharp/reference/libtmux-panerunresult/
[api-query-querydocument-requiredsnapshotdepth]: https://libtmux.org/csharp/reference/libtmux-query-querydocument-requiredsnapshotdepth/
[api-server]: https://libtmux.org/csharp/reference/libtmux-server/
[api-server-daemonversion]: https://libtmux.org/csharp/reference/libtmux-server-daemonversion/
[api-server-executecommandasync]: https://libtmux.org/csharp/reference/libtmux-server-executecommandasync/
[api-server-fromenvironment]: https://libtmux.org/csharp/reference/libtmux-server-fromenvironment/
[api-server-generation]: https://libtmux.org/csharp/reference/libtmux-server-generation/
[api-server-getsessionasync]: https://libtmux.org/csharp/reference/libtmux-server-getsessionasync/
[api-server-isaliveasync]: https://libtmux.org/csharp/reference/libtmux-server-isaliveasync/
[api-server-open]: https://libtmux.org/csharp/reference/libtmux-server-open/
[api-server-runprogramasync]: https://libtmux.org/csharp/reference/libtmux-server-runprogramasync/
[api-session]: https://libtmux.org/csharp/reference/libtmux-session/
[api-session-activepane]: https://libtmux.org/csharp/reference/libtmux-session-activepane/
[api-session-activewindow]: https://libtmux.org/csharp/reference/libtmux-session-activewindow/
[api-session-attached]: https://libtmux.org/csharp/reference/libtmux-session-attached/
[api-session-findwindowasync]: https://libtmux.org/csharp/reference/libtmux-session-findwindowasync/
[api-session-getwindowasync]: https://libtmux.org/csharp/reference/libtmux-session-getwindowasync/
[api-snapshotdepth-server]: https://libtmux.org/csharp/reference/libtmux-snapshotdepth-server/
[api-snapshotmetadata]: https://libtmux.org/csharp/reference/libtmux-snapshotmetadata/
[api-staleservergenerationexception]: https://libtmux.org/csharp/reference/libtmux-staleservergenerationexception/
[api-tmuxchain]: https://libtmux.org/csharp/reference/libtmux-tmuxchain/
[api-tmuxcommandresult]: https://libtmux.org/csharp/reference/libtmux-tmuxcommandresult/
[api-tmuxenvironment]: https://libtmux.org/csharp/reference/libtmux-tmuxenvironment/
[api-tmuxhooks]: https://libtmux.org/csharp/reference/libtmux-tmuxhooks/
[api-tmuxobjectnotfoundexception]: https://libtmux.org/csharp/reference/libtmux-tmuxobjectnotfoundexception/
[api-tmuxoptions]: https://libtmux.org/csharp/reference/libtmux-tmuxoptions/
[api-unsafetmuxfilter]: https://libtmux.org/csharp/reference/libtmux-unsafetmuxfilter/
[api-unsupportedqueryexpressionexception]: https://libtmux.org/csharp/reference/libtmux-unsupportedqueryexpressionexception/
[api-window]: https://libtmux.org/csharp/reference/libtmux-window/
[api-window-activepane]: https://libtmux.org/csharp/reference/libtmux-window-activepane/
[api-window-findpaneasync]: https://libtmux.org/csharp/reference/libtmux-window-findpaneasync/
[api-window-getpaneasync]: https://libtmux.org/csharp/reference/libtmux-window-getpaneasync/
[api-window-active]: https://libtmux.org/csharp/reference/libtmux-window-active/
[api-window-moveasync]: https://libtmux.org/csharp/reference/libtmux-window-moveasync/
[api-window-renameasync]: https://libtmux.org/csharp/reference/libtmux-window-renameasync/
