// fsharp-snippet: ServerFilters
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

        use! _worker =
            owned.Value
            |> Server.newOwnedSession
                token
                { SessionSpec.named "worker" with
                    Windows = [ WindowSpec.running "jobs" "/bin/sh" ]
                }

        let server = owned.Value
        let! sessions = server |> Server.sessions |> Query.list token

        let nativeMatches =
            sessions
            |> Seq.filter (fun session -> session.Name.StartsWith("de", StringComparison.Ordinal))
            |> Seq.toList

        let portableMatches =
            sessions |> Query.matching (Filter.startsWith "de" SessionFields.name)

        let! windows = server |> Server.windows |> Query.list token

        let matchingWindows =
            windows |> Query.matching (Filter.eq "shell" WindowFields.name)

        let! captured = server |> Server.capture token SnapshotDepth.Panes

        let demoSession =
            captured.Sessions |> Seq.find (fun session -> session.Id = demo.Value.Id)

        let demoPane = demoSession.Windows |> Seq.collect _.Panes |> Seq.exactlyOne

        let paneFilter = Filter.eq demoPane.Id PaneFields.id
        let matchingPanes = captured.Panes |> Query.matching paneFilter

        let hasDemoPane =
            paneFilter |> Filter.any WindowFields.panes |> Filter.any SessionFields.windows

        let matchingParents = captured.Sessions |> Query.matching hasDemoPane

        use! _control = server |> Control.enter token
        let! clients = server |> Server.clients |> Query.list token

        let controlClients =
            clients |> Query.matching (Filter.eq true ClientFields.controlMode)

        let names (sessions: seq<LibTmux.Session>) =
            "["
            + (sessions |> Seq.map (fun s -> $"\"{s.Name}\"") |> String.concat "; ")
            + "]"

        let windowNames =
            "["
            + (matchingWindows |> Seq.map (fun w -> $"\"{w.Name}\"") |> String.concat "; ")
            + "]"

        printfn "native: %s" (names nativeMatches)
        printfn "portable: %s" (names portableMatches)
        printfn "windows: %s" windowNames
        printfn "panes: %d" matchingPanes.Count
        printfn "parents: %s" (names matchingParents)
        printfn "control clients: %d" controlClients.Count
    }

runAsync().GetAwaiter().GetResult()
// endfsharp-snippet
