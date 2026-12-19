## PaneSize type

Namespace: [LibTmux.FSharp](../reference/libtmux-fsharp.md)

Assembly: LibTmux.FSharp.dll

Base Type: <code>obj</code>

All Interfaces: <code><a href="https://learn.microsoft.com/dotnet/api/system.collections.istructuralequatable">IStructuralEquatable</a></code>, <code><span><a href="https://learn.microsoft.com/dotnet/api/system.icomparable-1">IComparable</a>&lt;<a href="../reference/libtmux-fsharp-panesize.md">PaneSize</a>&gt;</span></code>, <code><a href="https://learn.microsoft.com/dotnet/api/system.icomparable">IComparable</a></code>, <code><a href="https://learn.microsoft.com/dotnet/api/system.collections.istructuralcomparable">IStructuralComparable</a></code>

A pane size in cells or as a percentage of available space.

### Union cases

<a name="Cells"></a>

#### <code><span>Cells&#32;cells</span></code>

A number of cells: columns for width, rows for height; at least 1.

**Parameters:**

**cells**: <code>int</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L9)

<a name="Percent"></a>

#### <code><span>Percent&#32;percent</span></code>

A share of available space, from 1 to 100.

**Parameters:**

**percent**: <code>int</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L11)

### Instance members

<a name="IsCells"></a>

#### <code><span>this.IsCells</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L12)

<a name="IsPercent"></a>

#### <code><span>this.IsPercent</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L13)
