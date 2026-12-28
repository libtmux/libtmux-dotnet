using System.Runtime.Versioning;

namespace LibTmux.Examples.Snippets;

/// <summary>The default mode: one command, one client, one materialized object.</summary>
[UnsupportedOSPlatform("windows")]
public static class OneShot
{
    /// <summary>Starts a server, builds a hierarchy, and types into the pane it made.</summary>
    [Example("Start a server, build a session and window, and type into a pane")]
    public static async Task ConnectAndBuild()
    {
        #region ConnectAndBuild
        if (OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("This example requires tmux.");
        }

        using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        DirectoryInfo root = Directory.CreateTempSubdirectory();
        try
        {
            ServerConnectionOptions options = new()
            {
                SocketPath = Path.Combine(root.FullName, "tmux"),
                ConfigurationFile = "/dev/null",
            };
            await using OwnedServerScope owned =
                await Server.CreateOwnedAsync(options, ct);
            Server server = owned.Value;
            Session session = await server.CreateSessionAsync(
                new NewSessionRequest { Name = "build" }, ct);
            Window window = await session.CreateWindowAsync(
                new NewWindowRequest { Name = "tests" }, ct);
            Pane pane = (await window.GetPanesAsync(ct))[0];

            await pane.SendTextAsync("dotnet test", cancellationToken: ct);
            Console.WriteLine($"{session.Name}:{window.Name}");
        }
        finally
        {
            root.Delete(recursive: true);
        }
        #endregion
    }

    /// <summary>Creates a temporary session on a running server.</summary>
    [Example("Borrow a server for one session")]
    public static async Task BorrowForOneSession()
    {
        #region BorrowForOneSession
        Server server = await Server.ConnectAsync();
        await using OwnedSessionScope work = await server.CreateOwnedSessionAsync();
        Console.WriteLine($"Temporary session {work.Value.Id}");
        #endregion
    }

    /// <summary>Creates a window and prints what tmux answered about it.</summary>
    [Example("One command, one materialized window")]
    public static async Task CreateWindow(Session session, CancellationToken ct)
    {
        #region CreateWindow
        Window window = await session.CreateWindowAsync(new NewWindowRequest { Name = "build" }, ct);
        Console.WriteLine($"{window.Id} {window.Index}:{window.Name}");
        #endregion
    }
}
