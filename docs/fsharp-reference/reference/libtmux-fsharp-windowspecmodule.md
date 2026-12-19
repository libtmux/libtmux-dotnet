## WindowSpec module

Namespace: [LibTmux.FSharp](../reference/libtmux-fsharp.md)

Assembly: LibTmux.FSharp.dll

Starts window descriptions.

### Functions and values

<a name="empty"></a>

#### <code><span>WindowSpec.empty&#32;<span></span></span></code>

A window tmux names after its command, running the default shell.

Returns: <code><a href="../reference/libtmux-fsharp-windowspec.md">WindowSpec</a></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L161)

<a name="named"></a>

#### <code><span>WindowSpec.named&#32;<span>name</span></span></code>

A named window running the default shell.

**Parameters:**

**name**: <code>string</code>

Returns: <code><a href="../reference/libtmux-fsharp-windowspec.md">WindowSpec</a></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L170)

<a name="running"></a>

#### <code><span>WindowSpec.running&#32;<span>name&#32;command</span></span></code>

A named window whose first pane runs a command instead of the default shell.

**Parameters:**

**name**: <code>string</code>

**command**: <code>string</code>

Returns: <code><a href="../reference/libtmux-fsharp-windowspec.md">WindowSpec</a></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L172)
