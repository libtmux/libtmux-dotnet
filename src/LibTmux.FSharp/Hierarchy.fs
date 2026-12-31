namespace LibTmux.FSharp

open System
open System.Collections.Generic
open System.Threading
open LibTmux
open LibTmux.Query

module private SpecMapping =
    // An empty map adds no -e flags, the same as none.
    let environment (values: Map<string, string>) : IReadOnlyDictionary<string, string> = values

    let validatePaneSize (paramName: string) (size: PaneSize option) =
        match size with
        | Some(PaneSize.Cells cells) when cells < 1 ->
            raise (ArgumentOutOfRangeException(paramName, cells, "A pane size in cells is at least 1."))
        | Some(PaneSize.Percent percent) when percent < 1 || percent > 100 ->
            raise (ArgumentOutOfRangeException(paramName, percent, "A pane share runs from 1 to 100."))
        | _ -> ()

    let toTmuxSize (size: PaneSize option) =
        match size with
        | Some(PaneSize.Cells cells) -> Nullable(TmuxSize.Cells cells)
        | Some(PaneSize.Percent percent) -> Nullable(TmuxSize.Percent percent)
        | None -> Nullable()

    let toSplitRequest (split: SplitSpec) =
        SplitPaneRequest(
            Direction = Option.toNullable split.Direction,
            Command = Option.toObj split.Command,
            StartDirectory = Option.toObj split.Directory,
            Size = toTmuxSize split.Size,
            Environment = environment split.Environment
        )

    let splitAll (cancellationToken: CancellationToken) (first: LibTmux.Pane) (splits: SplitSpec list) =
        backgroundTask {
            let mutable current = first

            for split in splits do
                let! next = current.SplitAsync(toSplitRequest split, cancellationToken)
                current <- next
        }

    let validateSessionSpec (paramName: string) (spec: SessionSpec) =
        let first = List.tryHead spec.Windows
        let firstDirectory = first |> Option.bind _.Directory

        match spec.Directory, firstDirectory with
        | Some session, Some window when session <> window ->
            raise (
                ArgumentException(
                    "The session and its first window name different directories; tmux starts that window in one.",
                    paramName
                )
            )
        | _ -> ()

        match first with
        | Some window when not window.Environment.IsEmpty ->
            raise (
                ArgumentException(
                    "tmux sets the first window's environment for the whole session; put it in the session's Environment.",
                    paramName
                )
            )
        | _ -> ()

        // Checked before anything is created, so a bad size cannot leave half a session behind.
        for window in spec.Windows do
            for split in window.Splits do
                validatePaneSize paramName split.Size

        NewSessionRequest(
            Name = spec.Name,
            WindowName = (first |> Option.bind _.Name |> Option.toObj),
            Command = (first |> Option.bind _.Command |> Option.toObj),
            StartDirectory = (firstDirectory |> Option.orElse spec.Directory |> Option.toObj),
            Environment = environment spec.Environment
        )

    let populateSession (cancellationToken: CancellationToken) (spec: SessionSpec) (session: LibTmux.Session) =
        backgroundTask {
            match spec.Windows with
            | first :: rest ->
                let! panes = session.GetPanesAsync(cancellationToken)
                do! splitAll cancellationToken panes[0] first.Splits

                for window in rest do
                    let! created =
                        session.CreateWindowAsync(
                            NewWindowRequest(
                                Name = Option.toObj window.Name,
                                Command = Option.toObj window.Command,
                                StartDirectory = Option.toObj window.Directory,
                                Environment = environment window.Environment
                            ),
                            cancellationToken
                        )

                    let! panes = created.GetPanesAsync(cancellationToken)
                    do! splitAll cancellationToken panes[0] window.Splits
            | [] -> ()

            return! session.RefreshAsync(cancellationToken)
        }

[<RequireQualifiedAccess>]
module Server =
    let createOwned (cancellationToken: CancellationToken) (options: ServerConnectionOptions) =
        LibTmux.Server.CreateOwnedAsync(options, cancellationToken)

    let connect (cancellationToken: CancellationToken) (options: ServerConnectionOptions) =
        LibTmux.Server.ConnectAsync(options, cancellationToken)

    let sessions (server: LibTmux.Server) =
        Query<LibTmux.Session>.Create(server, QueryTarget.Session, None, None)

    let windows (server: LibTmux.Server) =
        Query<LibTmux.Window>.Create(server, QueryTarget.Window, None, None)

    let panes (server: LibTmux.Server) =
        Query<LibTmux.Pane>.Create(server, QueryTarget.Pane, None, None)

    let clients (server: LibTmux.Server) =
        Query<LibTmux.Client>.Create(server, QueryTarget.Client, None, None)

    let within (timeout: TimeSpan) (server: LibTmux.Server) = server.Within(timeout)

    let newSession (cancellationToken: CancellationToken) (spec: SessionSpec) (server: LibTmux.Server) =
        let request = SpecMapping.validateSessionSpec (nameof spec) spec

        backgroundTask {
            let! session = server.CreateSessionAsync(request, cancellationToken)
            return! SpecMapping.populateSession cancellationToken spec session
        }

    let newOwnedSession (cancellationToken: CancellationToken) (spec: SessionSpec) (server: LibTmux.Server) =
        let request = SpecMapping.validateSessionSpec (nameof spec) spec

        backgroundTask {
            let! scope = server.CreateOwnedSessionAsync(request, cancellationToken)

            try
                let! refreshed = SpecMapping.populateSession cancellationToken spec scope.Value
                return new OwnedSessionScope(refreshed)
            with primary ->
                try
                    do! scope.DisposeAsync()
                with cleanup ->
                    CleanupFailure.attach primary cleanup

                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(primary).Throw()
                return Unchecked.defaultof<OwnedSessionScope>
        }

    let capture (cancellationToken: CancellationToken) depth (server: LibTmux.Server) =
        server.CaptureSnapshotAsync(depth, cancellationToken)

    let tryFindSession (cancellationToken: CancellationToken) (id: SessionId) (server: LibTmux.Server) =
        backgroundTask {
            let! session = server.FindSessionAsync(id, cancellationToken)
            return Option.ofObj session
        }

    let tryFindSessionByName (cancellationToken: CancellationToken) (name: string) (server: LibTmux.Server) =
        backgroundTask {
            let! session = server.FindSessionAsync(name, cancellationToken)
            return Option.ofObj session
        }

    let tryFindWindow (cancellationToken: CancellationToken) id (server: LibTmux.Server) =
        backgroundTask {
            let! window = server.FindWindowAsync(id, cancellationToken)
            return Option.ofObj window
        }

    let tryFindPane (cancellationToken: CancellationToken) id (server: LibTmux.Server) =
        backgroundTask {
            let! pane = server.FindPaneAsync(id, cancellationToken)
            return Option.ofObj pane
        }

    let tryFindClient (cancellationToken: CancellationToken) name (server: LibTmux.Server) =
        ArgumentException.ThrowIfNullOrWhiteSpace(name, nameof name)

        backgroundTask {
            let! clients = server.GetClientsAsync(cancellationToken)
            return clients |> Seq.tryFind (fun client -> client.Name = name)
        }

[<RequireQualifiedAccess>]
module Session =
    let windows (session: LibTmux.Session) =
        Query<LibTmux.Window>.Create(session.Server, QueryTarget.Window, Some session.Id, None)

    let panes (session: LibTmux.Session) =
        Query<LibTmux.Pane>.Create(session.Server, QueryTarget.Pane, Some session.Id, None)

    let activePane (cancellationToken: CancellationToken) (session: LibTmux.Session) =
        session.GetActivePaneAsync(cancellationToken)

    let holdWaitClient (cancellationToken: CancellationToken) (session: LibTmux.Session) =
        session.HoldWaitClientAsync(cancellationToken)

    let rename (cancellationToken: CancellationToken) (name: string) (session: LibTmux.Session) =
        session.RenameAsync(name, cancellationToken)

    let kill (cancellationToken: CancellationToken) (session: LibTmux.Session) =
        session.KillAsync(cancellationToken = cancellationToken)

    let newWindow (cancellationToken: CancellationToken) (request: NewWindowRequest) (session: LibTmux.Session) =
        session.CreateWindowAsync(request, cancellationToken)

    let newWindowNamed (cancellationToken: CancellationToken) (name: string) (session: LibTmux.Session) =
        session.CreateWindowAsync(name, cancellationToken)

    let newWindowWith (cancellationToken: CancellationToken) (spec: WindowSpec) (session: LibTmux.Session) =
        for split in spec.Splits do
            SpecMapping.validatePaneSize (nameof spec) split.Size

        backgroundTask {
            let! created =
                session.CreateWindowAsync(
                    NewWindowRequest(
                        Name = Option.toObj spec.Name,
                        Command = Option.toObj spec.Command,
                        StartDirectory = Option.toObj spec.Directory,
                        Environment = SpecMapping.environment spec.Environment
                    ),
                    cancellationToken
                )

            if spec.Splits.IsEmpty then
                return created
            else
                let! panes = created.GetPanesAsync(cancellationToken)
                do! SpecMapping.splitAll cancellationToken panes[0] spec.Splits
                return! created.RefreshAsync(cancellationToken)
        }

[<RequireQualifiedAccess>]
module Window =
    let placementKey window = Placement.key window

    let panes (window: LibTmux.Window) =
        let struct (session, windowIndex) = window.PlacementScope()

        match Option.ofNullable session, Option.ofNullable windowIndex with
        | Some sessionId, Some index ->
            Query<LibTmux.Pane>.Create(window.Server, QueryTarget.Pane, Some sessionId, Some window.Id, index)
        | Some sessionId, None ->
            Query<LibTmux.Pane>.Create(window.Server, QueryTarget.Pane, Some sessionId, Some window.Id)
        | None, _ -> Query<LibTmux.Pane>.Create(window.Server, QueryTarget.Pane, None, Some window.Id)

    let activePane (cancellationToken: CancellationToken) (window: LibTmux.Window) =
        window.GetActivePaneAsync(cancellationToken)

    let rename (cancellationToken: CancellationToken) (name: string) (window: LibTmux.Window) =
        window.RenameAsync(name, cancellationToken)

    let select (cancellationToken: CancellationToken) (window: LibTmux.Window) = window.SelectAsync(cancellationToken)

    let kill (cancellationToken: CancellationToken) (window: LibTmux.Window) =
        window.KillAsync(cancellationToken = cancellationToken)

    let setLayout (cancellationToken: CancellationToken) (layout: Layout) (window: LibTmux.Window) =
        let name = Layout.toTmux (nameof layout) layout
        window.SelectLayoutAsync(SelectLayoutRequest(Layout = name), cancellationToken)

    let resize (cancellationToken: CancellationToken) (request: ResizeWindowRequest) (window: LibTmux.Window) =
        window.ResizeAsync(request, cancellationToken)

    let resizeTo
        (cancellationToken: CancellationToken)
        (width: int option)
        (height: int option)
        (window: LibTmux.Window)
        =
        window.ResizeAsync(
            ResizeWindowRequest(Width = Option.toNullable width, Height = Option.toNullable height),
            cancellationToken
        )

    let move (cancellationToken: CancellationToken) (request: MoveWindowRequest) (window: LibTmux.Window) =
        window.MoveAsync(request, cancellationToken)

[<RequireQualifiedAccess>]
module Pane =
    let currentPath (pane: LibTmux.Pane) = Option.ofObj pane.CurrentPath
    let currentCommand (pane: LibTmux.Pane) = Option.ofObj pane.CurrentCommand

    let capture (cancellationToken: CancellationToken) request (pane: LibTmux.Pane) =
        pane.CaptureAsync(request, cancellationToken)

    let captureVisible (cancellationToken: CancellationToken) (pane: LibTmux.Pane) =
        pane.CaptureAsync(CapturePaneRequest(), cancellationToken)

    let readSince (cancellationToken: CancellationToken) (position: PaneOutputPosition option) (pane: LibTmux.Pane) =
        pane.ReadOutputSinceAsync(Option.toObj position, cancellationToken)

    let findOnScreen (cancellationToken: CancellationToken) search (pane: LibTmux.Pane) =
        backgroundTask {
            let! row = pane.FindOnScreenAsync(ScreenSearch.toCore search, cancellationToken)
            return Option.ofNullable row
        }

    let waitForText (cancellationToken: CancellationToken) (timeout: TimeSpan) (text: string) (pane: LibTmux.Pane) =
        pane.WaitForTextAsync(text, timeout, cancellationToken)

    let waitFor (cancellationToken: CancellationToken) (request: PaneWaitRequest) (pane: LibTmux.Pane) =
        pane.WaitForTextAsync(request, cancellationToken)

    let sendAndWait
        (cancellationToken: CancellationToken)
        (timeout: TimeSpan)
        (line: string)
        (text: string)
        (pane: LibTmux.Pane)
        =
        pane.SendTextAndWaitAsync(line, text, timeout, cancellationToken)

    let sendAndWaitFor
        (cancellationToken: CancellationToken)
        (keys: SendKeysRequest)
        (request: PaneWaitRequest)
        (pane: LibTmux.Pane)
        =
        pane.SendKeysAndWaitAsync(keys, request, cancellationToken)

    let waitUntil
        (cancellationToken: CancellationToken)
        (timeout: TimeSpan)
        (condition: IReadOnlyList<string> -> bool)
        (pane: LibTmux.Pane)
        =
        pane.WaitUntilAsync(Func<_, _> condition, timeout, cancellationToken)

    let run (cancellationToken: CancellationToken) (timeout: TimeSpan) (command: string) (pane: LibTmux.Pane) =
        pane.RunAsync(command, timeout, cancellationToken)

    let sendLine (cancellationToken: CancellationToken) (line: string) (pane: LibTmux.Pane) =
        pane.SendTextAsync(line, true, cancellationToken)

    let sendText (cancellationToken: CancellationToken) (text: string) (pane: LibTmux.Pane) =
        pane.SendTextAsync(text, false, cancellationToken)

    let sendEnter (cancellationToken: CancellationToken) (pane: LibTmux.Pane) = pane.SendEnterAsync(cancellationToken)

    let pressKey (cancellationToken: CancellationToken) (key: Key) (pane: LibTmux.Pane) =
        let name = Key.toTmux (nameof key) key
        pane.SendKeysAsync(SendKeysRequest(Text = name, Enter = false), cancellationToken)

    let sendKeys (cancellationToken: CancellationToken) request (pane: LibTmux.Pane) =
        pane.SendKeysAsync(request, cancellationToken)

    let split (cancellationToken: CancellationToken) request (pane: LibTmux.Pane) =
        pane.SplitAsync(request, cancellationToken)

    let splitWith (cancellationToken: CancellationToken) (spec: SplitSpec) (pane: LibTmux.Pane) =
        SpecMapping.validatePaneSize (nameof spec) spec.Size
        pane.SplitAsync(SpecMapping.toSplitRequest spec, cancellationToken)

    let select (cancellationToken: CancellationToken) (pane: LibTmux.Pane) =
        pane.SelectAsync(cancellationToken = cancellationToken)

    let kill (cancellationToken: CancellationToken) (pane: LibTmux.Pane) =
        pane.KillAsync(cancellationToken = cancellationToken)

    let setTitle (cancellationToken: CancellationToken) (title: string) (pane: LibTmux.Pane) =
        pane.SetTitleAsync(title, cancellationToken)

    let resize (cancellationToken: CancellationToken) (request: ResizePaneRequest) (pane: LibTmux.Pane) =
        pane.ResizeAsync(request, cancellationToken)

    let resizeTo
        (cancellationToken: CancellationToken)
        (width: PaneSize option)
        (height: PaneSize option)
        (pane: LibTmux.Pane)
        =
        SpecMapping.validatePaneSize (nameof width) width
        SpecMapping.validatePaneSize (nameof height) height

        pane.ResizeAsync(
            ResizePaneRequest(Width = SpecMapping.toTmuxSize width, Height = SpecMapping.toTmuxSize height),
            cancellationToken
        )

    let swap (cancellationToken: CancellationToken) (request: SwapPaneRequest) (pane: LibTmux.Pane) =
        pane.SwapAsync(request, cancellationToken)

    let respawn (cancellationToken: CancellationToken) (request: RespawnRequest) (pane: LibTmux.Pane) =
        pane.RespawnAsync(request, cancellationToken)

    let clearHistory (cancellationToken: CancellationToken) (pane: LibTmux.Pane) =
        pane.ClearHistoryAsync(cancellationToken = cancellationToken)

[<RequireQualifiedAccess>]
module OwnedProgram =
    let spawn (cancellationToken: CancellationToken) (options: ProgramOptions) (server: LibTmux.Server) =
        server.RunProgramAsync(options, cancellationToken)

    let wait (cancellationToken: CancellationToken) (timeout: TimeSpan) (program: LibTmux.OwnedProgram) =
        program.WaitAsync(timeout, cancellationToken)

    let withProgram
        (cancellationToken: CancellationToken)
        (options: ProgramOptions)
        (work: CancellationToken -> LibTmux.OwnedProgram -> System.Threading.Tasks.Task<'T>)
        (server: LibTmux.Server)
        =
        server.WithProgramAsync(options, Func<_, _, _>(fun program token -> work token program), cancellationToken)

    let run (cancellationToken: CancellationToken) (timeout: TimeSpan) (options: ProgramOptions) server =
        withProgram cancellationToken options (fun token program -> wait token timeout program) server

[<RequireQualifiedAccess>]
module Options =
    let get (cancellationToken: CancellationToken) (key: TmuxOptionKey<'T>) (options: TmuxOptions) =
        options.GetAsync(key, cancellationToken)

    let set (cancellationToken: CancellationToken) (key: TmuxOptionKey<'T>) (value: 'T) (options: TmuxOptions) =
        options.SetAsync(key, value, cancellationToken)

    let tryGetRaw (cancellationToken: CancellationToken) (name: string) (options: TmuxOptions) =
        backgroundTask {
            let! option = options.GetAsync(name, cancellationToken)
            return Option.ofObj option
        }

    let setRaw (cancellationToken: CancellationToken) (name: string) (value: string) (options: TmuxOptions) =
        options.SetAsync(name, value, cancellationToken)

    let unset (cancellationToken: CancellationToken) (name: string) (options: TmuxOptions) =
        options.UnsetAsync(name, cancellationToken)

[<RequireQualifiedAccess>]
module Chain =
    let start (server: LibTmux.Server) = server.Chain()

    let newWindow (session: LibTmux.Session) (name: string) (chain: TmuxChain) =
        // The id is the session's only on the server it was read from.
        chain.Then(
            TmuxCommand(
                "new-window",
                [| "-t"; session.Id.ToString() + ":"; "-n"; name |],
                RequiredGeneration = Nullable session.Generation
            )
        )

    let splitLeftRight (chain: TmuxChain) = chain.Then("split-window", "-h")

    let splitTopBottom (chain: TmuxChain) = chain.Then("split-window", "-v")

    let sendLine (line: string) (chain: TmuxChain) =
        ArgumentNullException.ThrowIfNull line
        chain.Then("send-keys", "-l", "--", line + "\r")

    let setLayout (layout: Layout) (chain: TmuxChain) =
        let name = Layout.toTmux (nameof layout) layout
        chain.Then(TmuxCommand("select-layout", [| name |], ChecksLayout = true))

    let add (command: TmuxCommand) (chain: TmuxChain) = chain.Then(command)

    let run (cancellationToken: CancellationToken) (chain: TmuxChain) = chain.ExecuteAsync(cancellationToken)
