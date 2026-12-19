using System.Runtime.Versioning;
using LibTmux.IntegrationTests.Infrastructure;
using LibTmux.IntegrationTests.Transport;

namespace LibTmux.IntegrationTests.Snapshots;

[UnsupportedOSPlatform("windows")]
public sealed class ServerMirrorTests
{
    private static readonly TimeSpan Arrival = TimeSpan.FromSeconds(5);

    [UnixFact]
    public async Task An_announced_change_is_published_as_a_newer_view()
    {
        TmuxFeatureSupport.RequireControl();
        using CancellationTokenSource bound = Bounded();
        CancellationToken token = bound.Token;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Session anchor = await AnchorAsync(raw, token);
        await using ServerMirror mirror = await ServerMirror.OpenAsync(anchor, cancellationToken: token);

        await raw.ExecuteAsync(["new-window", "-d", "-n", "added", "-t", raw.SessionName], token);
        ServerMirrorView added = await mirror.WaitUntilAsync(
            view => view.Server.Windows.Any(window => window.Name == "added"),
            Arrival,
            token);

        Assert.True(added.Epoch > 0);
        Assert.Contains(added.Clients, client => client.IsControlClient);
    }

    [UnixFact]
    public async Task A_change_tmux_does_not_announce_is_seen_within_the_refresh_interval()
    {
        TmuxFeatureSupport.RequireControl();
        using CancellationTokenSource bound = Bounded();
        CancellationToken token = bound.Token;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Session anchor = await AnchorAsync(raw, token);
        await using ServerMirror mirror = await ServerMirror.OpenAsync(
            anchor,
            TimeSpan.FromMilliseconds(100),
            token);

        // A pane's running command changes without any notification.
        await raw.ExecuteAsync(["respawn-pane", "-k", "-t", $"{raw.SessionName}:0.0", "exec sleep 60"], token);
        ServerMirrorView running = await mirror.WaitUntilAsync(
            view => view.Server.Panes.Any(pane => pane.CurrentCommand == "sleep"),
            Arrival,
            token);

        Assert.True(running.Epoch > 0);
    }

    // With detach-on-destroy off, tmux moves the mirror's client to another
    // session instead of ending it.
    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData("on")]
    [InlineData("off")]
    public async Task The_mirror_ends_when_its_anchor_session_is_gone(string detachOnDestroy)
    {
        TmuxFeatureSupport.RequireControl();
        using CancellationTokenSource bound = Bounded();
        CancellationToken token = bound.Token;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        await raw.ExecuteAsync(["set-option", "-g", "detach-on-destroy", detachOnDestroy], token);
        await raw.ExecuteAsync(["new-session", "-d", "-s", raw.SessionName + "-other"], token);
        Session anchor = await AnchorAsync(raw, token);
        await using ServerMirror mirror = await ServerMirror.OpenAsync(anchor, cancellationToken: token);

        await raw.ExecuteAsync(["kill-session", "-t", raw.SessionName], token);
        ServerMirrorView? view = mirror.Current;
        while (view is not null)
        {
            view = await mirror.WaitForNewerAsync(view.Epoch, token).WaitAsync(Arrival, token);
        }

        Assert.True(mirror.IsEnded);
        Assert.IsType<TmuxObjectNotFoundException>(mirror.Failure);
    }

    // Killed without %exit, the client's stream faults while the server and
    // the anchor live on, so the mirror attaches a new client.
    [UnixFact]
    public async Task The_mirror_reattaches_when_its_client_is_killed()
    {
        TmuxFeatureSupport.RequireControl();
        using CancellationTokenSource bound = Bounded();
        CancellationToken token = bound.Token;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Session anchor = await AnchorAsync(raw, token, forceProcessTransport: true);
        await using ServerMirror mirror = await ServerMirror.OpenAsync(anchor, cancellationToken: token);
        string[] killed = System.Text.Encoding.UTF8.GetString(
            (await raw.ExecuteAsync(["list-clients", "-F", "#{client_pid} #{client_name}"], token)).StandardOutput).Trim().Split(' ', 2);

        using (System.Diagnostics.Process client = System.Diagnostics.Process.GetProcessById(int.Parse(killed[0], System.Globalization.CultureInfo.InvariantCulture)))
        {
            client.Kill();
            await client.WaitForExitAsync(token);
        }

        // Only a new client can show the window added after the kill and
        // be listed itself, so the view proves the mirror attached again.
        await raw.ExecuteAsync(["new-window", "-d", "-n", "after", "-t", raw.SessionName], token);
        await mirror.WaitUntilAsync(
            view => view.Server.Windows.Any(window => window.Name == "after")
                && view.Clients.Any(client => client.IsControlClient && client.Name != killed[1]),
            Arrival,
            token);

        Assert.False(mirror.IsEnded);
    }

    // A reattach that fails once, as a busy server can make it, is tried again.
    [UnixFact]
    public async Task The_mirror_tries_a_failed_reattach_again()
    {
        TmuxFeatureSupport.RequireControl();
        using CancellationTokenSource bound = Bounded();
        CancellationToken token = bound.Token;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        string refuse = Path.Join(Path.GetDirectoryName(raw.SocketPath)!, $"refuse-{Guid.NewGuid():N}");
        string tmux = Path.Join(Path.GetDirectoryName(raw.SocketPath)!, $"tmux-{Guid.NewGuid():N}");
        await TestExecutable.WriteAsync(
            tmux,
            "#!/bin/sh\n"
            + $"case \" $* \" in *\" -C \"*) [ -e '{refuse}' ] && {{ rm -f '{refuse}'; exit 1; }} ;; esac\n"
            + $"exec '{raw.TmuxBinaryPath}' \"$@\"\n",
            token);
        Session anchor = await AnchorAsync(raw, token, tmux);
        await using ServerMirror mirror = await ServerMirror.OpenAsync(anchor, cancellationToken: token);
        string[] killed = System.Text.Encoding.UTF8.GetString(
            (await raw.ExecuteAsync(["list-clients", "-F", "#{client_pid} #{client_name}"], token)).StandardOutput).Trim().Split(' ', 2);

        await File.WriteAllTextAsync(refuse, string.Empty, token);
        using (System.Diagnostics.Process client = System.Diagnostics.Process.GetProcessById(int.Parse(killed[0], System.Globalization.CultureInfo.InvariantCulture)))
        {
            client.Kill();
            await client.WaitForExitAsync(token);
        }

        await mirror.WaitUntilAsync(
            view => view.Clients.Any(client => client.IsControlClient && client.Name != killed[1]),
            Arrival,
            token);
        Assert.False(File.Exists(refuse), "the refused attach was never tried");
        Assert.False(mirror.IsEnded);
    }

    // A waiter whose condition never holds must fail when the server dies
    // under a refreshing mirror, not sleep out its own timeout.
    [UnixFact]
    public async Task A_waiter_fails_when_the_server_dies_under_a_refreshing_mirror()
    {
        TmuxFeatureSupport.RequireControl();
        using CancellationTokenSource bound = Bounded();
        CancellationToken token = bound.Token;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Session anchor = await AnchorAsync(raw, token);
        await using ServerMirror mirror = await ServerMirror.OpenAsync(
            anchor,
            TimeSpan.FromMilliseconds(50),
            token);
        Task<ServerMirrorView> waiting = mirror.WaitUntilAsync(_ => false, TimeSpan.FromMinutes(10), token);

        await raw.ExecuteAsync(["kill-server"], token);

        await Assert.ThrowsAsync<InvalidOperationException>(() => waiting.WaitAsync(Arrival, token));
        Assert.True(mirror.IsEnded);
    }

    // Every wait here is for tmux, which answers within seconds, so a stall
    // fails where it waits instead of running into the hang dump.
    private static CancellationTokenSource Bounded()
    {
        CancellationTokenSource bound =
            CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        bound.CancelAfter(TestBudget.Settle);
        return bound;
    }

    // A test that picks the mirror's client out of a bare list-clients keeps the
    // library off a control client of its own, which that list would also show.
    private static async Task<Session> AnchorAsync(
        RawTmuxTestContext raw,
        CancellationToken token,
        string? tmux = null,
        bool forceProcessTransport = false)
    {
        Server server = await Server.ConnectAsync(
            new ServerConnectionOptions
            {
                TmuxBinaryPath = tmux ?? raw.TmuxBinaryPath,
                SocketPath = raw.SocketPath,
                ConfigurationFile = "/dev/null",
                TransportMode = forceProcessTransport || tmux is not null ? TmuxTransportMode.Process : TmuxTransportMode.Automatic, // a stand-in tmux counts and refuses the -C launches itself
            },
            token);
        IReadOnlyList<Session> sessions = await server.GetSessionsAsync(token);
        return Assert.Single(sessions, session => session.Name == raw.SessionName);
    }

    [UnixFact]
    public async Task WaitUntilAsync_separates_owned_expiry_from_predicate_faults_and_cancellation()
    {
        TmuxFeatureSupport.RequireControl();
        using CancellationTokenSource bound = Bounded();
        CancellationToken token = bound.Token;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Session anchor = await AnchorAsync(raw, token);
        await using ServerMirror mirror = await ServerMirror.OpenAsync(anchor, cancellationToken: token);

        using var preCanceled = new CancellationTokenSource();
        preCanceled.Cancel();
        int predicateCalls = 0;
        OperationCanceledException preCancelError = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => mirror.WaitUntilAsync(_ => { predicateCalls++; return true; }, Arrival, preCanceled.Token));
        Assert.Equal(preCanceled.Token, preCancelError.CancellationToken);
        Assert.Equal(0, predicateCalls);

        using var foreign = new CancellationTokenSource();
        foreign.Cancel();
        OperationCanceledException foreignFinite = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => mirror.WaitUntilAsync(_ => throw new OperationCanceledException(foreign.Token), Arrival, token));
        Assert.Equal(foreign.Token, foreignFinite.CancellationToken);

        OperationCanceledException foreignInfinite = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => mirror.WaitUntilAsync(_ => throw new OperationCanceledException(foreign.Token), Timeout.InfiniteTimeSpan, token));
        Assert.Equal(foreign.Token, foreignInfinite.CancellationToken);

        var predicateTimeout = new TmuxWaitTimeoutException("predicate timed out", TimeSpan.FromMilliseconds(25));
        TmuxWaitTimeoutException thrownTimeout = await Assert.ThrowsAsync<TmuxWaitTimeoutException>(
            () => mirror.WaitUntilAsync(_ => throw predicateTimeout, Arrival, token));
        Assert.Same(predicateTimeout, thrownTimeout);

        Assert.Null(await mirror.WaitForMatchAsync(_ => false, TimeSpan.FromMilliseconds(40), token));
        await Assert.ThrowsAsync<TmuxWaitTimeoutException>(
            () => mirror.WaitUntilAsync(_ => false, TimeSpan.FromMilliseconds(40), token));
    }
}
