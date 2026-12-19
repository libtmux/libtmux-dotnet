## TmuxFailure module

Namespace: [LibTmux.FSharp](../reference/libtmux-fsharp.md)

Assembly: LibTmux.FSharp.dll

Recognises tmux failures by whether running the operation again could repeat what it did.

Every <code>LibTmuxException</code> says whether its command reached tmux, so match
 on that rather than on the exception type. <code>NotSent</code> is the only failure
 after which running the same command again is always safe. It says nothing
 about commands sent before it: an operation that ran one command and then
 failed to send another has already acted. <code>Async.AwaitTask</code> and
 <code>Task.Wait</code> hand a failure over inside an <code>AggregateException</code>;
 one holding a single failure is matched as that failure.

### Active patterns

<a name="(%7cMayHaveRun%7c_%7c)"></a>

#### <code><span>TmuxFailure.(|MayHaveRun|_|)&#32;<span>error</span></span></code>

Matches a failure, or a cancellation, after which tmux may already have acted.

**Parameters:**

**error**: <code>exn</code>

Returns: <code><span>exn&#32;option</span></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Library.fs#L135)

<a name="(%7cNotSent%7c_%7c)"></a>

#### <code><span>TmuxFailure.(|NotSent|_|)&#32;<span>error</span></span></code>

Matches a failure whose command never reached tmux; running it again repeats nothing.

**Parameters:**

**error**: <code>exn</code>

Returns: <code><span>LibTmuxException&#32;option</span></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Library.fs#L125)

<a name="(%7cRan%7c_%7c)"></a>

#### <code><span>TmuxFailure.(|Ran|_|)&#32;<span>error</span></span></code>

Matches a failure after tmux ran the command: tmux reported an error, or its answer could not be used.

Running the command again repeats whatever it did; a read can simply be read again.

**Parameters:**

**error**: <code>exn</code>

Returns: <code><span>LibTmuxException&#32;option</span></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Library.fs#L130)
