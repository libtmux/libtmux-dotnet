// fsharp-snippet: Quickstart
open System
open System.IO
open System.Threading
open LibTmux
open LibTmux.FSharp

let runAsync () =
    task {
        use deadline = new CancellationTokenSource(TimeSpan.FromSeconds 30.)
        let token = deadline.Token

        // A server of its own on a private socket, without user configuration.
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

        // One session whose window runs a plain shell.
        let! session =
            owned.Value |> Server.newSession token (SessionSpec.running "build" "/bin/sh")

        // Narrow the listing in tmux, then recheck every row.
        let! active =
            session
            |> Session.panes
            |> Query.where (PaneFields.active |> Filter.eq true)
            |> Query.list token

        printfn "active panes in build: %d" active.Count

        // Type a command and wait for what it prints, not for its echo.
        let! printed =
            active[0] |> Pane.sendAndWait token (TimeSpan.FromSeconds 10.) "echo ok" "ok"

        printfn "pane printed ok: %b" printed.Found
    }

runAsync().GetAwaiter().GetResult()
// endfsharp-snippet
