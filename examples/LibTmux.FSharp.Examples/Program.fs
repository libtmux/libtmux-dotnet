open System
open System.IO
open System.Reflection
open System.Threading
open System.Threading.Tasks
open LibTmux
open LibTmux.FSharp
open LibTmux.Testing
open LibTmux.FSharp.Examples

let private exactlyOne label source =
    source
    |> Selection.exactlyOne
    |> Result.defaultWith (fun error -> failwithf "%s: %A" label error)

let private verifyPackedAssembly () =
    if Environment.GetEnvironmentVariable("LIBTMUX_FSHARP_EXPECT_PACKED") = "1" then
        let assembly = typeof<Filter<Pane>>.Assembly

        let expected =
            Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>()
            |> Seq.find (fun attribute -> attribute.Key = "ExpectedPackageVersion")
            |> _.Value
            |> Option.ofObj
            |> Option.defaultWith (fun () -> failwith "The example has no expected package version.")

        let version =
            assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            |> Option.ofObj
            |> Option.defaultWith (fun () -> failwith "The F# package has no informational version.")
            |> _.InformationalVersion

        let cache =
            Environment.GetEnvironmentVariable("NUGET_PACKAGES")
            |> Option.ofObj
            |> Option.filter (String.IsNullOrWhiteSpace >> not)
            |> Option.defaultWith (fun () -> failwith "Set NUGET_PACKAGES to an isolated cache.")

        let restored =
            Directory.EnumerateFiles(
                Path.Combine(cache, "libtmux.fsharp", expected, "lib"),
                "LibTmux.FSharp.dll",
                SearchOption.AllDirectories
            )

        let loaded = File.ReadAllBytes(assembly.Location)

        let exactVersion =
            version = expected
            || version.StartsWith(expected + "+", StringComparison.Ordinal)

        if
            assembly.GetName().Name <> "LibTmux.FSharp"
            || not exactVersion
            || restored |> Seq.exists (fun path -> File.ReadAllBytes(path) = loaded) |> not
        then
            failwith "The F# example did not load the expected packed LibTmux.FSharp assembly."

let private verifyBoundedCleanupAsync (cancellationToken: CancellationToken) =
    task {
        let mutable started = 0
        let mutable active = 0
        let failure = InvalidOperationException("expected bounded worker failure")

        let failingWork (_: CancellationToken) value =
            task {
                Interlocked.Increment(&started) |> ignore
                Interlocked.Increment(&active) |> ignore

                try
                    do! Task.Yield()

                    if value <= 2 then
                        raise failure

                    return value
                finally
                    Interlocked.Decrement(&active) |> ignore
            }

        let failing =
            GuideSnippets.boundedMapAsync 2 cancellationToken failingWork [ 1; 2; 3; 4 ]

        let mutable observedFailure = false

        try
            let! _ = failing.WaitAsync(TimeSpan.FromMilliseconds 750., cancellationToken)
            ()
        with :? InvalidOperationException as error when obj.ReferenceEquals(error, failure) ->
            observedFailure <- true

        if not observedFailure || started <> 4 || active <> 0 then
            failwith "The bounded helper did not drain all workers after failure."

        use canceled = new CancellationTokenSource()
        let token = canceled.Token

        let entered =
            TaskCompletionSource<unit>(TaskCreationOptions.RunContinuationsAsynchronously)

        let held =
            TaskCompletionSource<unit>(TaskCreationOptions.RunContinuationsAsynchronously)

        let mutable cancelStarted = 0
        let mutable cancelActive = 0
        let mutable cancelMaximum = 0
        let maximumLock = obj ()

        let cancelableWork (workToken: CancellationToken) value =
            task {
                let active = Interlocked.Increment(&cancelActive)
                lock maximumLock (fun () -> cancelMaximum <- max cancelMaximum active)

                if Interlocked.Increment(&cancelStarted) = 2 then
                    entered.TrySetResult() |> ignore

                try
                    do! held.Task.WaitAsync(workToken)
                    return value
                finally
                    Interlocked.Decrement(&cancelActive) |> ignore
            }

        let pending = GuideSnippets.boundedMapAsync 2 token cancelableWork [ 1; 2; 3; 4 ]

        try
            do! entered.Task.WaitAsync(TimeSpan.FromMilliseconds 750., cancellationToken)

            if cancelStarted <> 2 || cancelMaximum <> 2 then
                failwith "The bounded helper did not hold two workers before cancellation."

            canceled.Cancel()

            let mutable observedCancellation = false

            try
                let! _ = pending.WaitAsync(TimeSpan.FromMilliseconds 750., cancellationToken)
                ()
            with :? OperationCanceledException as error when error.CancellationToken = token ->
                observedCancellation <- true

            if
                not observedCancellation
                || not pending.IsCanceled
                || cancelMaximum > 2
                || cancelActive <> 0
            then
                failwithf
                    "Bounded cancellation: observed=%b taskCanceled=%b started=%d maximum=%d active=%d status=%A"
                    observedCancellation
                    pending.IsCanceled
                    cancelStarted
                    cancelMaximum
                    cancelActive
                    pending.Status
        finally
            canceled.Cancel()
            held.TrySetCanceled(token) |> ignore
    }

// The guides name sockets and leave the root to tmux. Moving the root here
// keeps those servers away from the default socket, and clearing TMUX and any
// LIBTMUX_SOCKET* variable keeps a run started inside tmux or a configured
// shell from reaching a server it does not own.
let private testTmux () =
    let nonBlank (candidate: string | null) =
        match candidate with
        | null -> None
        | value when String.IsNullOrWhiteSpace value -> None
        | value -> Some value

    nonBlank (Environment.GetEnvironmentVariable "LIBTMUX_TEST_TMUX")
    |> Option.orElseWith (fun () -> nonBlank (Environment.GetEnvironmentVariable "LIBTMUX_TMUX"))
    |> Option.defaultValue "tmux"

let private enterSocketRoot () =
    let root = Directory.CreateTempSubdirectory "lt-"
    Environment.SetEnvironmentVariable("TMUX_TMPDIR", root.FullName)

    for name in
        [
            "TMUX"
            "TMUX_PANE"
            "LIBTMUX_SOCKET"
            "LIBTMUX_SOCKET_PATH"
            "LIBTMUX_SOCKET_NAME"
        ] do
        Environment.SetEnvironmentVariable(name, null)

    { new IDisposable with
        member _.Dispose() = root.Delete true
    }

let private runAsync () =
    task {
        verifyPackedAssembly ()
        use _socketRoot = enterSocketRoot ()
        use deadline = new CancellationTokenSource(TimeSpan.FromSeconds 10.)
        let cancellationToken = deadline.Token
        let binary = testTmux ()

        let connection =
            ServerConnectionOptions(
                SocketName = "libtmux-fsharp-example-" + Guid.NewGuid().ToString("N"),
                TmuxBinaryPath = binary
            )

        use! scope =
            TmuxTestFactory().CreateHierarchyAsync(TmuxTestOptions(connection), cancellationToken)

        // Control clients are promised from tmux 3.7 and running a command in a
        // pane from 3.4, so older daemons skip the parts that need them.
        let controlOk = scope.Server.Version.Value.IsAtLeast(TmuxVersion.Parse "3.7")
        let runOk = scope.Server.Version.Value.IsAtLeast(TmuxVersion.Parse "3.4")

        let! tour =
            if not runOk then
                Task.FromResult None
            else
                task {
                    use! owned =
                        ServerConnectionOptions(
                            SocketName = "libtmux-fsharp-tour-" + Guid.NewGuid().ToString("N"),
                            ConfigurationFile = "/dev/null",
                            TmuxBinaryPath = binary
                        )
                        |> Server.createOwned cancellationToken

                    let! _ =
                        owned.Value
                        |> Server.newSession cancellationToken (SessionSpec.running "tour" "/bin/sh")

                    return! GuideSnippets.runInShellAsync cancellationToken owned.Value
                }

        match tour with
        | None when not runOk -> printfn "SKIP README tour: needs tmux 3.4"
        | Some(true, 0, listing) when listing |> Seq.exists (fun line -> line.Contains "usr") -> ()
        | unexpected -> failwithf "The README tour did not send, wait and run: %A" unexpected

        let! ownedCommands = GuideSnippets.readOwnedPaneCommandsAsync cancellationToken

        match ownedCommands with
        | [ command ] when not (String.IsNullOrWhiteSpace command) -> ()
        | _ -> failwithf "The package README did not read one owned pane command: %A" ownedCommands

        let! ownedPaneIds, foundPaneId =
            GuideSnippets.inspectOwnedSessionAsync cancellationToken

        if
            ownedPaneIds.Length <> 2
            || not (foundPaneId |> Option.exists (fun id -> List.contains id ownedPaneIds))
        then
            failwith "The getting-started guide did not find its new pane."

        let! captured = scope.Server |> Server.capture cancellationToken SnapshotDepth.Panes

        let command =
            captured.Panes
            |> Seq.choose Pane.currentCommand
            |> exactlyOne "captured pane command"

        let! guideCommands =
            GuideSnippets.readPaneCommandsAsync cancellationToken scope.Server

        if guideCommands |> List.contains command |> not then
            failwith "The getting-started guide did not read the captured pane command."

        let! guideMatches =
            GuideSnippets.readMatchingSessionNamesAsync [ command ] cancellationToken scope.Server

        if guideMatches |> List.isEmpty then
            failwith "The capture-and-filter guide did not match the owned session."

        let! _ = GuideSnippets.readEditorSessionNamesAsync cancellationToken scope.Server

        let chainOutput = GuideSnippets.readChainOutputAsync cancellationToken scope.Server

        let! chained = chainOutput

        if chained <> [ "fsharp-chain-first"; "fsharp-chain-second" ] then
            failwith "The chaining guide did not preserve command order."

        let! built = GuideSnippets.buildWorkspaceAsync cancellationToken scope.Server

        if built <> ("build", [ "editor"; "logs" ]) then
            failwithf "The workspace guide built %A." built

        match! GuideSnippets.readSessionNamesAsync cancellationToken scope.Server with
        | Ok names when names |> List.contains scope.Session.Name -> ()
        | other -> failwithf "The retry guide read %A." other

        if scope.Server.Version.Value.IsAtLeast(TmuxVersion.Parse "3.4") then
            let! greeting = GuideSnippets.greetingAsync cancellationToken

            if greeting <> [ "hello" ] then
                failwithf "The testing guide read %A." greeting
        else
            printfn "SKIP testing guide: running a command in a pane needs tmux 3.4"

        let ciOptions = GuideSnippets.testOptionsWith binary

        do!
            task {
                use! ciScope = TmuxTestFactory().CreateServerAsync(ciOptions, cancellationToken)

                if
                    ciScope.Server.ConnectionOptions.SocketName
                    <> ciOptions.ConnectionOptions.SocketName
                then
                    failwith "The CI test options did not reach the test server."
            }

        let! history, stage, _ =
            GuideSnippets.tuneAsync cancellationToken scope.Session scope.Window

        if history <> 50_000 || stage <> "build" then
            failwithf "The typed option guide read back %d and %s." history stage

        let! settings =
            GuideSnippets.inspectCoreSettingsAsync cancellationToken scope.Server scope.Session

        match settings.Rendered with
        | Some [ rendered ] when
            settings.StatusKeys = [ "vi", true ]
            && settings.Alias = Some "fsharp-window=new-window"
            && settings.HookIndexes = [ 3 ]
            && settings.Variable = Some "ready"
            && rendered.StartsWith("fsharp-", StringComparison.Ordinal)
            ->
            printfn "Core interop: command-alias[40], inherited status-keys=vi, hook[3], %s" rendered
        | _ -> failwithf "The core interop guide observed %A." settings

        let! operations =
            GuideSnippets.exerciseCoreOperationsAsync
                cancellationToken
                scope.Server
                scope.Session
                scope.Window
                scope.Pane

        if
            operations.Moved.Id <> scope.Window.Id
            || operations.Moved.Index <> 3
            || operations.Remaining.Count <> 1
            || operations.Remaining[0].Id <> scope.Window.Id
            || operations.LaidOut.Id <> scope.Window.Id
            || operations.Resized.Id <> operations.Split.Id
            || operations.Resized.Height < 1
            || operations.Buffer <> "fsharp-ready"
            || operations.InModeWhileCopying <> "1"
            || operations.InModeAfter <> "0"
        then
            failwith "The core operations guide did not link, move, lay out, buffer and copy as shown."

        let! input = GuideSnippets.exerciseWindowInputAsync cancellationToken scope.Session

        let literal (command: string list) = List.contains "-l" command

        match input.Literal, input.KeyName, input.TextThenEnter with
        | [ typed ], [ pressed ], [ text; enter ] when
            input.Window.Name = "fsharp-input"
            && input.Panes = 1
            && literal typed
            && not (literal pressed)
            && literal text
            && not (literal enter)
            && List.last enter = "Enter"
            ->
            ()
        | _ -> failwithf "The window input guide built %A." input

        let encodedFilter = GuideSnippets.encodeEditorPaneFilter ()
        let decodedFilter = GuideSnippets.decodeFilter encodedFilter

        if
            decodedFilter
            <> Filter.toDocument (Filter.oneOf [ "nvim"; "vim" ] PaneFields.currentCommand)
        then
            failwith "The JSON guide did not round trip the portable filter."

        let firstTwoEntered =
            TaskCompletionSource<unit>(TaskCreationOptions.RunContinuationsAsynchronously)

        let mutable entered = 0
        let mutable inFlight = 0
        let mutable maximumInFlight = 0
        let maximumLock = obj ()

        let recordMaximum value =
            lock maximumLock (fun () -> maximumInFlight <- max maximumInFlight value)

        let work (token: CancellationToken) (value: int) =
            task {
                let active = Interlocked.Increment(&inFlight)
                recordMaximum active

                if Interlocked.Increment(&entered) = 2 then
                    firstTwoEntered.TrySetResult() |> ignore

                do! firstTwoEntered.Task.WaitAsync(token)
                Interlocked.Decrement(&inFlight) |> ignore
                return value * value
            }

        let! squared = GuideSnippets.boundedMapAsync 2 cancellationToken work [ 1; 2; 3; 4 ]

        if squared <> [ 1; 4; 9; 16 ] || maximumInFlight <> 2 then
            failwith "The bounded-concurrency guide did not preserve its bound and input order."

        do! verifyBoundedCleanupAsync cancellationToken

        let! captures =
            GuideSnippets.capturePanesBoundedAsync 2 cancellationToken captured.Panes

        if captures.Length <> captured.Panes.Count then
            failwith "The bounded capture guide did not complete every pane read."

        let native =
            captured.Panes
            |> Seq.filter (fun pane -> Pane.currentCommand pane = Some command)
            |> Seq.toArray

        let portable =
            captured.Panes |> Query.matching (Filter.eq command PaneFields.currentCommand)

        if
            portable.Count <> native.Length
            || portable
               |> Seq.exists2 (fun (left: Pane) (right: Pane) -> left.Id <> right.Id) native
        then
            failwith "The portable filter did not match the native captured-pane query."

        let! watchedPane =
            scope.Pane
            |> Pane.split cancellationToken (SplitPaneRequest(Command = "/bin/sh"))

        if controlOk then
            // The async guide runs a command in a shell of its own.
            let! shell =
                scope.Pane
                |> Pane.split cancellationToken (SplitPaneRequest(Command = "/bin/sh"))

            let! _ =
                shell
                |> Pane.sendAndWait cancellationToken (TimeSpan.FromSeconds 10.) "echo ready" "ready"

            let! ran =
                Async.StartAsTask(GuideSnippets.runInAsync shell "exit 3", cancellationToken = cancellationToken)

            if ran <> "exited 3" then
                failwithf "The async guide did not report the command's exit status: %s" ran

            let! watcher = scope.Session |> Control.enterSession cancellationToken

            let! watched =
                watcher
                |> Control.useSession (fun control ->
                    task {
                        let reading =
                            GuideSnippets.readPaneUntilAsync cancellationToken "watched" watchedPane control

                        do! watchedPane |> Pane.sendLine cancellationToken "printf 'watch''ed\\n'"

                        return! reading
                    })

            if not (watched.Contains "watched") then
                failwithf "The pane watch guide did not read the pane's output: %A" watched

            let! observed =
                scope.Server
                |> Control.withSession cancellationToken (fun control ->
                    task {
                        let events = GuideSnippets.readUntilTerminalAsync cancellationToken control
                        do! scope.Server.KillAsync(cancellationToken)
                        return! events
                    })

            match List.tryLast observed with
            | Some(:? TmuxExitEvent) -> ()
            | _ -> failwith "The control-mode guide did not observe tmux exiting."
        else
            printfn "SKIP async guide and control-mode guides: need tmux 3.7"

        // The READMEs quote these two blocks. They get a server and a deadline
        // of their own, so they cannot spend what the steps above are bound by.
        use readmeDeadline = new CancellationTokenSource(TimeSpan.FromSeconds 30.)
        let readmeToken = readmeDeadline.Token

        use! readmeServer =
            ServerConnectionOptions(
                SocketName = "libtmux-fsharp-readme-" + Guid.NewGuid().ToString("N"),
                ConfigurationFile = "/dev/null",
                TmuxBinaryPath = binary
            )
            |> Server.createOwned readmeToken

        let! readmeSession =
            readmeServer.Value
            |> Server.newSession readmeToken (SessionSpec.running "readme" "/bin/sh")

        let! readmePane = readmeSession |> Session.activePane readmeToken
        let! shells = GuideSnippets.shellPanesAsync readmeToken readmeServer.Value

        if shells.Count <> 1 then
            failwithf "The README examples did not list one shell: %d." shells.Count

        if scope.Server.Version.Value.IsAtLeast(TmuxVersion.Parse "3.4") then
            let! exited = GuideSnippets.exitStatusAsync readmeToken readmePane

            match exited with
            | Some(3, [ "ok" ]) -> ()
            | unexpected -> failwithf "The README example did not run to exit status 3: %A" unexpected
        else
            printfn "SKIP README run example: running a command in a pane needs tmux 3.4"

        if scope.Server.Version.Value.IsAtLeast(TmuxVersion.Parse "3.6") then
            let! program = GuideSnippets.programExitAsync readmeToken readmeServer.Value

            match program with
            | Some 3 -> ()
            | unexpected -> failwithf "The README example did not run its program to exit status 3: %A" unexpected

            let! signaled =
                GuideSnippets.programOptionsAndTerminateAsync readmeToken readmeServer.Value

            match signaled with
            | "TERM", [ "hi" ] -> ()
            | unexpected -> failwithf "The F# options/terminate example returned unexpected result: %A" unexpected
        else
            printfn "SKIP README program example: running a program from its arguments needs tmux 3.6"

        printfn "PASS F# snapshot and portable query example"
    }

[<EntryPoint>]
let main _ =
    if OperatingSystem.IsWindows() then
        Console.Error.WriteLine("The F# tmux example requires tmux on Linux or macOS.")
        1
    else
        (runAsync ()).GetAwaiter().GetResult()
        0
