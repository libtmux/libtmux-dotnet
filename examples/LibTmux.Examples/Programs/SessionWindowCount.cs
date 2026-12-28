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
    Session session = await server.CreateSessionAsync(
        new NewSessionRequest { Name = "watch", Command = "/bin/cat" }, token);

    await using IControlModeSession control =
        await server.EnterControlModeAsync(session.Id.ToString(), token);
    const string subscription = "windows";
    await control.SubscribeSessionAsync(
        subscription, "#{session_windows}", token);
    await using IAsyncEnumerator<TmuxEvent> events =
        control.Events.GetAsyncEnumerator(token);

    // Wait for the initial sample before changing what tmux will sample.
    await PrintCountAsync("1");
    await session.CreateWindowAsync(
        new NewWindowRequest { Name = "logs", Command = "/bin/cat" }, token);
    await PrintCountAsync("2");

    async Task PrintCountAsync(string expected)
    {
        while (await events.MoveNextAsync())
        {
            if (events.Current is TmuxNotificationEvent
                {
                    Name: "subscription-changed",
                    Arguments: [subscription, .., ":", string count],
                })
            {
                if (count != expected)
                {
                    throw new InvalidOperationException(
                        $"Expected {expected} windows, got '{count}'.");
                }

                Console.WriteLine($"windows: {count}");
                return;
            }
        }

        throw new InvalidOperationException(
            "The control client ended before reporting a window count.");
    }
}
finally
{
    socketRoot.Delete(recursive: true);
}
