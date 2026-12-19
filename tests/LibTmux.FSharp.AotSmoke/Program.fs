open System
open System.Globalization
open System.IO
open System.Threading
open LibTmux
open LibTmux.FSharp
open LibTmux.Testing

let private socketRoot = "/tmp/libtmux-dotnet-test"

let private testTmux () =
    let nonBlank (candidate: string | null) =
        match candidate with
        | null -> None
        | value when String.IsNullOrWhiteSpace value -> None
        | value -> Some value

    nonBlank (Environment.GetEnvironmentVariable "LIBTMUX_TEST_TMUX")
    |> Option.orElseWith (fun () -> nonBlank (Environment.GetEnvironmentVariable "LIBTMUX_TMUX"))
    |> Option.defaultValue "tmux"

let private createOptions () =
    Directory.CreateDirectory(socketRoot) |> ignore
    Environment.SetEnvironmentVariable("TMUX_TMPDIR", socketRoot)
    Environment.SetEnvironmentVariable("TMPDIR", socketRoot)

    for name in
        [
            "TMUX"
            "TMUX_PANE"
            "LIBTMUX_SOCKET"
            "LIBTMUX_SOCKET_PATH"
            "LIBTMUX_SOCKET_NAME"
        ] do
        Environment.SetEnvironmentVariable(name, null)

    let connection =
        ServerConnectionOptions(
            TmuxBinaryPath = testTmux (),
            SocketName = ("libtmux-fsharp-aot-" + Guid.NewGuid().ToString("N"))[..23],
            ConfigurationFile = "/dev/null"
        )

    TmuxTestOptions(connectionOptions = connection)

[<EntryPoint>]
let main _ =
    let run =
        task {
            if OperatingSystem.IsWindows() then
                Console.Error.WriteLine("tmux does not run on Windows.")
                return 1
            else
                use! scope =
                    TmuxTestFactory().CreateHierarchyAsync(createOptions (), CancellationToken.None)

                let! captured =
                    scope.Server |> Server.capture CancellationToken.None SnapshotDepth.Panes

                let commands = captured.Panes |> Seq.choose Pane.currentCommand |> Seq.toList

                // Portable filters bind catalog accessors, so trimming keeps them.
                let withPane =
                    captured.Sessions
                    |> Query.matching (
                        Filter.allOf
                            [
                                SessionFields.name |> Filter.containsIgnoreCase ""
                                PaneFields.currentCommand
                                |> Filter.matches "."
                                |> Filter.any WindowFields.panes
                                |> Filter.any SessionFields.windows
                            ]
                    )

                // Direct pattern matching on Result<_, CardinalityError> avoids
                // FSharp.Core's reflection-based printf formatter and works under NativeAOT.
                let! sole =
                    scope.Server |> Server.sessions |> Query.tryExactlyOne CancellationToken.None

                let! atMost =
                    scope.Server |> Server.sessions |> Query.atMostOne CancellationToken.None

                let! oneLive =
                    scope.Server |> Server.sessions |> Query.exactlyOne CancellationToken.None

                let! emptyLive =
                    scope.Server
                    |> Server.sessions
                    |> Query.where (SessionFields.name |> Filter.eq "__no_such_session__")
                    |> Query.exactlyOne CancellationToken.None

                let! _extra =
                    scope.Server
                    |> Server.newSession CancellationToken.None (SessionSpec.named "aot-extra")

                let! multiLive =
                    scope.Server |> Server.sessions |> Query.exactlyOne CancellationToken.None

                let! bothSessions =
                    scope.Server |> Server.sessions |> Query.list CancellationToken.None

                let resultAgree =
                    match
                        oneLive,
                        emptyLive,
                        multiLive,
                        Selection.exactlyOne withPane,
                        Selection.exactlyOne (Seq.empty<LibTmux.Session>),
                        Selection.exactlyOne bothSessions
                    with
                    | Ok liveOne,
                      Error NoMatches,
                      Error MultipleMatches,
                      Ok localOne,
                      Error NoMatches,
                      Error MultipleMatches ->
                        liveOne.Id.Equals(scope.Session.Id) && localOne.Id.Equals(scope.Session.Id)
                    | _ -> false

                let agree =
                    resultAgree
                    && match
                        sole,
                        atMost,
                        Selection.tryExactlyOne withPane,
                        Selection.atMostOne captured.Sessions,
                        captured.Sessions |> Seq.tryExactlyOne
                       with
                       | Some live, Some bounded, Some filtered, Some localAtMost, Some local ->
                           live.Id.Equals(local.Id)
                           && bounded.Id.Equals(local.Id)
                           && filtered.Id.Equals(local.Id)
                           && localAtMost.Id.Equals(local.Id)
                       | _ -> false

                let shapes =
                    match ScreenSearch.Text "aot" with
                    | ScreenSearch.Text _ ->
                        ignore (Window.placementKey scope.Window)
                        true
                    | _ -> false

                Console.WriteLine(
                    "panes "
                    + commands.Length.ToString(CultureInfo.InvariantCulture)
                    + " matched "
                    + withPane.Count.ToString(CultureInfo.InvariantCulture)
                )

                return
                    if commands.Length.Equals(1) && withPane.Count.Equals(1) && agree && shapes then
                        0
                    else
                        1
        }

    run.GetAwaiter().GetResult()
