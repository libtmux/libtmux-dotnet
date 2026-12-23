open System
open System.Collections.Generic
open System.IO
open System.Threading
open LibTmux
open LibTmux.FSharp

let runAsync () =
    task {
        use deadline = new CancellationTokenSource(TimeSpan.FromSeconds 15.)
        let token = deadline.Token
        let timeout = TimeSpan.FromSeconds 4.
        let directory = Directory.CreateTempSubdirectory "libtmux-example-"

        try
            let options =
                ServerConnectionOptions(
                    SocketPath = Path.Combine(directory.FullName, "tmux"),
                    ConfigurationFile = "/dev/null"
                )

            use! owned = options |> Server.createOwned token

            // The dashboard paints row 2 and parks its cursor on row 12.
            let program =
                """exec /bin/sh -c 'printf "\033[2;1Hqueued\033[12;1H"; """
                + "read -r step; "
                + """printf "\033[2;1Hpassed\033[12;1H"; exec cat'"""

            let spec = SessionSpec.running "dashboard" program
            let! session = owned.Value |> Server.newSession token spec

            let! pane = session |> Session.activePane token

            let waitForStatus status =
                task {
                    let hasStatus (rows: IReadOnlyList<string>) =
                        rows.Count > 1 && rows[1].TrimEnd() = status

                    let! result = pane |> Pane.waitUntil token timeout hasStatus

                    if not result.Found then
                        invalidOp $"Expected {status}, got {result.Outcome}."
                }

            do! waitForStatus "queued"
            do! pane |> Pane.pressKey token "Enter"
            do! waitForStatus "passed"
            let! screen = pane |> Pane.capture token (CapturePaneRequest())
            printfn "%s" (screen[1].TrimEnd())
        finally
            directory.Delete true
    }

runAsync().GetAwaiter().GetResult()
