open System
open System.Threading
open LibTmux
open LibTmux.FSharp

let check label condition =
    if not condition then
        failwith label

    printfn "PASS %s" label

let private testTmux () =
    let nonBlank (candidate: string) =
        if isNull candidate || String.IsNullOrWhiteSpace candidate then
            None
        else
            Some candidate

    nonBlank (Environment.GetEnvironmentVariable "LIBTMUX_TEST_TMUX")
    |> Option.orElseWith (fun () -> nonBlank (Environment.GetEnvironmentVariable "LIBTMUX_TMUX"))
    |> Option.defaultValue "tmux"

let run () =
    task {
        use deadline = new CancellationTokenSource(TimeSpan.FromSeconds 10.)
        let token = deadline.Token

        for name in
            [
                "TMUX"
                "TMUX_PANE"
                "LIBTMUX_SOCKET"
                "LIBTMUX_SOCKET_PATH"
                "LIBTMUX_SOCKET_NAME"
            ] do
            Environment.SetEnvironmentVariable(name, null)

        let binary = testTmux ()

        let options =
            ServerConnectionOptions(
                SocketName = "libtmux-fsharp-sdk10-" + Guid.NewGuid().ToString("N"),
                ConfigurationFile = "/dev/null",
                TmuxBinaryPath = binary
            )

        use! scope = LibTmux.Server.CreateOwnedAsync(options, token)
        let server = scope.Value

        let! created =
            server.CreateSessionAsync(NewSessionRequest(Name = "sdk10", Command = "/bin/sh"), token)

        let! sessions = server |> Server.sessions |> Query.list token

        let named =
            sessions
            |> Query.matching (SessionFields.name |> Filter.startsWith "sdk")
            |> Selection.exactlyOne

        check
            "filters and selects with the SDK's FSharp.Core"
            (match named with
             | Ok session -> session.Id = created.Id
             | Error _ -> false)

        let! found = server |> Server.tryFindSession token created.Id
        check "runs task helpers with the SDK's FSharp.Core" (found |> Option.exists (fun s -> s.Id = created.Id))
    }

[<EntryPoint>]
let main _ =
    let fsharpCore = typeof<option<int>>.Assembly.GetName().Version
    check $"runs on .NET 10 with FSharp.Core {fsharpCore}" (Environment.Version.Major = 10 && fsharpCore.Major = 10)
    run().GetAwaiter().GetResult()
    0
