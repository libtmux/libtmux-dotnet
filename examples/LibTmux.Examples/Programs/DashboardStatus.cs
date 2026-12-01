using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using LibTmux;

if (OperatingSystem.IsWindows())
{
    throw new PlatformNotSupportedException("This example requires tmux.");
}

using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(15));
CancellationToken token = deadline.Token;
TimeSpan timeout = TimeSpan.FromSeconds(4);
DirectoryInfo directory = Directory.CreateTempSubdirectory("libtmux-example-");
try
{
    ServerConnectionOptions options = new()
    {
        SocketPath = Path.Combine(directory.FullName, "tmux"),
        ConfigurationFile = "/dev/null",
    };
    await using OwnedServerScope owned =
        await Server.CreateOwnedAsync(options, token);
    // The dashboard paints row 2 and parks its cursor on row 12.
    const string program =
        """exec /bin/sh -c 'printf "\033[2;1Hqueued\033[12;1H"; """ +
        """read -r step; printf "\033[2;1Hpassed\033[12;1H"; exec cat'""";
    Session session = await owned.Value.CreateSessionAsync(
        new NewSessionRequest { Name = "dashboard", Command = program }, token);
    Pane pane = await session.GetActivePaneAsync(token);

    await WaitForStatusAsync("queued");
    await pane.EnterAsync(token);
    await WaitForStatusAsync("passed");
    IReadOnlyList<string> screen =
        await pane.CaptureAsync(cancellationToken: token);
    Console.WriteLine(screen[1].TrimEnd());

    async Task WaitForStatusAsync(string status)
    {
        PaneWaitResult result = await pane.WaitUntilAsync(
            rows => rows.Count > 1 && rows[1].TrimEnd() == status,
            timeout, token);
        if (!result.Found)
        {
            throw new InvalidOperationException(
                $"Waiting for '{status}' ended with {result.Outcome}.");
        }
    }
}
finally
{
    directory.Delete(recursive: true);
}
