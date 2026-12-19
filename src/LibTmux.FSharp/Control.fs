namespace LibTmux.FSharp

open System
open System.Collections.Generic
open System.Runtime.ExceptionServices
open System.Threading
open System.Threading.Tasks
open LibTmux

[<RequireQualifiedAccess>]
type StreamStep<'State> =
    | Continue of state: 'State
    | Stop of state: 'State

    override this.ToString() =
        match this with
        | Continue _ -> "continue"
        | Stop _ -> "stop"

module private AsyncCleanup =
    let private combinedMarker = obj ()

    let run (cleanupKey: string) (work: unit -> Task<'T>) (cleanup: unit -> Task) =
        backgroundTask {
            let mutable outcome: Result<'T, exn> option = None

            try
                let! result = work ()
                outcome <- Some(Ok result)
            with error ->
                outcome <- Some(Error error)

            let mutable cleanupFailure: exn option = None

            try
                do! cleanup ()
            with error ->
                cleanupFailure <- Some error

            match outcome, cleanupFailure with
            | Some(Ok result), None -> return result
            | Some(Ok _), Some cleanup ->
                ExceptionDispatchInfo.Capture(cleanup).Throw()
                return Unchecked.defaultof<'T>
            | Some(Error primary), None ->
                ExceptionDispatchInfo.Capture(primary).Throw()
                return Unchecked.defaultof<'T>
            | Some(Error primary), Some cleanup ->
                primary.Data[cleanupKey] <-
                    match primary.Data[cleanupKey] with
                    | :? AggregateException as existing when
                        obj.ReferenceEquals(existing.Data[cleanupKey], combinedMarker)
                        ->
                        let combined =
                            AggregateException(
                                seq {
                                    yield! existing.InnerExceptions
                                    yield cleanup
                                }
                            )

                        combined.Data[cleanupKey] <- combinedMarker
                        combined :> exn
                    | :? exn as existing ->
                        let combined = AggregateException([| existing; cleanup |])
                        combined.Data[cleanupKey] <- combinedMarker
                        combined :> exn
                    | _ -> cleanup

                ExceptionDispatchInfo.Capture(primary).Throw()
                return Unchecked.defaultof<'T>
            | None, _ -> return invalidOp "The asynchronous resource scope did not finish its work."
        }

[<RequireQualifiedAccess>]
module Control =
    [<Literal>]
    let private CleanupFailureKey = "LibTmux.FSharp.CleanupFailure"

    let enter (cancellationToken: CancellationToken) (server: LibTmux.Server) =
        server.EnterControlModeAsync(cancellationToken = cancellationToken)

    let enterSession (cancellationToken: CancellationToken) (session: LibTmux.Session) =
        session.Server.EnterControlModeAsync(session.Id.ToString(), cancellationToken)

    let useSession (work: IControlModeSession -> Task<'State>) (session: IControlModeSession) =
        AsyncCleanup.run CleanupFailureKey (fun () -> work session) (fun () -> session.DisposeAsync().AsTask())

    let withSession
        (cancellationToken: CancellationToken)
        (work: IControlModeSession -> Task<'State>)
        (server: LibTmux.Server)
        =
        backgroundTask {
            let! session = enter cancellationToken server
            return! useSession work session
        }

    let events (session: IControlModeSession) = session.Events

    let tryParseNotification (notification: TmuxNotificationEvent) =
        if isNull (box notification) then
            None
        else
            match notification.TryParse() with
            | true, parsed -> Some parsed
            | false, _ -> None

    let watchPane (pane: LibTmux.Pane) (session: IControlModeSession) =
        PaneObservation.WatchAsync(session, pane)

    let watchPanes (panes: LibTmux.Pane list) (session: IControlModeSession) =
        PaneObservation.WatchAsync(session, (panes :> IReadOnlyCollection<LibTmux.Pane>))

    let private consume
        (cancellationToken: CancellationToken)
        (source: IAsyncEnumerable<'T>)
        (work: IAsyncEnumerator<'T> -> Task<'Result>)
        =
        backgroundTask {
            let reader = source.GetAsyncEnumerator(cancellationToken)

            return!
                AsyncCleanup.run CleanupFailureKey (fun () -> work reader) (fun () -> reader.DisposeAsync().AsTask())
        }

    let iter (cancellationToken: CancellationToken) (handler: 'T -> Task) (source: IAsyncEnumerable<'T>) =
        consume cancellationToken source (fun reader ->
            backgroundTask {
                let mutable reading = true

                while reading do
                    let! next = reader.MoveNextAsync()

                    if next then
                        do! handler reader.Current
                    else
                        reading <- false
            })

    let foldWhile
        (cancellationToken: CancellationToken)
        (folder: 'State -> 'T -> Task<StreamStep<'State>>)
        (initial: 'State)
        (source: IAsyncEnumerable<'T>)
        =
        consume cancellationToken source (fun reader ->
            backgroundTask {
                let mutable state = initial
                let mutable reading = true

                while reading do
                    let! next = reader.MoveNextAsync()

                    if next then
                        let! step = folder state reader.Current

                        match step with
                        | StreamStep.Continue nextState -> state <- nextState
                        | StreamStep.Stop nextState ->
                            state <- nextState
                            reading <- false
                    else
                        reading <- false

                return state
            })

    let cleanupFailure (error: exn) =
        match error.Data[CleanupFailureKey] with
        | :? exn as cleanup -> Some cleanup
        | _ -> None

[<RequireQualifiedAccess>]
module Mirror =
    let start (cancellationToken: CancellationToken) (anchor: LibTmux.Session) =
        ServerMirror.OpenAsync(anchor, cancellationToken = cancellationToken)

    let startRefreshing (cancellationToken: CancellationToken) (every: TimeSpan) (anchor: LibTmux.Session) =
        ServerMirror.OpenAsync(anchor, every, cancellationToken)

    let current (mirror: ServerMirror) = mirror.Current

    let views (mirror: ServerMirror) = mirror.WatchAsync()

    let waitUntil
        (cancellationToken: CancellationToken)
        (timeout: TimeSpan)
        (condition: ServerMirrorView -> bool)
        (mirror: ServerMirror)
        =
        mirror.WaitUntilAsync(Func<_, _> condition, timeout, cancellationToken)

    let tryWaitUntil
        (cancellationToken: CancellationToken)
        (timeout: TimeSpan)
        (condition: ServerMirrorView -> bool)
        (mirror: ServerMirror)
        =
        backgroundTask {
            let! view =
                mirror.WaitForMatchAsync(Func<_, _> condition, timeout, cancellationToken)

            return Option.ofObj view
        }
