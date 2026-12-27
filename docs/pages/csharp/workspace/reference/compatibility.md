---
title: Runtime and configuration support
description: Runtime requirements and configuration boundaries for the C# workspace command.
port: csharp
product: workspace
sidebar:
  label: Runtime and configuration support
  group: "Reference"
  order: 30
tableOfContents: true
---

`tmux-workspace` is the .NET command for loading and capturing tmux
workspaces. The [installation guide](../../guides/installation/) sets up the
command and runs a session on a private socket. The walkthroughs require tmux
3.3a or newer. A daemon older than 3.3a is refused before any effect; see [tmux support](../../../../tmux/guides/tmux-support/).

## Runtime and execution

The command is a .NET tool that runs on .NET 10 or .NET 11. Native services
handle loading, capture, discovery, search, conversion, import and editing.

Plugins, custom builders and `shell` use an optional interpreter with tmuxp
1.74.0. Set `TMUX_WORKSPACE_PYTHON` to select it. Use detached loading for
extension workspaces when terminal handoff is unavailable.

`LibTmux.Workspace` is a separate library API. Its parser and builder contract
does not define every configuration feature accepted by the CLI.

## Configuration and failure handling

Read [configuration](../../configuration/) for the CLI's fields. Unsupported
execution fields fail visibly; generic [conversion](../../cli/convert/)
preserves document values without proving that they can be executed.

Use [machine output](../output/) for automation and check both the process
status and any retained effects. Capture reads live tmux state; it cannot
recover original command arguments, scripts, comments or application state.

[Examples](../../examples/gallery/) provide complete starter documents. Their
pane commands can need additional applications and directories when adapted.
Use [library internals](../../internals/) for the programmatic builder.

[CLI source](https://github.com/libtmux/libtmux-dotnet/blob/872f001215c61998b31e806c0e11e7060b780c37/src/LibTmux.Workspace.Cli/README.md).
