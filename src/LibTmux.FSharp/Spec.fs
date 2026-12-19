namespace LibTmux.FSharp

open System
open System.Globalization
open LibTmux

// Each spec and union spells out its own ToString: the one F# would generate goes
// through FSharp.Core's reflection-based formatter, which NativeAOT rejects.

[<RequireQualifiedAccess>]
type PaneSize =
    | Cells of cells: int
    | Percent of percent: int

    override this.ToString() =
        match this with
        | PaneSize.Cells cells -> cells.ToString(CultureInfo.InvariantCulture) + " cells"
        | PaneSize.Percent percent -> percent.ToString(CultureInfo.InvariantCulture) + "%"

[<RequireQualifiedAccess>]
type Key =
    | Enter
    | Escape
    | Tab
    | BackTab
    | Backspace
    | Space
    | Up
    | Down
    | Left
    | Right
    | Home
    | End
    | PageUp
    | PageDown
    | Insert
    | Delete
    | Ctrl of key: char
    | Alt of key: char
    | F of number: int
    | Named of name: string

    override this.ToString() =
        match this with
        | Enter -> "Enter"
        | Escape -> "Escape"
        | Tab -> "Tab"
        | BackTab -> "BTab"
        | Backspace -> "BSpace"
        | Space -> "Space"
        | Up -> "Up"
        | Down -> "Down"
        | Left -> "Left"
        | Right -> "Right"
        | Home -> "Home"
        | End -> "End"
        | PageUp -> "PageUp"
        | PageDown -> "PageDown"
        | Insert -> "Insert"
        | Delete -> "Delete"
        | Ctrl ch -> "C-" + ch.ToString()
        | Alt ch -> "M-" + ch.ToString()
        | F number -> "F" + number.ToString(CultureInfo.InvariantCulture)
        | Named name -> name

module internal Key =
    let toTmux (paramName: string) (key: Key) =
        ArgumentNullException.ThrowIfNull(box key, paramName)

        match key with
        | Key.Ctrl ch when Char.IsWhiteSpace ch || Char.IsControl ch ->
            raise (ArgumentException("A control key character cannot be whitespace or a control character.", paramName))
        | Key.Alt ch when Char.IsWhiteSpace ch || Char.IsControl ch ->
            raise (ArgumentException("An Alt key character cannot be whitespace or a control character.", paramName))
        | Key.F number when number < 1 || number > 12 ->
            raise (ArgumentOutOfRangeException(paramName, number, "Function keys range from F1 to F12."))
        | Key.Named name ->
            ArgumentException.ThrowIfNullOrWhiteSpace(name, paramName)

            if name |> Seq.exists (fun ch -> Char.IsWhiteSpace ch || Char.IsControl ch) then
                raise (ArgumentException("A named key cannot contain whitespace or control characters.", paramName))

            name
        | other -> other.ToString()

[<RequireQualifiedAccess>]
type Layout =
    | EvenHorizontal
    | EvenVertical
    | MainHorizontal
    | MainVertical
    | Tiled
    | Custom of layout: string

    override this.ToString() =
        match this with
        | EvenHorizontal -> "even-horizontal"
        | EvenVertical -> "even-vertical"
        | MainHorizontal -> "main-horizontal"
        | MainVertical -> "main-vertical"
        | Tiled -> "tiled"
        | Custom layout -> layout

module internal Layout =
    let toTmux (paramName: string) (layout: Layout) =
        ArgumentNullException.ThrowIfNull(box layout, paramName)

        match layout with
        | Layout.Custom value ->
            ArgumentException.ThrowIfNullOrWhiteSpace(value, paramName)
            value
        | other -> other.ToString()

type SplitSpec =
    {
        Direction: PaneDirection option
        Command: string option
        Directory: string option
        Size: PaneSize option
        Environment: Map<string, string>
    }

    override this.ToString() =
        "split running " + defaultArg this.Command "the default shell"

type WindowSpec =
    {
        Name: string option
        Command: string option
        Directory: string option
        Environment: Map<string, string>
        Splits: SplitSpec list
    }

    override this.ToString() =
        "window " + defaultArg this.Name "named by tmux"

type SessionSpec =
    {
        Name: string
        Directory: string option
        Environment: Map<string, string>
        Windows: WindowSpec list
    }

    override this.ToString() = "session " + this.Name

[<RequireQualifiedAccess>]
module SplitSpec =
    let empty =
        {
            Direction = None
            Command = None
            Directory = None
            Size = None
            Environment = Map.empty
        }

[<RequireQualifiedAccess>]
module WindowSpec =
    let empty =
        {
            Name = None
            Command = None
            Directory = None
            Environment = Map.empty
            Splits = []
        }

    let named name = { empty with Name = Some name }

    let running name command =
        { named name with
            Command = Some command
        }

[<RequireQualifiedAccess>]
module SessionSpec =
    let named name =
        {
            Name = name
            Directory = None
            Environment = Map.empty
            Windows = []
        }

    let running name command =
        { named name with
            Windows =
                [
                    { WindowSpec.empty with
                        Command = Some command
                    }
                ]
        }
