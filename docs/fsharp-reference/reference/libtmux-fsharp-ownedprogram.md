## OwnedProgram module

Namespace: [LibTmux.FSharp](../reference/libtmux-fsharp.md)

Assembly: LibTmux.FSharp.dll

Runs programs in panes the library creates and owns.

<p class='fsdocs-para'>
 A program is described by the core <code>ProgramOptions</code>, such as
 <code>ProgramOptions(&quot;printf&quot;, [ &quot;%s\n&quot;; &quot;two words&quot; ])</code>: the executable and
 its arguments reach the program as written, with no shell in between. It
 runs in a session of its own, and its owner removes the program&#39;s pane and
 nothing else.
 </p><p class='fsdocs-para'><code>run</code> and <code>withProgram</code> remove that pane before they return,
 whether the work finished, failed or was cancelled. <code>spawn</code> hands the
 owner to the caller, who disposes it, as with <code>use</code> in a task. The
 rest of an owner is on the core <code>LibTmux.OwnedProgram</code>: its <code>Pane</code>
 for input, <code>CaptureAsync</code> and <code>TerminateAsync</code>.
 </p><p class='fsdocs-para'>versionadded: 0.6.0</p>

### Functions and values

<a name="run"></a>

#### <code><span>OwnedProgram.run&#32;<span>cancellationToken&#32;timeout&#32;options&#32;server</span></span></code>

Runs a program to its exit and removes it; match <code>ProgramRun</code> on the result.

A program still running when the time runs out is sent <code>SIGTERM</code> and its pane is removed.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**timeout**: <code><a href="https://learn.microsoft.com/dotnet/api/system.timespan">TimeSpan</a></code>

**options**: <code>ProgramOptions</code>

**server**: <code>Server</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;ProgramResult&gt;</span></code>

`TmuxWaitTimeoutException` The program was still running when the time ran out.

`TmuxVersionTooLowException` The server is older than tmux 3.6.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L415)

<a name="spawn"></a>

#### <code><span>OwnedProgram.spawn&#32;<span>cancellationToken&#32;options&#32;server</span></span></code>

Starts a program and gives the caller its owner.

The core&#39;s <code>Server.RunProgramAsync</code>. Dispose the owner to remove the program and its pane.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**options**: <code>ProgramOptions</code>

**server**: <code>Server</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;OwnedProgram&gt;</span></code>

`TmuxVersionTooLowException` The server is older than tmux 3.6.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L401)

<a name="wait"></a>

#### <code><span>OwnedProgram.wait&#32;<span>cancellationToken&#32;timeout&#32;program</span></span></code>

Waits for a program to exit and reports how it ended; match <code>ProgramRun</code> on the result.

The core&#39;s <code>OwnedProgram.WaitAsync</code>. The wait only observes: running out of time or being
 cancelled leaves the program running and its owner usable.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**timeout**: <code><a href="https://learn.microsoft.com/dotnet/api/system.timespan">TimeSpan</a></code>

**program**: <code>OwnedProgram</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;ProgramResult&gt;</span></code>

`TmuxWaitTimeoutException` The program was still running when the time ran out.

`TmuxObjectNotFoundException`tmux no longer has the program&#39;s pane.

`TmuxPaneException` The pane was respawned and runs a process the owner did not start.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L404)

<a name="withProgram"></a>

#### <code><span>OwnedProgram.withProgram&#32;<span>cancellationToken&#32;options&#32;work&#32;server</span></span></code>

Runs work against a program and removes the program before returning.

The core&#39;s <code>Server.WithProgramAsync</code>. The work receives the same cancellation token. Its
 failure is the one raised; a failure to remove the pane afterwards is kept in that
 exception&#39;s <code>Data</code> under <code>LibTmux.CleanupFailure</code>.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**options**: <code>ProgramOptions</code>

**work**: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a>&#32;->&#32;OwnedProgram&#32;->&#32;<span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;'T&gt;</span></span></code>

**server**: <code>Server</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;'T&gt;</span></code>

Type parameters: 'T

`TmuxVersionTooLowException` The server is older than tmux 3.6.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L407)
