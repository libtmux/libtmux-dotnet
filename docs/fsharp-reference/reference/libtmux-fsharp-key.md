## Key type

Namespace: [LibTmux.FSharp](../reference/libtmux-fsharp.md)

Assembly: LibTmux.FSharp.dll

Base Type: <code>obj</code>

All Interfaces: <code><a href="https://learn.microsoft.com/dotnet/api/system.collections.istructuralequatable">IStructuralEquatable</a></code>, <code><span><a href="https://learn.microsoft.com/dotnet/api/system.icomparable-1">IComparable</a>&lt;<a href="../reference/libtmux-fsharp-key.md">Key</a>&gt;</span></code>, <code><a href="https://learn.microsoft.com/dotnet/api/system.icomparable">IComparable</a></code>, <code><a href="https://learn.microsoft.com/dotnet/api/system.collections.istructuralcomparable">IStructuralComparable</a></code>

A tmux key name for <code>Pane.pressKey</code>.

### Union cases

<a name="Alt"></a>

#### <code><span>Alt&#32;key</span></code>

Alt/Meta with a non-whitespace, non-control character (<code>M-&lt;char&gt;</code>).

**Parameters:**

**key**: <code>char</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L54)

<a name="BackTab"></a>

#### <code><span>BackTab</span></code>

Shift+Tab (<code>BTab</code>).

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L26)

<a name="Backspace"></a>

#### <code><span>Backspace</span></code>

The Backspace key (<code>BSpace</code>).

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L28)

<a name="Ctrl"></a>

#### <code><span>Ctrl&#32;key</span></code>

Ctrl with a non-whitespace, non-control character (<code>C-&lt;char&gt;</code>).

**Parameters:**

**key**: <code>char</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L52)

<a name="Delete"></a>

#### <code><span>Delete</span></code>

Delete key (<code>Delete</code>).

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L50)

<a name="Down"></a>

#### <code><span>Down</span></code>

Down arrow (<code>Down</code>).

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L34)

<a name="End"></a>

#### <code><span>End</span></code>

End key (<code>End</code>).

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L42)

<a name="Enter"></a>

#### <code><span>Enter</span></code>

The Enter key (<code>Enter</code>).

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L20)

<a name="Escape"></a>

#### <code><span>Escape</span></code>

The Escape key (<code>Escape</code>).

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L22)

<a name="F"></a>

#### <code><span>F&#32;number</span></code>

Function key <code>F1</code> through <code>F12</code>.

**Parameters:**

**number**: <code>int</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L56)

<a name="Home"></a>

#### <code><span>Home</span></code>

Home key (<code>Home</code>).

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L40)

<a name="Insert"></a>

#### <code><span>Insert</span></code>

Insert key (<code>Insert</code>).

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L48)

<a name="Left"></a>

#### <code><span>Left</span></code>

Left arrow (<code>Left</code>).

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L36)

<a name="Named"></a>

#### <code><span>Named&#32;name</span></code>

An explicit tmux key name, validated before dispatch as non-blank with no whitespace or control characters.

**Parameters:**

**name**: <code>string</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L58)

<a name="PageDown"></a>

#### <code><span>PageDown</span></code>

Page Down key (<code>PageDown</code>).

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L46)

<a name="PageUp"></a>

#### <code><span>PageUp</span></code>

Page Up key (<code>PageUp</code>).

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L44)

<a name="Right"></a>

#### <code><span>Right</span></code>

Right arrow (<code>Right</code>).

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L38)

<a name="Space"></a>

#### <code><span>Space</span></code>

The Space key (<code>Space</code>).

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L30)

<a name="Tab"></a>

#### <code><span>Tab</span></code>

The Tab key (<code>Tab</code>).

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L24)

<a name="Up"></a>

#### <code><span>Up</span></code>

Up arrow (<code>Up</code>).

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fsi#L32)

### Instance members

<a name="IsAlt"></a>

#### <code><span>this.IsAlt</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L39)

<a name="IsBackTab"></a>

#### <code><span>this.IsBackTab</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L25)

<a name="IsBackspace"></a>

#### <code><span>this.IsBackspace</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L26)

<a name="IsCtrl"></a>

#### <code><span>this.IsCtrl</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L38)

<a name="IsDelete"></a>

#### <code><span>this.IsDelete</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L37)

<a name="IsDown"></a>

#### <code><span>this.IsDown</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L29)

<a name="IsEnd"></a>

#### <code><span>this.IsEnd</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L33)

<a name="IsEnter"></a>

#### <code><span>this.IsEnter</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L22)

<a name="IsEscape"></a>

#### <code><span>this.IsEscape</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L23)

<a name="IsF"></a>

#### <code><span>this.IsF</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L40)

<a name="IsHome"></a>

#### <code><span>this.IsHome</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L32)

<a name="IsInsert"></a>

#### <code><span>this.IsInsert</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L36)

<a name="IsLeft"></a>

#### <code><span>this.IsLeft</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L30)

<a name="IsNamed"></a>

#### <code><span>this.IsNamed</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L41)

<a name="IsPageDown"></a>

#### <code><span>this.IsPageDown</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L35)

<a name="IsPageUp"></a>

#### <code><span>this.IsPageUp</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L34)

<a name="IsRight"></a>

#### <code><span>this.IsRight</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L31)

<a name="IsSpace"></a>

#### <code><span>this.IsSpace</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L27)

<a name="IsTab"></a>

#### <code><span>this.IsTab</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L24)

<a name="IsUp"></a>

#### <code><span>this.IsUp</span></code>

Returns: <code>bool</code>

[Source](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.FSharp/Spec.fs#L28)
