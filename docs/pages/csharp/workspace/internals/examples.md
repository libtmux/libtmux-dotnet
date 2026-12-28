---
title: "C# workspace builder examples"
description: "Internal examples for building and inspecting workspaces through the C# API."
port: csharp
product: workspace
aliases: [examples/workspace-from-file]
sidebar:
  group: Internals
  label: Examples
  order: 3
tableOfContents: true
---

Build a two-window workspace, print its size, and remove its private tmux server.
Use a POSIX host with tmux on `PATH` and the .NET 10 SDK.

## Create the project

Create a new directory:

```console
$ mkdir dotnet-workspace-example
$ cd dotnet-workspace-example
```

Save the following project file. It installs the `LibTmux.Workspace` package and
its `LibTmux` dependency, both 0.5.1, from NuGet.

```xml title="WorkspaceExample.csproj"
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
    <PackageReference Include="LibTmux.Workspace" Version="0.5.1" />
  </ItemGroup>
</Project>
```

## Build and inspect

Save this complete program as `Program.cs` beside the project file:

```csharp title="Program.cs"
using System;
using System.Threading;
using System.Threading.Tasks;
using LibTmux;
using LibTmux.Workspace;

internal static class Program
{
    private static async Task Main()
    {
        if (OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("This example requires POSIX tmux.");

        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        WorkspaceFile workspace = WorkspaceFile.Parse("""
            session_name: built
            options:
              default-shell: /bin/sh
            windows:
              - window_name: editor
                panes:
                  - shell_command: echo editing
                  - shell_command: echo watching
              - window_name: server
                panes:
                  - shell_command: echo serving
            """);

        OwnedServerScope owned = await Server.CreateOwnedAsync(
            new ServerConnectionOptions
            {
                SocketName = $"workspace-{Guid.NewGuid():N}",
                ConfigurationFile = "/dev/null",
            },
            deadline.Token);
        Exception? failure = null;
        try
        {
            WorkspaceResult result = await new WorkspaceBuilder(owned.Value)
                .BuildAsync(workspace, deadline.Token);
            Console.WriteLine(
                $"{result.Session.Name}: {result.Windows.Count} windows");
            foreach (string unsupported in result.Unsupported)
                Console.WriteLine(unsupported);
        }
        catch (Exception error)
        {
            failure = error;
            throw;
        }
        finally
        {
            try { await owned.DisposeAsync(); }
            catch (Exception stop) when (failure is not null)
            {
                throw new AggregateException(failure, stop);
            }
        }
    }
}
```

Build and run it from the example directory:

```console
$ dotnet run --project WorkspaceExample.csproj --configuration Release
```

The program prints `built: 2 windows`. The `finally` block disposes the owned
scope, which stops the server on success or failure. If the build and the stop
both fail, the program throws both errors together. Its unique socket and empty
tmux configuration keep the example separate from an existing server. The
deadline bounds construction; disposal takes no token and gives its stop five
seconds.
From tmux 3.7, a server that has stopped responding
[holds disposal until it exits](../../../concepts/transports/#if-the-server-stops-responding).

`BuildAsync` returns after creating the workspace and sending its commands.
That does not establish completion of programs running in the panes. A build
failure can leave partial results; the owned server scope removes them here.

<a id="where-this-comes-from"></a>
<a id="source-inclusion"></a>

[Workspace API source](https://github.com/libtmux/libtmux-dotnet/tree/872f001215c61998b31e806c0e11e7060b780c37/src/LibTmux.Workspace)
