namespace LibTmux.FSharp

open LibTmux

/// <summary>A pane size in cells or as a percentage of available space.</summary>
[<RequireQualifiedAccess>]
type PaneSize =
    /// <summary>A number of cells: columns for width, rows for height; at least 1.</summary>
    | Cells of cells: int
    /// <summary>A share of available space, from 1 to 100.</summary>
    | Percent of percent: int

    /// <summary>Returns text such as <c>"20 cells"</c> or <c>"50%"</c>, without formatting through printf.</summary>
    override ToString: unit -> string

/// <summary>A tmux key name for <c>Pane.pressKey</c>.</summary>
[<RequireQualifiedAccess>]
type Key =
    /// <summary>The Enter key (<c>Enter</c>).</summary>
    | Enter
    /// <summary>The Escape key (<c>Escape</c>).</summary>
    | Escape
    /// <summary>The Tab key (<c>Tab</c>).</summary>
    | Tab
    /// <summary>Shift+Tab (<c>BTab</c>).</summary>
    | BackTab
    /// <summary>The Backspace key (<c>BSpace</c>).</summary>
    | Backspace
    /// <summary>The Space key (<c>Space</c>).</summary>
    | Space
    /// <summary>Up arrow (<c>Up</c>).</summary>
    | Up
    /// <summary>Down arrow (<c>Down</c>).</summary>
    | Down
    /// <summary>Left arrow (<c>Left</c>).</summary>
    | Left
    /// <summary>Right arrow (<c>Right</c>).</summary>
    | Right
    /// <summary>Home key (<c>Home</c>).</summary>
    | Home
    /// <summary>End key (<c>End</c>).</summary>
    | End
    /// <summary>Page Up key (<c>PageUp</c>).</summary>
    | PageUp
    /// <summary>Page Down key (<c>PageDown</c>).</summary>
    | PageDown
    /// <summary>Insert key (<c>Insert</c>).</summary>
    | Insert
    /// <summary>Delete key (<c>Delete</c>).</summary>
    | Delete
    /// <summary>Ctrl with a non-control character (<c>C-&lt;char&gt;</c>).</summary>
    | Ctrl of key: char
    /// <summary>Alt/Meta with a non-control character (<c>M-&lt;char&gt;</c>).</summary>
    | Alt of key: char
    /// <summary>Function key <c>F1</c> through <c>F12</c>.</summary>
    | F of number: int
    /// <summary>An explicit tmux key name, validated before dispatch as non-blank with no whitespace or control characters.</summary>
    | Named of name: string

    /// <summary>Returns the tmux key name (for example <c>"Enter"</c>, <c>"BTab"</c>, <c>"C-c"</c>, or <c>"F5"</c>) without formatting through printf.</summary>
    override ToString: unit -> string

module internal Key =
    val toTmux: paramName: string -> key: Key -> string

/// <summary>A tmux window layout preset or custom layout string.</summary>
[<RequireQualifiedAccess>]
type Layout =
    /// <summary>Side-by-side panes of equal width (<c>even-horizontal</c>).</summary>
    | EvenHorizontal
    /// <summary>Stacked panes of equal height (<c>even-vertical</c>).</summary>
    | EvenVertical
    /// <summary>One main pane above the rest (<c>main-horizontal</c>).</summary>
    | MainHorizontal
    /// <summary>One main pane beside the rest (<c>main-vertical</c>).</summary>
    | MainVertical
    /// <summary>An even grid (<c>tiled</c>).</summary>
    | Tiled
    /// <summary>An explicit tmux layout string, validated as non-blank before dispatch.</summary>
    | Custom of layout: string

    /// <summary>Returns the tmux layout name (such as <c>"even-horizontal"</c>) or custom layout string without formatting through printf.</summary>
    override ToString: unit -> string

module internal Layout =
    val toTmux: paramName: string -> layout: Layout -> string

/// <summary>Describes a pane split off the pane created before it.</summary>
/// <remarks>Build one from <c>SplitSpec.empty</c> with a copy-and-update expression.</remarks>
type SplitSpec =
    {
        /// <summary>Where the new pane goes, beside the pane before it; tmux puts it below when None.</summary>
        Direction: PaneDirection option
        /// <summary>The command the pane runs instead of the default shell.</summary>
        Command: string option
        /// <summary>The pane's working directory.</summary>
        Directory: string option
        /// <summary>The pane's size, such as <c>PaneSize.Cells 20</c> or <c>PaneSize.Percent 30</c>; tmux splits in half when None.</summary>
        Size: PaneSize option
        /// <summary>Variables added to the pane's environment.</summary>
        Environment: Map<string, string>
    }

    /// <summary>Returns <c>"split running &lt;command&gt;"</c> (or <c>"split running the default shell"</c>) without formatting through printf.</summary>
    override ToString: unit -> string

/// <summary>Describes a window: its first pane, then each pane split off the one before.</summary>
/// <remarks>Build one from <c>WindowSpec.named</c> or <c>WindowSpec.empty</c> with a copy-and-update expression.</remarks>
type WindowSpec =
    {
        /// <summary>The window's name; tmux names it after its command when None.</summary>
        Name: string option
        /// <summary>The command the first pane runs instead of the default shell.</summary>
        Command: string option
        /// <summary>The first pane's working directory.</summary>
        Directory: string option
        /// <summary>Variables added to the first pane's environment; a session's first window takes them from the session instead.</summary>
        Environment: Map<string, string>
        /// <summary>The panes split off in order, each beside the pane before it.</summary>
        Splits: SplitSpec list
    }

    /// <summary>Returns <c>"window &lt;name&gt;"</c> (or <c>"window named by tmux"</c>) without formatting through printf.</summary>
    override ToString: unit -> string

/// <summary>Describes a session and its windows, for <c>Server.newSession</c>.</summary>
/// <remarks>
/// tmux gives a new session one window, which the first <c>WindowSpec</c>
/// becomes; each later one is a window of its own. A session with no windows
/// listed gets tmux's single default window.
/// </remarks>
type SessionSpec =
    {
        /// <summary>The session's name.</summary>
        Name: string
        /// <summary>The working directory of the session and its first window.</summary>
        Directory: string option
        /// <summary>Variables added to the session's environment.</summary>
        Environment: Map<string, string>
        /// <summary>The windows, in order; the first is the one tmux creates with the session.</summary>
        Windows: WindowSpec list
    }

    /// <summary>Returns <c>"session &lt;name&gt;"</c> without formatting through printf.</summary>
    override ToString: unit -> string

/// <summary>Starts split descriptions.</summary>
[<RequireQualifiedAccess>]
module SplitSpec =
    /// <summary>A split below the pane before it, running the default shell.</summary>
    val empty: SplitSpec

/// <summary>Starts window descriptions.</summary>
[<RequireQualifiedAccess>]
module WindowSpec =
    /// <summary>A window tmux names after its command, running the default shell.</summary>
    val empty: WindowSpec

    /// <summary>A named window running the default shell.</summary>
    val named: name: string -> WindowSpec

    /// <summary>A named window whose first pane runs a command instead of the default shell.</summary>
    val running: name: string -> command: string -> WindowSpec

/// <summary>Starts session descriptions.</summary>
[<RequireQualifiedAccess>]
module SessionSpec =
    /// <summary>A named session with tmux's single default window.</summary>
    val named: name: string -> SessionSpec

    /// <summary>A named session whose one window runs a command instead of the default shell.</summary>
    /// <remarks>Such as <c>SessionSpec.running "build" "/bin/sh"</c>, for a shell that <c>Pane.run</c> accepts whatever the user's login shell is.</remarks>
    val running: name: string -> command: string -> SessionSpec
