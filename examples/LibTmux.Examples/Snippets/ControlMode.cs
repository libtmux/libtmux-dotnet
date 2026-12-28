using System.Runtime.Versioning;

namespace LibTmux.Examples.Snippets;

/// <summary>One client held open, so tmux reports what nobody asked for.</summary>
[UnsupportedOSPlatform("windows")]
public static class ControlMode
{
    /// <summary>Waits for a command's rendered ready line.</summary>
    [Example("Wait for text rendered by a pane", RequiresTmux = "3.7")]
    public static async Task WaitForPaneText()
    {
        #region WaitForPaneText
        DirectoryInfo root = Directory.CreateTempSubdirectory();
        try
        {
            string? testTmux = Environment.GetEnvironmentVariable("LIBTMUX_TEST_TMUX");
            string? binary = !string.IsNullOrWhiteSpace(testTmux)
                ? testTmux
                : Environment.GetEnvironmentVariable("LIBTMUX_TMUX");
            await using OwnedServerScope owned = await Server.CreateOwnedAsync(
                new ServerConnectionOptions
                {
                    SocketPath = Path.Combine(root.FullName, "tmux"),
                    ConfigurationFile = "/dev/null",
                    TmuxBinaryPath = string.IsNullOrWhiteSpace(binary) ? "tmux" : binary,
                });
            Session session = await owned.Value.CreateSessionAsync(
                new NewSessionRequest { Name = "text-wait", Command = "exec /bin/sh" });
            Window window = (await session.GetWindowsAsync()).Single();
            Pane pane = (await window.GetPanesAsync()).Single();

            Task<PaneWaitResult> waiting = pane.WaitForTextAsync(
                PaneWaitRequest.FromTextPatterns(["observer-ready"], simpleMatch: true)
                    with
                { Timeout = TimeSpan.FromSeconds(5) });
            await pane.SendTextAsync("printf 'observer-%s\\n' ready");
            PaneWaitResult result = await waiting;
            if (result.Outcome is not (PaneWaitOutcome.Matched
                or PaneWaitOutcome.PresentAtEntry))
            {
                throw new InvalidOperationException($"Pane text wait ended: {result.Outcome}");
            }

            Console.WriteLine($"{result.Outcome}: {string.Join(' ', result.Tail)}");
        }
        finally
        {
            root.Delete(recursive: true);
        }
        #endregion
    }

    /// <summary>Waits for tmux to announce the window this created.</summary>
    [Example("Hold a client open and read an event nobody asked for", RequiresTmux = "3.7")]
    public static async Task WatchForWindowAdd(Server server, CancellationToken ct)
    {
        #region WatchForWindowAdd
        await using IControlModeSession control =
            await server.EnterControlModeAsync(cancellationToken: ct);

        await control.SendAsync(
            TmuxCommand.Create("new-window", "-d", "-n", "build"), ct);

        await foreach (TmuxEvent observed in control.Events.WithCancellation(ct))
        {
            if (observed is TmuxNotificationEvent { Name: "window-add" } added)
            {
                Console.WriteLine($"window-add {added.Arguments[0]}");
                break;
            }
        }
        #endregion
    }

    /// <summary>Reads the marker that says the event buffer discarded events.</summary>
    [Example("React to a control stream that fell behind", RequiresTmux = "3.7")]
    public static async Task NoticeDroppedEvents(Server server, CancellationToken ct)
    {
        #region NoticeDroppedEvents
        await using IControlModeSession control = await server.EnterControlModeAsync(cancellationToken: ct);

        await control.SendAsync(TmuxCommand.Create("new-window", "-d", "-n", "build"), ct);

        await foreach (TmuxEvent observed in control.Events.WithCancellation(ct))
        {
            if (observed is TmuxEventsDroppedEvent dropped)
            {
                // Anything cached from this stream is now a guess, so the
                // marker is a signal to re-read rather than to log.
                Console.WriteLine($"missed {dropped.Count}, {dropped.TotalDropped} in total");
                continue;
            }

            if (observed is TmuxNotificationEvent { Name: "window-add" })
            {
                break;
            }
        }
        #endregion
    }
}
