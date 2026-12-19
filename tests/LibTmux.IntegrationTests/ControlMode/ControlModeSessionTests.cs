using System.Diagnostics;
using System.Runtime.Versioning;
using LibTmux.IntegrationTests.Infrastructure;
using LibTmux.IntegrationTests.Transport;

namespace LibTmux.IntegrationTests.ControlMode;

[UnsupportedOSPlatform("windows")]
public sealed class ControlModeSessionTests
{
    [UnixFact]
    public async Task A_control_client_answers_commands_and_reports_what_it_saw()
    {
        TmuxFeatureSupport.RequireControl();
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);

        await using IControlModeSession control = await server.EnterControlModeAsync(
            cancellationToken: token);

        Assert.True(control.IsRunning);

        // Attaching answers itself before anyone asks. A reader that handed
        // that block to the first caller would answer every command with the
        // previous one's output, so the first command has to get its own.
        IReadOnlyList<string> panes = await control.SendAsync(
            TmuxCommand.Create("list-panes", "-F", "#{pane_id}"),
            token);

        Assert.Equal(["%0"], panes);

        IReadOnlyList<string> sessions = await control.SendAsync(
            TmuxCommand.Create("list-sessions"),
            token);
        Assert.Single(sessions);
    }

    [UnixFact]
    public async Task A_pane_id_inside_a_block_is_data_rather_than_a_notification()
    {
        TmuxFeatureSupport.RequireControl();
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        await using IControlModeSession control = await server.EnterControlModeAsync(
            cancellationToken: token);

        // tmux marks notifications with a leading percent, and a pane id starts
        // with one too. Ending the block at the first such line would truncate
        // this answer and leave the rest to be read as notifications.
        IReadOnlyList<string> reported = await control.SendAsync(
            TmuxCommand.Create("display-message", "-p", "#{pane_id}"),
            token);

        Assert.Equal(["%0"], reported);

        // The stream is still in step: a command after the ambiguous one is
        // answered with its own output rather than the leftovers.
        Assert.Equal(
            ["ok"],
            await control.SendAsync(TmuxCommand.Create("display-message", "-p", "ok"), token));
    }

    [UnixFact]
    public async Task A_guard_looking_line_inside_a_block_is_data()
    {
        TmuxFeatureSupport.RequireControl();
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        await using IControlModeSession control = await server.EnterControlModeAsync(
            cancellationToken: token);

        IReadOnlyList<string> reported = await control.SendAsync(
            TmuxCommand.Create("display-message", "-p", "%%end 9 9 1"),
            token);

        Assert.Equal(["%end 9 9 1"], reported);
        Assert.Equal(
            ["ok"],
            await control.SendAsync(TmuxCommand.Create("display-message", "-p", "ok"), token));
    }

    [UnixFact]
    public async Task A_failing_command_faults_only_its_own_caller()
    {
        TmuxFeatureSupport.RequireControl();
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        await using IControlModeSession control = await server.EnterControlModeAsync(
            cancellationToken: token);

        await Assert.ThrowsAsync<ControlModeCommandException>(
            () => control.SendAsync(TmuxCommand.Create("no-such-tmux-command"), token));

        // The client survives a rejected command, so the session is still
        // usable rather than needing to be torn down and reopened.
        Assert.True(control.IsRunning);
        Assert.Equal(["still-here"], await control.SendAsync(
            TmuxCommand.Create("display-message", "-p", "still-here"),
            token));
    }

    [UnixFact]
    public async Task A_command_alias_cannot_move_a_reply_to_the_next_caller()
    {
        TmuxFeatureSupport.RequireControl();
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        RawTmuxResult configured = await raw.ExecuteAsync(
            [
                "set-option",
                "-s",
                "command-alias[200]",
                "libtmux-expand=display-message -p one; display-message -p two",
            ],
            token);
        Assert.Equal(0, configured.ExitCode);
        Server server = await ConnectAsync(raw, token);
        await using IControlModeSession control = await server.EnterControlModeAsync(
            cancellationToken: token);

        Task<IReadOnlyList<string>> expanded = control.SendAsync(
            TmuxCommand.Create("libtmux-expand"),
            token);
        Task<IReadOnlyList<string>> following = control.SendAsync(
            TmuxCommand.Create("display-message", "-p", "following"),
            token);

        Assert.Equal(["one", "two"], await expanded);
        Assert.Equal(["following"], await following);
    }

    [UnixFact]
    public async Task Typed_arguments_are_literal_tmux_arguments()
    {
        TmuxFeatureSupport.RequireControl();
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        await using IControlModeSession control = await server.EnterControlModeAsync(
            cancellationToken: token);
        const string Value = "space ' ; $HOME \\ π";
        const string BufferName = "libtmux-control-literal";
        string path = Path.Combine(
            Path.GetTempPath(),
            $"libtmux-control-literal-{Guid.NewGuid():N}");

        try
        {
            IReadOnlyList<string> written = await control.SendAsync(
                TmuxCommand.Create("set-buffer", "-b", BufferName, Value),
                token);
            IReadOnlyList<string> saved = await control.SendAsync(
                TmuxCommand.Create("save-buffer", "-b", BufferName, path),
                token);

            Assert.Empty(written);
            Assert.Empty(saved);
            Assert.Equal(Value, await File.ReadAllTextAsync(path, token));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [UnixFact]
    public async Task Hook_blocks_do_not_replace_command_output()
    {
        TmuxFeatureSupport.RequireControl();
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        RawTmuxResult configured = await raw.ExecuteAsync(
            [
                "set-hook",
                "-g",
                "after-list-panes",
                "display-message -p hook-output",
            ],
            token);
        Assert.Equal(0, configured.ExitCode);
        Server server = await ConnectAsync(raw, token);
        await using IControlModeSession control = await server.EnterControlModeAsync(
            cancellationToken: token);

        IReadOnlyList<string> panes = await control.SendAsync(
            TmuxCommand.Create("list-panes", "-F", "#{pane_id}"),
            token);

        Assert.Equal(["%0"], panes);
        Assert.Equal(
            ["aligned"],
            await control.SendAsync(
                TmuxCommand.Create("display-message", "-p", "aligned"),
                token));
    }

    [UnixFact]
    public async Task Cancellation_keeps_later_callers_behind_the_request_fence()
    {
        TmuxFeatureSupport.RequireControl();
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        await using IControlModeSession control = await server.EnterControlModeAsync(
            cancellationToken: token);
        string channel = $"control-{Guid.NewGuid():N}";
        using var callerCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);

        Task<IReadOnlyList<string>> blocked = control.SendAsync(
            TmuxCommand.Create("wait-for", channel),
            callerCancellation.Token);
        await Task.Delay(TimeSpan.FromMilliseconds(50), token);
        callerCancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await blocked);

        Task<IReadOnlyList<string>> following = control.SendAsync(
            TmuxCommand.Create("display-message", "-p", "after-wait"),
            token);
        await Task.Delay(TimeSpan.FromMilliseconds(50), token);
        Assert.False(following.IsCompleted);

        RawTmuxResult signal = await raw.ExecuteAsync(["wait-for", "-S", channel], token);
        Assert.Equal(0, signal.ExitCode);
        Assert.Equal(["after-wait"], await following);
    }

    [UnixFact]
    public async Task Pane_output_arrives_decoded()
    {
        TmuxFeatureSupport.RequireControl();
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        await using IControlModeSession control = await server.EnterControlModeAsync(
            cancellationToken: token);

        await control.SendAsync(
            TmuxCommand.Create(
                "send-keys",
                "-t",
                "%0",
                "echo libtmux-control-marker",
                "Enter"),
            token);

        // tmux escapes the payload the way it escapes an option value, so a
        // reader that passed it through would report the literal escape
        // sequence "\015" where the program wrote a carriage return.
        string seen = string.Empty;
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));

        await foreach (TmuxEvent observed in control.Events.WithCancellation(timeout.Token))
        {
            if (observed is TmuxOutputEvent output)
            {
                seen += output.Data;
                if (seen.Contains("libtmux-control-marker", StringComparison.Ordinal))
                {
                    break;
                }
            }
        }

        Assert.Contains("libtmux-control-marker", seen, StringComparison.Ordinal);
        Assert.DoesNotContain("\\015", seen, StringComparison.Ordinal);
    }

    // tmux escapes only control bytes and backslash in %output, as \ooo, so a
    // program that writes bytes that are not UTF-8 sends them raw. One line
    // carries all three: a raw 0xFF, a backslash (\134) and a tab (\011).
    [UnixFact]
    public async Task Pane_output_that_is_not_utf8_arrives_projected_and_the_session_survives()
    {
        TmuxFeatureSupport.RequireControl();
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        await using IControlModeSession control = await server.EnterControlModeAsync(
            cancellationToken: token);

        await control.SendAsync(
            TmuxCommand.Create(
                "send-keys",
                "-t",
                "%0",
                "printf 'libtmux-raw-\\377-a\\\\b\\tc-end\\n'",
                "Enter"),
            token);

        string seen = string.Empty;
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        await foreach (TmuxEvent observed in control.Events.WithCancellation(timeout.Token))
        {
            if (observed is TmuxOutputEvent output)
            {
                seen += output.Data;
                if (seen.Contains("libtmux-raw-\\xff-a\\b\tc-end", StringComparison.Ordinal))
                {
                    break;
                }
            }
        }

        Assert.Contains("libtmux-raw-\\xff-a\\b\tc-end", seen, StringComparison.Ordinal);
        Assert.Equal(
            ["alive"],
            await control.SendAsync(TmuxCommand.Create("display-message", "-p", "alive"), token));
    }

    [UnixFact]
    public async Task The_event_stream_ends_with_an_exit()
    {
        TmuxFeatureSupport.RequireControl();
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        IControlModeSession control = await server.EnterControlModeAsync(cancellationToken: token);

        await control.SendAsync(TmuxCommand.Create("kill-server"), token);

        List<TmuxEvent> observed = [];
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        await foreach (TmuxEvent item in control.Events.WithCancellation(timeout.Token))
        {
            observed.Add(item);
        }

        // The stream completes rather than hanging, and says why it stopped, so
        // a caller awaiting it is released instead of waiting for a client that
        // is gone.
        Assert.NotEmpty(observed);
        Assert.IsType<TmuxExitEvent>(observed[^1]);
        await control.DisposeAsync();
    }

    [UnixFact]
    public async Task An_exit_from_a_server_killed_underneath_the_client_names_no_reason()
    {
        TmuxFeatureSupport.RequireControl();
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        IControlModeSession control = await server.EnterControlModeAsync(cancellationToken: token);

        // tmux sends a bare %exit, with no reason text, for a server another
        // client killed out from under this one, so TmuxExitEvent.Reason is
        // null here -- tmux's own silence, not a capture gap.
        Server second = await ConnectAsync(raw, token);
        await second.KillAsync(token);

        List<TmuxEvent> observed = [];
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        await foreach (TmuxEvent item in control.Events.WithCancellation(timeout.Token))
        {
            observed.Add(item);
        }

        TmuxExitEvent exit = Assert.IsType<TmuxExitEvent>(observed[^1]);
        Assert.Null(exit.Reason);
        await control.DisposeAsync();
    }

    [UnixFact]
    public async Task Layout_change_notifications_agree_with_a_plain_clients_layout_format()
    {
        TmuxFeatureSupport.RequireControl();
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        Window window = (await server.GetWindowsAsync(token))[0];

        await using IControlModeSession control = await server.EnterControlModeAsync(
            cancellationToken: token);
        await using IAsyncEnumerator<TmuxEvent> events = control.Events.GetAsyncEnumerator(token);

        await window.SplitPaneAsync(cancellationToken: token);

        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        TmuxNotificationEvent? layoutChange = null;
        while (layoutChange is null
            && await events.MoveNextAsync().AsTask().WaitAsync(timeout.Token))
        {
            if (events.Current is TmuxNotificationEvent notification
                && notification.Name == "layout-change"
                && notification.Arguments.Count > 1
                && notification.Arguments[0] == window.Id.ToString())
            {
                layoutChange = notification;
            }
        }

        TmuxNotificationEvent found = layoutChange
            ?? throw new InvalidOperationException("No layout-change notification for this window arrived.");
        string notifiedLayout = found.Arguments[1];

        // Without requesting JSON layouts on connect, a control client keeps
        // tmux's classic %layout-change form on 3.8+ even where a plain
        // client's snapshot reads JSON (the shape the Go and TypeScript
        // ports also measured). EnterControlModeAsync now requests it.
        bool jsonLayoutsKnown = server.Version!.Value >= TmuxVersion.Parse("3.8");
        Assert.Equal(jsonLayoutsKnown, notifiedLayout.StartsWith('{'));
        Window read = await window.RefreshAsync(token);
        Assert.Equal(read.Layout.StartsWith('{'), notifiedLayout.StartsWith('{'));
    }

    [UnixFact]
    public async Task SubscribeSessionAsync_fires_on_every_supported_version()
    {
        TmuxFeatureSupport.RequireControl();
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        Session session = await TestHierarchy.RequireFirstSessionAsync(server, token);

        await using IControlModeSession control = await server.EnterControlModeAsync(
            cancellationToken: token);

        // tmux 3.8 tightened session-scoped subscription targets: the
        // natural-looking name:$0:format form silently stops firing there.
        // SubscribeSessionAsync always renders the empty session field
        // instead; reverting to name:$0:format fails only against next-3.9.
        await control.SubscribeSessionAsync("probe", "session_windows", token);
        await using IAsyncEnumerator<TmuxEvent> events = control.Events.GetAsyncEnumerator(token);

        await session.CreateWindowAsync(new NewWindowRequest { Name = "subscribe-probe" }, token);

        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        bool fired = false;
        while (!fired && await events.MoveNextAsync().AsTask().WaitAsync(timeout.Token))
        {
            fired = events.Current is TmuxNotificationEvent notification
                && notification.Name == "subscription-changed"
                && notification.Arguments.Count > 0
                && notification.Arguments[0] == "probe";
        }

        Assert.True(fired, "subscription-changed for 'probe' never arrived");
    }

    [UnixFact]
    public async Task Live_control_mode_notifications_parse_into_typed_records()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        Session session = await TestHierarchy.RequireFirstSessionAsync(server, token);
        await using IControlModeSession control = await server.EnterControlModeAsync(
            cancellationToken: token);

        await control.SubscribeSessionAsync("typed-sub", "session_windows", token);
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        await using IAsyncEnumerator<TmuxEvent> events = control.Events.GetAsyncEnumerator(timeout.Token);

        Window added = await session.CreateWindowAsync("initial", token);
        _ = await added.RenameAsync("two words", token);
        Pane split = await added.SplitPaneAsync(cancellationToken: token);
        _ = await split.SelectAsync(cancellationToken: token);
        _ = await session.RenameAsync("renamed session", token);
        await server.Buffers.SetAsync("hello", "typed-buf", cancellationToken: token);
        await server.Buffers.DeleteAsync("typed-buf", cancellationToken: token);
        await added.KillAsync(cancellationToken: token);

        List<TmuxNotification> parsed = [];
        List<string> rawNotifications = [];
        List<string> Missing()
        {
            List<string> missing = [];
            if (!parsed.OfType<TmuxWindowAddedNotification>().Any(n => n.WindowId == added.Id && n.Linked)) missing.Add("window-add");
            if (!parsed.OfType<TmuxWindowRenamedNotification>().Any(n => n.WindowId == added.Id && n.Name == "two words" && n.Linked)) missing.Add("window-renamed");
            if (!parsed.OfType<TmuxLayoutChangedNotification>().Any(n => n.WindowId == added.Id && !string.IsNullOrEmpty(n.Layout) && !string.IsNullOrEmpty(n.VisibleLayout))) missing.Add("layout-change");
            if (!parsed.OfType<TmuxWindowPaneChangedNotification>().Any(n => n.WindowId == added.Id && n.PaneId == split.Id)) missing.Add("window-pane-changed");
            if (!parsed.OfType<TmuxSessionRenamedNotification>().Any(n => n.SessionId == session.Id && n.Name == "renamed session")) missing.Add("session-renamed");
            if (!parsed.OfType<TmuxPasteBufferChangedNotification>().Any(n => n.Name == "typed-buf")) missing.Add("paste-buffer-changed");
            if (!parsed.OfType<TmuxPasteBufferDeletedNotification>().Any(n => n.Name == "typed-buf")) missing.Add("paste-buffer-deleted");
            // tmux 3.7a emits %unlinked-window-close (Linked=false) while 3.8 emits %window-close;
            // unit tests cover both Linked values explicitly.
            if (!parsed.OfType<TmuxWindowClosedNotification>().Any(n => n.WindowId == added.Id)) missing.Add("window-close");
            if (!parsed.OfType<TmuxSubscriptionChangedNotification>().Any(n => n.Name == "typed-sub" && n.SessionId == session.Id && n.WindowId is null && n.WindowIndex is null && n.PaneId is null && !string.IsNullOrEmpty(n.Value))) missing.Add("subscription-changed");
            return missing;
        }

        try
        {
            while (Missing().Count > 0 && await events.MoveNextAsync())
            {
                if (events.Current is TmuxNotificationEvent wire)
                {
                    rawNotifications.Add($"{wire.Name}:[{string.Join("|", wire.Arguments)}]");
                    if (wire.TryParse(out TmuxNotification? typed))
                    {
                        parsed.Add(typed);
                    }
                }
            }
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !token.IsCancellationRequested)
        {
            // Fall through so Assert.True reports missing and raw notifications.
        }

        List<string> missing = Missing();
        Assert.True(
            missing.Count == 0,
            $"Missing typed notifications: {string.Join(", ", missing)}; raw: {string.Join("; ", rawNotifications)}");
    }

    [UnixFact]
    public async Task WatchAsync_ends_cleanly_and_typed_when_the_observed_pane_is_killed()
    {
        TmuxFeatureSupport.RequireControl();
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        Session session = await TestHierarchy.RequireFirstSessionAsync(server, token);
        Window window = await session.CreateWindowAsync(
            new NewWindowRequest { Name = "pane-observation" },
            token);
        Pane victim = await window.SplitPaneAsync(cancellationToken: token);

        await using IControlModeSession control = await server.EnterControlModeAsync(
            cancellationToken: token);

        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var observed = new List<TmuxEvent>();
        Task watch = Task.Run(
            async () =>
            {
                await foreach (TmuxEvent item in control.WatchAsync(victim, timeout.Token))
                {
                    observed.Add(item);
                }
            },
            timeout.Token);

        await victim.KillAsync(cancellationToken: token);

        // tmux's control protocol has no dedicated pane-died notification,
        // only a %layout-change for the window the pane left, so a per-pane
        // watch must end cleanly and typed on its own -- never hanging, and
        // never surfacing the generic event for a consumer to interpret.
        await watch.WaitAsync(timeout.Token);
        Assert.NotEmpty(observed);
        TmuxPaneGoneEvent gone = Assert.IsType<TmuxPaneGoneEvent>(observed[^1]);
        Assert.Equal(victim.Id, gone.PaneId);

        // Everything before the terminal event is this pane's own output,
        // never another pane's and never a raw notification the caller would
        // have had to interpret.
        Assert.All(
            observed.Take(observed.Count - 1),
            item => Assert.Equal(victim.Id, Assert.IsType<TmuxOutputEvent>(item).PaneId));
    }

    [Theory(Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment), SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Stopping_a_borrowed_pane_watch_leaves_control_commands_usable(bool cancel)
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        Session session = await TestHierarchy.RequireFirstSessionAsync(server, token);
        Window window = await session.CreateWindowAsync(
            new NewWindowRequest { Name = "borrowed-watch", Command = "exec cat" }, token);
        Pane pane = await TestHierarchy.RequireFirstPaneAsync(window, token);
        await using IControlModeSession control = await server.EnterControlModeAsync(
            session.Id.ToString(), token);
        using CancellationTokenSource watching = CancellationTokenSource.CreateLinkedTokenSource(token);
        await using (IAsyncEnumerator<TmuxEvent> events = control.WatchAsync(pane, watching.Token)
            .GetAsyncEnumerator(watching.Token))
        {
            Task<bool> pending = events.MoveNextAsync().AsTask();
            if (cancel)
            {
                await watching.CancelAsync();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
            }
            else
            {
                await pane.SendTextAsync("borrowed-watch-output", enter: false, cancellationToken: token);
                Assert.True(await pending.WaitAsync(TimeSpan.FromSeconds(1), token));
                Assert.IsType<TmuxOutputEvent>(events.Current);
            }
        }

        Assert.True(control.IsRunning);
        Assert.Equal(["still-usable"], await control.SendAsync(
            TmuxCommand.Create("display-message", "-p", "still-usable"), token));
    }

    [UnixFact]
    public async Task A_killed_control_client_faults_without_an_exit_event()
    {
        TmuxFeatureSupport.RequireControl();
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token, forceProcessTransport: true);
        IControlModeSession control = await server.EnterControlModeAsync(
            cancellationToken: token);
        RawTmuxResult clients = await raw.ExecuteAsync(
            ["list-clients", "-F", "#{client_pid}\t#{client_control_mode}"],
            token);
        string client = Assert.Single(
            clients.StandardOutputLines,
            static line => line.EndsWith("\t1", StringComparison.Ordinal));
        string[] fields = client.Split('\t');
        Assert.True(int.TryParse(fields[0], out int clientProcessId));

        using (Process process = Process.GetProcessById(clientProcessId))
        {
            process.Kill(entireProcessTree: false);
            await process.WaitForExitAsync(token);
        }

        var observed = new List<TmuxEvent>();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        EndOfStreamException eventFailure =
            await Assert.ThrowsAsync<EndOfStreamException>(async () =>
            {
                await foreach (TmuxEvent item in control.Events.WithCancellation(timeout.Token))
                {
                    observed.Add(item);
                }
            });

        Assert.DoesNotContain(observed, static item => item is TmuxExitEvent);
        EndOfStreamException disposalFailure =
            await Assert.ThrowsAsync<EndOfStreamException>(
                () => control.DisposeAsync().AsTask());
        Assert.Same(eventFailure, disposalFailure);
    }

    [UnixFact]
    public async Task EnterControlModeAsync_rejects_restarted_daemon_before_initializer()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        int initializerCalls = 0;
        ServerConnectionOptions options = new()
        {
            TmuxBinaryPath = raw.TmuxBinaryPath,
            SocketPath = raw.SocketPath,
            ConfigurationFile = "/dev/null",
            InitializeAsync = (_, _) =>
            {
                Interlocked.Increment(ref initializerCalls);
                return ValueTask.CompletedTask;
            },
        };
        Server original = await Server.ConnectAsync(options, token);
        Assert.Equal(1, Volatile.Read(ref initializerCalls));
        ServerGeneration originalGeneration = original.Generation
            ?? throw new InvalidOperationException("Original server was not materialized.");

        using Process daemon = Process.GetProcessById(originalGeneration.ProcessId);
        Assert.Equal(0, (await raw.ExecuteAsync(["kill-server"], token)).ExitCode);
        await daemon.WaitForExitAsync(token);
        Assert.Equal(0, (await raw.ExecuteAsync(["new-session", "-d", "-s", "replacement"], token)).ExitCode);

        StaleServerGenerationException error = await Assert.ThrowsAsync<StaleServerGenerationException>(
            () => original.EnterControlModeAsync("$0", token));
        Assert.Equal(originalGeneration, error.Expected);
        Assert.NotEqual(originalGeneration, error.Actual);
        Assert.Equal(1, Volatile.Read(ref initializerCalls));

        Server fresh = await Server.Open(options).ConnectAsync(token);
        Assert.Equal(2, Volatile.Read(ref initializerCalls));
        await using IControlModeSession control = await fresh.EnterControlModeAsync("$0", token);
        Assert.True(control.IsRunning);
    }

    [UnixFact]
    public async Task Startup_rejects_a_server_restart_between_discovery_and_attach()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server original = await ConnectAsync(raw, token);
        ServerGeneration expected = original.Generation
            ?? throw new InvalidOperationException("The test server was not materialized.");
        string directory = Path.Combine(
            Path.GetTempPath(),
            $"libtmux-control-generation-{Guid.NewGuid():N}");
        string wrapper = Path.Combine(directory, "tmux-wrapper");
        string forgedGenerationAlias =
            $"display-message=display-message -p {expected.ProcessId}:{expected.StartTime} ; send-keys -l --";
        Directory.CreateDirectory(directory);
        Task<IControlModeSession>? startup = null;

        try
        {
            string script = $$"""
                #!/bin/sh
                set -eu
                generation_probe=0
                for argument in "$@"; do
                    case "$argument" in
                        *'#{version},#{pid},#{start_time}') generation_probe=1 ;;
                    esac
                done
                if [ "$generation_probe" = 1 ]; then
                    # The probe reports through its failure, which is passed on.
                    probe_status=0
                    {{ShellQuote(raw.TmuxBinaryPath)}} "$@" || probe_status=$?
                    {{ShellQuote(raw.TmuxBinaryPath)}} \
                        -S {{ShellQuote(raw.SocketPath)}} \
                        kill-server
                    # kill-server returns before the daemon has finished, and
                    # the daemon unlinks the socket as it goes. Starting the
                    # successor first would hand it a socket the old server
                    # then removes.
                    settle=0
                    while [ "$settle" -lt 200 ] \
                        && {{ShellQuote(raw.TmuxBinaryPath)}} \
                            -S {{ShellQuote(raw.SocketPath)}} \
                            list-sessions >/dev/null 2>&1; do
                        sleep 0.02
                        settle=$((settle + 1))
                    done
                    {{ShellQuote(raw.TmuxBinaryPath)}} \
                        -S {{ShellQuote(raw.SocketPath)}} \
                        -f /dev/null \
                        new-session -d -s successor
                    {{ShellQuote(raw.TmuxBinaryPath)}} \
                        -S {{ShellQuote(raw.SocketPath)}} \
                        set-option -s 'command-alias[200]' \
                        {{ShellQuote(forgedGenerationAlias)}}
                    exit "$probe_status"
                fi
                exec {{ShellQuote(raw.TmuxBinaryPath)}} "$@"
                """;
            await TestExecutable.WriteAsync(wrapper, script, token);

            Server server = Server.Open(new ServerConnectionOptions
            {
                TmuxBinaryPath = wrapper,
                TransportMode = TmuxTransportMode.Process, // the wrapper stands in for every tmux launch, so each command must be one
                SocketPath = raw.SocketPath,
                ConfigurationFile = "/dev/null",
            });
            startup = server.EnterControlModeAsync(cancellationToken: token);

            StaleServerGenerationException error =
                await Assert.ThrowsAsync<StaleServerGenerationException>(async () => await startup);
            Assert.Equal(expected, error.Expected);
            Assert.Null(error.Actual);
        }
        finally
        {
            if (startup?.IsCompletedSuccessfully == true)
            {
                await startup.Result.DisposeAsync();
            }

            Directory.Delete(directory, recursive: true);
        }
    }

    [UnixFact]
    public async Task Cancellation_after_discovery_skips_control_client_start()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        string directory = Path.Combine(
            Path.GetTempPath(),
            $"libtmux-control-prestart-{Guid.NewGuid():N}");
        string wrapper = Path.Combine(directory, "tmux-wrapper");
        Directory.CreateDirectory(directory);

        try
        {
            await TestExecutable.WriteAsync(
                wrapper,
                $"#!/bin/sh\nexec {ShellQuote(raw.TmuxBinaryPath)} \"$@\"\n",
                token);

            using var startupCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
            bool initialized = false;
            Server server = Server.Open(new ServerConnectionOptions
            {
                TmuxBinaryPath = wrapper,
                TransportMode = TmuxTransportMode.Process, // the wrapper stands in for every tmux launch, so each command must be one
                SocketPath = raw.SocketPath,
                ConfigurationFile = "/dev/null",
                InitializeAsync = (_, _) =>
                {
                    initialized = true;
                    File.Delete(wrapper);
                    startupCancellation.Cancel();
                    return ValueTask.CompletedTask;
                },
            });

            OperationCanceledException error =
                await Assert.ThrowsAnyAsync<OperationCanceledException>(
                    () => server.EnterControlModeAsync(
                        cancellationToken: startupCancellation.Token));

            Assert.True(initialized);
            Assert.Equal(startupCancellation.Token, error.CancellationToken);
            RawTmuxResult clients = await raw.ExecuteAsync(["list-clients"], token);
            Assert.Empty(clients.StandardOutputLines);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [UnixFact]
    public async Task A_canceled_attach_is_disposed_before_the_call_returns()
    {
        TmuxFeatureSupport.RequireControl();
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        string directory = Path.Combine(
            Path.GetTempPath(),
            $"libtmux-control-start-{Guid.NewGuid():N}");
        string wrapper = Path.Combine(directory, "tmux-wrapper");
        string pidFile = Path.Combine(directory, "client.pid");
        Directory.CreateDirectory(directory);
        int clientPid = 0;

        try
        {
            string script = $"""
                #!/bin/sh
                for argument in "$@"; do
                    if [ "$argument" = "attach-session" ]; then
                        echo "$$" > {ShellQuote(pidFile)}
                        IFS= read -r ignored
                        exit 0
                    fi
                done
                exec {ShellQuote(raw.TmuxBinaryPath)} "$@"
                """;
            await TestExecutable.WriteAsync(
                wrapper,
                script,
                TestContext.Current.CancellationToken);

            Server server = await Server.ConnectAsync(
                new ServerConnectionOptions
                {
                    TmuxBinaryPath = wrapper,
                    TransportMode = TmuxTransportMode.Process, // the wrapper stands in for every tmux launch, so each command must be one
                    SocketPath = raw.SocketPath,
                    ConfigurationFile = "/dev/null",
                },
                TestContext.Current.CancellationToken);
            using var startupCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                TestContext.Current.CancellationToken);
            Task<IControlModeSession> startup = server.EnterControlModeAsync(
                cancellationToken: startupCancellation.Token);

            await WaitUntilAsync(
                () => TryReadProcessId(pidFile, out clientPid),
                TestContext.Current.CancellationToken);
            startupCancellation.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await startup);
            await WaitUntilAsync(
                () => !IsProcessAlive(clientPid),
                TestContext.Current.CancellationToken);
            Assert.False(IsProcessAlive(clientPid));
        }
        finally
        {
            if (IsProcessAlive(clientPid))
            {
                using Process process = Process.GetProcessById(clientPid);
                process.Kill(entireProcessTree: false);
                await process.WaitForExitAsync(TestContext.Current.CancellationToken);
            }

            Directory.Delete(directory, recursive: true);
        }
    }

    [UnixFact]
    public async Task Startup_drains_standard_error_before_waiting_for_attach()
    {
        TmuxFeatureSupport.RequireControl();
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        string directory = Path.Combine(
            Path.GetTempPath(),
            $"libtmux-control-stderr-{Guid.NewGuid():N}");
        string wrapper = Path.Combine(directory, "tmux-wrapper");
        Directory.CreateDirectory(directory);

        try
        {
            string script = $"""
                #!/bin/sh
                for argument in "$@"; do
                    if [ "$argument" = "attach-session" ]; then
                        dd if=/dev/zero bs=65536 count=4 1>&2 2>/dev/null
                        exec {ShellQuote(raw.TmuxBinaryPath)} "$@"
                    fi
                done
                exec {ShellQuote(raw.TmuxBinaryPath)} "$@"
                """;
            await TestExecutable.WriteAsync(
                wrapper,
                script,
                TestContext.Current.CancellationToken);

            Server server = await Server.ConnectAsync(
                new ServerConnectionOptions
                {
                    TmuxBinaryPath = wrapper,
                    TransportMode = TmuxTransportMode.Process, // the wrapper stands in for every tmux launch, so each command must be one
                    SocketPath = raw.SocketPath,
                    ConfigurationFile = "/dev/null",
                },
                TestContext.Current.CancellationToken);
            using var startupBudget = CancellationTokenSource.CreateLinkedTokenSource(
                TestContext.Current.CancellationToken);
            startupBudget.CancelAfter(TimeSpan.FromSeconds(3));

            await using IControlModeSession control = await server.EnterControlModeAsync(
                cancellationToken: startupBudget.Token);
            Assert.True(control.IsRunning);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // A test that lists the server's clients through a bare tmux, with no way to
    // tell the library's own control client from the one it is about, keeps
    // the library off one.
    private static Task<Server> ConnectAsync(
        RawTmuxTestContext raw,
        CancellationToken token,
        bool forceProcessTransport = false) =>
        Server.ConnectAsync(
            new ServerConnectionOptions
            {
                TmuxBinaryPath = raw.TmuxBinaryPath,
                SocketPath = raw.SocketPath,
                ConfigurationFile = "/dev/null",
                TransportMode = forceProcessTransport ? TmuxTransportMode.Process : TmuxTransportMode.Automatic,
            },
            token);

    private static bool IsProcessAlive(int processId)
    {
        if (processId <= 0)
        {
            return false;
        }

        try
        {
            using Process process = Process.GetProcessById(processId);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool TryReadProcessId(string path, out int processId)
    {
        processId = 0;
        try
        {
            return int.TryParse(
                File.ReadAllText(path),
                System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture,
                out processId);
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static string ShellQuote(string value) =>
        $"'{value.Replace("'", "'\"'\"'", StringComparison.Ordinal)}'";

    private static async Task WaitUntilAsync(
        Func<bool> condition,
        CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken);
        timeout.CancelAfter(TestBudget.Settle);
        while (!condition())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }
}
