open System
open System.IO
open System.Threading
open System.Threading.Tasks
open LibTmux
open LibTmux.FSharp

let runAsync () =
    task {
        use deadline = new CancellationTokenSource(TimeSpan.FromSeconds 15.)
        let token = deadline.Token

        let socketRoot = Directory.CreateTempSubdirectory "libtmux-example-"

        use _cleanup =
            { new IDisposable with
                member _.Dispose() = socketRoot.Delete true
            }

        let options =
            ServerConnectionOptions(
                SocketPath = Path.Combine(socketRoot.FullName, "tmux.sock"),
                ConfigurationFile = "/dev/null"
            )

        use! owned = options |> Server.createOwned token

        let spec = SessionSpec.running "watch" "/bin/cat"
        let! session = owned.Value |> Server.newSession token spec
        use! client = session |> Control.enterSession token
        let events = Control.events client

        let subscription = "windows"
        let format = "#{session_windows}"
        let! _ = client.SubscribeSessionAsync(subscription, format, token)

        let nextCount _ (event: TmuxEvent) =
            let step =
                match event with
                | :? TmuxNotificationEvent as change when
                    change.Name = "subscription-changed"
                    && Seq.tryHead change.Arguments = Some subscription
                    ->
                    StreamStep.Stop(Seq.tryLast change.Arguments)
                | _ -> StreamStep.Continue None

            Task.FromResult step

        let printCount expected =
            task {
                let! report = events |> Control.foldWhile token nextCount None

                match report with
                | Some count ->
                    if count <> expected then
                        invalidOp $"Expected {expected}, got {count}."

                    printfn $"windows: {count}"
                | None -> invalidOp "The control client ended before reporting."
            }

        // Wait for the initial sample before changing what tmux will sample.
        do! printCount "1"
        let newWindow = NewWindowRequest(Name = "logs", Command = "/bin/cat")
        let! _ = session |> Session.newWindow token newWindow
        do! printCount "2"
    }

runAsync().GetAwaiter().GetResult()
