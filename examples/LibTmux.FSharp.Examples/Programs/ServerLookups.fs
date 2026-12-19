// fsharp-snippet: ServerLookups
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

        use! demo =
            owned.Value
            |> Server.newOwnedSession
                token
                { SessionSpec.named "demo" with
                    Windows = [ WindowSpec.running "shell" "/bin/sh" ]
                }

        let server = owned.Value
        let! windows = server |> Server.windows |> Query.list token
        let! panes = server |> Server.panes |> Query.list token
        let window = windows |> Seq.exactlyOne
        let pane = panes |> Seq.exactlyOne

        use! _control = server |> Control.enter token
        let! clients = server |> Server.clients |> Query.list token
        let client = clients |> Seq.exactlyOne

        let! foundSession = server |> Server.tryFindSession token demo.Value.Id
        let! foundWindow = server |> Server.tryFindWindow token window.Id
        let! foundPane = server |> Server.tryFindPane token pane.Id
        let! foundClient = server |> Server.tryFindClient token client.Name

        let! missingSession =
            server |> Server.tryFindSession token (SessionId Int32.MaxValue)

        let! missingWindow = server |> Server.tryFindWindow token (WindowId Int32.MaxValue)
        let! missingPane = server |> Server.tryFindPane token (PaneId Int32.MaxValue)
        let! missingClient = server |> Server.tryFindClient token (client.Name + "-missing")

        let formatStringOption (value: string option) =
            match value with
            | Some text -> $"Some \"{text}\""
            | None -> "None"

        let formatBoolOption (value: bool option) =
            match value with
            | Some flag ->
                let text = if flag then "true" else "false"
                $"Some {text}"
            | None -> "None"

        let missingFlags =
            [
                missingSession.IsSome
                missingWindow.IsSome
                missingPane.IsSome
                missingClient.IsSome
            ]
            |> List.map (fun flag -> if flag then "true" else "false")
            |> String.concat "; "

        printfn "session: %s" (formatStringOption (foundSession |> Option.map _.Name))
        printfn "window: %s" (formatStringOption (foundWindow |> Option.map _.Name))
        printfn "pane: %s" (formatBoolOption (foundPane |> Option.map (fun found -> found.Id = pane.Id)))
        printfn "client: %s" (formatBoolOption (foundClient |> Option.map (fun found -> found.Name = client.Name)))
        printfn "missing: [%s]" missingFlags
    }

runAsync().GetAwaiter().GetResult()
// endfsharp-snippet
