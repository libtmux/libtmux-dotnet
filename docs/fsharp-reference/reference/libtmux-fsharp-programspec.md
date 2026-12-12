## ProgramSpec type

Namespace: [LibTmux.FSharp](../reference/libtmux-fsharp.md)

Assembly: LibTmux.FSharp.dll

Base Type: <code>obj</code>

All Interfaces: <code><a href="https://learn.microsoft.com/dotnet/api/system.collections.istructuralequatable">IStructuralEquatable</a></code>, <code><span><a href="https://learn.microsoft.com/dotnet/api/system.icomparable-1">IComparable</a>&lt;<a href="../reference/libtmux-fsharp-programspec.md">ProgramSpec</a>&gt;</span></code>, <code><a href="https://learn.microsoft.com/dotnet/api/system.icomparable">IComparable</a></code>, <code><a href="https://learn.microsoft.com/dotnet/api/system.collections.istructuralcomparable">IStructuralComparable</a></code>

Describes a terminal application with literal arguments and initial geometry.

### Record fields

<a name="Arguments"></a>

#### <code>Arguments</code>

Gets the literal arguments after the executable.

Field type: <code><span>string&#32;list</span></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fsi#L807)

<a name="Directory"></a>

#### <code>Directory</code>

Gets the absolute working directory when supplied.

Field type: <code><span>string&#32;option</span></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fsi#L809)

<a name="Environment"></a>

#### <code>Environment</code>

Gets the added environment assignments.

Field type: <code><span><a href="https://fsharp.github.io/fsharp-core-docs/reference/fsharp-collections-fsharpmap-2">Map</a>&lt;<span>string,&#32;string</span>&gt;</span></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fsi#L811)

<a name="Executable"></a>

#### <code>Executable</code>

Gets the absolute executable path.

Field type: <code>string</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fsi#L805)

<a name="Height"></a>

#### <code>Height</code>

Gets the terminal height in cells.

Field type: <code>int</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fsi#L815)

<a name="Width"></a>

#### <code>Width</code>

Gets the terminal width in cells.

Field type: <code>int</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fsi#L813)
