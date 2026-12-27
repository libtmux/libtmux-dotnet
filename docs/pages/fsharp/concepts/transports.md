---
port: fsharp
route: concepts/transports
title: Commands and control mode
description: Use F# one-shot commands and persistent control connections with explicit cleanup.
sidebar:
  label: Commands and control mode
  group: Concepts
  order: 5
tableOfContents: true
---

Choose one-shot commands for bounded operations and a control connection when you need a persistent tmux client. Closing a client releases its resources; it does not mean the tmux server should be stopped.

[`Server.capture`](../../reference/libtmux-fsharp-server-capture/) returns a task and takes an explicit cancellation token. [`Control.withSession`](../../reference/libtmux-fsharp-control-withsession/) brackets a persistent control session and closes it when the callback finishes.

## Available transports

By default a connection sends most one-shot commands through a shared background
control client, and below tmux 3.7 every command runs as its own tmux process.
These commands always run as their own process:

- Waiting for another client: `wait-for`.
- Starting or ending a server or session, or attaching to one: `start-server`,
  `kill-server`, `new-session`, `kill-session` and `attach-session`.
- Removing or moving a window or pane: `kill-window`, `kill-pane`,
  `unlink-window`, `move-window`, `join-pane` and `move-pane`.
- Reading or writing a file: `source-file`, `save-buffer` and `load-buffer`.
- Running a shell command: `run-shell`, and `if-shell` without `-F`.
- Acting on a client, such as opening a menu on it or switching its session:
  `switch-client`, `detach-client`, `lock-client`, `suspend-client`,
  `refresh-client`, `choose-tree`, `choose-buffer`, `choose-client`,
  `display-menu`, `display-popup`, `display-panes`, `command-prompt` and
  `confirm-before`.
- Showing a message on a client, copying a buffer to its clipboard, or sending
  keys to it: `display-message` without `-p`, `set-buffer -w` and
  `send-keys -K`.

Other window and pane commands, such as `break-pane`, `swap-pane`,
`swap-window`, `respawn-pane` and `pipe-pane`, use the shared client like the
rest.

Set `TransportMode = TmuxTransportMode.Process` in `ServerConnectionOptions` to
run one process per command on every tmux version.

The shared client is an attached tmux client. A `list-clients` you run yourself
shows it and `#{session_attached}` counts it, so `exit-unattached` does not stop
the server and `destroy-unattached` does not destroy its session. The library's
own readings leave it out: `Server.clients` does not list it, and
`SessionFields.attached` ignores it, so a session that only the shared client is
attached to reads as unattached. A command with no target acts on the shared
client's session, and a window or pane you add opens in that session's directory
unless you give it one, without your program's `PATH`. From tmux 3.7, disposing
an `OwnedServerScope` also closes the shared client, so a server that has
stopped responding holds disposal until that server exits. Process mode avoids
these effects, and its disposal gives up after five seconds.

## Setup and run

Use an empty directory on Linux with tmux 3.3a or newer and the .NET 10 SDK. The control connection program needs tmux 3.7 or newer; older releases refuse it. The project file installs [`LibTmux.FSharp`](https://www.nuget.org/packages/LibTmux.FSharp/0.5.1) 0.5.1 from NuGet ([source](https://github.com/libtmux/libtmux-dotnet/tree/872f001215c61998b31e806c0e11e7060b780c37/src/LibTmux.FSharp)). Save the project file below, then save any complete program on this page. Each program has its own imports and entry point.

```xml title="Query.fsproj"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Example Condition="'$(Example)' == ''">Local</Example>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$(Example).fs" />
    <PackageReference Include="LibTmux.FSharp" Version="0.5.1" />
  </ItemGroup>
</Project>
```

Each program starts a private tmux server in a new temporary directory and creates two sessions: `work-one` with an `editor` window, and `work-two` with a `logs` window. Each pane runs `cat` so it stays alive. The program connects to that socket by path, runs its example, and stops only that server when it finishes or fails. If tmux cannot be stopped, the program keeps the directory, prints its location and fails with the stop error in place of any earlier one. From tmux 3.7, a server that has stopped responding [holds disposal until it exits](#available-transports).

Each run starts from the same two-session fixture. Programs do not depend on another example having run first. Their assertions fail if the observed result differs.

## Run a bounded command and inspect its result

Read the session list and filter it locally. The program bounds startup, connection and reads with a ten-second timeout so an unavailable server fails visibly.

```fsharp title="Local.fs"
open System
open System.IO
open System.Threading
open System.Threading.Tasks
open LibTmux
open LibTmux.FSharp

let example (server: LibTmux.Server) (token: CancellationToken) = task {
    let! captured = server |> Server.capture token SnapshotDepth.Sessions
    let prefix = Filter.startsWith "work-" SessionFields.name
    let matching = captured.Sessions |> Query.matching prefix
    let names = matching |> Seq.map (fun session -> session.Name) |> Seq.sort |> Seq.toList
    if names <> [ "work-one"; "work-two" ] then failwith "Unexpected sessions"
    printfn "%s" (String.concat ", " names)
    let native = captured.Sessions |> Seq.filter (fun session -> session.Name.StartsWith("work-"))
    if Seq.length native <> matching.Count then failwith "Local filters disagree"
    let onlyOne = Filter.allOf [
        Filter.startsWith "work-" SessionFields.name
        Filter.eq "work-one" SessionFields.name
    ]
    let selected = captured.Sessions |> Query.matching onlyOne
    if selected.Count <> 1 || selected[0].Name <> "work-one" then failwith "Wrong AND result"
    let either = Filter.oneOf [ "work-one"; "work-two" ] SessionFields.name
    if (captured.Sessions |> Query.matching either).Count <> 2 then failwith "Wrong OR result"
    let excluded = Filter.eq "work-one" SessionFields.name |> Filter.negate
    let remaining = captured.Sessions |> Query.matching excluded
    if remaining.Count <> 1 || remaining[0].Name <> "work-two" then failwith "Wrong NOT result"
}

let run () = task {
    let directory = Directory.CreateTempSubdirectory("libtmux-example-")
    let mutable owned: OwnedServerScope = null
    try
        use timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10.0))
        let token = timeout.Token
        let socket = Path.Combine(directory.FullName, "tmux.sock")
        let options =
            ServerConnectionOptions(
                SocketPath = socket, ConfigurationFile = "/dev/null")
        let! scope = LibTmux.Server.CreateOwnedAsync(options, token)
        owned <- scope
        for name, window in [ "work-one", "editor"; "work-two", "logs" ] do
            let request =
                NewSessionRequest(
                    Name = name, WindowName = window, Command = "/bin/cat")
            let! _ = scope.Value.CreateSessionAsync(request, token)
            ()
        let! server = LibTmux.Server.ConnectAsync(
            ServerConnectionOptions(SocketPath = socket), token)
        do! example server token
    finally
        if not (isNull owned) then
            try owned.DisposeAsync().AsTask().GetAwaiter().GetResult()
            with _ ->
                eprintfn "Cannot stop tmux; kept %s" directory.FullName
                reraise ()
        directory.Delete(true)
}

[<EntryPoint>]
let main _ =
    try
        run().GetAwaiter().GetResult()
        0
    with error ->
        eprintfn "%O" error
        1
```

```console
$ dotnet build Query.fsproj --maxcpucount:1 -p:Example=Local &&
  dotnet run --project Query.fsproj --no-build -p:Example=Local
```

Expected program output:

```text
work-one, work-two
```

## Open and close a control client

Send `list-sessions` over a persistent control connection, verify the response, then close the control client. A subsequent ordinary read verifies the tmux server still has both sessions.

```fsharp title="Control.fs"
open System
open System.IO
open System.Threading
open System.Threading.Tasks
open LibTmux
open LibTmux.FSharp

let example (server: LibTmux.Server) (token: CancellationToken) = task {
    do! server |> Control.withSession token (fun control -> task {
        let command = TmuxCommand.Create("list-sessions", "-F", "#{session_name}")
        let! lines = control.SendAsync(command, token)
        let names = lines |> Seq.sort |> Seq.toList
        if names <> [ "work-one"; "work-two" ] then failwith "Unexpected sessions"
        printfn "%s" (String.concat ", " names)
    })
    let! captured = server |> Server.capture token SnapshotDepth.Sessions
    if captured.Sessions.Count <> 2 then failwith "Server lost its sessions"
    printfn "control client closed; server still running"
}

let run () = task {
    let directory = Directory.CreateTempSubdirectory("libtmux-example-")
    let mutable owned: OwnedServerScope = null
    try
        use timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10.0))
        let token = timeout.Token
        let socket = Path.Combine(directory.FullName, "tmux.sock")
        let options =
            ServerConnectionOptions(
                SocketPath = socket, ConfigurationFile = "/dev/null")
        let! scope = LibTmux.Server.CreateOwnedAsync(options, token)
        owned <- scope
        for name, window in [ "work-one", "editor"; "work-two", "logs" ] do
            let request =
                NewSessionRequest(
                    Name = name, WindowName = window, Command = "/bin/cat")
            let! _ = scope.Value.CreateSessionAsync(request, token)
            ()
        let! server = LibTmux.Server.ConnectAsync(
            ServerConnectionOptions(SocketPath = socket), token)
        do! example server token
    finally
        if not (isNull owned) then
            try owned.DisposeAsync().AsTask().GetAwaiter().GetResult()
            with _ ->
                eprintfn "Cannot stop tmux; kept %s" directory.FullName
                reraise ()
        directory.Delete(true)
}

[<EntryPoint>]
let main _ =
    try
        run().GetAwaiter().GetResult()
        0
    with error ->
        eprintfn "%O" error
        1
```

```console
$ dotnet build Query.fsproj --maxcpucount:1 -p:Example=Control &&
  dotnet run --project Query.fsproj --no-build -p:Example=Control
```

Expected program output:

```text
work-one, work-two
control client closed; server still running
```

## Timeouts and ownership

An operation that times out may already have reached tmux. Read the current state before retrying a mutation such as creating a window. A cancellation signal does not roll back a completed tmux command.

Here each program owns the private server and stops it after its work is done. An application connecting to an existing server should close its own client resources and leave that server running. See [attaching to tmux](../../guides/attaching-to-tmux/) for the connection-only example.
