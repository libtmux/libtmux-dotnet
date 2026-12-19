using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using LibTmux.IntegrationTests.Infrastructure;
using LibTmux.Internal;

namespace LibTmux.IntegrationTests.Transport;

[UnsupportedOSPlatform("windows")]
public sealed class ControlTransportTests
{
    [UnixFact]
    public async Task One_client_carries_the_commands_and_is_left_out_of_every_listing()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        await RawTmuxTestContext.SkipBelowControlClientAsync(token);
        Server server = await ConnectAsync(raw, token);
        Server sameSocket = await ConnectAsync(raw, token);

        Session session = Assert.Single(await server.GetSessionsAsync(token));
        _ = await sameSocket.GetSessionsAsync(token);

        // Both handles share the one client, which sizes nothing and hears no output.
        string[] own = await ControlClientsAsync(raw, token);
        string row = Assert.Single(own);
        Assert.Contains("ignore-size", row, StringComparison.Ordinal);
        Assert.Contains("no-output", row, StringComparison.Ordinal);

        // tmux counts it as attached; the library's own answers do not.
        Assert.Empty(await server.GetClientsAsync(token));
        Assert.Empty(await server.GetAttachedSessionsAsync(token));
        Assert.False(session.Attached);
        Assert.False((await session.RefreshAsync(token)).Attached);
        Assert.Equal(
            "1",
            (await raw.ExecuteAsync(["display-message", "-p", "-t", session.Id.ToString(), "#{session_attached}"], token))
                .StandardOutputText.Trim());
    }

    [UnixFact]
    public async Task A_client_command_with_no_client_named_fails_rather_than_acting_on_the_library_client()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        await RawTmuxTestContext.SkipBelowControlClientAsync(token);
        Server server = await ConnectAsync(raw, token);
        _ = await server.GetSessionsAsync(token);
        string before = Assert.Single(await ControlClientsAsync(raw, token));

        TmuxCommandException failure = await Assert.ThrowsAsync<TmuxCommandException>(
            () => server.DetachClientAsync(cancellationToken: token));
        Assert.Contains("no current client", failure.Result.StandardErrorLines);
        Assert.Contains("no current client", (await Assert.ThrowsAsync<TmuxCommandException>(
            () => server.LockClientAsync(cancellationToken: token))).Result.StandardErrorLines);
        _ = await Assert.ThrowsAsync<TmuxCommandException>(
            () => server.DetachClientAsync(shellCommand: "true", cancellationToken: token));

        // Its client is still the one it was.
        _ = await server.GetSessionsAsync(token);
        Assert.Equal(before, Assert.Single(await ControlClientsAsync(raw, token)));
    }

    [UnixFact]
    public async Task Shared_control_client_enforces_each_connections_output_limit_in_either_order()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        string payload = new('x', 9000);

        // Order 1: default limit warms the shared client, tighter limit connects second.
        await using (RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token))
        {
            await RawTmuxTestContext.SkipBelowControlClientAsync(token);
            ServerConnectionOptions options = new()
            {
                TmuxBinaryPath = raw.TmuxBinaryPath,
                SocketPath = raw.SocketPath,
                ConfigurationFile = "/dev/null",
            };
            Server wide = await Server.ConnectAsync(options, token);
            _ = await wide.GetSessionsAsync(token);

            Server capped = await Server.ConnectAsync(
                options with { MaxCapturedBytesPerStream = 8192 },
                token);
            _ = await Assert.ThrowsAsync<TmuxTransportException>(
                () => capped.ExecuteCommandAsync(["display-message", "-p", payload], token));

            TmuxCommandResult wideReply = await wide.ExecuteCommandAsync(
                ["display-message", "-p", payload],
                token);
            Assert.Equal(9001, wideReply.StandardOutput.Length);
        }

        // Order 2: tighter limit warms the shared client, default limit connects second.
        await using (RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token))
        {
            await RawTmuxTestContext.SkipBelowControlClientAsync(token);
            ServerConnectionOptions options = new()
            {
                TmuxBinaryPath = raw.TmuxBinaryPath,
                SocketPath = raw.SocketPath,
                ConfigurationFile = "/dev/null",
            };
            Server capped = await Server.ConnectAsync(
                options with { MaxCapturedBytesPerStream = 8192 },
                token);
            _ = await capped.GetSessionsAsync(token);

            Server wide = await Server.ConnectAsync(options, token);
            TmuxCommandResult wideReply = await wide.ExecuteCommandAsync(
                ["display-message", "-p", payload],
                token);
            Assert.Equal(9001, wideReply.StandardOutput.Length);

            _ = await Assert.ThrowsAsync<TmuxTransportException>(
                () => capped.ExecuteCommandAsync(["display-message", "-p", payload], token));
        }
    }

    [UnixFact]
    public async Task A_client_command_with_no_client_named_acts_on_the_client_that_is_not_the_librarys()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        await RawTmuxTestContext.SkipBelowControlClientAsync(token);
        Server server = await ConnectAsync(raw, token);
        _ = await server.GetSessionsAsync(token);
        string before = Assert.Single(await ControlClientsAsync(raw, token));

        await using PtyAttachedClientScope attached = await PtyAttachedClientScope.StartAsync(raw, token);
        _ = await WaitForClientsAsync(server, 1, token);

        // Its commands make it the client tmux saw last, which is the one a
        // client command with no target would otherwise pick.
        _ = await server.GetSessionsAsync(token);
        await server.DetachClientAsync(cancellationToken: token);

        // The terminal client left; the library's did not.
        _ = await WaitForClientsAsync(server, 0, token);
        _ = await server.GetSessionsAsync(token);
        Assert.Equal(before, Assert.Single(await ControlClientsAsync(raw, token)));
    }

    [UnixFact]
    public async Task The_client_follows_its_server_when_its_session_ends()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        await RawTmuxTestContext.SkipBelowControlClientAsync(token);
        Server server = await ConnectAsync(raw, token);
        _ = await server.CreateSessionAsync(new NewSessionRequest { Name = "spare" }, token);
        IReadOnlyList<Session> sessions = await server.GetSessionsAsync(token);
        string pinned = SessionOf(Assert.Single(await ControlClientsAsync(raw, token)));

        await sessions.Single(session => session.Name == pinned).KillAsync(cancellationToken: token);

        // The next command meets a server whose client went with its session.
        Session remaining = Assert.Single(await server.GetSessionsAsync(token));
        Assert.NotEqual(pinned, remaining.Name);
        Assert.Equal(remaining.Name, SessionOf(Assert.Single(await ControlClientsAsync(raw, token))));
        Assert.Empty(await server.GetAttachedSessionsAsync(token));
        Assert.False((await remaining.RefreshAsync(token)).Attached);

        // With no session left there is nothing to attach to, and commands say so.
        await remaining.KillAsync(cancellationToken: token);
        Assert.False(await server.IsAliveAsync(token));
    }

    [UnixFact]
    public async Task A_client_that_was_killed_is_started_again_by_the_next_command()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        await RawTmuxTestContext.SkipBelowControlClientAsync(token);
        Server server = await ConnectAsync(raw, token);
        _ = await server.GetSessionsAsync(token);
        string[] first = (await ControlClientsAsync(raw, token))[0].Split('\t');

        using (Process client = Process.GetProcessById(int.Parse(first[1], CultureInfo.InvariantCulture)))
        {
            client.Kill();
            await client.WaitForExitAsync(token);
        }

        Assert.NotEmpty(await server.GetSessionsAsync(token));
        string[] second = Assert.Single(await ControlClientsAsync(raw, token)).Split('\t');
        Assert.NotEqual(first[0], second[0]);
        Assert.Empty(await server.GetClientsAsync(token));
    }

    [UnixFact]
    public async Task A_reply_line_longer_than_a_control_line_is_returned_whole()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        await RawTmuxTestContext.SkipBelowControlClientAsync(token);
        Server server = await ConnectAsync(raw, token);
        _ = await server.GetSessionsAsync(token);
        string client = Assert.Single(await ControlClientsAsync(raw, token));
        const int Length = 70_000;
        RawTmuxResult created = await raw.ExecuteAsync(
            [
                "new-window", "-d", "-P", "-F", "#{pane_id}", "-t", raw.SessionName, "--",
                "/bin/sh", "-c", $"head -c {Length} /dev/zero | tr '\\000' x; sleep 30",
            ],
            token);
        string pane = created.StandardOutputText.Trim();

        TmuxCommandResult captured = await WaitForAsync(
            async () => await server.ExecuteCommandAsync(["capture-pane", "-p", "-J", "-t", pane, "-S", "-"], token),
            result => result.StandardOutputLines.Any(line => line.Length >= Length),
            token);

        Assert.Equal(0, captured.ExitCode);
        Assert.Contains(captured.StandardOutputLines, line => line.Length == Length);

        // The reply came over the client, which a line over its limit would have ended.
        Assert.Equal(client, Assert.Single(await ControlClientsAsync(raw, token)));
    }

    [UnixFact]
    public async Task Detaching_every_other_client_or_a_sessions_clients_leaves_the_library_client_attached()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        await RawTmuxTestContext.SkipBelowControlClientAsync(token);
        Server server = await ConnectAsync(raw, token);
        Session session = Assert.Single(await server.GetSessionsAsync(token));
        string before = Assert.Single(await ControlClientsAsync(raw, token));

        await using PtyAttachedClientScope first = await PtyAttachedClientScope.StartAsync(raw, token);
        _ = await WaitForClientsAsync(server, 1, token);
        await using PtyAttachedClientScope second = await PtyAttachedClientScope.StartAsync(raw, token);
        IReadOnlyList<Client> both = await WaitForClientsAsync(server, 2, token);

        await server.DetachAllClientsAsync(both[0].Name, cancellationToken: token);
        IReadOnlyList<Client> kept = await WaitForClientsAsync(server, 1, token);
        Assert.Equal(both[0].Name, kept[0].Name);
        _ = await server.GetSessionsAsync(token);
        Assert.Equal(before, Assert.Single(await ControlClientsAsync(raw, token)));

        await session.DetachClientAsync(cancellationToken: token);
        _ = await WaitForClientsAsync(server, 0, token);
        _ = await server.GetSessionsAsync(token);
        Assert.Equal(before, Assert.Single(await ControlClientsAsync(raw, token)));
    }

    [UnixFact]
    public async Task A_message_with_no_client_named_is_shown_on_the_other_client()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        await RawTmuxTestContext.SkipBelowControlClientAsync(token);
        Server server = await ConnectAsync(raw, token);
        _ = await server.GetSessionsAsync(token);

        await using IControlModeSession other = await server.EnterControlModeAsync(cancellationToken: token);
        string text = $"shown-{Guid.NewGuid():N}";

        await server.DisplayMessageAsync(new DisplayMessageRequest { Message = text }, token);

        // The message is a notification on the client it was shown on. If it
        // went to the library's own client this wait ends by the budget.
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(token);
        budget.CancelAfter(TestBudget.Settle);
        await foreach (TmuxEvent seen in other.Events.WithCancellation(budget.Token))
        {
            if (seen is TmuxNotificationEvent { Name: "message" } message
                && string.Join(' ', message.Arguments) == text)
            {
                return;
            }
        }

        Assert.Fail("The message never reached the other client.");
    }

    [UnixFact]
    public async Task A_window_moved_out_of_the_clients_last_window_session_is_reported_as_moved()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        await RawTmuxTestContext.SkipBelowControlClientAsync(token);
        Server server = await ConnectAsync(raw, token);
        _ = await server.CreateSessionAsync(new NewSessionRequest { Name = "spare" }, token);
        IReadOnlyList<Session> sessions = await server.GetSessionsAsync(token);
        string pinned = SessionOf(Assert.Single(await ControlClientsAsync(raw, token)));
        Session from = sessions.Single(session => session.Name == pinned);
        Session into = sessions.Single(session => session.Name != pinned);
        Window only = Assert.Single(await from.GetWindowsAsync(token));

        Window moved = await only.MoveAsync(
            new MoveWindowRequest { Session = into.Name, Destination = "9" },
            token);

        Assert.Equal(only.Id, moved.Id);
        Assert.Single(await server.GetSessionsAsync(token));
        Assert.Equal(into.Name, SessionOf(Assert.Single(await ControlClientsAsync(raw, token))));
    }

    [UnixFact]
    public async Task A_reply_over_the_output_bound_fails_that_command_and_not_the_client()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        await RawTmuxTestContext.SkipBelowControlClientAsync(token);
        Server server = await Server.ConnectAsync(
            new ServerConnectionOptions
            {
                TmuxBinaryPath = raw.TmuxBinaryPath,
                SocketPath = raw.SocketPath,
                ConfigurationFile = "/dev/null",
                MaxCapturedBytesPerStream = 8192,
            },
            token);
        _ = await server.GetSessionsAsync(token);
        string client = Assert.Single(await ControlClientsAsync(raw, token));
        RawTmuxResult created = await raw.ExecuteAsync(
            [
                "new-window", "-d", "-P", "-F", "#{pane_id}", "-t", raw.SessionName, "--",
                "/bin/sh", "-c", "head -c 20000 /dev/zero | tr '\\000' x; sleep 30",
            ],
            token);
        string pane = created.StandardOutputText.Trim();

        // The row is joined into one line over the bound, whichever transport answers.
        await Assert.ThrowsAnyAsync<LibTmuxException>(() => WaitForAsync(
            async () => await server.ExecuteCommandAsync(["capture-pane", "-p", "-J", "-t", pane, "-S", "-"], token),
            result => result.StandardOutputLines.Any(line => line.Length >= 20000),
            token));

        // The client that carried it went on.
        Assert.NotEmpty(await server.GetSessionsAsync(token));
        Assert.Equal(client, Assert.Single(await ControlClientsAsync(raw, token)));
    }

    [UnixFact]
    public async Task A_socket_path_that_names_another_daemon_is_not_answered_by_the_client_attached_to_the_first()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext first = await RawTmuxTestContext.StartAsync(token);
        await RawTmuxTestContext.SkipBelowControlClientAsync(token);
        await using RawTmuxTestContext second = await RawTmuxTestContext.StartAsync(token);
        string link = Path.Combine(Path.GetTempPath(), $"ltcs-link-{Guid.NewGuid():N}.sock");
        File.CreateSymbolicLink(link, first.SocketPath);
        try
        {
            Server server = await Server.ConnectAsync(
                new ServerConnectionOptions
                {
                    TmuxBinaryPath = first.TmuxBinaryPath,
                    SocketPath = link,
                    ConfigurationFile = "/dev/null",
                },
                token);
            Session session = Assert.Single(await server.GetSessionsAsync(token));
            _ = await session.ExecuteCommandAsync(["display-message", "-p", "#{session_id}"], cancellationToken: token);
            Assert.Single(await ControlClientsAsync(first, token));

            // The path now names a daemon the client is not connected to.
            File.Delete(link);
            File.CreateSymbolicLink(link, second.SocketPath);

            // The generation the session was read at is the first daemon's.
            _ = await Assert.ThrowsAsync<StaleServerGenerationException>(
                () => session.ExecuteCommandAsync(["set-option", "-g", "@moved", "1"], cancellationToken: token));
            Assert.Equal(
                string.Empty,
                (await first.ExecuteAsync(["show-options", "-gqv", "@moved"], token)).StandardOutputText.Trim());
        }
        finally
        {
            File.Delete(link);
        }
    }

    [UnixFact]
    public async Task A_window_made_with_the_shared_client_attached_is_sized_as_one_made_without_it()
    {
        CancellationToken token = TestContext.Current.CancellationToken;

        async Task<string> NewWindowSizeAsync(bool forceProcessTransport)
        {
            await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
            Server server = await Server.ConnectAsync(
                new ServerConnectionOptions
                {
                    TmuxBinaryPath = raw.TmuxBinaryPath,
                    SocketPath = raw.SocketPath,
                    ConfigurationFile = "/dev/null",
                    TransportMode = forceProcessTransport ? TmuxTransportMode.Process : TmuxTransportMode.Automatic,
                },
                token);
            Session session = Assert.Single(await server.GetSessionsAsync(token));
            _ = await raw.ExecuteAsync(["set-option", "-t", raw.SessionName, "default-size", "45x11"], token);
            Window made = await session.CreateWindowAsync(new NewWindowRequest { Name = "sized" }, token);
            return (await raw.ExecuteAsync(
                    ["display-message", "-p", "-t", made.Id.ToString(), "#{window_width}x#{window_height}"], token))
                .StandardOutputText.Trim();
        }

        // A window made over the shared client must take the default size, as
        // one made over a process does, whatever size the client itself has.
        string withoutClient = await NewWindowSizeAsync(forceProcessTransport: true);
        string withClient = await NewWindowSizeAsync(forceProcessTransport: false);

        Assert.Equal(withoutClient, withClient);
    }

    [UnixFact]
    public async Task A_connection_whose_environment_turns_the_client_off_starts_none()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        await RawTmuxTestContext.SkipBelowControlClientAsync(token);

        async Task<int> ClientsAfterAReadAsync(string? setting)
        {
            Server server = await Server.ConnectAsync(
                new ServerConnectionOptions
                {
                    TmuxBinaryPath = raw.TmuxBinaryPath,
                    SocketPath = raw.SocketPath,
                    ConfigurationFile = "/dev/null",
                    ChildEnvironment = new Dictionary<string, string?> { ["LIBTMUX_CONTROL_TRANSPORT"] = setting },
                },
                token);
            _ = await server.GetSessionsAsync(token);
            return (await ControlClientsAsync(raw, token)).Length;
        }

        // The environment a connection is given decides for that connection
        // alone, so work in the same process that does not turn it off is
        // unaffected.
        Assert.Equal(0, await ClientsAfterAReadAsync("0"));
        Assert.Equal(1, await ClientsAfterAReadAsync("1"));
    }

    [UnixFact]
    public async Task TransportMode_Process_starts_no_control_client_even_when_env_enables_it()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        await RawTmuxTestContext.SkipBelowControlClientAsync(token);

        foreach (string? envSetting in new string?[] { null, "1" })
        {
            ServerConnectionOptions options = new()
            {
                TmuxBinaryPath = raw.TmuxBinaryPath,
                SocketPath = raw.SocketPath,
                ConfigurationFile = "/dev/null",
                TransportMode = TmuxTransportMode.Process,
                ChildEnvironment = envSetting is null
                    ? null
                    : new Dictionary<string, string?> { ["LIBTMUX_CONTROL_TRANSPORT"] = envSetting },
            };
            Server server = await Server.ConnectAsync(options, token);
            _ = await server.GetSessionsAsync(token);
            Assert.Empty(await ControlClientsAsync(raw, token));
        }
    }

    [UnixFact]
    public async Task KillAsync_and_OwnedServerScope_DisposeAsync_evict_control_client_registry_entries()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await RawTmuxTestContext.SkipBelowControlClientAsync(token);

        // OwnedServerScope.DisposeAsync eviction
        string ownedFingerprint;
        await using (OwnedServerScope owned = await Server.CreateOwnedAsync(
            new ServerConnectionOptions
            {
                TmuxBinaryPath = RawTmuxTestContext.ConfiguredBinary,
                SocketName = $"ltcs-evict-own-{Guid.NewGuid():N}",
                ConfigurationFile = "/dev/null",
            },
            token))
        {
            _ = await owned.Value.CreateSessionAsync(new NewSessionRequest { Name = "work" }, token);
            _ = await owned.Value.GetSessionsAsync(token);
            ownedFingerprint = owned.Value.Connection!.GetEndpointFingerprint();
            Assert.NotNull(TmuxControlClient.Find(ownedFingerprint));
        }

        Assert.Null(TmuxControlClient.Find(ownedFingerprint));

        // Server.KillAsync eviction
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        _ = await server.GetSessionsAsync(token);
        string killedFingerprint = server.Connection!.GetEndpointFingerprint();
        Assert.NotNull(TmuxControlClient.Find(killedFingerprint));

        await server.KillAsync(token);
        Assert.Null(TmuxControlClient.Find(killedFingerprint));
    }

    [UnixFact]
    public async Task Ephemeral_owned_servers_leave_no_lingering_control_clients_or_registry_entries()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await RawTmuxTestContext.SkipBelowControlClientAsync(token);

        var fingerprints = new List<string>();
        var clientPids = new List<int>();
        for (int index = 0; index < 10; index++)
        {
            await using OwnedServerScope owned = await Server.CreateOwnedAsync(
                new ServerConnectionOptions
                {
                    TmuxBinaryPath = RawTmuxTestContext.ConfiguredBinary,
                    SocketName = $"ltcs-eph-{index}-{Guid.NewGuid():N}",
                    ConfigurationFile = "/dev/null",
                },
                token);
            _ = await owned.Value.CreateSessionAsync(new NewSessionRequest { Name = "work" }, token);
            _ = await owned.Value.GetSessionsAsync(token);
            string fingerprint = owned.Value.Connection!.GetEndpointFingerprint();
            fingerprints.Add(fingerprint);
            TmuxControlClient holder = Assert.IsType<TmuxControlClient>(TmuxControlClient.Find(fingerprint));
            OwnControlClient own = Assert.IsType<OwnControlClient>(holder.Own);
            clientPids.Add(int.Parse(own.Name["client-".Length..], CultureInfo.InvariantCulture));
        }

        // Check each owned endpoint and client PID individually because sibling
        // test classes share the process-wide registry while running in parallel.
        foreach (string fingerprint in fingerprints)
        {
            Assert.Null(TmuxControlClient.Find(fingerprint));
        }

        foreach (int pid in clientPids)
        {
            try
            {
                using Process client = Process.GetProcessById(pid);
                Assert.True(client.HasExited, $"Control client PID {pid} is still running.");
            }
            catch (ArgumentException)
            {
                // Process already exited and was reaped.
            }
        }
    }

    [UnixFact]
    public async Task The_client_attached_hook_fires_once_per_attach()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        await RawTmuxTestContext.SkipBelowControlClientAsync(token);
        _ = await raw.ExecuteAsync(
            [
                "set-hook", "-g", "client-attached",
                "set-option -gF @attached \"#{e|+:#{?#{@attached},#{@attached},0},1}\"",
            ],
            token);
        Server server = await ConnectAsync(raw, token);

        for (int command = 0; command < 5; command++)
        {
            _ = await server.GetSessionsAsync(token);
        }

        Assert.Equal("1", await AttachCountAsync(raw, token));

        string[] client = (await ControlClientsAsync(raw, token))[0].Split('\t');
        using (Process process = Process.GetProcessById(int.Parse(client[1], CultureInfo.InvariantCulture)))
        {
            process.Kill();
            await process.WaitForExitAsync(token);
        }

        _ = await server.GetSessionsAsync(token);
        _ = await server.GetSessionsAsync(token);
        Assert.Equal("2", await AttachCountAsync(raw, token));
    }

    private static async Task<string> AttachCountAsync(RawTmuxTestContext raw, CancellationToken token) =>
        (await raw.ExecuteAsync(["show-options", "-gqv", "@attached"], token)).StandardOutputText.Trim();

    // Each row: name, process id, flags, session name, for the control-mode clients only.
    private static async Task<string[]> ControlClientsAsync(RawTmuxTestContext raw, CancellationToken token)
    {
        RawTmuxResult listed = await raw.ExecuteAsync(
            ["list-clients", "-F", "#{client_name}\t#{client_pid}\t#{client_flags}\t#{session_name}\t#{client_control_mode}"],
            token);
        return
        [
            .. listed.StandardOutputLines
                .Where(static line => line.EndsWith("\t1", StringComparison.Ordinal))
                .Select(static line => line[..^2]),
        ];
    }

    private static string SessionOf(string row) => row.Split('\t')[3];

    private static Task<Server> ConnectAsync(RawTmuxTestContext raw, CancellationToken token) =>
        Server.ConnectAsync(
            new ServerConnectionOptions
            {
                TmuxBinaryPath = raw.TmuxBinaryPath,
                SocketPath = raw.SocketPath,
                ConfigurationFile = "/dev/null",
            },
            token);

    private static async Task<IReadOnlyList<Client>> WaitForClientsAsync(
        Server server,
        int expected,
        CancellationToken token)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow + TestBudget.Settle;
        IReadOnlyList<Client> clients = [];
        while (DateTimeOffset.UtcNow < deadline)
        {
            clients = await server.GetClientsAsync(token);
            if (clients.Count == expected)
            {
                return clients;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(20), token);
        }

        throw new InvalidOperationException($"tmux reports {clients.Count} clients, expected {expected}.");
    }

    private static async Task<T> WaitForAsync<T>(
        Func<Task<T>> read,
        Func<T, bool> done,
        CancellationToken token)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow + TestBudget.Settle;
        T value = await read();
        while (!done(value) && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), token);
            value = await read();
        }

        return value;
    }
}
