## Layout type

Namespace: [LibTmux.FSharp](../reference/libtmux-fsharp.md)

Assembly: LibTmux.FSharp.dll

Base Type: <code>obj</code>

All Interfaces: <code><a href="https://learn.microsoft.com/dotnet/api/system.collections.istructuralequatable">IStructuralEquatable</a></code>, <code><span><a href="https://learn.microsoft.com/dotnet/api/system.icomparable-1">IComparable</a>&lt;<a href="../reference/libtmux-fsharp-layout.md">Layout</a>&gt;</span></code>, <code><a href="https://learn.microsoft.com/dotnet/api/system.icomparable">IComparable</a></code>, <code><a href="https://learn.microsoft.com/dotnet/api/system.collections.istructuralcomparable">IStructuralComparable</a></code>

A tmux window layout preset or custom layout string.

### Union cases

<a name="Custom"></a>

#### <code><span>Custom&#32;layout</span></code>

An explicit tmux layout string, validated as non-blank before dispatch.

**Parameters:**

**layout**: <code>string</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L80)

<a name="EvenHorizontal"></a>

#### <code><span>EvenHorizontal</span></code>

Side-by-side panes of equal width (<code>even-horizontal</code>).

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L70)

<a name="EvenVertical"></a>

#### <code><span>EvenVertical</span></code>

Stacked panes of equal height (<code>even-vertical</code>).

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L72)

<a name="MainHorizontal"></a>

#### <code><span>MainHorizontal</span></code>

One main pane above the rest (<code>main-horizontal</code>).

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L74)

<a name="MainVertical"></a>

#### <code><span>MainVertical</span></code>

One main pane beside the rest (<code>main-vertical</code>).

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L76)

<a name="Tiled"></a>

#### <code><span>Tiled</span></code>

An even grid (<code>tiled</code>).

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L78)

### Instance members

<a name="IsCustom"></a>

#### <code><span>this.IsCustom</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L93)

<a name="IsEvenHorizontal"></a>

#### <code><span>this.IsEvenHorizontal</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L88)

<a name="IsEvenVertical"></a>

#### <code><span>this.IsEvenVertical</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L89)

<a name="IsMainHorizontal"></a>

#### <code><span>this.IsMainHorizontal</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L90)

<a name="IsMainVertical"></a>

#### <code><span>this.IsMainVertical</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L91)

<a name="IsTiled"></a>

#### <code><span>this.IsTiled</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L92)
