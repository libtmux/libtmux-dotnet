namespace LibTmux.FSharp.Tests

open System
open System.Collections.Generic
open System.Text
open System.Threading
open System.Threading.Tasks
open LibTmux
open LibTmux.Internal
open LibTmux.FSharp
open Xunit

module AbsentEntity =
    /// What tmux answers for a target it cannot resolve: its own fields
    /// resolve and every entity field is empty.
    let reply (arguments: string array) =
        let guarded = "17:29\n"

        match Array.tryFindIndexBack ((=) "-t") arguments with
        | Some index when index + 1 < arguments.Length ->
            let command =
                match arguments.[index + 1].[0] with
                | '@' -> "list-windows"
                | '%' -> "list-panes"
                | _ -> "list-sessions"

            let projection = FormatProjection.Create(command, TmuxVersion.Parse "3.3a")

            let value (name: string) =
                match name with
                | "pid" -> "17"
                | "start_time" -> "29"
                | _ -> ""

            guarded
            + (projection.Fields
               |> Seq.map (fun field -> value field.WireName + FormatProjection.RowSeparator)
               |> String.concat "")
            + "\n"
        | _ -> guarded

module ContractTests =
    let private versionReply (arguments: string array) =
        let output = Encoding.UTF8.GetBytes("tmux 3.7\n")

        Task.FromResult(
            TmuxCommandResult(
                arguments,
                0,
                ReadOnlyMemory<byte>(output),
                ReadOnlyMemory<byte>.Empty,
                [| "tmux 3.7" |],
                [||]
            )
        )

    [<Fact>]
    let ``exactlyOne rejects null sequence`` () =
        Assert.Throws<ArgumentNullException>(fun () -> Selection.exactlyOne (Unchecked.defaultof<seq<int>>) |> ignore)
        |> ignore

    [<Fact>]
    let ``exactlyOne distinguishes cardinality and stops after two matches`` () =
        Assert.Equal<Result<int, CardinalityError>>(Error NoMatches, Selection.exactlyOne Seq.empty)
        Assert.Equal<Result<int, CardinalityError>>(Ok 42, Selection.exactlyOne [ 42 ])
        let mutable disposed = false

        let source =
            seq {
                try
                    yield 1
                    yield 2
                    failwith "A third element must never be requested."
                finally
                    disposed <- true
            }

        Assert.Equal<Result<int, CardinalityError>>(Error MultipleMatches, Selection.exactlyOne source)
        Assert.True disposed

    [<Fact>]
    let ``tryExactlyOne and atMostOne handle cardinality and dispose after two elements`` () =
        Assert.Equal<int option>(None, Selection.tryExactlyOne Seq.empty)
        Assert.Equal<int option>(Some 42, Selection.tryExactlyOne [ 42 ])
        Assert.Equal<int option>(None, Selection.atMostOne Seq.empty)
        Assert.Equal<int option>(Some 42, Selection.atMostOne [ 42 ])

        let mutable tryDisposed = false
        let mutable atMostDisposed = false

        let twoItems onDispose =
            seq {
                try
                    yield 1
                    yield 2
                    failwith "A third element must never be requested."
                finally
                    onDispose ()
            }

        Assert.Equal<int option>(None, Selection.tryExactlyOne (twoItems (fun () -> tryDisposed <- true)))
        Assert.True tryDisposed

        Assert.Throws<InvalidOperationException>(fun () ->
            Selection.atMostOne (twoItems (fun () -> atMostDisposed <- true)) |> ignore)
        |> ignore

        Assert.Throws<ArgumentNullException>(fun () ->
            Selection.tryExactlyOne (Unchecked.defaultof<seq<int>>) |> ignore)
        |> ignore

        Assert.Throws<ArgumentNullException>(fun () -> Selection.atMostOne (Unchecked.defaultof<seq<int>>) |> ignore)
        |> ignore

        Assert.True atMostDisposed

    [<Fact>]
    let ``public F# unions and placement key override ToString without reflection`` () =
        Assert.Equal("no matches", CardinalityError.NoMatches.ToString())
        Assert.Equal("multiple matches", CardinalityError.MultipleMatches.ToString())
        Assert.Equal("captured", (CaptureState.Captured 1).ToString())
        Assert.Contains("Server", (CaptureState<int>.Uncaptured("panes", SnapshotDepth.Server)).ToString())
        Assert.Contains("Sessions", (CaptureState<int>.Uncaptured("sessions", SnapshotDepth.Sessions)).ToString())
        Assert.Contains("Windows", (CaptureState<int>.Uncaptured("windows", SnapshotDepth.Windows)).ToString())
        Assert.Contains("Panes", (CaptureState<int>.Uncaptured("panes", SnapshotDepth.Panes)).ToString())
        Assert.Contains("hello", (ScreenSearch.Text "hello").ToString())
        Assert.Contains("ignore case", (ScreenSearch.TextIgnoringCase "hello").ToString())
        Assert.Contains("regex", (ScreenSearch.PosixRegex "a+").ToString())
        Assert.Contains("ignore case", (ScreenSearch.PosixRegexIgnoringCase "a+").ToString())
        Assert.Equal("continue", (StreamStep.Continue 1).ToString())
        Assert.Equal("stop", (StreamStep.Stop 1).ToString())

        let connection =
            TmuxConnection(
                ServerConnectionOptions(SocketName = "fsharp-placement-key"),
                fun _ _ -> failwith "No tmux command expected."
            )

        let generation = ServerGeneration(17, 29)
        let server = LibTmux.Server(connection, generation, "tmux 3.8")
        let fields = Dictionary<string, string | null>()
        fields["session_id"] <- "$1"
        fields["window_index"] <- "5"
        let window = LibTmux.Window(server, connection, generation, WindowId 2, fields)
        Assert.Equal("17:29:$1:5:@2", (Window.placementKey window).ToString())

    [<Fact>]
    let ``unread relations remain explicit without contacting tmux`` () =
        let server =
            LibTmux.Server.Open(ServerConnectionOptions(SocketName = "fsharp-no-io"))

        match Snapshot.relation server.Panes with
        | Uncaptured(relation, depth) ->
            Assert.Equal("panes", relation)
            Assert.Equal(SnapshotDepth.Server, depth)
        | Captured _ -> failwith "An unqueried endpoint cannot contain captured panes."

    let private readServer operation token (connection: TmuxConnection) server : Task =
        let generation = ServerGeneration(17, 29)

        match operation with
        | "sessions" -> server |> Server.sessions |> Query.list token :> Task
        | "windows" -> server |> Server.windows |> Query.list token :> Task
        | "panes" -> server |> Server.panes |> Query.list token :> Task
        | "clients" -> server |> Server.clients |> Query.list token :> Task
        | "filteredSessions" ->
            server
            |> Server.sessions
            |> Query.where (SessionFields.name |> Filter.startsWith "de")
            |> Query.list token
            :> Task
        | "sessionPanes" ->
            LibTmux.Session(server, connection, generation, SessionId 7, Dictionary<string, string>())
            |> Session.panes
            |> Query.showing (ScreenSearch.Text "a,b")
            |> Query.list token
            :> Task
        | "windowPanes" ->
            LibTmux.Window(server, connection, generation, WindowId 7, Dictionary<string, string>())
            |> Window.panes
            |> Query.whereUnsafe (UnsafeTmuxFilter "#{pane_active}")
            |> Query.list token
            :> Task
        | "tryFindSession" -> Server.tryFindSession token (SessionId 7) server
        | "tryFindWindow" -> Server.tryFindWindow token (WindowId 7) server
        | "tryFindPane" -> Server.tryFindPane token (PaneId 7) server
        | "tryFindClient" -> Server.tryFindClient token "client-7" server
        | _ -> invalidArg (nameof operation) operation

    [<Theory>]
    [<InlineData("sessions", "list-sessions", "")>]
    [<InlineData("windows", "list-windows", "-a")>]
    [<InlineData("panes", "list-panes", "-a")>]
    [<InlineData("clients", "list-clients", "")>]
    [<InlineData("filteredSessions", "list-sessions", "#{m:de*,#{session_name}}")>]
    [<InlineData("sessionPanes", "list-panes", "#{C:a#,b}")>]
    [<InlineData("windowPanes", "list-panes", "#{pane_active}")>]
    [<InlineData("tryFindSession", "display-message", "$7")>]
    [<InlineData("tryFindWindow", "display-message", "@7")>]
    [<InlineData("tryFindPane", "display-message", "%7")>]
    [<InlineData("tryFindClient", "list-clients", "")>]
    let ``server reads forward cancellation and preserve transport diagnostics`` operation command target =
        task {
            use source = new CancellationTokenSource()
            let token = source.Token

            let failure =
                TmuxOperationCanceledException("tmux client canceled", token, true, 117)

            let mutable observedToken = CancellationToken.None
            let mutable observedCommand = Array.empty<string>

            let connection =
                TmuxConnection(
                    ServerConnectionOptions(SocketName = "fsharp-lookup-cancellation"),
                    Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>
                        (fun request cancellationToken ->
                            let arguments = request.LogicalArguments |> Seq.toArray

                            if arguments = [| "-V" |] then
                                versionReply arguments
                            elif arguments |> Array.contains command then
                                observedCommand <- arguments
                                observedToken <- cancellationToken
                                Task.FromException<TmuxCommandResult>(failure)
                            else
                                Task.FromException<TmuxCommandResult>(
                                    InvalidOperationException("Unexpected tmux command.")
                                ))
                )

            let server = LibTmux.Server(connection, ServerGeneration(17, 29), "tmux 3.7")

            let! observed =
                Assert.ThrowsAsync<TmuxOperationCanceledException>(fun () ->
                    readServer operation token connection server)

            Assert.Contains(command, observedCommand)

            if target <> "" then
                Assert.Contains(target, observedCommand)

            Assert.Equal(token, observedToken)
            Assert.Same(failure, observed)
            Assert.True(observed.CommandMayHaveExecuted)
            Assert.Equal(117, observed.ClientProcessId)
        }

    [<Theory>]
    [<InlineData("tryFindSession")>]
    [<InlineData("tryFindWindow")>]
    [<InlineData("tryFindPane")>]
    [<InlineData("tryFindClient")>]
    let ``optional server lookups distinguish absence from a failed command`` operation =
        task {
            let failure = TmuxTransportException("The tmux read failed.", [| "list" |])
            let mutable failCommand = false
            let mutable reads = 0

            let connection =
                TmuxConnection(
                    ServerConnectionOptions(SocketName = "fsharp-lookup-absence"),
                    Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>(fun request _ ->
                        let arguments = request.LogicalArguments |> Seq.toArray

                        if arguments = [| "-V" |] then
                            versionReply arguments
                        else
                            reads <- reads + 1

                            if failCommand then
                                Task.FromException<TmuxCommandResult>(failure)
                            else
                                Task.FromResult(
                                    TmuxCommandResult(
                                        arguments,
                                        0,
                                        ReadOnlyMemory<byte>(Encoding.UTF8.GetBytes(AbsentEntity.reply arguments)),
                                        ReadOnlyMemory<byte>.Empty,
                                        [||],
                                        [||]
                                    )
                                ))
                )

            // tmux answers a missing ID with a successful row whose entity fields are empty.
            let server = LibTmux.Server(connection, ServerGeneration(17, 29), "tmux 3.3a")

            let! absent =
                task {
                    match operation with
                    | "tryFindSession" ->
                        let! found = Server.tryFindSession CancellationToken.None (SessionId 7) server
                        return Option.isNone found
                    | "tryFindWindow" ->
                        let! found = Server.tryFindWindow CancellationToken.None (WindowId 7) server
                        return Option.isNone found
                    | "tryFindPane" ->
                        let! found = Server.tryFindPane CancellationToken.None (PaneId 7) server
                        return Option.isNone found
                    | _ ->
                        let! found = Server.tryFindClient CancellationToken.None "client-7" server
                        return Option.isNone found
                }

            Assert.True(absent)
            Assert.Equal(1, reads)
            failCommand <- true

            let! observed =
                Assert.ThrowsAsync<TmuxTransportException>(fun () ->
                    readServer operation CancellationToken.None connection server)

            Assert.Equal(failure.Message, observed.Message)
            Assert.Equal(failure.Dispatch, observed.Dispatch)
            Assert.Equal(2, reads)
        }

    [<Fact>]
    let ``pressKey sends one key name and no Enter`` () =
        task {
            let sent = System.Collections.Concurrent.ConcurrentQueue<string array>()

            let connection =
                TmuxConnection(
                    ServerConnectionOptions(SocketName = "fsharp-press-key"),
                    Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>(fun request _ ->
                        let arguments = request.LogicalArguments |> Seq.toArray

                        if arguments = [| "-V" |] then
                            versionReply arguments
                        else
                            sent.Enqueue arguments

                            Task.FromResult(
                                TmuxCommandResult(
                                    arguments,
                                    0,
                                    ReadOnlyMemory<byte>(Encoding.UTF8.GetBytes("17:29\n")),
                                    ReadOnlyMemory<byte>.Empty,
                                    [||],
                                    [||]
                                )
                            ))
                )

            let generation = ServerGeneration(17, 29)
            let server = LibTmux.Server(connection, generation, "tmux 3.7")

            let pane =
                LibTmux.Pane(server, connection, generation, PaneId 1, Dictionary<string, string>())

            do! pane |> Pane.pressKey CancellationToken.None (Key.Ctrl 'c')

            // Each command also carries the server generation check, so look
            // for the key; a following Enter would be a second command.
            let arguments = Assert.Single(sent)
            Assert.Contains("C-c", arguments)
            Assert.DoesNotContain("-l", arguments)

            Assert.Throws<ArgumentException>(fun () ->
                pane |> Pane.pressKey CancellationToken.None (Key.Named " ") |> ignore)
            |> ignore

            Assert.Throws<ArgumentException>(fun () ->
                pane |> Pane.pressKey CancellationToken.None (Key.Named "a b") |> ignore)
            |> ignore

            Assert.Throws<ArgumentException>(fun () ->
                pane |> Pane.pressKey CancellationToken.None (Key.Ctrl '\n') |> ignore)
            |> ignore

            Assert.Throws<ArgumentException>(fun () ->
                pane |> Pane.pressKey CancellationToken.None (Key.Alt '\000') |> ignore)
            |> ignore

            Assert.Throws<ArgumentOutOfRangeException>(fun () ->
                pane |> Pane.pressKey CancellationToken.None (Key.F 0) |> ignore)
            |> ignore

            Assert.Throws<ArgumentNullException>(fun () ->
                pane
                |> Pane.pressKey CancellationToken.None (Unchecked.defaultof<Key>)
                |> ignore)
            |> ignore

            Assert.Throws<ArgumentOutOfRangeException>(fun () ->
                pane |> Pane.pressKey CancellationToken.None (Key.F 13) |> ignore)
            |> ignore
        }

    [<Fact>]
    let ``send keys keeps post-dispatch cancellation token and diagnostics`` () =
        task {
            use source = new CancellationTokenSource()
            let token = source.Token

            let failure =
                TmuxOperationCanceledException("tmux client canceled", token, true, 117)

            let dispatched =
                TaskCompletionSource<string array * CancellationToken>(
                    TaskCreationOptions.RunContinuationsAsynchronously
                )

            let reply =
                TaskCompletionSource<TmuxCommandResult>(TaskCreationOptions.RunContinuationsAsynchronously)

            let connection =
                TmuxConnection(
                    ServerConnectionOptions(SocketName = "fsharp-send-cancellation"),
                    Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>
                        (fun request cancellationToken ->
                            let arguments = request.LogicalArguments |> Seq.toArray

                            if arguments = [| "-V" |] then
                                versionReply arguments
                            elif arguments |> Array.contains "send-keys" then
                                dispatched.SetResult((arguments, cancellationToken))
                                reply.Task
                            else
                                Task.FromException<TmuxCommandResult>(
                                    InvalidOperationException("Unexpected tmux command.")
                                ))
                )

            let generation = ServerGeneration(17, 29)
            let server = LibTmux.Server(connection, generation, "tmux 3.7")

            let pane =
                LibTmux.Pane(server, connection, generation, PaneId 1, Dictionary<string, string>())

            let pending =
                pane
                |> Pane.sendKeys token (SendKeysRequest(Text = "payload", Literal = true, Enter = false))

            try
                let! (arguments, forwardedToken) =
                    dispatched.Task.WaitAsync(TimeSpan.FromSeconds(1.))

                Assert.Contains("send-keys", arguments)
                Assert.Contains("payload", arguments)
                Assert.Equal(token, forwardedToken)
                Assert.False(pending.IsCompleted)

                source.Cancel()
                reply.SetException(failure)

                let! observed = Assert.ThrowsAsync<TmuxOperationCanceledException>(fun () -> pending)
                Assert.Same(failure, observed)
                Assert.Equal(token, observed.CancellationToken)
                Assert.True(observed.CommandMayHaveExecuted)
                Assert.Equal(117, observed.ClientProcessId)
            finally
                reply.TrySetException(failure) |> ignore
        }

    [<Fact>]
    let ``send keys rejects cancellation before mutation dispatch`` () =
        task {
            use source = new CancellationTokenSource()
            let token = source.Token
            let mutable mutations = 0

            let connection =
                TmuxConnection(
                    ServerConnectionOptions(SocketName = "fsharp-send-precancelled"),
                    Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>
                        (fun request cancellationToken ->
                            let arguments = request.LogicalArguments |> Seq.toArray

                            if arguments = [| "-V" |] then
                                versionReply arguments
                            elif arguments |> Array.contains "send-keys" then
                                cancellationToken.ThrowIfCancellationRequested()
                                mutations <- mutations + 1

                                Task.FromException<TmuxCommandResult>(
                                    InvalidOperationException("A canceled request was dispatched.")
                                )
                            else
                                Task.FromException<TmuxCommandResult>(
                                    InvalidOperationException("Unexpected tmux command.")
                                ))
                )

            let generation = ServerGeneration(17, 29)
            let server = LibTmux.Server(connection, generation, "tmux 3.7")

            let pane =
                LibTmux.Pane(server, connection, generation, PaneId 1, Dictionary<string, string>())

            source.Cancel()

            let! observed =
                Assert.ThrowsAnyAsync<OperationCanceledException>(fun () ->
                    pane
                    |> Pane.sendKeys token (SendKeysRequest(Text = "payload", Literal = true, Enter = false)))

            Assert.Equal(token, observed.CancellationToken)
            Assert.Equal(0, mutations)
        }

    [<Fact>]
    let ``a blank layout name is refused before anything is sent`` () =
        let connection =
            TmuxConnection(
                ServerConnectionOptions(SocketName = "fsharp-layout"),
                Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>(fun request _ ->
                    Task.FromException<TmuxCommandResult>(InvalidOperationException("Nothing should be sent.")))
            )

        let generation = ServerGeneration(17, 32)
        let server = LibTmux.Server(connection, generation, "tmux 3.7")

        let window =
            LibTmux.Window(server, connection, generation, WindowId 3, Dictionary<string, string>())

        Assert.Throws<ArgumentNullException>(fun () ->
            window
            |> Window.setLayout CancellationToken.None (Unchecked.defaultof<Layout>)
            |> ignore)
        |> ignore

        for blank in [ ""; " " ] do
            Assert.ThrowsAny<ArgumentException>(fun () ->
                window
                |> Window.setLayout CancellationToken.None (Layout.Custom blank)
                |> ignore)
            |> ignore

    [<Fact>]
    let ``pane, window and session functions send the command they name`` () =
        task {
            let sent = Collections.Concurrent.ConcurrentQueue<string list>()

            let connection =
                TmuxConnection(
                    ServerConnectionOptions(SocketName = "fsharp-kill"),
                    Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>(fun request _ ->
                        let arguments = request.LogicalArguments |> Seq.toArray

                        if arguments = [| "-V" |] then
                            versionReply arguments
                        else
                            // Entity commands follow the server generation guard's.
                            let guard = Array.LastIndexOf(arguments, ";")
                            sent.Enqueue(arguments |> Array.skip (guard + 1) |> List.ofArray)
                            let generation = Encoding.UTF8.GetBytes("17:31\n")

                            Task.FromResult(
                                TmuxCommandResult(
                                    arguments,
                                    0,
                                    ReadOnlyMemory<byte>(generation),
                                    ReadOnlyMemory<byte>.Empty,
                                    [| "17:31" |],
                                    [||]
                                )
                            ))
                )

            let generation = ServerGeneration(17, 31)
            let server = LibTmux.Server(connection, generation, "tmux 3.7")
            let fields () = Dictionary<string, string>()
            let token = TestContext.Current.CancellationToken

            do!
                LibTmux.Pane(server, connection, generation, PaneId 4, fields ())
                |> Pane.kill token

            do!
                LibTmux.Window(server, connection, generation, WindowId 3, fields ())
                |> Window.kill token

            do!
                LibTmux.Session(server, connection, generation, SessionId 2, fields ())
                |> Session.kill token

            let pane = LibTmux.Pane(server, connection, generation, PaneId 5, fields ())
            do! pane |> Pane.clearHistory token
            do! pane |> Pane.respawn token (RespawnRequest(KillExistingProcess = true))

            Assert.Equal<string list>(
                [
                    "kill-pane -t %4"
                    "kill-window -t @3"
                    "kill-session -t $2"
                    "clear-history -t %5"
                    "respawn-pane -t %5 -k"
                ],
                sent |> Seq.map (String.concat " ") |> List.ofSeq
            )
        }

module PaneRunTests =
    let private describe result =
        match result with
        | PaneRun.Exited status -> "exited " + string status
        | PaneRun.Ended -> "ended"
        | PaneRun.NotStarted -> "not started"
        | PaneRun.TimedOut -> "timed out"

    [<Fact>]
    let ``runs are told apart by how they ended`` () =
        let run status timedOut started =
            PaneRunResult(status, timedOut, [], TimeSpan.Zero, started, false)

        Assert.Equal("exited 3", describe (run (Nullable 3) false true))

        Assert.Equal(
            "ended",
            describe (PaneRunResult(Nullable(), false, [], TimeSpan.Zero, true, false, PaneExited = true))
        )
        // The shell's exit decides, whether or not the command was seen to begin.
        Assert.Equal(
            "ended",
            describe (PaneRunResult(Nullable(), false, [], TimeSpan.Zero, false, false, PaneExited = true))
        )

        Assert.Equal("timed out", describe (run (Nullable()) true true))
        Assert.Equal("not started", describe (run (Nullable()) false false))
        // A timed-out run whose start marker scrolled off may have executed; report TimedOut.
        Assert.Equal("timed out", describe (run (Nullable()) true false))
        // Contradictory flags follow strict precedence: Exited > Ended > TimedOut > NotStarted.
        Assert.Equal(
            "exited 7",
            describe (PaneRunResult(Nullable 7, true, [], TimeSpan.Zero, false, false, PaneExited = true))
        )

        Assert.Equal(
            "ended",
            describe (PaneRunResult(Nullable(), true, [], TimeSpan.Zero, false, false, PaneExited = true))
        )

        Assert.Throws<ArgumentOutOfRangeException>(fun () -> describe (run (Nullable()) false true) |> ignore)
        |> ignore

module ProgramRunTests =
    let private describe result =
        match result with
        | ProgramRun.Exited status -> "exited " + string status
        | ProgramRun.Signaled signal -> "signaled " + signal

    [<Fact>]
    let ``programs are told apart by how they ended`` () =
        Assert.Equal("exited 7", describe (ProgramResult(Nullable 7, null, [])))
        Assert.Equal("exited 0", describe (ProgramResult(Nullable 0, null, [])))
        Assert.Equal("signaled TERM", describe (ProgramResult(Nullable(), "TERM", [])))

        Assert.Throws<ArgumentOutOfRangeException>(fun () -> describe (ProgramResult(Nullable(), null, [])) |> ignore)
        |> ignore

module PaneWaitTests =
    let private describe result =
        match result with
        | PaneWait.Found -> "found"
        | PaneWait.Printed -> "printed"
        | PaneWait.Stopped pattern -> "stopped by " + pattern
        | PaneWait.TimedOut -> "timed out"
        | PaneWait.Ended -> "ended"

    [<Fact>]
    let ``every wait outcome has one pattern`` () =
        let wait outcome (pattern: string | null) =
            PaneWaitResult(outcome, pattern, TimeSpan.Zero) |> describe

        Assert.Equal<string list>(
            [
                "found"
                "found"
                "printed"
                "stopped by FAIL"
                "timed out"
                "ended"
                "ended"
            ],
            [
                wait PaneWaitOutcome.Matched "ok"
                wait PaneWaitOutcome.PresentAtEntry "ok"
                wait PaneWaitOutcome.AnyOutput null
                wait PaneWaitOutcome.Stopped "FAIL"
                wait PaneWaitOutcome.TimedOut null
                wait PaneWaitOutcome.PaneExited null
                wait PaneWaitOutcome.AlternateScreen null
            ]
        )

        // An outcome the core adds later must have a case here before it ships.
        for outcome in Enum.GetValues<PaneWaitOutcome>() do
            wait outcome "pattern" |> ignore

module PaneWatchTests =
    let private describe event =
        match event with
        | PaneWatch.Output output -> "output " + output.Data
        | PaneWatch.Paused pane -> "paused " + pane.ToString()
        | PaneWatch.Continued pane -> "continued " + pane.ToString()
        | PaneWatch.Dropped loss -> "dropped " + loss.Count.ToString()
        | PaneWatch.Gone pane -> "gone " + pane.ToString()
        | PaneWatch.Exited reason -> "exited " + defaultArg reason "silently"

    [<Fact>]
    let ``every event a pane watch yields has one pattern`` () =
        let pane = PaneId 3

        Assert.Equal<string list>(
            [
                "output hi"
                "paused %3"
                "continued %3"
                "dropped 2"
                "gone %3"
                "exited silently"
                "exited detached"
            ],
            [
                describe (TmuxOutputEvent(pane, "hi"))
                describe (TmuxPanePausedEvent pane)
                describe (TmuxPaneContinuedEvent pane)
                describe (TmuxEventsDroppedEvent(2L, 5L))
                describe (TmuxPaneGoneEvent pane)
                describe (TmuxExitEvent null)
                describe (TmuxExitEvent "detached")
            ]
        )

        // A watch never yields a notification, so matching one is a mistake.
        Assert.Throws<ArgumentOutOfRangeException>(fun () ->
            describe (TmuxNotificationEvent("window-add", [| "@1" |])) |> ignore)
        |> ignore

        // An event type the core adds later fails here until it has a case, or
        // is shown never to reach a pane watch.
        Assert.Equal<string array>(
            [|
                "TmuxEventsDroppedEvent"
                "TmuxExitEvent"
                "TmuxNotificationEvent"
                "TmuxOutputEvent"
                "TmuxPaneContinuedEvent"
                "TmuxPaneGoneEvent"
                "TmuxPanePausedEvent"
            |],
            typeof<TmuxEvent>.Assembly.GetTypes()
            |> Array.filter (fun kind -> kind.IsSubclassOf typeof<TmuxEvent> && not kind.IsAbstract)
            |> Array.map (fun kind -> kind.Name)
            |> Array.sort
        )

module FailureTests =
    let private failure dispatch =
        LibTmuxException("tmux failed", (dispatch: TmuxDispatchState)) :> exn

    let private describe error =
        match error with
        | TmuxFailure.NotSent _ -> "not sent"
        | TmuxFailure.Ran _ -> "ran"
        | TmuxFailure.MayHaveRun _ -> "may have run"
        | _ -> "other"

    [<Fact>]
    let ``failures are told apart by whether tmux saw the command`` () =
        let canceled ran =
            TmuxOperationCanceledException("canceled", CancellationToken.None, ran, 7) :> exn

        Assert.Equal<string list>(
            [ "not sent"; "ran"; "may have run"; "may have run"; "other"; "other" ],
            [
                failure TmuxDispatchState.NotDispatched
                failure TmuxDispatchState.Dispatched
                failure TmuxDispatchState.Unknown
                canceled true
                canceled false
                InvalidOperationException("not tmux") :> exn
            ]
            |> List.map describe
        )

    // Async.AwaitTask loses a tmux client's cancellation after it started;
    // TmuxAsync keeps it, and still cancels the workflow for any other.
    [<Fact>]
    let ``an async workflow keeps the cancellation that says tmux may have acted`` () =
        use canceled = new CancellationTokenSource()
        canceled.Cancel()

        let kept () : Task<int> =
            task { return raise (TmuxOperationCanceledException("may have run", canceled.Token, true, 7)) }

        let plain () : Task<int> =
            task { return raise (OperationCanceledException(canceled.Token)) }

        let failed () : Task =
            task { return raise (failure TmuxDispatchState.Unknown) } :> Task

        let describe (work: Async<unit>) =
            let attempt =
                async {
                    try
                        do! work
                        return "ran"
                    with TmuxFailure.MayHaveRun error ->
                        return "may have run: " + error.GetType().Name
                }

            // Async.Catch keeps what was raised; a cancelled workflow escapes it.
            try
                match Async.RunSynchronously(Async.Catch attempt) with
                | Choice1Of2 outcome -> outcome
                | Choice2Of2 error -> "raised " + error.GetType().Name
            with :? OperationCanceledException ->
                "cancelled"

        Assert.Equal(
            "may have run: TmuxOperationCanceledException",
            describe (TmuxAsync.awaitTask (kept ()) |> Async.Ignore)
        )

        Assert.Equal("cancelled", describe (TmuxAsync.awaitTask (plain ()) |> Async.Ignore))

        // Still running when awaited, as a real call is.
        let later () : Task<int> =
            task {
                do! Task.Delay 20
                return raise (TmuxOperationCanceledException("may have run", canceled.Token, true, 7))
            }

        Assert.Equal(
            "may have run: TmuxOperationCanceledException",
            describe (TmuxAsync.awaitTask (later ()) |> Async.Ignore)
        )

        // A client cancelled before it could act is an ordinary cancellation.
        let unsent () : Task<int> =
            task { return raise (TmuxOperationCanceledException("not sent", canceled.Token, false, 7)) }

        Assert.Equal("cancelled", describe (TmuxAsync.awaitTask (unsent ()) |> Async.Ignore))
        Assert.Equal("may have run: LibTmuxException", describe (TmuxAsync.awaitUnitTask (failed ())))
        Assert.Equal("raised TaskCanceledException", describe (Async.AwaitTask(kept ()) |> Async.Ignore))

    // Async.AwaitTask and Task.Wait wrap a failed task's exception; a match
    // that missed it would read a command that may have run as some other failure.
    [<Fact>]
    let ``a failure wrapped by Async.AwaitTask is told apart the same way`` () =
        let failed dispatch =
            Task.FromException<unit>(failure dispatch)
            |> Async.AwaitTask
            |> Async.Catch
            |> Async.RunSynchronously

        let wrapped =
            [
                TmuxDispatchState.NotDispatched
                TmuxDispatchState.Dispatched
                TmuxDispatchState.Unknown
            ]
            |> List.map (fun dispatch ->
                match failed dispatch with
                | Choice2Of2 error -> error
                | Choice1Of2() -> failwith "the task failed")

        Assert.All(wrapped, fun error -> Assert.IsType<AggregateException>(error) |> ignore)
        Assert.Equal<string list>([ "not sent"; "ran"; "may have run" ], wrapped |> List.map describe)

        let both =
            AggregateException(failure TmuxDispatchState.NotDispatched, failure TmuxDispatchState.Dispatched)

        Assert.Equal("other", describe both)

    [<Fact>]
    let ``a chain's steps act on what the one before made and send nothing until run`` () =
        let generation = ServerGeneration(96, 906)

        let connection =
            TmuxConnection(
                ServerConnectionOptions(SocketName = "fsharp-chain-steps"),
                Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>(fun _ _ ->
                    raise (InvalidOperationException "Building a chain reached tmux."))
            )

        let server = Server(connection, generation, "tmux 3.7")
        let session = Session(server, connection, generation, SessionId 3, Dictionary())

        let chain =
            server
            |> Chain.start
            |> Chain.newWindow session "watch"
            |> Chain.splitLeftRight
            |> Chain.splitTopBottom
            |> Chain.sendLine "tail -f log"
            |> Chain.setLayout Layout.Tiled

        Assert.Equal<string list list>(
            [
                [ "new-window"; "-t"; "$3:"; "-n"; "watch" ]
                [ "split-window"; "-h" ]
                [ "split-window"; "-v" ]
                [ "send-keys"; "-l"; "--"; "tail -f log\r" ]
                [ "select-layout"; "tiled" ]
            ],
            [ for command in chain.Commands -> List.ofSeq (command.ToArguments()) ]
        )

        // The new window's session id holds only on the server it was read from,
        // and the layout is checked before tmux, which some versions crash on.
        Assert.Equal(Nullable generation, chain.Commands[0].RequiredGeneration)
        Assert.True(chain.Commands[4].ChecksLayout)

        Assert.ThrowsAsync<ArgumentException>(fun () ->
            server
            |> Chain.start
            |> Chain.setLayout (Layout.Custom "no-such-layout")
            |> Chain.run CancellationToken.None
            :> Task)
        |> fun refused -> refused.GetAwaiter().GetResult() |> ignore

        Assert.Throws<ArgumentNullException>(fun () ->
            server |> Chain.start |> Chain.sendLine (Unchecked.defaultof<string>) |> ignore)
        |> ignore

        let emptyLine = server |> Chain.start |> Chain.sendLine ""
        Assert.Equal<string list>([ "send-keys"; "-l"; "--"; "\r" ], List.ofSeq (emptyLine.Commands[0].ToArguments()))

    [<Fact>]
    let ``a session description is checked before tmux and names itself without printf`` () =
        task {
            let connection =
                TmuxConnection(
                    ServerConnectionOptions(SocketName = "fsharp-session-spec"),
                    Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>(fun _ _ ->
                        raise (InvalidOperationException "A rejected description reached tmux."))
                )

            let server = Server(connection, ServerGeneration(97, 907), "tmux 3.7")

            let conflicting =
                { SessionSpec.named "dev" with
                    Directory = Some "/srv"
                    Windows =
                        [
                            { WindowSpec.named "editor" with
                                Directory = Some "/tmp"
                            }
                        ]
                }

            let! _ =
                Assert.ThrowsAsync<ArgumentException>(fun () ->
                    Server.newSession CancellationToken.None conflicting server :> Task)

            // tmux would give the first window's environment to the whole session.
            let windowEnvironment =
                { SessionSpec.named "dev" with
                    Windows =
                        [
                            { WindowSpec.named "editor" with
                                Environment = Map [ "EDITOR", "nvim" ]
                            }
                        ]
                }

            let! _ =
                Assert.ThrowsAsync<ArgumentException>(fun () ->
                    Server.newSession CancellationToken.None windowEnvironment server :> Task)

            // A size outside the documented range is refused before the session exists;
            // tmux itself refuses a share over 100 and clamps a split of no cells.
            for size in [ PaneSize.Cells 0; PaneSize.Percent 101 ] do
                let sized =
                    { SessionSpec.named "dev" with
                        Windows =
                            [
                                { WindowSpec.named "editor" with
                                    Splits =
                                        [
                                            { SplitSpec.empty with
                                                Size = Some size
                                            }
                                        ]
                                }
                            ]
                    }

                let! _ =
                    Assert.ThrowsAsync<ArgumentOutOfRangeException>(fun () ->
                        Server.newSession CancellationToken.None sized server :> Task)

                ()

            Assert.Equal(
                ("session dev", "window editor", "split running the default shell"),
                (string conflicting, string conflicting.Windows[0], string SplitSpec.empty)
            )

            Assert.Equal(("20 cells", "50%"), (string (PaneSize.Cells 20), string (PaneSize.Percent 50)))
        }

    [<Fact>]
    let ``retry does not repeat an operation once any command it sent reached tmux`` () =
        task {
            let sent = ResizeArray<string>()
            let mutable flaky = 0
            let mutable absent = 0
            let slow = TaskCompletionSource<TmuxCommandResult>()

            let connection =
                TmuxConnection(
                    ServerConnectionOptions(SocketName = "fsharp-retry-ledger"),
                    Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>(fun request _ ->
                        let name = request.LogicalArguments |> Seq.last
                        sent.Add name

                        if name = "flaky" then
                            flaky <- flaky + 1

                        if name = "absent" then
                            absent <- absent + 1

                        if name = "slow" then
                            slow.Task
                        elif name = "absent" && absent = 1 then
                            // The client ran, but no server listened.
                            Task.FromResult(
                                TmuxCommandResult(
                                    request.LogicalArguments,
                                    1,
                                    ReadOnlyMemory.Empty,
                                    ReadOnlyMemory.Empty,
                                    [],
                                    [ "no server running on /tmp/fsharp-retry-ledger" ]
                                )
                            )
                        elif name = "refused" || (name = "flaky" && flaky = 1) then
                            Task.FromException<TmuxCommandResult>(
                                TmuxTransportException(
                                    "refused",
                                    request.LogicalArguments,
                                    TmuxDispatchState.NotDispatched
                                )
                            )
                        else
                            // The connection asks the version first; any other command echoes its name.
                            let line = if name = "-V" then "tmux 3.7" else name

                            Task.FromResult(
                                TmuxCommandResult(
                                    request.LogicalArguments,
                                    0,
                                    ReadOnlyMemory(Encoding.UTF8.GetBytes(line + "\n")),
                                    ReadOnlyMemory.Empty,
                                    [ line ],
                                    []
                                )
                            ))
                )

            let server = Server(connection, ServerGeneration(95, 905), "tmux 3.7")

            let run name token =
                server.ExecuteCommandAsync([ name ], token)

            let count name =
                sent |> Seq.filter ((=) name) |> Seq.length

            // The first step ran, so the second step's NotSent does not make the whole safe to repeat.
            let! _ =
                Assert.ThrowsAsync<TmuxTransportException>(fun () ->
                    Retry.ifNotSent CancellationToken.None 2 (fun token ->
                        task {
                            let! _ = run "first" token
                            return! run "refused" token
                        })
                    :> Task)

            // A command an inner retry ran counts for the outer retry too.
            let! _ =
                Assert.ThrowsAsync<TmuxTransportException>(fun () ->
                    Retry.ifNotSent CancellationToken.None 2 (fun token ->
                        task {
                            let! _ = Retry.ifNotSent token 2 (run "nested")
                            return! run "refused" token
                        })
                    :> Task)

            // A command still in flight when another is refused counts as sent.
            let! _ =
                Assert.ThrowsAsync<TmuxTransportException>(fun () ->
                    Retry.ifNotSent CancellationToken.None 2 (fun token ->
                        task {
                            let pending = run "slow" token
                            let! _ = run "refused" token
                            return! pending
                        })
                    :> Task)

            slow.SetResult(TmuxCommandResult([ "slow" ], 0, ReadOnlyMemory.Empty, ReadOnlyMemory.Empty, [], []))

            // A lone command refused before dispatch is still repeated.
            let! recovered = Retry.ifNotSent CancellationToken.None 2 (run "flaky")

            // A command no server heard is repeated, as while a server starts.
            let! started =
                Retry.ifNotSent CancellationToken.None 2 (fun token ->
                    task {
                        let! result = run "absent" token

                        return
                            if result.ExitCode = 0 then
                                result
                            else
                                raise (TmuxCommandException("absent failed", result))
                    })

            Assert.Equal(
                (1, 1, 1, 2, 0, 2, 0),
                (count "first",
                 count "nested",
                 count "slow",
                 count "flaky",
                 recovered.ExitCode,
                 count "absent",
                 started.ExitCode)
            )
        }

    [<Fact>]
    let ``retry after delays waits before each attempt and stops when they run out`` () =
        task {
            let mutable attempts = 0
            let started = Diagnostics.Stopwatch.StartNew()

            let! _ =
                Assert.ThrowsAsync<LibTmuxException>(fun () ->
                    Retry.ifNotSentAfter
                        CancellationToken.None
                        [ TimeSpan.FromMilliseconds 20.; TimeSpan.FromMilliseconds 30. ]
                        (fun _ ->
                            attempts <- attempts + 1
                            Task.FromException<int>(failure TmuxDispatchState.NotDispatched))
                    :> Task)

            Assert.Equal(3, attempts)
            Assert.True(started.Elapsed >= TimeSpan.FromMilliseconds 50.)
        }

    [<Fact>]
    let ``pre-cancelled retry never invokes callback and cancels backoff`` () =
        task {
            use canceled = new CancellationTokenSource()
            canceled.Cancel()
            let mutable calls = 0

            let! first =
                Assert.ThrowsAnyAsync<OperationCanceledException>(fun () ->
                    Retry.ifNotSent canceled.Token 2 (fun _ ->
                        calls <- calls + 1
                        Task.FromResult 1)
                    :> Task)

            Assert.Equal(canceled.Token, first.CancellationToken)
            Assert.Equal(0, calls)

            let! second =
                Assert.ThrowsAnyAsync<OperationCanceledException>(fun () ->
                    Retry.ifNotSentAfter canceled.Token [ TimeSpan.FromMilliseconds 20. ] (fun _ ->
                        calls <- calls + 1
                        Task.FromResult 1)
                    :> Task)

            Assert.Equal(canceled.Token, second.CancellationToken)
            Assert.Equal(0, calls)

            use backoffCancel = new CancellationTokenSource()
            let mutable backoffCalls = 0

            let! third =
                Assert.ThrowsAnyAsync<OperationCanceledException>(fun () ->
                    Retry.ifNotSentAfter backoffCancel.Token [ TimeSpan.FromSeconds 5. ] (fun _ ->
                        backoffCalls <- backoffCalls + 1
                        backoffCancel.CancelAfter(TimeSpan.FromMilliseconds 40.)
                        Task.FromException<int>(failure TmuxDispatchState.NotDispatched))
                    :> Task)

            Assert.Equal(backoffCancel.Token, third.CancellationToken)
            Assert.Equal(1, backoffCalls)
        }

    [<Fact>]
    let ``retry runs again only while tmux never saw the command`` () =
        task {
            let mutable attempts = 0

            let failingWith dispatch _ =
                attempts <- attempts + 1
                Task.FromException<int>(failure dispatch)

            let! _ =
                Assert.ThrowsAsync<LibTmuxException>(fun () ->
                    Retry.ifNotSent CancellationToken.None 2 (failingWith TmuxDispatchState.NotDispatched) :> Task)

            let notSentAttempts = attempts
            attempts <- 0

            let! _ =
                Assert.ThrowsAsync<LibTmuxException>(fun () ->
                    Retry.ifNotSent CancellationToken.None 2 (failingWith TmuxDispatchState.Unknown) :> Task)

            let mutable calls = 0

            let! recovered =
                Retry.ifNotSent CancellationToken.None 1 (fun _ ->
                    calls <- calls + 1

                    if calls = 1 then
                        Task.FromException<int>(failure TmuxDispatchState.NotDispatched)
                    else
                        Task.FromResult 42)

            Assert.Equal((3, 1, 42), (notSentAttempts, attempts, recovered))
        }

    [<Fact>]
    let ``fsharp ergonomics helpers dispatch exact argv and map optional results`` () =
        task {
            let commands = ResizeArray<string array>()

            let emptyOk (arguments: string array) =
                Task.FromResult(
                    TmuxCommandResult(arguments, 0, ReadOnlyMemory<byte>.Empty, ReadOnlyMemory<byte>.Empty, [||], [||])
                )

            let generation = ServerGeneration(17, 29)

            let connection =
                TmuxConnection(
                    ServerConnectionOptions(SocketName = "fsharp-ergonomics"),
                    Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>(fun request _ ->
                        let arguments = request.LogicalArguments |> Seq.toArray
                        let inner = request.Commands.[request.Commands.Count - 1] |> Seq.toArray
                        commands.Add(inner)

                        let reply (raw: string) (lines: string array) =
                            let bytes = Encoding.UTF8.GetBytes(raw)

                            Task.FromResult(
                                TmuxCommandResult(
                                    arguments,
                                    0,
                                    ReadOnlyMemory<byte>(bytes),
                                    ReadOnlyMemory<byte>.Empty,
                                    lines,
                                    [||]
                                )
                            )

                        match inner.[0] with
                        | "-V" -> reply "tmux 3.3a\n" [| "tmux 3.3a" |]
                        | "display-message" when inner |> Array.contains "%4" ->
                            let projection = FormatProjection.Create("list-panes", TmuxVersion.Parse "3.3a")

                            let value (name: string) =
                                match name with
                                | "pid" -> "17"
                                | "start_time" -> "29"
                                | "session_id" -> "$1"
                                | "window_id" -> "@9"
                                | "pane_id" -> "%4"
                                | _ -> ""

                            let row =
                                "17:29\n"
                                + (projection.Fields
                                   |> Seq.map (fun field -> value field.WireName + FormatProjection.RowSeparator)
                                   |> String.concat "")
                                + "\n"

                            reply row [||]
                        | "display-message" when inner |> Array.contains "=found:" ->
                            let projection = FormatProjection.Create("list-sessions", TmuxVersion.Parse "3.3a")

                            let value (name: string) =
                                match name with
                                | "pid" -> "17"
                                | "start_time" -> "29"
                                | "session_id" -> "$2"
                                | "session_name" -> "found"
                                | "session_attached" -> "0"
                                | _ -> ""

                            let row =
                                "17:29\n"
                                + (projection.Fields
                                   |> Seq.map (fun field -> value field.WireName + FormatProjection.RowSeparator)
                                   |> String.concat "")
                                + "\n"

                            reply row [||]
                        | "display-message" -> reply (AbsentEntity.reply arguments) [||]
                        | "new-window" -> reply "17:29\n@9\n" [| "17:29"; "@9" |]
                        | "list-windows" ->
                            let projection = FormatProjection.Create("list-windows", TmuxVersion.Parse "3.3a")

                            let value (name: string) =
                                match name with
                                | "pid" -> "17"
                                | "start_time" -> "29"
                                | "session_id" -> "$1"
                                | "window_id" -> "@9"
                                | "window_name" -> "editor"
                                | "window_index" -> "1"
                                | "window_active" -> "0"
                                | _ -> ""

                            let row =
                                "17:29\n"
                                + (projection.Fields
                                   |> Seq.map (fun field -> value field.WireName + FormatProjection.RowSeparator)
                                   |> String.concat "")
                                + "\n"

                            reply row [||]
                        | "list-panes" ->
                            let projection = FormatProjection.Create("list-panes", TmuxVersion.Parse "3.3a")

                            let value (name: string) =
                                match name with
                                | "pid" -> "17"
                                | "start_time" -> "29"
                                | "session_id" -> "$1"
                                | "window_id" -> "@9"
                                | "pane_id" -> "%4"
                                | _ -> ""

                            let row =
                                "17:29\n"
                                + (projection.Fields
                                   |> Seq.map (fun field -> value field.WireName + FormatProjection.RowSeparator)
                                   |> String.concat "")
                                + "\n"

                            reply row [||]
                        | "show-options" when inner |> Array.contains "@present" ->
                            reply "17:29\n@present \"ok\"\n" [| "17:29"; "@present \"ok\"" |]
                        | "show-options" -> reply "17:29\n" [| "17:29" |]
                        | "set-option" -> reply "17:29\n" [| "17:29" |]
                        | "send-keys" -> reply "17:29\n" [| "17:29" |]
                        | _ -> emptyOk arguments)
                )

            let server = LibTmux.Server(connection, generation, "tmux 3.3a")
            let! missing = Server.tryFindSessionByName CancellationToken.None "work" server
            let! found = Server.tryFindSessionByName CancellationToken.None "found" server

            let session =
                LibTmux.Session(server, connection, generation, SessionId 1, Dictionary())

            let! created = Session.newWindowNamed CancellationToken.None "editor" session
            let pane = LibTmux.Pane(server, connection, generation, PaneId 4, Dictionary())
            let! entered = Pane.sendEnter CancellationToken.None pane
            let! unsetBefore = Options.tryGetRaw CancellationToken.None "@fsharp" session.Options
            let! present = Options.tryGetRaw CancellationToken.None "@present" session.Options
            let! _ = Options.setRaw CancellationToken.None "@fsharp" "ok" session.Options
            do! Options.unset CancellationToken.None "@fsharp" session.Options

            Assert.True(Option.isNone missing)
            Assert.Equal(Some(SessionId 2), found |> Option.map (fun s -> s.Id))
            Assert.Contains(commands, fun argv -> argv.[0] = "display-message" && argv |> Array.contains "=work:")
            Assert.Equal("editor", created.Name)
            Assert.Equal(PaneId 4, entered.Id)
            Assert.Contains(commands, fun argv -> argv = [| "send-keys"; "-t"; "%4"; "Enter" |])
            Assert.True(Option.isNone unsetBefore)
            Assert.Equal(Some "ok", present |> Option.bind (fun option -> Option.ofObj option.Value.Raw))

            Assert.Contains(commands, fun argv -> argv = [| "show-options"; "-q"; "-t"; "$1"; "--"; "@fsharp" |])

            Assert.Contains(commands, fun argv -> argv = [| "set-option"; "-t"; "$1"; "--"; "@fsharp"; "ok" |])

            Assert.Contains(commands, fun argv -> argv = [| "set-option"; "-u"; "-t"; "$1"; "--"; "@fsharp" |])
        }

    [<Fact>]
    let ``newWindowWith splitWith and resizeTo issue expected tmux commands`` () =
        task {
            let commands = ResizeArray<string array>()
            let generation = ServerGeneration(17, 29)

            let windowRow =
                let projection = FormatProjection.Create("list-windows", TmuxVersion.Parse "3.3a")

                let value (name: string) =
                    match name with
                    | "pid" -> "17"
                    | "start_time" -> "29"
                    | "session_id" -> "$1"
                    | "window_id" -> "@9"
                    | "window_name" -> "build"
                    | "window_index" -> "1"
                    | "window_active" -> "0"
                    | _ -> ""

                "17:29\n"
                + (projection.Fields
                   |> Seq.map (fun field -> value field.WireName + FormatProjection.RowSeparator)
                   |> String.concat "")
                + "\n"

            let paneRow =
                let projection = FormatProjection.Create("list-panes", TmuxVersion.Parse "3.3a")

                let value (name: string) =
                    match name with
                    | "pid" -> "17"
                    | "start_time" -> "29"
                    | "session_id" -> "$1"
                    | "window_id" -> "@9"
                    | "pane_id" -> "%4"
                    | _ -> ""

                "17:29\n"
                + (projection.Fields
                   |> Seq.map (fun field -> value field.WireName + FormatProjection.RowSeparator)
                   |> String.concat "")
                + "\n"

            let connection =
                TmuxConnection(
                    ServerConnectionOptions(SocketName = "fsharp-spec-helpers"),
                    Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>(fun request _ ->
                        let arguments = request.LogicalArguments |> Seq.toArray
                        let inner = request.Commands.[request.Commands.Count - 1] |> Seq.toArray
                        commands.Add inner

                        let reply (raw: string) (lines: string array) =
                            let bytes = Encoding.UTF8.GetBytes(raw)

                            Task.FromResult(
                                TmuxCommandResult(
                                    arguments,
                                    0,
                                    ReadOnlyMemory<byte>(bytes),
                                    ReadOnlyMemory<byte>.Empty,
                                    lines,
                                    [||]
                                )
                            )

                        match inner.[0] with
                        | "-V" -> reply "tmux 3.3a\n" [| "tmux 3.3a" |]
                        | "new-window" -> reply "17:29\n@9\n" [| "17:29"; "@9" |]
                        | "split-window" -> reply "17:29\n%4\n" [| "17:29"; "%4" |]
                        | "list-windows" -> reply windowRow [||]
                        | "list-panes" -> reply paneRow [||]
                        | "display-message" when
                            inner
                            |> Array.exists (fun a ->
                                a.Contains("@9", StringComparison.Ordinal)
                                || a.Contains("$1:1", StringComparison.Ordinal))
                            ->
                            reply windowRow [||]
                        | "display-message" when
                            inner |> Array.exists (fun a -> a.Contains("%4", StringComparison.Ordinal))
                            ->
                            reply paneRow [||]
                        | _ -> reply "17:29\n" [| "17:29" |])
                )

            let server = LibTmux.Server(connection, generation, "tmux 3.3a")

            let session =
                LibTmux.Session(server, connection, generation, SessionId 1, Dictionary())

            let window =
                LibTmux.Window(server, connection, generation, WindowId 9, Dictionary())

            let pane = LibTmux.Pane(server, connection, generation, PaneId 4, Dictionary())

            let splitSpec =
                { SplitSpec.empty with
                    Direction = Some PaneDirection.Right
                    Size = Some(PaneSize.Percent 35)
                    Command = Some "cat"
                    Environment = Map.ofList [ "FOO", "bar" ]
                }

            let windowSpec =
                { WindowSpec.empty with
                    Name = Some "build"
                    Splits = [ splitSpec ]
                }

            let! created = Session.newWindowWith CancellationToken.None windowSpec session
            let! splitPane = Pane.splitWith CancellationToken.None splitSpec pane

            let! resizedWindow =
                Window.resizeTo CancellationToken.None (Some 120) (Some 40) window

            let! resizedPane =
                Pane.resizeTo CancellationToken.None (Some(PaneSize.Percent 50)) (Some(PaneSize.Cells 20)) pane

            Assert.Equal("build", created.Name)
            Assert.Equal(PaneId 4, splitPane.Id)
            Assert.Equal(WindowId 9, resizedWindow.Id)
            Assert.Equal(PaneId 4, resizedPane.Id)

            Assert.Contains(
                commands,
                fun argv ->
                    argv.[0] = "new-window"
                    && argv |> Array.contains "-n"
                    && argv |> Array.contains "build"
            )

            let specSplits =
                commands
                |> Seq.filter (fun argv ->
                    argv.[0] = "split-window"
                    && argv |> Array.contains "-h"
                    && argv |> Array.contains "35%"
                    && argv |> Array.contains "FOO=bar")
                |> Seq.length

            Assert.Equal(2, specSplits)

            Assert.Contains(commands, fun argv -> argv = [| "resize-window"; "-t"; "@9"; "-x"; "120"; "-y"; "40" |])
            Assert.Contains(commands, fun argv -> argv = [| "resize-pane"; "-t"; "%4"; "-x"; "50%"; "-y"; "20" |])
        }

    [<Fact>]
    let ``splitWith newWindowWith and resizeTo reject invalid pane sizes before IO`` () =
        let mutable calls = 0
        let generation = ServerGeneration(17, 29)

        let connection =
            TmuxConnection(
                ServerConnectionOptions(SocketName = "fsharp-spec-invalid"),
                Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>(fun _ _ ->
                    calls <- calls + 1
                    failwith "No tmux command should be sent.")
            )

        let server = LibTmux.Server(connection, generation, "tmux 3.3a")

        let session =
            LibTmux.Session(server, connection, generation, SessionId 1, Dictionary())

        let pane = LibTmux.Pane(server, connection, generation, PaneId 4, Dictionary())

        let zeroCells =
            { SplitSpec.empty with
                Size = Some(PaneSize.Cells 0)
            }

        let overPercent =
            { SplitSpec.empty with
                Size = Some(PaneSize.Percent 101)
            }

        Assert.Throws<ArgumentOutOfRangeException>(fun () ->
            Pane.splitWith CancellationToken.None zeroCells pane |> ignore)
        |> ignore

        Assert.Throws<ArgumentOutOfRangeException>(fun () ->
            Session.newWindowWith
                CancellationToken.None
                { WindowSpec.empty with
                    Splits = [ overPercent ]
                }
                session
            |> ignore)
        |> ignore

        let widthEx =
            Assert.Throws<ArgumentOutOfRangeException>(fun () ->
                Pane.resizeTo CancellationToken.None (Some(PaneSize.Cells 0)) None pane
                |> ignore)

        Assert.Equal("width", widthEx.ParamName)

        let heightEx =
            Assert.Throws<ArgumentOutOfRangeException>(fun () ->
                Pane.resizeTo CancellationToken.None None (Some(PaneSize.Percent 0)) pane
                |> ignore)

        Assert.Equal("height", heightEx.ParamName)

        Assert.Equal(0, calls)

    [<Fact>]
    let ``Key and Layout cases validate and work against real tmux`` () =
        task {
            let ct = TestContext.Current.CancellationToken

            use! scope =
                LibTmux.Testing.TmuxTestFactory().CreateSessionAsync(cancellationToken = ct)

            let! pane = scope.Session.GetActivePaneAsync(ct)
            let! windows = scope.Session.GetWindowsAsync(ct)
            let window = windows[0]

            let allKeys =
                [
                    Key.Enter, "Enter"
                    Key.Escape, "Escape"
                    Key.Tab, "Tab"
                    Key.BackTab, "BTab"
                    Key.Backspace, "BSpace"
                    Key.Space, "Space"
                    Key.Up, "Up"
                    Key.Down, "Down"
                    Key.Left, "Left"
                    Key.Right, "Right"
                    Key.Home, "Home"
                    Key.End, "End"
                    Key.PageUp, "PageUp"
                    Key.PageDown, "PageDown"
                    Key.Insert, "Insert"
                    Key.Delete, "Delete"
                    Key.Ctrl 'c', "C-c"
                    Key.Alt 'x', "M-x"
                    Key.F 1, "F1"
                    Key.F 12, "F12"
                    Key.Named "C-Space", "C-Space"
                ]

            for key, expected in allKeys do
                Assert.Equal(expected, string key)

                let! _ =
                    scope.Session.Server.ExecuteCommandAsync(
                        [| "bind-key"; "-T"; "fsharp-key-check"; expected; "refresh-client" |],
                        cancellationToken = ct
                    )

                do! pane |> Pane.pressKey ct key

            let allLayouts =
                [
                    Layout.EvenHorizontal, "even-horizontal"
                    Layout.EvenVertical, "even-vertical"
                    Layout.MainHorizontal, "main-horizontal"
                    Layout.MainVertical, "main-vertical"
                    Layout.Tiled, "tiled"
                ]

            for layout, expected in allLayouts do
                Assert.Equal(expected, string layout)
                let! _ = window |> Window.setLayout ct layout
                ()
        }

    [<Fact>]
    let ``Server.newOwnedSession populates and cleans up on disposal or partial failure`` () =
        task {
            let ct = TestContext.Current.CancellationToken

            use! serverScope =
                LibTmux.Testing.TmuxTestFactory().CreateServerAsync(cancellationToken = ct)

            let server = serverScope.Server

            // Keep an anchor session alive so disposing owned-ok does not shut down the server.
            let! _anchor =
                server.CreateSessionAsync(NewSessionRequest(Name = "anchor"), cancellationToken = ct)

            let spec =
                { SessionSpec.named "owned-ok" with
                    Windows = [ WindowSpec.running "first" "/bin/sh"; WindowSpec.running "second" "/bin/sh" ]
                }

            let! sessionScope = Server.newOwnedSession ct spec server
            let sessionName = sessionScope.Value.Name

            let! windowNames =
                task {
                    let! windows = sessionScope.Value.GetWindowsAsync(ct)
                    return windows |> Seq.map (fun w -> w.Name) |> Seq.toList
                }

            do! sessionScope.DisposeAsync()
            Assert.Equal<string list>([ "first"; "second" ], windowNames)
            Assert.Equal("owned-ok", sessionName)
            let! after = Server.tryFindSessionByName ct sessionName server
            Assert.True(Option.isNone after)

            // Partial failure: second window fails, created session must still be disposed.
            let commands = ResizeArray<string array>()

            let mutable killed = 0
            let killFailure = InvalidOperationException("kill failed")

            let fakeConnection =
                TmuxConnection(
                    ServerConnectionOptions(SocketName = "fsharp-owned-partial"),
                    Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>(fun request _ ->
                        let arguments = request.LogicalArguments |> Seq.toArray
                        let inner = request.Commands.[request.Commands.Count - 1] |> Seq.toArray
                        commands.Add inner

                        let reply (raw: string) (lines: string array) =
                            let bytes = Encoding.UTF8.GetBytes(raw)

                            Task.FromResult(
                                TmuxCommandResult(
                                    arguments,
                                    0,
                                    ReadOnlyMemory<byte>(bytes),
                                    ReadOnlyMemory<byte>.Empty,
                                    lines,
                                    [||]
                                )
                            )

                        match inner.[0] with
                        | "-V" -> reply "tmux 3.3a\n" [| "tmux 3.3a" |]
                        | "new-session" -> reply "17:29\t$1\t@1\t%1\t0\n" [| "17:29\t$1\t@1\t%1\t0" |]
                        | "list-panes" ->
                            let projection = FormatProjection.Create("list-panes", TmuxVersion.Parse "3.3a")

                            let row =
                                "17:29\n"
                                + (projection.Fields
                                   |> Seq.map (fun f ->
                                       (match f.WireName with
                                        | "pid" -> "17"
                                        | "start_time" -> "29"
                                        | "session_id" -> "$1"
                                        | "window_id" -> "@1"
                                        | "pane_id" -> "%1"
                                        | _ -> "")
                                       + FormatProjection.RowSeparator)
                                   |> String.concat "")
                                + "\n"

                            reply row [||]
                        | "display-message" when inner.[inner.Length - 1].Contains("session_name") ->
                            let projection = FormatProjection.Create("list-sessions", TmuxVersion.Parse "3.3a")

                            let row =
                                "17:29\n"
                                + (projection.Fields
                                   |> Seq.map (fun f ->
                                       (match f.WireName with
                                        | "pid" -> "17"
                                        | "start_time" -> "29"
                                        | "session_id" -> "$1"
                                        | "session_name" -> "partial"
                                        | _ -> "")
                                       + FormatProjection.RowSeparator)
                                   |> String.concat "")
                                + "\n"

                            reply row [||]
                        | "display-message" -> reply "17:29\n" [| "17:29" |]
                        | "new-window" -> Task.FromException<TmuxCommandResult>(System.IO.IOException("window boom"))
                        | "kill-session" ->
                            killed <- killed + 1
                            Task.FromException<TmuxCommandResult>(killFailure)
                        | _ -> reply "17:29\n" [| "17:29" |])
                )

            let fakeServer =
                LibTmux.Server(fakeConnection, ServerGeneration(17, 29), "tmux 3.3a")

            let partialSpec =
                { SessionSpec.named "partial" with
                    Windows = [ WindowSpec.named "one"; WindowSpec.named "two" ]
                }

            let! thrown =
                Assert.ThrowsAsync<System.IO.IOException>(fun () ->
                    Server.newOwnedSession CancellationToken.None partialSpec fakeServer :> Task)

            Assert.Equal(1, killed)
            Assert.Equal(Some(killFailure :> exn), Control.cleanupFailure thrown)
        }

    [<Fact>]
    let ``Pane.captureVisible and Retry.ifNotSentUnit helpers behave as specified`` () =
        task {
            let ct = TestContext.Current.CancellationToken

            use! scope =
                LibTmux.Testing.TmuxTestFactory().CreateSessionAsync(cancellationToken = ct)

            let! pane = scope.Session.GetActivePaneAsync(ct)

            let! _ =
                pane
                |> Pane.sendAndWait ct (TimeSpan.FromSeconds 5.) "echo CAP_MARKER_42" "CAP_MARKER_42"

            let! visible = pane |> Pane.captureVisible ct
            Assert.Contains(visible, fun line -> line.Contains("CAP_MARKER_42", StringComparison.Ordinal))

            use canceled = new CancellationTokenSource()
            canceled.Cancel()
            let mutable unitCalls = 0

            let! _ =
                Assert.ThrowsAnyAsync<OperationCanceledException>(fun () ->
                    Retry.ifNotSentUnit canceled.Token 2 (fun _ ->
                        unitCalls <- unitCalls + 1
                        Task.CompletedTask))

            let! _ =
                Assert.ThrowsAnyAsync<OperationCanceledException>(fun () ->
                    Retry.ifNotSentUnitAfter canceled.Token [ TimeSpan.FromMilliseconds 10. ] (fun _ ->
                        unitCalls <- unitCalls + 1
                        Task.CompletedTask))

            Assert.Equal(0, unitCalls)

            let! _ =
                Assert.ThrowsAsync<ArgumentOutOfRangeException>(fun () ->
                    Retry.ifNotSentUnitAfter ct [ TimeSpan.FromMilliseconds -1. ] (fun _ -> Task.CompletedTask))

            let mutable attempts = 0

            do!
                Retry.ifNotSentUnit ct 2 (fun _ ->
                    attempts <- attempts + 1

                    if attempts = 1 then
                        Task.FromException(TmuxTransportException("refused", [], TmuxDispatchState.NotDispatched))
                    else
                        Task.CompletedTask)

            Assert.Equal(2, attempts)

            let mutable delayedAttempts = 0

            do!
                Retry.ifNotSentUnitAfter ct [ TimeSpan.FromMilliseconds 10. ] (fun _ ->
                    delayedAttempts <- delayedAttempts + 1

                    if delayedAttempts = 1 then
                        Task.FromException(TmuxTransportException("refused", [], TmuxDispatchState.NotDispatched))
                    else
                        Task.CompletedTask)

            Assert.Equal(2, delayedAttempts)
        }

    [<Fact>]
    let ``facade has zero Obsolete members and enforces With naming rule`` () =
        let assembly = typeof<PaneSize>.Assembly

        let obsolete =
            assembly.GetExportedTypes()
            |> Array.collect (fun t ->
                let typeName = Option.ofObj t.FullName |> Option.defaultValue t.Name

                let onType =
                    if t.IsDefined(typeof<ObsoleteAttribute>, false) then
                        [| typeName |]
                    else
                        [||]

                let onMembers =
                    t.GetMembers(
                        Reflection.BindingFlags.Public
                        ||| Reflection.BindingFlags.Static
                        ||| Reflection.BindingFlags.Instance
                    )
                    |> Array.filter (fun m -> m.IsDefined(typeof<ObsoleteAttribute>, false))
                    |> Array.map (fun m -> typeName + "." + m.Name)

                Array.append onType onMembers)

        Assert.Empty(obsolete)

        // Spec-taking functions paired with core-request functions must end with "With".
        let checkModule (moduleName: string) (expectedPairs: (string * string) list) =
            match assembly.GetType(moduleName) with
            | null -> Assert.Fail("Missing module " + moduleName)
            | moduleType ->
                let names =
                    moduleType.GetMethods(Reflection.BindingFlags.Public ||| Reflection.BindingFlags.Static)
                    |> Array.map (fun m -> m.Name)
                    |> Set.ofArray

                for baseName, specName in expectedPairs do
                    Assert.Contains(baseName, names)
                    Assert.Contains(specName, names)
                    Assert.EndsWith("With", specName)

        checkModule "LibTmux.FSharp.Session" [ "newWindow", "newWindowWith" ]
        checkModule "LibTmux.FSharp.Pane" [ "split", "splitWith" ]

    [<Fact>]
    let ``Server.tryFindClient validates blank name synchronously`` () =
        let server = Unchecked.defaultof<LibTmux.Server>

        let failure =
            Assert.Throws<ArgumentException>(fun () ->
                Server.tryFindClient CancellationToken.None "   " server |> ignore)

        Assert.Equal("name", failure.ParamName)

    [<Fact>]
    let ``Key.Ctrl and Key.Alt reject whitespace characters`` () =
        let pane = Unchecked.defaultof<LibTmux.Pane>

        let ctrlFailure =
            Assert.Throws<ArgumentException>(fun () ->
                Pane.pressKey CancellationToken.None (Key.Ctrl ' ') pane |> ignore)

        let altFailure =
            Assert.Throws<ArgumentException>(fun () ->
                Pane.pressKey CancellationToken.None (Key.Alt '\t') pane |> ignore)

        Assert.Equal("key", ctrlFailure.ParamName)
        Assert.Equal("key", altFailure.ParamName)
