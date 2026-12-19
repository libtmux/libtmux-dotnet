## Control module

Namespace: [LibTmux.FSharp](../reference/libtmux-fsharp.md)

Assembly: LibTmux.FSharp.dll

Opens control clients and reads their event streams.

Streams are cold: nothing is read until a consumer enumerates one, and the
 consumer supplies the cancellation token. Any <code>IAsyncEnumerable</code>
 library composes them, including FSharp.Control.TaskSeq.

### Functions and values

<a name="cleanupFailure"></a>

#### <code><span>Control.cleanupFailure&#32;<span>error</span></span></code>

Returns the cleanup failure attached to the exception a helper rethrew.

When work and cleanup both fail, the helpers rethrow the work&#39;s exception
 unchanged and attach the cleanup&#39;s; this reads it back. A single cleanup
 failure is kept by identity. When nested scopes both fail during cleanup,
 they are combined in inner-then-outer order into an <code>AggregateException</code>.
 The work&#39;s exception keeps its type so that a handler written for it, such as
 <code>:? TmuxPaneException</code> or a <code>when</code> filter, still matches;
 an <code>AggregateException</code> of both would slip past those handlers.

**Parameters:**

**error**: <code>exn</code>

Returns: <code><span>exn&#32;option</span></code>

[ArgumentNullException](https://learn.microsoft.com/dotnet/api/system.argumentnullexception)<span class="fsdocs-param-name">error</span> is null.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Control.fs#L161)

<a name="enter"></a>

#### <code><span>Control.enter&#32;<span>cancellationToken&#32;server</span></span></code>

Opens a control client attached to the most recently used session.

The caller owns and asynchronously disposes the returned client. On a
 server with several sessions, <code>enterSession</code> attaches to a chosen one.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**server**: <code>Server</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;IControlModeSession&gt;</span></code>

`TmuxVersionTooLowException` The server is older than tmux 3.7, which is the minimum safe release for explicit control mode.

`StaleServerGenerationException` The server daemon restarted after the handle was read.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Control.fs#L80)

<a name="enterSession"></a>

#### <code><span>Control.enterSession&#32;<span>cancellationToken&#32;session</span></span></code>

Opens a control client attached to a session.

The caller owns and asynchronously disposes the returned client.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**session**: <code>Session</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;IControlModeSession&gt;</span></code>

`IncompleteSnapshotException` The session was not read through a server.

`TmuxVersionTooLowException` The server is older than tmux 3.7, which is the minimum safe release for explicit control mode.

`StaleServerGenerationException` The server daemon restarted after the handle was read.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Control.fs#L83)

<a name="events"></a>

#### <code><span>Control.events&#32;<span>session</span></span></code>

Streams every event a control client reports.

A client has one event stream; reading it while another reader is reading raises <code>InvalidOperationException</code>.

**Parameters:**

**session**: <code>IControlModeSession</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.collections.generic.iasyncenumerable-1">IAsyncEnumerable</a>&lt;TmuxEvent&gt;</span></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Control.fs#L99)

<a name="foldWhile"></a>

#### <code><span>Control.foldWhile&#32;<span>cancellationToken&#32;folder&#32;initial&#32;source</span></span></code>

Folds items until the stream ends or the folder returns Stop.

The helper disposes its enumerator but leaves the control client open.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**folder**: <code><span>'State&#32;->&#32;'T&#32;->&#32;<span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;<span><a href="../reference/libtmux-fsharp-streamstep-1.md">StreamStep</a>&lt;'State&gt;</span>&gt;</span></span></code>

**initial**: <code>'State</code>

**source**: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.collections.generic.iasyncenumerable-1">IAsyncEnumerable</a>&lt;'T&gt;</span></code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;'State&gt;</span></code>

Type parameters: 'State, 'T

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Control.fs#L133)

<a name="iter"></a>

#### <code><span>Control.iter&#32;<span>cancellationToken&#32;handler&#32;source</span></span></code>

Awaits one handler at a time for each item until the stream ends.

The helper disposes its enumerator but leaves the control client open.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**handler**: <code><span>'T&#32;->&#32;<a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task">Task</a></span></code>

**source**: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.collections.generic.iasyncenumerable-1">IAsyncEnumerable</a>&lt;'T&gt;</span></code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;unit&gt;</span></code>

Type parameters: 'T

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Control.fs#L126)

<a name="tryParseNotification"></a>

#### <code><span>Control.tryParseNotification&#32;<span>notification</span></span></code>

Parses a recognized control-mode notification into its typed record, or <code>None</code>.

**Parameters:**

**notification**: <code>TmuxNotificationEvent</code>

Returns: <code><span>TmuxNotification&#32;option</span></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Control.fs#L101)

<a name="useSession"></a>

#### <code><span>Control.useSession&#32;<span>work&#32;session</span></span></code>

Runs work with an owned control client and disposes it after the returned task completes.

The work function receives the client and must forward its own cancellation token.

**Parameters:**

**work**: <code><span>IControlModeSession&#32;->&#32;<span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;'State&gt;</span></span></code>

**session**: <code>IControlModeSession</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;'State&gt;</span></code>

Type parameters: 'State

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Control.fs#L86)

<a name="watchPane"></a>

#### <code><span>Control.watchPane&#32;<span>pane&#32;session</span></span></code>

Streams one pane&#39;s output from a borrowed control client.

<p class='fsdocs-para'>
 The stream ends with <code>TmuxPaneGoneEvent</code> once the pane is confirmed
 gone, or with <code>TmuxExitEvent</code> when the client ends.
 <code>TmuxPanePausedEvent</code> and <code>TmuxPaneContinuedEvent</code> bracket output
 a slow reader missed. It reads the client&#39;s single event stream, so other
 events are consumed and dropped; follow several panes through one client
 with <code>watchPanes</code>. Match what it yields with <code>PaneWatch</code>.
 </p><p class='fsdocs-para'>
 tmux discards output it has not yet sent once a pane&#39;s program exits,
 so the last lines of a program that exits at once may never arrive.
 Read final output with <code>Pane.run</code>, or capture a pane kept with
 <code>remain-on-exit</code>.
 </p>

**Parameters:**

**pane**: <code>Pane</code>

**session**: <code>IControlModeSession</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.collections.generic.iasyncenumerable-1">IAsyncEnumerable</a>&lt;TmuxEvent&gt;</span></code>

[ArgumentException](https://learn.microsoft.com/dotnet/api/system.argumentexception) The pane is not in the session the client is attached to; tmux sends a control client output only from that session.

[InvalidOperationException](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) The pane&#39;s window left the client&#39;s session while it was watched, so tmux sends none of its output any more.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Control.fs#L109)

<a name="watchPanes"></a>

#### <code><span>Control.watchPanes&#32;<span>panes&#32;session</span></span></code>

Streams several panes&#39; output from one borrowed control client.

Each output event names its pane. Each pane confirmed gone is reported by
 a <code>TmuxPaneGoneEvent</code> after the output buffered before it went,
 unless the client ends first, and the stream ends once every pane is gone,
 or with <code>TmuxExitEvent</code> when the client ends. Events after that stay
 unread for the client&#39;s next reader. Match what it yields with
 <code>PaneWatch</code>.

**Parameters:**

**panes**: <code><span>Pane&#32;list</span></code>

**session**: <code>IControlModeSession</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.collections.generic.iasyncenumerable-1">IAsyncEnumerable</a>&lt;TmuxEvent&gt;</span></code>

[ArgumentException](https://learn.microsoft.com/dotnet/api/system.argumentexception) The list is empty, or a pane is not in the session the client is attached to.

[InvalidOperationException](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) A pane&#39;s window left the client&#39;s session while it was watched.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Control.fs#L112)

<a name="withSession"></a>

#### <code><span>Control.withSession&#32;<span>cancellationToken&#32;work&#32;server</span></span></code>

Opens a control client, runs work, and disposes the client after the returned task completes.

The cancellation token starts the client; the work function forwards its
 own token. Like <code>enter</code>, the client attaches to the most recently
 used session; for a chosen one, pass <code>enterSession</code>&#39;s client to
 <code>useSession</code>.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**work**: <code><span>IControlModeSession&#32;->&#32;<span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;'State&gt;</span></span></code>

**server**: <code>Server</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;'State&gt;</span></code>

Type parameters: 'State

`TmuxVersionTooLowException` The server is older than tmux 3.7, which is the minimum safe release for explicit control mode.

`StaleServerGenerationException` The server daemon restarted after the handle was read.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Control.fs#L89)
