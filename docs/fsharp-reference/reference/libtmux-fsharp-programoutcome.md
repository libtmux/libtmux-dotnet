## ProgramOutcome type

Namespace: [LibTmux.FSharp](../reference/libtmux-fsharp.md)

Assembly: LibTmux.FSharp.dll

Base Type: <code>obj</code>

All Interfaces: <code><a href="https://learn.microsoft.com/dotnet/api/system.collections.istructuralequatable">IStructuralEquatable</a></code>, <code><span><a href="https://learn.microsoft.com/dotnet/api/system.icomparable-1">IComparable</a>&lt;<a href="../reference/libtmux-fsharp-programoutcome.md">ProgramOutcome</a>&gt;</span></code>, <code><a href="https://learn.microsoft.com/dotnet/api/system.icomparable">IComparable</a></code>, <code><a href="https://learn.microsoft.com/dotnet/api/system.collections.istructuralcomparable">IStructuralComparable</a></code>

Represents a settled exit and its final terminal screen.

### Record fields

<a name="Exit"></a>

#### <code>Exit</code>

Gets the recorded exit.

Field type: <code><a href="../reference/libtmux-fsharp-programexit.md">ProgramExit</a></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fsi#L840)

<a name="Screen"></a>

#### <code>Screen</code>

Gets the final rendered lines with a bounded history tail.

Field type: <code><span>string&#32;list</span></code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fsi#L842)
