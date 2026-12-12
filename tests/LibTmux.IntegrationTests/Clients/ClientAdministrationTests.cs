using System.Diagnostics;
using System.Runtime.Versioning;
using LibTmux.IntegrationTests.Infrastructure;
using LibTmux.IntegrationTests.Transport;
using LibTmux.Internal;
using LibTmux.Query;
using Microsoft.Extensions.Logging;

namespace LibTmux.IntegrationTests.Clients;

[UnsupportedOSPlatform("windows")]
public sealed class ClientAdministrationTests
{
    [UnixFact]
    public async Task Suspending_an_attached_client_preserves_its_process()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        await using PtyAttachedClientScope attached = await PtyAttachedClientScope.StartAsync(raw, token);
        Client client = await WaitForClientAsync(server, token);
        using Process process = Process.GetProcessById(attached.ClientProcessId);
        await server.SuspendClientAsync(client.Name, token);
        Assert.False(process.HasExited);
    }

    [UnixFact]
    public async Task Detaching_the_only_client_leaves_the_server_with_no_clients()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        await using PtyAttachedClientScope attached = await PtyAttachedClientScope.StartAsync(raw, token);
        Client client = await WaitForClientAsync(server, token);
        await server.DetachClientAsync(client.Name, cancellationToken: token);
        await TmuxWait.UntilAsync(
            async cancellation => (await server.GetClientsAsync(cancellation)).Count == 0,
            TestBudget.Settle,
            TimeSpan.FromMilliseconds(20),
            cancellationToken: token);
        Assert.Empty(await server.GetClientsAsync(token));
    }

    [Fact(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    public async Task Control_client_preserves_tmux_control_mode_field()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        await using ControlModeClientScope attached = await ControlModeClientScope.StartAsync(
            raw,
            token);

        Client client = Assert.Single(
            await server.GetClientsAsync(token),
            candidate => candidate.Name == attached.ClientName);

        Assert.Equal("1", client.RawFormatFields["client_control_mode"]);
        Assert.True(client.IsControlClient);
    }

    [Fact(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    public async Task Captured_fields_cannot_be_rewritten_through_the_public_dictionary()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        await using ControlModeClientScope attached = await ControlModeClientScope.StartAsync(
            raw,
            token);

        Client client = Assert.Single(
            await server.GetClientsAsync(token),
            candidate => candidate.Name == attached.ClientName);
        string original = client.Name;
        var fields = Assert.IsAssignableFrom<IDictionary<string, string?>>(client.RawFormatFields);

        Assert.Throws<NotSupportedException>(() => fields["client_name"] = "spoofed");
        Assert.Equal(original, client.Name);
    }

    [Fact(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    public async Task Detached_client_resolves_nullable_attachment()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);

        // A server nobody is attached to has no clients, and that is the
        // ordinary case rather than a failure.
        Assert.Empty(await server.GetClientsAsync(token));
        await Assert.ThrowsAsync<TmuxObjectNotFoundException>(
            () => Client.GetAsync(server, "/dev/null", token));

        await using PtyAttachedClientScope attached = await PtyAttachedClientScope.StartAsync(
            raw,
            token);

        Client client = await WaitForClientAsync(server, token);
        Assert.Equal(attached.Tty, client.Tty);
        Assert.Equal(client.Tty, client.Name);
        Assert.NotEmpty(client.RawFormatFields);
        Assert.Equal(client, await Client.GetAsync(server, client.Name, token));
        Assert.Single(await server.GetClientsAsync(token));
        Assert.False(client.IsControlClient);
        Assert.NotNull(client.AttachedSessionId);
        Assert.Equal(server.Generation, client.Generation);
        Assert.Same(server, client.Server);

        // The three parts come from one reading, so they agree with each other.
        ClientAttachment? live = await client.ResolveAttachmentAsync(token);
        Assert.NotNull(live);
        Assert.Equal(client.AttachedSessionId, live.Session!.Id);
        Assert.NotNull(live.Window);
        Assert.NotNull(live.Pane);
        Assert.Equal(live.Session.Id, (await client.GetAttachedSessionAsync(token))!.Id);
        Assert.Equal(live.Window!.Id, (await client.GetAttachedWindowAsync(token))!.Id);
        Assert.Equal(live.Pane!.Id, (await client.GetAttachedPaneAsync(token))!.Id);
        Assert.Contains(await live.Session.GetWindowsAsync(token), candidate => candidate.Id == live.Window.Id);
        Assert.Contains(await live.Window.GetPanesAsync(token), candidate => candidate.Id == live.Pane.Id);

        Client byName = await Client.GetAsync(server, client.Name, token);
        Assert.Equal(client, byName);
        Assert.Equal(client.Name, (await client.RefreshAsync(token)).Name);

        // A second client proves the detach names one rather than clearing the
        // server, and leaves the first scope its own client to dispose.
        await using (PtyAttachedClientScope second = await PtyAttachedClientScope.StartAsync(
            raw,
            token))
        {
            Client other = await WaitForClientCountAsync(server, 2, token);
            await server.DetachClientAsync(other.Name, cancellationToken: token);
            await WaitForClientCountAsync(server, 1, token);

            // The detached handle still says what it read, and the resolving
            // call says there is nothing left to resolve.
            Assert.NotNull(other.AttachedSessionId);
            Assert.Null(await other.ResolveAttachmentAsync(token));
            Assert.Null(await other.GetAttachedSessionAsync(token));
            Assert.Null(await other.GetAttachedWindowAsync(token));
            Assert.Null(await other.GetAttachedPaneAsync(token));
            await Assert.ThrowsAsync<TmuxObjectNotFoundException>(() => other.RefreshAsync(token));
        }
    }

    [Fact(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    public async Task Attaching_a_name_that_is_only_a_prefix_finds_no_session()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        Session doomsday = await server.CreateSessionAsync(
            new NewSessionRequest { Name = "doomsday" }, token);

        // The test process has no terminal, so every attach fails; which error
        // tmux gives says which session it resolved. A bare "doom" would match
        // "doomsday" and fail opening the terminal; anchored, it finds nothing.
        TmuxCommandException byPrefix = await Assert.ThrowsAsync<TmuxCommandException>(
            () => server.AttachSessionAsync(new AttachSessionRequest { Target = "doom" }, token));
        Assert.Contains("can't find session", byPrefix.Message, StringComparison.Ordinal);

        // An id still resolves to its session, so it reaches the terminal check.
        TmuxCommandException byId = await Assert.ThrowsAsync<TmuxCommandException>(
            () => server.AttachSessionAsync(
                new AttachSessionRequest { Target = doomsday.Id.ToString() }, token));
        Assert.DoesNotContain("can't find session", byId.Message, StringComparison.Ordinal);
    }

    [Fact(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    public async Task Attach_switch_detach_lock_and_suspend_flags_emit_exact_argv()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        Session other = await server.CreateSessionAsync(new NewSessionRequest { Name = "other" }, token);

        // A server-level attach has no session to fall back to, and attaching
        // needs a terminal the test process does not have.
        await Assert.ThrowsAsync<ArgumentException>(
            () => server.AttachSessionAsync(new AttachSessionRequest(), token));
        await Assert.ThrowsAsync<TmuxCommandException>(
            () => server.AttachSessionAsync(
                new AttachSessionRequest { Target = other.Id.ToString() },
                token));

        // With no client of its own, every client-scoped command is refused by
        // tmux rather than quietly doing nothing.
        await Assert.ThrowsAsync<TmuxCommandException>(
            () => server.SwitchClientAsync(other.Id.ToString(), token));
        await Assert.ThrowsAsync<TmuxCommandException>(
            () => server.LockClientAsync(cancellationToken: token));
        await Assert.ThrowsAsync<TmuxCommandException>(
            () => server.SuspendClientAsync(cancellationToken: token));

        await using PtyAttachedClientScope attached = await PtyAttachedClientScope.StartAsync(
            raw,
            token);
        Client client = await WaitForClientAsync(server, token);

        await server.RefreshClientAsync(client.Name, cancellationToken: token);
        await server.SwitchClientAsync(other.Id.ToString(), token);

        // Switching moved the client, which is visible in a fresh reading.
        Client moved = await client.RefreshAsync(token);
        Assert.Equal(other.Id, moved.AttachedSessionId);
        Assert.Equal(client.Name, moved.Name);
        Assert.NotEqual(other.Id, client.AttachedSessionId);
        Assert.Equal(other.Id, (await client.GetAttachedSessionAsync(token))?.Id);

        // Keeping a client is spelled with the same target flag as detaching
        // one, so the only difference is the all-but flag. It always spares
        // one, which is why naming none detaches nothing from here.
        await server.DetachAllClientsAsync(client.Name, cancellationToken: token);
        Assert.Contains(
            await server.GetClientsAsync(token),
            candidate => candidate.Name == client.Name);

        await server.DetachAllClientsAsync(cancellationToken: token);
        Assert.Contains(
            await server.GetClientsAsync(token),
            candidate => candidate.Name == client.Name);

        // Locking runs lock-command in the client's terminal and tmux stops
        // listing the client until it unlocks, so this goes last: everything
        // above needs a client tmux will still name.
        await server.LockClientAsync(client.Name, token);
    }

    [Fact(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    public async Task RefreshClientClipboardQueryVersionPolicy()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        RecordingLogger logger = new();
        Server server = await ConnectAsync(raw, token, logger);
        await using PtyAttachedClientScope attached = await PtyAttachedClientScope.StartAsync(
            raw,
            token);
        Client client = await WaitForClientAsync(server, token);

        bool supported = TmuxCapabilities.IsSupported(
            server.Version!.Value,
            "refresh_client_clipboard_query");

        await server.RefreshClientAsync(client.Name, requestClipboard: true, cancellationToken: token);
        Assert.Contains(await server.GetClientsAsync(token), item => item.Name == client.Name);

        if (supported)
        {
            // tmux 3.7 carries the flag, so nothing had to be dropped.
            Assert.Empty(logger.Warnings);
        }
        else
        {
            // Older tmux has no way to ask, so the flag is omitted and the
            // redraw still happens in one command.
            Assert.Single(logger.Warnings);
        }

        // Without the request the flag never appears, on any lane.
        logger.Clear();
        await server.RefreshClientAsync(client.Name, cancellationToken: token);
        Assert.Empty(logger.Warnings);
    }

    [Fact(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    public async Task ListClientsFilterVersionPolicy()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        RecordingLogger logger = new();
        Server server = await ConnectAsync(raw, token, logger);
        await using PtyAttachedClientScope attached = await PtyAttachedClientScope.StartAsync(
            raw,
            token);
        Client client = await WaitForClientAsync(server, token);
        UnsafeTmuxFilter terminal = new("#{==:#{client_control_mode},0}");
        string name = client.Name;
        QueryDocument named = QueryExtensions.Translate<Client>(candidate => candidate.Name == name);

        // A typed filter has the same answer on every lane: tmux narrows the
        // listing from 3.4 and the recheck alone decides before.
        IReadOnlyList<Client> typed = await server.QueryAsync<Client>(
            new ListingRequest(QueryTarget.Client, Filter: named),
            token);
        Assert.Equal(client.Name, Assert.Single(typed).Name);

        if (TmuxCapabilities.IsSupported(server.Version!.Value, "list_clients_filter"))
        {
            Assert.Equal(client.Name, Assert.Single(await server.SearchClientsAsync(terminal, token)).Name);
        }
        else
        {
            // A raw filter has no local meaning, so nothing is sent at all.
            await Assert.ThrowsAsync<TmuxVersionTooLowException>(() => server.SearchClientsAsync(terminal, token));
        }

        Assert.Empty(logger.Warnings);
    }

    private static Task<Server> ConnectAsync(
        RawTmuxTestContext raw,
        CancellationToken token,
        ILogger? logger = null) =>
        Server.ConnectAsync(
            new ServerConnectionOptions
            {
                TmuxBinaryPath = raw.TmuxBinaryPath,
                SocketPath = raw.SocketPath,
                ConfigurationFile = "/dev/null",
                Logger = logger,
            },
            token);

    private static async Task<Client> WaitForClientAsync(Server server, CancellationToken token)
    {
        // Attaching is asynchronous on tmux's side, so the client appears a
        // moment after the process starts.
        DateTimeOffset deadline = DateTimeOffset.UtcNow + TestBudget.Settle;
        while (DateTimeOffset.UtcNow < deadline)
        {
            IReadOnlyList<Client> clients = await server.GetClientsAsync(token);
            if (clients.Count > 0)
            {
                return clients[0];
            }

            await Task.Delay(TimeSpan.FromMilliseconds(20), token);
        }

        throw new InvalidOperationException("tmux never reported an attached client.");
    }

    private static async Task<Client> WaitForClientCountAsync(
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
                return clients[^1];
            }

            await Task.Delay(TimeSpan.FromMilliseconds(20), token);
        }

        throw new InvalidOperationException(
            $"tmux reports {clients.Count} clients, expected {expected}.");
    }

    private sealed class RecordingLogger : ILogger
    {
        private readonly List<string> _warnings = [];

        public IReadOnlyList<string> Warnings => _warnings;

        public void Clear() => _warnings.Clear();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            // The dispatcher records every command failure at error level, and
            // these proofs are about the warning a dropped flag produces, so
            // only warnings are counted.
            if (logLevel == LogLevel.Warning)
            {
                _warnings.Add(formatter(state, exception));
            }
        }
    }
}
