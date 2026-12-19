using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using LibTmux;

if (OperatingSystem.IsWindows())
{
    throw new PlatformNotSupportedException("This example requires tmux.");
}

using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(10));
CancellationToken token = deadline.Token;
DirectoryInfo socketRoot = Directory.CreateTempSubdirectory("libtmux-example-");
try
{
    await using OwnedServerScope owned = await Server.CreateOwnedAsync(
        new ServerConnectionOptions
        {
            SocketPath = Path.Combine(socketRoot.FullName, "tmux.sock"),
            ConfigurationFile = "/dev/null",
        }, token);

    Server server = owned.Value;
    Session alpha = await server.CreateSessionAsync(
        new NewSessionRequest { Name = "alpha", Command = "/bin/cat" }, token);
    Session beta = await server.CreateSessionAsync(
        new NewSessionRequest { Name = "beta", Command = "/bin/cat" }, token);
    Window shared = (await alpha.GetWindowsAsync(token)).Single();

    foreach (string index in new[] { "4", "7" })
    {
        await shared.LinkAsync(new LinkWindowRequest(beta.Id.ToString())
        {
            TargetIndex = index,
            Detach = true,
        }, token);
    }

    IReadOnlyList<Window> placements = await beta.GetWindowsAsync(token);
    Window four = placements.Single(window => window.Index == 4);
    Window seven = placements.Single(window => window.Index == 7);
    if (four.Id != shared.Id || seven.Id != shared.Id
        || four.Edge.Key == seven.Edge.Key)
    {
        throw new InvalidOperationException(
            "Expected two placements of the same window.");
    }

    string first = $"{beta.Name}:{four.Index}";
    string second = $"{beta.Name}:{seven.Index}";
    Console.WriteLine($"{first} and {second} share a window ID.");

    await beta.SelectWindowAsync("7", token);
    Window active = (await beta.GetWindowsAsync(token)).Single(
        window => window.IsActive);
    if (active.Edge.Key != seven.Edge.Key)
    {
        throw new InvalidOperationException(
            $"Expected {second}. tmux selected index {active.Index}.");
    }

    Console.WriteLine($"Active window: {beta.Name}:{active.Index}");
}
finally
{
    socketRoot.Delete(recursive: true);
}
