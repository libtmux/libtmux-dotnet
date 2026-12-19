namespace LibTmux.FSharp.Tests

open System
open System.Collections.Generic
open System.IO
open System.Text
open System.Threading
open System.Threading.Tasks
open LibTmux
open LibTmux.FSharp
open LibTmux.Internal
open Xunit

type private EventSession(events: TmuxEvent list, ?failure: exn, ?cleanupFailure: exn, ?sessionCleanupFailure: exn) =
    let items = List.toArray events
    let mutable disposed = false
    let mutable disposeCalls = 0
    let mutable reads = 0

    member _.ReaderDisposed = disposed
    member _.DisposeCalls = disposeCalls
    member _.Reads = reads

    interface IControlModeSession with
        member _.Events =
            { new IAsyncEnumerable<TmuxEvent> with
                member _.GetAsyncEnumerator(cancellationToken) =
                    let mutable index = -1

                    { new IAsyncEnumerator<TmuxEvent> with
                        member _.Current = items[index]

                        member _.MoveNextAsync() =
                            cancellationToken.ThrowIfCancellationRequested()
                            reads <- reads + 1
                            index <- index + 1

                            if index < items.Length then
                                ValueTask<bool>(true)
                            else
                                match failure with
                                | Some error -> ValueTask<bool>(Task.FromException<bool>(error))
                                | None -> ValueTask<bool>(false)

                        member _.DisposeAsync() =
                            disposed <- true

                            match cleanupFailure with
                            | Some error -> ValueTask(Task.FromException(error))
                            | None -> ValueTask()
                    }
            }

        member _.IsRunning = true

        member _.SendAsync(_, _) =
            Task.FromResult<IReadOnlyList<string>>([])

        member _.DisposeAsync() =
            disposeCalls <- disposeCalls + 1

            match sessionCleanupFailure with
            | Some error -> ValueTask(Task.FromException(error))
            | None -> ValueTask()

// A pane watch lists the server's panes; this lists only the panes it was
// told are alive.
type private LivePaneSession(events: TmuxEvent list, alive: Set<string>) =
    let source = EventSession(events) :> IControlModeSession
    let mutable probes = 0

    member _.Probes = probes

    interface IControlModeSession with
        member _.Events = source.Events
        member _.IsRunning = true

        member _.SendAsync(command, _) =
            Assert.Equal("list-panes", command.Name)
            probes <- probes + 1
            Task.FromResult<IReadOnlyList<string>>(List.ofSeq alive)

        member _.DisposeAsync() = ValueTask()

module ControlTests =
    [<Fact>]
    let ``watchPanes passes only the listed panes' output through one client`` () =
        task {
            let generation = ServerGeneration(94, 904)

            let connection =
                TmuxConnection(
                    ServerConnectionOptions(SocketName = "fsharp-watch-panes"),
                    Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>(fun _ _ ->
                        raise (InvalidOperationException "A watch reached the server handle."))
                )

            let server = Server(connection, generation, "tmux 3.7")

            let pane id =
                Pane(server, connection, generation, PaneId id, Dictionary())

            let session =
                LivePaneSession(
                    [
                        TmuxOutputEvent(PaneId 17, "build")
                        TmuxNotificationEvent("layout-change", [ "@1" ])
                        TmuxOutputEvent(PaneId 99, "other")
                        TmuxOutputEvent(PaneId 18, "test")
                    ],
                    set [ "%17"; "%18" ]
                )

            let! printed =
                session
                |> Control.watchPanes [ pane 17; pane 18 ]
                |> Control.foldWhile
                    CancellationToken.None
                    (fun printed event ->
                        task {
                            match event with
                            | :? TmuxOutputEvent as output -> return StreamStep.Continue(printed @ [ output.Data ])
                            | _ -> return StreamStep.Continue printed
                        })
                    []

            Assert.Equal<string list>([ "build"; "test" ], printed)
            // One listing answers for both panes when the watch starts, and
            // one after the layout change; asking pane by pane takes four.
            Assert.Equal(2, session.Probes)

            Assert.Throws<ArgumentException>(fun () -> session |> Control.watchPanes [] |> ignore)
            |> ignore
        }

    [<Fact>]
    let ``fold stops before the next event and leaves a borrowed client open`` () =
        task {
            let session =
                EventSession([ TmuxNotificationEvent("first", []); TmuxNotificationEvent("second", []) ])

            let! count =
                session
                |> Control.events
                |> Control.foldWhile
                    CancellationToken.None
                    (fun state _ -> Task.FromResult(StreamStep.Stop(state + 1)))
                    0

            Assert.Equal(1, count)
            Assert.Equal(1, session.Reads)
            Assert.True(session.ReaderDisposed)
            Assert.Equal(0, session.DisposeCalls)
        }

    [<Fact>]
    let ``fold carries each state to the next event until the stream ends`` () =
        task {
            let session =
                EventSession([ TmuxNotificationEvent("first", []); TmuxNotificationEvent("second", []) ])

            let! names =
                session
                |> Control.events
                |> Control.foldWhile
                    CancellationToken.None
                    (fun names event ->
                        Task.FromResult(StreamStep.Continue((event :?> TmuxNotificationEvent).Name :: names)))
                    []

            Assert.Equal<string list>([ "second"; "first" ], names)
            Assert.True(session.ReaderDisposed)
        }

    [<Fact>]
    let ``iter awaits each handler and disposes the borrowed reader`` () =
        task {
            let session =
                EventSession([ TmuxNotificationEvent("first", []); TmuxNotificationEvent("second", []) ])

            let observed = ResizeArray<string>()
            let mutable inFlight = 0
            let mutable maximumInFlight = 0

            do!
                session
                |> Control.events
                |> Control.iter CancellationToken.None (fun event ->
                    task {
                        inFlight <- inFlight + 1
                        maximumInFlight <- max maximumInFlight inFlight
                        observed.Add((event :?> TmuxNotificationEvent).Name)
                        do! Task.Yield()
                        inFlight <- inFlight - 1
                    })

            Assert.Equal([ "first"; "second" ], observed)
            Assert.Equal(1, maximumInFlight)
            Assert.True(session.ReaderDisposed)
            Assert.Equal(0, session.DisposeCalls)
        }

    [<Fact>]
    let ``handler failure preserves the error and disposes the borrowed reader`` () =
        task {
            let failure = InvalidOperationException("handler failed")
            let session = EventSession([ TmuxNotificationEvent("first", []) ])

            let! thrown =
                Assert.ThrowsAsync<InvalidOperationException>(fun () ->
                    Control.iter CancellationToken.None (fun _ -> Task.FromException(failure)) (Control.events session))

            Assert.Same(failure, thrown)
            Assert.True(session.ReaderDisposed)
            Assert.Equal(0, session.DisposeCalls)
        }

    [<Fact>]
    let ``handler failure remains primary when reader cleanup also fails`` () =
        task {
            let primary = InvalidOperationException("handler failed")
            let cleanup = IOException("reader cleanup failed")

            let session =
                EventSession([ TmuxNotificationEvent("first", []) ], cleanupFailure = cleanup)

            let! thrown =
                Assert.ThrowsAsync<InvalidOperationException>(fun () ->
                    Control.iter CancellationToken.None (fun _ -> Task.FromException(primary)) (Control.events session))

            Assert.Same(primary, thrown)
            Assert.Equal(Some(cleanup :> exn), Control.cleanupFailure thrown)
            Assert.True(session.ReaderDisposed)
            Assert.Equal(0, session.DisposeCalls)
        }

    [<Fact>]
    let ``reader cleanup failure propagates after a successful stream`` () =
        task {
            let cleanup = IOException("reader cleanup failed")
            let session = EventSession([], cleanupFailure = cleanup)

            let! thrown =
                Assert.ThrowsAsync<IOException>(fun () ->
                    Control.iter CancellationToken.None (fun _ -> Task.CompletedTask) (Control.events session))

            Assert.Same(cleanup, thrown)
            Assert.True(session.ReaderDisposed)
            Assert.Equal(0, session.DisposeCalls)
        }

    [<Fact>]
    let ``owned session scope disposes the client after work succeeds`` () =
        task {
            let session = EventSession([])

            let! result = Control.useSession (fun _ -> Task.FromResult("complete")) session

            Assert.Equal("complete", result)
            Assert.True(session.ReaderDisposed |> not)
            Assert.Equal(1, session.DisposeCalls)
        }

    [<Fact>]
    let ``owned session scope preserves work failure when client cleanup also fails`` () =
        task {
            let primary = InvalidOperationException("work failed")
            let cleanup = IOException("client cleanup failed")
            let session = EventSession([], sessionCleanupFailure = cleanup)

            let! thrown =
                Assert.ThrowsAsync<InvalidOperationException>(fun () ->
                    Control.useSession (fun _ -> Task.FromException<string>(primary)) session)

            Assert.Same(primary, thrown)
            Assert.Equal(Some(cleanup :> exn), Control.cleanupFailure thrown)
            Assert.True(session.ReaderDisposed |> not)
            Assert.Equal(1, session.DisposeCalls)
        }

    [<Fact>]
    let ``owned session cancellation awaits cleanup and preserves its token`` () =
        task {
            use canceled = new CancellationTokenSource()
            canceled.Cancel()
            let cleanup = IOException("client cleanup failed")
            let session = EventSession([], sessionCleanupFailure = cleanup)

            let operation =
                Control.useSession (fun _ -> Task.FromCanceled<string>(canceled.Token)) session

            let! thrown =
                Assert.ThrowsAnyAsync<OperationCanceledException>(fun () -> operation :> Task)

            Assert.True(operation.IsCanceled)
            Assert.Equal(canceled.Token, thrown.CancellationToken)
            Assert.Equal(Some(cleanup :> exn), Control.cleanupFailure thrown)
            Assert.Equal(1, session.DisposeCalls)
        }

    [<Fact>]
    let ``nested cleanup failures keep primary error and preserve reader then client order`` () =
        task {
            let primary = InvalidOperationException("handler failed")
            let readerCleanup = IOException("reader cleanup failed")
            let clientCleanup = ObjectDisposedException("client cleanup failed")

            let session =
                EventSession(
                    [ TmuxNotificationEvent("first", []) ],
                    cleanupFailure = readerCleanup,
                    sessionCleanupFailure = clientCleanup
                )

            let! thrown =
                Assert.ThrowsAsync<InvalidOperationException>(fun () ->
                    Control.useSession
                        (fun active ->
                            Control.iter
                                CancellationToken.None
                                (fun _ -> Task.FromException(primary))
                                (Control.events active))
                        session)

            Assert.Same(primary, thrown)

            match Control.cleanupFailure thrown with
            | Some(:? AggregateException as combined) ->
                Assert.Equal(2, combined.InnerExceptions.Count)
                Assert.Same(readerCleanup, combined.InnerExceptions[0])
                Assert.Same(clientCleanup, combined.InnerExceptions[1])
            | other -> Assert.Fail($"Expected AggregateException of both cleanup failures, got {other}.")

            Assert.True(session.ReaderDisposed)
            Assert.Equal(1, session.DisposeCalls)
        }

    [<Fact>]
    let ``three nested cleanup failures keep order without flattening user aggregates`` () =
        task {
            let primary = InvalidOperationException("handler failed")

            let readerCleanup =
                AggregateException(IOException("reader part 1"), IOException("reader part 2"))

            let middleCleanup = ObjectDisposedException("middle cleanup failed")
            let outerCleanup = InvalidOperationException("outer cleanup failed")

            let inner =
                EventSession(
                    [ TmuxNotificationEvent("first", []) ],
                    cleanupFailure = readerCleanup,
                    sessionCleanupFailure = middleCleanup
                )

            let outer = EventSession([], sessionCleanupFailure = outerCleanup)

            let! thrown =
                Assert.ThrowsAsync<InvalidOperationException>(fun () ->
                    Control.useSession
                        (fun _ ->
                            Control.useSession
                                (fun active ->
                                    Control.iter
                                        CancellationToken.None
                                        (fun _ -> Task.FromException(primary))
                                        (Control.events active))
                                inner)
                        outer)

            Assert.Same(primary, thrown)

            match Control.cleanupFailure thrown with
            | Some(:? AggregateException as combined) ->
                Assert.Equal(3, combined.InnerExceptions.Count)
                Assert.Same(readerCleanup, combined.InnerExceptions[0])
                Assert.Same(middleCleanup, combined.InnerExceptions[1])
                Assert.Same(outerCleanup, combined.InnerExceptions[2])
            | other -> Assert.Fail($"Expected AggregateException of all three cleanup failures, got {other}.")

            Assert.True(inner.ReaderDisposed)
            Assert.Equal(1, inner.DisposeCalls)
            Assert.Equal(1, outer.DisposeCalls)
        }

    [<Fact>]
    let ``Mirror.tryWaitUntil returns None only on owned expiry`` () =
        task {
            let connection =
                TmuxConnection(
                    ServerConnectionOptions(SocketName = "fsharp-mirror-wait"),
                    Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>(fun _ _ ->
                        Task.FromResult(
                            TmuxCommandResult([], 0, ReadOnlyMemory<byte>.Empty, ReadOnlyMemory<byte>.Empty, [], [])
                        ))
                )

            let server =
                Server(
                    connection,
                    Nullable(ServerGeneration(101, 202)),
                    "tmux 3.8",
                    Nullable(TmuxVersion.Parse "3.8"),
                    ServerSnapshot.Rows(SnapshotDepth.Panes, [], [], []),
                    TimeProvider.System,
                    0L,
                    DateTimeOffset.UtcNow,
                    CancellationToken.None
                )

            let session =
                { new IControlModeSession with
                    member _.Events =
                        { new IAsyncEnumerable<TmuxEvent> with
                            member _.GetAsyncEnumerator(cancellationToken) =
                                { new IAsyncEnumerator<TmuxEvent> with
                                    member _.Current = Unchecked.defaultof<TmuxEvent>

                                    member _.MoveNextAsync() =
                                        ValueTask<bool>(
                                            task {
                                                do! Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken)
                                                return false
                                            }
                                        )

                                    member _.DisposeAsync() = ValueTask()
                                }
                        }

                    member _.IsRunning = true

                    member _.SendAsync(_, _) =
                        Task.FromResult<IReadOnlyList<string>>([])

                    member _.DisposeAsync() = ValueTask()
                }

            let mirror =
                new ServerMirror(server, SessionId 0, TimeSpan.Zero, session, ServerMirrorView(0L, server, []))

            let mutable testError: System.Runtime.ExceptionServices.ExceptionDispatchInfo option =
                None

            try
                use preCanceled = new CancellationTokenSource()
                preCanceled.Cancel()
                let mutable calls = 0

                let! preCancelEx =
                    Assert.ThrowsAnyAsync<OperationCanceledException>(fun () ->
                        mirror
                        |> Mirror.tryWaitUntil preCanceled.Token (TimeSpan.FromSeconds 1.) (fun _ ->
                            calls <- calls + 1
                            true)
                        :> Task)

                Assert.Equal(preCanceled.Token, preCancelEx.CancellationToken)
                Assert.Equal(0, calls)

                use midCancel = new CancellationTokenSource()
                midCancel.CancelAfter(TimeSpan.FromMilliseconds 25.)

                let! midCancelEx =
                    Assert.ThrowsAnyAsync<OperationCanceledException>(fun () ->
                        mirror
                        |> Mirror.tryWaitUntil midCancel.Token (TimeSpan.FromSeconds 5.) (fun _ -> false)
                        :> Task)

                Assert.Equal(midCancel.Token, midCancelEx.CancellationToken)

                use foreign = new CancellationTokenSource()
                foreign.Cancel()

                let! foreignFinite =
                    Assert.ThrowsAnyAsync<OperationCanceledException>(fun () ->
                        mirror
                        |> Mirror.tryWaitUntil CancellationToken.None (TimeSpan.FromSeconds 1.) (fun _ ->
                            raise (OperationCanceledException(foreign.Token)))
                        :> Task)

                Assert.Equal(foreign.Token, foreignFinite.CancellationToken)

                let! foreignInfinite =
                    Assert.ThrowsAnyAsync<OperationCanceledException>(fun () ->
                        mirror
                        |> Mirror.tryWaitUntil CancellationToken.None Timeout.InfiniteTimeSpan (fun _ ->
                            raise (OperationCanceledException(foreign.Token)))
                        :> Task)

                Assert.Equal(foreign.Token, foreignInfinite.CancellationToken)

                let predicateTimeout =
                    TmuxWaitTimeoutException("predicate timeout", TimeSpan.FromMilliseconds 25.)

                let! thrownTimeout =
                    Assert.ThrowsAsync<TmuxWaitTimeoutException>(fun () ->
                        mirror
                        |> Mirror.tryWaitUntil CancellationToken.None (TimeSpan.FromSeconds 1.) (fun _ ->
                            raise predicateTimeout)
                        :> Task)

                Assert.Same(predicateTimeout, thrownTimeout)

                let! expired =
                    mirror
                    |> Mirror.tryWaitUntil CancellationToken.None (TimeSpan.FromMilliseconds 40.) (fun _ -> false)

                Assert.True(Option.isNone expired)
            with error ->
                testError <- Some(System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture error)

            do! mirror.DisposeAsync()

            match testError with
            | Some captured -> captured.Throw()
            | None -> ()
        }

    [<Fact>]
    let ``canceling control acquisition preserves the token and skips work`` () =
        task {
            use source = new CancellationTokenSource()
            let token = source.Token

            let acquiring =
                TaskCompletionSource<string array * CancellationToken>(
                    TaskCreationOptions.RunContinuationsAsynchronously
                )

            let held =
                TaskCompletionSource<TmuxCommandResult>(TaskCreationOptions.RunContinuationsAsynchronously)

            let connection =
                TmuxConnection(
                    ServerConnectionOptions(SocketName = "fsharp-control-acquisition"),
                    Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>
                        (fun request cancellationToken ->
                            let arguments = request.LogicalArguments |> Seq.toArray

                            if arguments = [| "-V" |] then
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
                            else
                                acquiring.SetResult((arguments, cancellationToken))
                                held.Task.WaitAsync(cancellationToken))
                )

            let server = LibTmux.Server(connection, ServerGeneration(17, 29), "tmux 3.7")
            let mutable worked = false

            let pending =
                Control.withSession
                    token
                    (fun _ ->
                        worked <- true
                        Task.FromResult("unexpected"))
                    server

            try
                let! (arguments, forwardedToken) = acquiring.Task.WaitAsync(TimeSpan.FromSeconds(1.))

                Assert.Contains("display-message", arguments)
                Assert.Equal(token, forwardedToken)
                Assert.False(pending.IsCompleted)

                source.Cancel()

                let! thrown =
                    Assert.ThrowsAnyAsync<OperationCanceledException>(fun () -> pending :> Task)

                Assert.Equal(token, thrown.CancellationToken)
                Assert.True(pending.IsCanceled)
                Assert.False(worked)
            finally
                source.Cancel()
                held.TrySetCanceled(token) |> ignore
        }

    [<Fact>]
    let ``buffered events precede a terminal stream failure`` () =
        task {
            let failure = IOException("stream failed")
            let session = EventSession([ TmuxNotificationEvent("retained", []) ], failure)
            let observed = ResizeArray<string>()

            let! thrown =
                Assert.ThrowsAsync<IOException>(fun () ->
                    session
                    |> Control.events
                    |> Control.iter CancellationToken.None (fun event ->
                        observed.Add((event :?> TmuxNotificationEvent).Name)
                        Task.CompletedTask)
                    :> Task)

            Assert.Same(failure, thrown)
            Assert.Equal([ "retained" ], observed)
            Assert.True(session.ReaderDisposed)
            Assert.Equal(0, session.DisposeCalls)
        }

    [<Fact>]
    let ``cancellation disposes the borrowed reader without closing the client`` () =
        task {
            use canceled = new CancellationTokenSource()
            canceled.Cancel()
            let session = EventSession([])

            let! _ =
                Assert.ThrowsAsync<OperationCanceledException>(fun () ->
                    Control.iter canceled.Token (fun _ -> Task.CompletedTask) (Control.events session))

            Assert.True(session.ReaderDisposed)
            Assert.Equal(0, session.DisposeCalls)
        }

type private CountingContext() =
    inherit SynchronizationContext()
    let posts = ref 0
    member _.Posts = posts.Value

    override _.Post(callback, state) =
        Interlocked.Increment(&posts.contents) |> ignore
        ThreadPool.QueueUserWorkItem((fun _ -> callback.Invoke state), null) |> ignore

type private PendingEventSession(count: int) =
    let mutable index = 0

    interface IControlModeSession with
        member _.Events =
            { new IAsyncEnumerable<TmuxEvent> with
                member _.GetAsyncEnumerator(_) =
                    { new IAsyncEnumerator<TmuxEvent> with
                        member _.Current = TmuxNotificationEvent(string index, [])

                        member _.MoveNextAsync() =
                            ValueTask<bool>(
                                Task.Run(fun () ->
                                    index <- index + 1
                                    index <= count)
                            )

                        member _.DisposeAsync() = ValueTask(Task.Run(fun () -> ()))
                    }
            }

        member _.IsRunning = true

        member _.SendAsync(_, _) =
            Task.FromResult<IReadOnlyList<string>>([])

        member _.DisposeAsync() = ValueTask(Task.Run(fun () -> ()))

module ContextTests =
    // tmux answers a missing ID with a successful row whose entity fields are empty.
    let private pendingReply (arguments: string array) =
        Task.Run(fun () ->
            let output, lines =
                if arguments = [| "-V" |] then
                    "tmux 3.3a\n", [| "tmux 3.3a" |]
                else
                    AbsentEntity.reply arguments, [||]

            TmuxCommandResult(
                arguments,
                0,
                ReadOnlyMemory<byte>(Encoding.UTF8.GetBytes(output)),
                ReadOnlyMemory<byte>.Empty,
                lines,
                [||]
            ))

    let private server () =
        let connection =
            TmuxConnection(
                ServerConnectionOptions(SocketName = "fsharp-context"),
                Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>(fun request _ ->
                    pendingReply (request.LogicalArguments |> Seq.toArray))
            )

        LibTmux.Server(connection, ServerGeneration(17, 29), "tmux 3.3a")

    let private operation name : unit -> Task =
        let token = CancellationToken.None

        match name with
        | "tryFindSession" -> fun () -> Server.tryFindSession token (SessionId 7) (server ())
        | "tryFindWindow" -> fun () -> Server.tryFindWindow token (WindowId 7) (server ())
        | "tryFindPane" -> fun () -> Server.tryFindPane token (PaneId 7) (server ())
        | "tryFindClient" -> fun () -> Server.tryFindClient token "client-7" (server ())
        | "iter" ->
            fun () -> Control.iter token (fun _ -> Task.Run(fun () -> ())) (Control.events (PendingEventSession 3))
        | "foldWhile" ->
            fun () ->
                Control.foldWhile
                    token
                    (fun count _ -> Task.Run(fun () -> StreamStep.Continue(count + 1)))
                    0
                    (Control.events (PendingEventSession 3))
        | "useSession" -> fun () -> Control.useSession (fun _ -> Task.Run(fun () -> 1)) (PendingEventSession 0)
        | _ -> invalidArg (nameof name) name

    [<Theory>]
    [<InlineData("tryFindSession")>]
    [<InlineData("tryFindWindow")>]
    [<InlineData("tryFindPane")>]
    [<InlineData("tryFindClient")>]
    [<InlineData("iter")>]
    [<InlineData("foldWhile")>]
    [<InlineData("useSession")>]
    let ``continuations never resume on the caller's synchronization context`` name =
        task {
            let context = CountingContext()
            let previous = SynchronizationContext.Current
            SynchronizationContext.SetSynchronizationContext context

            let pending =
                try
                    operation name ()
                finally
                    SynchronizationContext.SetSynchronizationContext previous

            do! pending.WaitAsync(TimeSpan.FromSeconds 5.)
            Assert.Equal(0, context.Posts)
        }

    [<Fact>]
    let ``Control.tryParseNotification maps recognized notifications to Some and unknown to None`` () =
        let known = TmuxNotificationEvent("window-renamed", [| "@3"; "my"; "window" |])
        let malformed = TmuxNotificationEvent("window-add", [| "not-a-window" |])
        let unknown = TmuxNotificationEvent("future-event", [| "arg" |])

        Assert.Equal(
            Some(TmuxWindowRenamedNotification(WindowId 3, "my window", true) :> TmuxNotification),
            Control.tryParseNotification known
        )

        Assert.True(Option.isNone (Control.tryParseNotification malformed))
        Assert.True(Option.isNone (Control.tryParseNotification unknown))
        Assert.True(Option.isNone (Control.tryParseNotification (Unchecked.defaultof<TmuxNotificationEvent>)))

    [<Fact>]
    let ``facade sources start every task without the caller's context`` () =
        let sources =
            IO.Directory.GetFiles(IO.Path.Combine(AppContext.BaseDirectory, "facade-source"), "*.fs")

        Assert.NotEmpty sources

        // backgroundTask ignores the caller's context; a plain task builder captures it.
        let plainTask = Text.RegularExpressions.Regex(@"(?<![A-Za-z])task\s*\{")

        for source in sources do
            Assert.DoesNotMatch(plainTask, IO.File.ReadAllText(source))

    [<Fact>]
    let ``facade sources never format through printf`` () =
        let sources =
            IO.Directory.GetFiles(IO.Path.Combine(AppContext.BaseDirectory, "facade-source"), "*.fs")

        Assert.NotEmpty sources

        // Scan F# tokens rather than raw characters so plain string literals
        // such as ":$" are allowed while interpolated strings ($"...", @$"...",
        // $@"...") and printf-family identifiers remain forbidden.
        let printfIdent =
            HashSet<string>(
                [
                    "printf"
                    "printfn"
                    "eprintf"
                    "eprintfn"
                    "fprintf"
                    "fprintfn"
                    "sprintf"
                    "bprintf"
                    "kprintf"
                    "ksprintf"
                    "kfprintf"
                    "kbprintf"
                    "failwithf"
                ],
                StringComparer.Ordinal
            )

        let skipStringLiteral (text: string) (start: int) =
            let len = text.Length
            let c = text[start]

            if c = '"' && start + 2 < len && text[start + 1] = '"' && text[start + 2] = '"' then
                // Triple-quoted string: backslash is literal; closes at three consecutive quotes.
                let mutable i = start + 3
                let mutable openString = true

                while i < len && openString do
                    if text[i] = '"' && i + 2 < len && text[i + 1] = '"' && text[i + 2] = '"' then
                        // 4+ trailing quotes leave the leading extra quotes inside the string.
                        while i + 3 < len && text[i + 3] = '"' do
                            i <- i + 1

                        i <- i + 3
                        openString <- false
                    else
                        i <- i + 1

                Some i
            elif c = '@' && start + 1 < len && text[start + 1] = '"' then
                let mutable i = start + 2
                let mutable inVerbatim = true

                while i < len && inVerbatim do
                    if text[i] = '"' then
                        if i + 1 < len && text[i + 1] = '"' then
                            i <- i + 2
                        else
                            i <- i + 1
                            inVerbatim <- false
                    else
                        i <- i + 1

                Some i
            elif c = '"' then
                let mutable i = start + 1

                while i < len && text[i] <> '"' do
                    if text[i] = '\\' && i + 1 < len then
                        i <- i + 2
                    else
                        i <- i + 1

                Some(if i < len then i + 1 else i)
            else
                None

        let findViolation (text: string) =
            let len = text.Length
            let mutable i = 0
            let mutable found: string option = None

            while i < len && found.IsNone do
                let c = text[i]

                if c = '/' && i + 1 < len && text[i + 1] = '/' then
                    i <- i + 2

                    while i < len && text[i] <> '\n' do
                        i <- i + 1
                elif c = '(' && i + 1 < len && text[i + 1] = '*' then
                    i <- i + 2
                    let mutable depth = 1

                    while i < len && depth > 0 do
                        match skipStringLiteral text i with
                        | Some next -> i <- next
                        | None ->
                            if text[i] = '(' && i + 1 < len && text[i + 1] = '*' then
                                depth <- depth + 1
                                i <- i + 2
                            elif text[i] = '*' && i + 1 < len && text[i + 1] = ')' then
                                depth <- depth - 1
                                i <- i + 2
                            else
                                i <- i + 1
                elif c = '$' && i + 1 < len && text[i + 1] = '"' then
                    found <- Some "interpolated string $\""
                elif c = '$' && i + 2 < len && text[i + 1] = '@' && text[i + 2] = '"' then
                    found <- Some "interpolated string $@\""
                elif c = '@' && i + 2 < len && text[i + 1] = '$' && text[i + 2] = '"' then
                    found <- Some "interpolated string @$\""
                elif c = '$' && i + 1 < len && text[i + 1] = '$' then
                    let mutable j = i

                    while j < len && text[j] = '$' do
                        j <- j + 1

                    if
                        j < len
                        && (text[j] = '"' || (text[j] = '@' && j + 1 < len && text[j + 1] = '"'))
                    then
                        found <- Some "interpolated string $$\""
                    else
                        i <- j
                else
                    match skipStringLiteral text i with
                    | Some next -> i <- next
                    | None ->
                        if c = '\'' then
                            if i + 2 < len && text[i + 1] <> '\\' && text[i + 2] = '\'' then
                                i <- i + 3
                            elif i + 3 < len && text[i + 1] = '\\' && text[i + 3] = '\'' then
                                i <- i + 4
                            else
                                i <- i + 1
                        elif Char.IsLetter c || c = '_' then
                            let start = i
                            i <- i + 1

                            while i < len && (Char.IsLetterOrDigit text[i] || text[i] = '_' || text[i] = '\'') do
                                i <- i + 1

                            let ident = text.Substring(start, i - start)

                            if printfIdent.Contains ident then
                                found <- Some ident
                        else
                            i <- i + 1

            found

        // Self-check strings, comments, char literals, type variables, and interpolated forms.
        for allowed in
            [
                "let x = \":$\""
                "// printfn \"no\""
                "(* printfn \"no\" *)"
                "let x = \"printfn\""
                "let x = \"\"\"foo \"printfn\" bar\"\"\""
                "let x = @\"a\"\"printfn\"\"b\""
                "let x = \"a\\\"printfn\\\"b\""
            ] do
            Assert.True(Option.isNone (findViolation allowed), $"Unexpected violation for: {allowed}")

        for forbidden in
            [
                "let x = $\"hi {y}\""
                "let x = @$\"hi {y}\""
                "let x = $@\"hi {y}\""
                "printfn \"hi\""
                "let x = @\"a\"\"b\"; printfn \"x\""
                "let x = \"a\\\"b\"; printfn \"x\""
                "let x = \"\"\"foo \" \"\"\"\nprintfn \"x\""
                "let x = \"\"\"\\\"\"\"\nprintfn \"x\""
                "(* \" *)\" *) let x = \"hi\"; printfn \"boom\""
                "(* \" (* \" *) printfn \"boom\""
                "let q = '\"'; printfn \"x\""
                "let s = '\\''; printfn \"x\""
                "let f (x: 'T) = printfn \"x\""
            ] do
            Assert.True(Option.isSome (findViolation forbidden), $"Missed violation for: {forbidden}")

        for source in sources do
            match findViolation (IO.File.ReadAllText(source)) with
            | Some hit -> Assert.Fail($"Forbidden printf/interpolation '{hit}' in {source}")
            | None -> ()

    [<Fact>]
    let ``Control.cleanupFailure rejects null synchronously`` () =
        let failure =
            Assert.Throws<ArgumentNullException>(fun () -> Control.cleanupFailure (Unchecked.defaultof<exn>) |> ignore)

        Assert.Equal("error", failure.ParamName)
