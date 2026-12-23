open System
open System.IO
open System.Threading
open LibTmux
open LibTmux.FSharp

let runAsync () =
    task {
        use deadline = new CancellationTokenSource(TimeSpan.FromSeconds 10.)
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

        let createSession name =
            let spec = SessionSpec.running name "/bin/cat"
            owned.Value |> Server.newSession token spec

        let! alpha = createSession "alpha"
        let! beta = createSession "beta"
        let! sourceWindows = alpha |> Session.windows |> Query.list token
        let shared = sourceWindows |> Seq.exactlyOne

        let betaId = beta.Id.ToString()

        let linkRequest index =
            LinkWindowRequest(betaId, TargetIndex = index, Detach = true)

        for index in [ "4"; "7" ] do
            do! shared.LinkAsync(linkRequest index, token)

        let! placements = beta |> Session.windows |> Query.list token

        let at index =
            placements |> Seq.find (fun window -> window.Index = index)

        let four, seven = at 4, at 7
        let sevenKey = Window.placementKey seven

        let sameWindow = four.Id = shared.Id && seven.Id = shared.Id

        if not sameWindow || Window.placementKey four = sevenKey then
            invalidOp "Expected two placements of the same window."

        let first = $"{beta.Name}:{four.Index}"
        let second = $"{beta.Name}:{seven.Index}"
        printfn "%s and %s share a window ID." first second

        let! _ = beta.SelectWindowAsync("7", token)
        let! currentWindows = beta |> Session.windows |> Query.list token
        let active = currentWindows |> Seq.find _.IsActive

        if Window.placementKey active <> sevenKey then
            invalidOp $"Expected {second}. tmux selected index {active.Index}."

        printfn "Active window: %s:%d" beta.Name active.Index
    }

runAsync().GetAwaiter().GetResult()
