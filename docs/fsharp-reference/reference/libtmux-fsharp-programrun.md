## ProgramRun module

Namespace: [LibTmux.FSharp](../reference/libtmux-fsharp.md)

Assembly: LibTmux.FSharp.dll

Recognises how a program run with <code>OwnedProgram.run</code> or awaited with <code>OwnedProgram.wait</code> ended.

versionadded: 0.6.0

### Active patterns

<a name="(%7cExited%7cSignaled%7c)"></a>

#### <code><span>ProgramRun.(|Exited|Signaled|)&#32;<span>result</span></span></code>

Tells how a program ended, one case per kind of ending, so a match that leaves one out draws a warning.

<code>Exited</code>: the program exited, carried as its exit status.
 <code>Signaled</code>: a signal ended the program, carried as the core&#39;s <code>ProgramResult.Signal</code> names it.

**Parameters:**

**result**: <code>ProgramResult</code>

Returns: <code><span><a href="https://fsharp.github.io/fsharp-core-docs/reference/fsharp-core-fsharpchoice-2">Choice</a>&lt;<span>int,&#32;string</span>&gt;</span></code>

[ArgumentOutOfRangeException](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) The result has neither an exit status nor a signal.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Library.fs#L160)
