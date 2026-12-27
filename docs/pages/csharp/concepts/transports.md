---
port: csharp
route: concepts/transports
title: Control mode vs one-shot
description: Choose between the shared control client, one process per command, command batches, and persistent connections.
sidebar:
  label: Control mode vs one-shot
  group: Concepts
  order: 3
tableOfContents: true
---

tmux takes commands from short-lived processes and from attached control-mode
clients, and it accepts several commands in one invocation:

1. **One process per command.** A fresh `tmux` process sends one request to
   the server, prints the result, and exits.
2. **A control-mode client.** `tmux -C attach-session` starts one long-lived
   tmux process that stays attached and speaks a line-oriented protocol over
   its stdout: commands go in, replies and asynchronous notifications
   (`%window-add`, `%output`, ...) come out, without starting a process per
   call.
3. **One invocation, several commands.** tmux accepts more than one command
   per invocation (`;`-joined, or one `-F`-tagged `list-*` per line).

<a id="where-each-port-draws-the-line"></a>

## Available transports

By default, from tmux 3.7 and except on Windows, a connection sends most
one-shot commands through a shared background control client that the library
manages. Below tmux 3.7 and on Windows, every command runs as its own process.
These commands always run as their own `tmux` process:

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

To run one process per command on every tmux version, connect with
`new ServerConnectionOptions { TransportMode = TmuxTransportMode.Process }`.
Setting `LIBTMUX_CONTROL_TRANSPORT=0` in the process environment does the same
for every connection whose `ServerConnectionOptions.ChildEnvironment` does not
set that variable. A connection that sets it there uses its own value instead,
so `0` in `ChildEnvironment` turns the shared client off for that connection
alone.

`Server.Chain` sends a group of commands as one request, and
`EnterControlModeAsync` opens a control-mode connection you own. Their
reference pages cover batching and control-mode setup.

Choose based on whether you need command results, notifications, or a batch of
changes.

<a id="notifications-and-commands-are-separable"></a>

## Persistent connections need tmux 3.7

Use `EnterControlModeAsync` for commands on a persistent connection and for
tmux's notifications. A control client that LibTmux manages needs tmux 3.7 or
newer. On an older server `EnterControlModeAsync` throws
`TmuxVersionTooLowException` before attaching anything, because attaching a
control client can crash tmux before 3.7.

## A control client is a real client

A control-mode connection attaches a tmux client, and so does the shared
client behind one-shot commands. Each appears in `list-clients`, increments
`session_attached`, and affects `exit-unattached`, `destroy-unattached`, client
hooks, and idle-client accounting. All connections to one endpoint in a process
share one background client, while each `EnterControlModeAsync` connection is
a client of its own.

The shared client attaches when a command first needs it and the server has a
session. It detaches when its session or the server ends, unless the session's
`detach-on-destroy` option switches clients to another session: `off`,
`previous` and `next` do when another session exists, and `no-detached` does
when a detached session exists. tmux then moves it to that session, and it
stays in use there. No timer detaches it when idle. After five minutes without
a command, the next command your program sends closes it, and a new client
attaches when a command needs one.

`Server.GetClientsAsync` does not list the shared client, and
`Session.Attached` does not count it. A `list-clients` you run yourself lists
it, and a format of your own that reads `#{session_attached}` counts it.

While the shared client is attached, a command you send through
`Server.ExecuteCommandAsync` without a target acts on the shared client's
session, not on the session tmux would pick for a separate process. A
`display-message -p` without `-c` reads `#{client_name}` and the other
`client_*` formats from the shared client. A window or pane you add to an
existing session opens in the session's directory unless you give it one, and
it does not take your program's `PATH`. Running one process per command avoids
these effects.

## Why fold several commands into one invocation

Creating an object can require a second command to read its resulting state.
Batching can reduce repeated reads and process starts.

A `Chain` sends its operations as one request. By default the request travels
over the shared control client. It runs as one `tmux` process instead when one
of its commands must run as a process, below tmux 3.7, or when the connection
runs one process per command.

<a id="choosing-a-lane"></a>

## What this costs in practice

The shared client avoids starting a process for most commands. A chain groups
a known sequence into one request. For occasional commands, keep the default;
measure your workload before changing transports for performance. Use a
control-mode connection when your program needs tmux events.

## Sending a command

This complete program starts a private tmux server in a new temporary
directory and sends one-shot commands to it with the default transport.
Disposing the `OwnedServerScope` stops only that server, and the program then
removes the directory.

`new-session` always runs as its own process. From tmux 3.7 the window and
pane reads, `send-keys` and `capture-pane` go over the shared client; below 3.7
they run as processes too. `GetClientsAsync` lists no clients on either
version.

```csharp title="Program.cs"
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LibTmux;

if (OperatingSystem.IsWindows())
    throw new PlatformNotSupportedException("Run this on Linux or macOS");

DirectoryInfo directory = Directory.CreateTempSubdirectory("libtmux-");
OwnedServerScope? owned = null;
Exception? failure = null;
try
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    CancellationToken token = timeout.Token;
    owned = await Server.CreateOwnedAsync(
        new ServerConnectionOptions
        {
            SocketPath = Path.Combine(directory.FullName, "tmux.sock"),
            ConfigurationFile = "/dev/null",
        }, token);
    Server server = owned.Value;

    // Start a session whose pane runs cat.
    Session session = await server.CreateSessionAsync(
        new NewSessionRequest { Name = "work", Command = "/bin/cat" }, token);

    // Find the pane, type into it, and capture until the text appears.
    Window window = (await session.GetWindowsAsync(token))[0];
    Pane pane = (await window.GetPanesAsync(token))[0];
    await pane.SendTextAsync("hello", cancellationToken: token);
    var lines = await pane.CaptureAsync(cancellationToken: token);
    while (!lines.Contains("hello"))
    {
        await Task.Delay(25, token);
        lines = await pane.CaptureAsync(cancellationToken: token);
    }
    Console.WriteLine($"{session.Name} {pane.Id}: hello");

    // Count the clients the library lists.
    var clients = await server.GetClientsAsync(token);
    Console.WriteLine($"clients listed: {clients.Count}");
}
catch (Exception error)
{
    failure = error;
    throw;
}
finally
{
    if (owned is not null)
    {
        try { await owned.DisposeAsync(); }
        catch (Exception stop)
        {
            Console.Error.WriteLine(
                $"Cannot stop tmux; kept {directory.FullName}");
            if (failure is null)
                throw;
            throw new AggregateException(failure, stop);
        }
    }
    directory.Delete(recursive: true);
}
```

## Setup and run

Use an empty directory on Linux or macOS with tmux 3.3a or newer and the
.NET 10 SDK; no existing tmux server is required. The project file installs
`LibTmux` 0.5.1 from NuGet
([source](https://github.com/libtmux/libtmux-dotnet/tree/872f001215c61998b31e806c0e11e7060b780c37/src/LibTmux))
and disables implicit imports, so every required import appears in the
program. Save both files using the displayed names.

```xml title="Transports.csproj"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>disable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="Program.cs" />
    <PackageReference Include="LibTmux" Version="0.5.1" />
  </ItemGroup>
</Project>
```

```console
$ dotnet build Transports.csproj --maxcpucount:1 &&
  dotnet run --project Transports.csproj --no-build
```

Expected program output:

```text
work %0: hello
clients listed: 0
```

## If the server stops responding

The ten-second timeout bounds every call that takes its token, so a pane that
never shows the text, or a server that never answers, ends that call with an
exception. Disposing the `OwnedServerScope` takes no token and gives its own
stop five seconds. In process mode, and below tmux 3.7, disposal throws if the
server has not exited by then, so the program ends instead of hanging.

From tmux 3.7, the default mode has no such limit: a server that has stopped
responding holds disposal until that server exits. When the stop fails,
disposal closes the shared control client and waits for that client's output to
end, which tmux keeps open until the server exits.

When disposal throws, the program keeps the directory and the socket in it,
prints the directory's path, and throws the error, inside an
`AggregateException` with the program's own error if one came first. A stop
that the server never answered fails with an `OperationCanceledException`, not
a `LibTmuxException`, so the program catches any `Exception` from disposal.

## Watch the control protocol

These commands attach a control client by hand, so tmux's own protocol is
visible. Before tmux 3.7, a notification that fires while a control client is
still identifying itself to the server crashes the server and ends every
session on it ([fixed in 3.7](https://github.com/tmux/tmux/commit/e5a2a25fafb8ee107c230d8acad694f6b635f8bb)).
Use tmux 3.7 or newer, and a private server named `protocol` that holds none of
your work.

Start the private server with one detached session:

```console
$ tmux -L protocol new-session -d
```

Attach a control client and send it `list-sessions` on standard input. Each
reply arrives between `%begin` and `%end` lines, and `%exit` marks the client
leaving when its input ends. Without the pipe, the client reads the commands
you type, and an empty line detaches it.

```console
$ printf 'list-sessions\n' | tmux -L protocol -C attach-session
```

Stop the private server:

```console
$ tmux -L protocol kill-server
```
