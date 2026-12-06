open System
open System.IO
open System.Threading
open LibTmux
open LibTmux.FSharp

let run () =
    task {
        use deadline = new CancellationTokenSource(TimeSpan.FromSeconds 15.)
        let token = deadline.Token
        let socketRoot = Directory.CreateTempSubdirectory "libtmux-example-"

        use _cleanup =
            { new IDisposable with
                member _.Dispose() = socketRoot.Delete true
            }

        let binary =
            [ "LIBTMUX_TEST_TMUX"; "LIBTMUX_TMUX" ]
            |> List.tryPick (Environment.GetEnvironmentVariable >> Option.ofObj)
            |> Option.defaultValue "tmux"

        let options =
            ServerConnectionOptions(
                SocketPath = Path.Combine(socketRoot.FullName, "tmux.sock"),
                ConfigurationFile = "/dev/null",
                TmuxBinaryPath = binary
            )

        use! owned = Server.createOwned token options
        let server = owned.Value

        let! anchor =
            server |> Server.newSession token (SessionSpec.running "example" "/bin/sh")

        let program =
            { ProgramSpec.create "/bin/sh" with
                Arguments = [ "-c"; "IFS= read -r line; printf 'received <%s>\\n' \"$line\"; exit 7" ]
            }

        let! result =
            server
            |> Program.withProgram token (Some(TimeSpan.FromSeconds 10.)) program (fun wait owner ->
                task {
                    use observation = CancellationTokenSource.CreateLinkedTokenSource wait
                    let first = Program.wait observation.Token owner
                    observation.Cancel()

                    try
                        let! _ = first
                        invalidOp "The first observation completed early."
                    with :? OperationCanceledException when observation.IsCancellationRequested ->
                        Console.WriteLine("observation cancelled")

                    do! owner.SendTextAsync("hello; literally", pressEnter = true, cancellationToken = wait)
                    return! Program.wait wait owner
                })

        match result.Exit with
        | ProgramExit.Exited 7 when List.contains "received <hello; literally>" result.Screen ->
            Console.WriteLine("received <hello; literally>")
            Console.WriteLine(result.Exit.ToString())
        | _ -> invalidOp "The terminal output or exit status was lost."

        let! sessions = server |> Server.sessions |> Query.list token

        match Seq.tryExactlyOne sessions with
        | Some remaining when remaining.Id.Equals(anchor.Id) -> ()
        | _ -> invalidOp "The application session remained after disposal."
    }

run().GetAwaiter().GetResult()
