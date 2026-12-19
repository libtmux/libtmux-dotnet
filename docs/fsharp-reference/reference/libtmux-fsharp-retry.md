## Retry module

Namespace: [LibTmux.FSharp](../reference/libtmux-fsharp.md)

Assembly: LibTmux.FSharp.dll

Runs an operation again only when tmux never saw it.

### Functions and values

<a name="ifNotSent"></a>

#### <code><span>Retry.ifNotSent&#32;<span>cancellationToken&#32;retries&#32;operation</span></span></code>

Runs an operation, and again up to <code>retries</code> times while nothing it sent reached tmux.

An attempt is repeated only when it fails with <code>NotSent</code> and no
 command it sent before that failure reached tmux, counting every command
 the operation awaits, including through nested retries. An operation of
 several steps whose first step ran is therefore not repeated because a
 later step was refused before dispatch. Any other failure, and
 cancellation, propagates at once. Cancellation is checked before each
 attempt, so a pre-cancelled token never invokes
 <span class="fsdocs-param-name">operation</span>. A read that is safe to repeat whatever
 happened belongs in the caller&#39;s own retry policy.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**retries**: <code>int</code>

**operation**: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a>&#32;->&#32;<span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;'T&gt;</span></span></code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;'T&gt;</span></code>

Type parameters: 'T

[ArgumentOutOfRangeException](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) The retry count is negative.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Library.fs#L266)

<a name="ifNotSentAfter"></a>

#### <code><span>Retry.ifNotSentAfter&#32;<span>cancellationToken&#32;delays&#32;operation</span></span></code>

Runs an operation, and after each delay in turn runs it again while nothing it sent reached tmux.

Retries as <code>ifNotSent</code> does, once per delay, waiting that long
 first, so a server still starting has time to answer:
 <code>Retry.ifNotSentAfter ct [ TimeSpan.FromMilliseconds 100.; TimeSpan.FromMilliseconds 400. ] operation</code>.
 Cancellation is checked before each attempt and during delays, so a
 pre-cancelled token never invokes <span class="fsdocs-param-name">operation</span>.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**delays**: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.timespan">TimeSpan</a>&#32;list</span></code>

**operation**: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a>&#32;->&#32;<span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;'T&gt;</span></span></code>

Returns: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1">Task</a>&lt;'T&gt;</span></code>

Type parameters: 'T

[ArgumentOutOfRangeException](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) A delay is negative.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Library.fs#L272)

<a name="ifNotSentUnit"></a>

#### <code><span>Retry.ifNotSentUnit&#32;<span>cancellationToken&#32;retries&#32;operation</span></span></code>

Runs a unit operation, and again up to <code>retries</code> times while nothing it sent reached tmux.

The <code>Task</code> equivalent of <code>ifNotSent</code> for operations that return no value.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**retries**: <code>int</code>

**operation**: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a>&#32;->&#32;<a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task">Task</a></span></code>

Returns: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task">Task</a></code>

[ArgumentOutOfRangeException](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) The retry count is negative.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Library.fs#L281)

<a name="ifNotSentUnitAfter"></a>

#### <code><span>Retry.ifNotSentUnitAfter&#32;<span>cancellationToken&#32;delays&#32;operation</span></span></code>

Runs a unit operation, and after each delay in turn runs it again while nothing it sent reached tmux.

The <code>Task</code> equivalent of <code>ifNotSentAfter</code> for operations that return no value.

**Parameters:**

**cancellationToken**: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a></code>

**delays**: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.timespan">TimeSpan</a>&#32;list</span></code>

**operation**: <code><span><a href="https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken">CancellationToken</a>&#32;->&#32;<a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task">Task</a></span></code>

Returns: <code><a href="https://learn.microsoft.com/dotnet/api/system.threading.tasks.task">Task</a></code>

[ArgumentOutOfRangeException](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) A delay is negative.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Library.fs#L284)
