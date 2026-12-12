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

                let program =
                    { ProgramSpec.create "/bin/sh" with
                        Arguments = [ "-c"; "printf 'program ready\\n'; exit 7" ]
                    }

                let! programOk =
                    task {
                        try
                            let! outcome =
                                scope.Server
                                |> Program.run CancellationToken.None (Some(TimeSpan.FromSeconds 10.)) program

                            match outcome.Exit with
                            | ProgramExit.Exited 7 -> return List.contains "program ready" outcome.Screen
                            | _ -> return false
                        with :? TmuxVersionTooLowException as error when
                            error.Dispatch = TmuxDispatchState.NotDispatched
                            && not (error.ActualVersion.IsAtLeast(TmuxVersion("3.7")))
                            && String.Equals(error.CapabilityId, "owned-terminal-program", StringComparison.Ordinal) ->
                            return true
                    }

                // FSharp.Core's Result prints itself with printf, which NativeAOT
                // rejects, so trimmed code reads cardinality as an option.
                let! sole =
                    scope.Server |> Server.sessions |> Query.tryExactlyOne CancellationToken.None

                let! atMost =
                    scope.Server |> Server.sessions |> Query.atMostOne CancellationToken.None

                let agree =
                    match sole, atMost, captured.Sessions |> Seq.tryExactlyOne with
                    | Some live, Some bounded, Some local -> live.Id.Equals(local.Id) && bounded.Id.Equals(local.Id)
                    | _ -> false

                Console.WriteLine(
                    "panes "
                    + commands.Length.ToString(CultureInfo.InvariantCulture)
                    + " matched "
                    + withPane.Count.ToString(CultureInfo.InvariantCulture)
                )

                return
                    if commands.Length.Equals(1) && withPane.Count.Equals(1) && agree && programOk then
                        0
                    else
                        1
        }

    run.GetAwaiter().GetResult()
