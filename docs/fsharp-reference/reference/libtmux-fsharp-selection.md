## Selection module

Namespace: [LibTmux.FSharp](../reference/libtmux-fsharp.md)

Assembly: LibTmux.FSharp.dll

Selects values from ordinary F# sequences.

### Functions and values

<a name="atMostOne"></a>

#### <code><span>Selection.atMostOne&#32;<span>source</span></span></code>

Returns the sole match, or <code>None</code> when empty; several elements raise.

Examines at most two elements and disposes the enumerator on every path. Safe under NativeAOT.

**Parameters:**

**source**: <code><span>'T&#32;seq</span></code>

Returns: <code><span>'T&#32;option</span></code>

Type parameters: 'T

[ArgumentNullException](https://learn.microsoft.com/dotnet/api/system.argumentnullexception)<span class="fsdocs-param-name">source</span> is null.

[InvalidOperationException](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) The sequence contained more than one element.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Library.fs#L99)

<a name="exactlyOne"></a>

#### <code><span>Selection.exactlyOne&#32;<span>source</span></span></code>

Returns the sole match, examining at most two elements.

Disposes the enumerator on success, multiple matches or failure. Direct matching on <code>Result&lt;_, CardinalityError&gt;</code> publishes cleanly under NativeAOT with <code>FSharp.Core 10.1.404</code> (avoid reflective <code>%A</code>/<code>printf</code> formatting).

**Parameters:**

**source**: <code><span>'T&#32;seq</span></code>

Returns: <code><span><a href="https://fsharp.github.io/fsharp-core-docs/reference/fsharp-core-fsharpresult-2">Result</a>&lt;<span>'T,&#32;<a href="../reference/libtmux-fsharp-cardinalityerror.md">CardinalityError</a></span>&gt;</span></code>

Type parameters: 'T

[ArgumentNullException](https://learn.microsoft.com/dotnet/api/system.argumentnullexception)<span class="fsdocs-param-name">source</span> is null.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Library.fs#L74)

<a name="tryExactlyOne"></a>

#### <code><span>Selection.tryExactlyOne&#32;<span>source</span></span></code>

Returns the sole match, or <code>None</code> when there are none or several.

Examines at most two elements and disposes the enumerator on every path. Safe under NativeAOT.

**Parameters:**

**source**: <code><span>'T&#32;seq</span></code>

Returns: <code><span>'T&#32;option</span></code>

Type parameters: 'T

[ArgumentNullException](https://learn.microsoft.com/dotnet/api/system.argumentnullexception)<span class="fsdocs-param-name">source</span> is null.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Library.fs#L88)
