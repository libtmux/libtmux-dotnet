## Program module

Namespace: [LibTmux.FSharp](../reference/libtmux-fsharp.md)

Assembly: LibTmux.FSharp.dll

Runs terminal applications on an already running tmux 3.7 or newer.

### Functions and values

<a name="run"></a>

#### <code><span>Program.run&#32;<span>cancellationToken&#32;timeout&#32;spec&#32;server</span></span></code>

Waits for the program's exit and then removes its private session.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**timeout**: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.timespan">TimeSpan</a>&#32;option</span></code>

**spec**: <code><a href="../reference/libtmux-fsharp-programspec.md">ProgramSpec</a></code>

**server**: <code>Server</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;<a href="../reference/libtmux-fsharp-programoutcome.md">ProgramOutcome</a>&gt;</span></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L426)

<a name="spawn"></a>

#### <code><span>Program.spawn&#32;<span>cancellationToken&#32;spec&#32;server</span></span></code>

Starts a program in a private session and gives the caller ownership.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**spec**: <code><a href="../reference/libtmux-fsharp-programspec.md">ProgramSpec</a></code>

**server**: <code>Server</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;Program&gt;</span></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L403)

<a name="wait"></a>

#### <code><span>Program.wait&#32;<span>cancellationToken&#32;program</span></span></code>

Waits for a settled result while keeping ownership with the caller.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**program**: <code>Program</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;<a href="../reference/libtmux-fsharp-programoutcome.md">ProgramOutcome</a>&gt;</span></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L406)

<a name="withProgram"></a>

#### <code><span>Program.withProgram&#32;<span>cancellationToken&#32;timeout&#32;spec&#32;work&#32;server</span></span></code>

Runs work with a private program and awaits teardown before returning.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**timeout**: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.timespan">TimeSpan</a>&#32;option</span></code>

**spec**: <code><a href="../reference/libtmux-fsharp-programspec.md">ProgramSpec</a></code>

**work**: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a>&#32;->&#32;Program&#32;->&#32;<span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;'T&gt;</span></span></code>

**server**: <code>Server</code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;'T&gt;</span></code>

Type parameters: 'T

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L412)
