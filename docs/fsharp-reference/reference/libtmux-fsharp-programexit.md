## ProgramExit type

Namespace: [LibTmux.FSharp](../reference/libtmux-fsharp.md)

Assembly: LibTmux.FSharp.dll

Base Type: <code>obj</code>

All Interfaces: <code><a href="https://learn.microsoft.com/dotnet/api/system.collections.istructuralequatable">IStructuralEquatable</a></code>, <code><span><a href="https://learn.microsoft.com/dotnet/api/system.icomparable-1">IComparable</a>&lt;<a href="../reference/libtmux-fsharp-programexit.md">ProgramExit</a>&gt;</span></code>, <code><a href="https://learn.microsoft.com/dotnet/api/system.icomparable">IComparable</a></code>, <code><a href="https://learn.microsoft.com/dotnet/api/system.collections.istructuralcomparable">IStructuralComparable</a></code>

Describes how a terminal program ended.

### Union cases

<a name="ExecFailed"></a>

#### <code><span>ExecFailed</span></code>

Reports that the launcher could not execute the application.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fsi#L838)

<a name="Exited"></a>

#### <code><span>Exited&#32;status</span></code>

Reports the application's exit status.

**Parameters:**

**status**: <code>int</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fsi#L832)

<a name="SetupFailed"></a>

#### <code><span>SetupFailed</span></code>

Reports that the launcher could not prepare the application.

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fsi#L836)

<a name="Signaled"></a>

#### <code><span>Signaled&#32;signal</span></code>

Reports the signal as tmux spelled it.

**Parameters:**

**signal**: <code>string</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fsi#L834)

### Instance members

<a name="IsExecFailed"></a>

#### <code><span>this.IsExecFailed</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L374)

<a name="IsExited"></a>

#### <code><span>this.IsExited</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L371)

<a name="IsSetupFailed"></a>

#### <code><span>this.IsSetupFailed</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L373)

<a name="IsSignaled"></a>

#### <code><span>this.IsSignaled</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Hierarchy.fs#L372)
