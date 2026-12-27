---
title: Connect an MCP client
description: Install the .NET tool, select its tmux endpoint, and verify discovery.
port: csharp
product: mcp
equivalence: mcp-client-setup
sidebar:
  group: Guides
  order: 10
---

Configure your MCP client to launch `libtmux-mcp`. The executable selects one
tmux socket and its tools at startup, then serves MCP over stdin and stdout.
Use Linux, macOS, or WSL with tmux 3.3a or newer and a compatible .NET runtime.

The examples here use the [published package](https://www.nuget.org/packages/LibTmux.Mcp/0.5.1)
and its [source contract](https://github.com/libtmux/libtmux-dotnet/blob/872f001215c61998b31e806c0e11e7060b780c37/src/LibTmux.Mcp/README.md).

## Install the tool

Install the pinned release with the .NET SDK:

```console
$ dotnet tool install \
    --global \
    --version 0.5.1 \
    LibTmux.Mcp
```

The package targets .NET 10 and .NET 11. It installs the `libtmux-mcp`
executable; `dotnet add package` is not the installation method for this tool.
The client's launch environment must include the .NET tools directory on
`PATH`, normally [`$HOME/.dotnet/tools`](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-tool-install#global-tools)
on a POSIX host.

For a project-local installation and a complete C# client, use
[List sessions through MCP](../../examples/inspect-sessions/).

## Connect to an existing server

This client configuration selects the existing socket named `docs-agent`
and enables inspection tools:

```json
{
  "mcpServers": {
    "tmux": {
      "command": "libtmux-mcp",
      "env": {
        "LIBTMUX_SOCKET": "docs-agent",
        "LIBTMUX_TOOLSETS": "inspect"
      }
    }
  }
}
```

Use the name of the server you intend to inspect. A socket name corresponds
to tmux's `-L` option. `LIBTMUX_SOCKET_PATH` instead selects one absolute
socket path, corresponding to `-S`. If both are set, the path wins.

A pinned socket ignores an inherited `TMUX` value. `TMUX_PANE` can
identify the calling pane when the client runs inside the selected server;
discovery and mutation tools use that context to avoid inappropriate input
to the caller. Explicitly selecting a socket still requires checking that it
is the server you intend to control.

Ask the connected client to list tools, read `tmux://capabilities`, and call
[`list_sessions`](../../tools/list_sessions/). Check the reported socket and
session names before sending input. The capability resource records the
startup selection; use [`get_server_info`](../../tools/get_server_info/) and
the hierarchy tools for current state.

<a id="use-the-dedicated-server"></a>

## Leave the socket unset

Omit both socket variables and `libtmux-mcp` passes tmux no socket, so tmux
picks the server: the one named in `TMUX` when the client runs inside tmux,
otherwise the default socket. That is usually the server you work in.
`tmux://capabilities` reports the selector `default` for it. The tool passes
no `-f`, so a server tmux starts there reads your usual tmux configuration;
set `LIBTMUX_TMUX_CONFIG` to use another file. To keep the assistant on a
server of its own, set `LIBTMUX_SOCKET` to a name no server uses yet, such as
`assistant`.

A pinned socket with no server yet uses the tool's bundled minimal tmux
configuration. An explicit `LIBTMUX_TMUX_CONFIG` must be an absolute,
nonempty path. Every endpoint defaults to `inspect`, `manage`, and
`execute`; teardown requires an explicit selection. Select `inspect` when
that is all the client needs.

On shutdown, the MCP process leaves every tmux server running, including a
server its tools started. Closing an MCP client does not promise to stop work
already running in a pane. A server the tools started on a pinned socket also
outlives its last session, because the bundled configuration sets
`exit-empty off` and `exit-unattached off`. Stop the `assistant` server by its
socket name:

```console
$ tmux -L assistant kill-server
```

For a server on a `LIBTMUX_SOCKET_PATH` socket, give that path to `tmux -S`
instead of `-L`.

## Diagnose startup

Read stderr in the client's server log. Keep stdout exclusively for protocol
messages; a shell startup message on stdout can break the connection.

- If `libtmux-mcp` is not found, check the client's `PATH` or configure the
  installed executable's absolute path.
- If the tool cannot locate .NET, set `DOTNET_ROOT` to the runtime installation
  used by that client. Desktop launchers may not inherit a version manager's
  shell setup.
- Use `LIBTMUX_TMUX` to select a particular tmux executable. It is resolved
  when the MCP server starts.
- Use an absolute path in `LIBTMUX_SOCKET_PATH`. `LIBTMUX_SOCKET_NAME` on its
  own stops startup; use `LIBTMUX_SOCKET` for a socket name. The executable
  takes no positional socket argument.
- Check toolset and tool names against [Tool selection](../../topics/tool-selection/).
  Unknown names and malformed comma-separated lists stop startup.
- Remove `LIBTMUX_SAFETY` if it is present. This release rejects the retired
  variable instead of treating it as an additional policy.

Restart the MCP connection after changing its environment. Changing a
terminal's environment does not reconfigure a server process already running
inside another client.

The [startup implementation](https://github.com/libtmux/libtmux-dotnet/blob/872f001215c61998b31e806c0e11e7060b780c37/src/LibTmux.Mcp/Policy/McpStartup.cs)
defines socket selection and the default toolsets. The
[tool-selection implementation](https://github.com/libtmux/libtmux-dotnet/blob/872f001215c61998b31e806c0e11e7060b780c37/src/LibTmux.Mcp/Policy/CapabilitySelection.cs)
defines registration and filter precedence.
