using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using LibTmux.IntegrationTests.Infrastructure;
using LibTmux.IntegrationTests.Transport;
using LibTmux.Internal;
using Microsoft.Extensions.Logging;

namespace LibTmux.IntegrationTests.Hierarchy;

[UnsupportedOSPlatform("windows")]
public sealed class ServerSessionLifecycleTests
{
    [UnixFact]
    public async Task A_live_session_belongs_to_the_connected_server_generation()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        Session session = await TestHierarchy.RequireFirstSessionAsync(server, token);

        Assert.True(server.IsMaterialized);
        Assert.Equal(session.Generation, server.Generation);
        Assert.True(server.Version is { IsValid: true });
        Assert.StartsWith("$", session.Id.ToString(), StringComparison.Ordinal);
        Assert.NotEmpty(session.Name);
        Assert.Same(server, session.Server);
        Assert.True(await server.IsAliveAsync(token));
        Assert.True(await server.HasSessionAsync(session.Name, true, token));
        Assert.False(await server.HasSessionAsync("absent", true, token));
        Assert.Equal(session.Id, (await session.RefreshAsync(token)).Id);
        Assert.Equal("renamed", (await session.RenameAsync("renamed", token)).Name);
    }

    [UnixFact]
    public async Task Throw_if_dead_reports_an_absent_socket()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        await server.ThrowIfDeadAsync(token);
        Server absent = Server.Open(IsolatedOptions());
        await Assert.ThrowsAsync<TmuxCommandException>(() => absent.ThrowIfDeadAsync(token));
        Assert.False(await absent.IsAliveAsync(token));
    }

    [UnixFact]
    public async Task An_owned_server_remains_usable_after_an_empty_server_exits()
    {
        CancellationToken token = TestContext.Current.CancellationToken;

        Server bare = Server.Open(IsolatedOptions());
        Assert.False(bare.IsMaterialized);

        // Starting a server that holds no sessions cannot claim a materialized
        // handle, because tmux exits again immediately.
        await bare.StartServerAsync(token);
        Assert.False(bare.IsMaterialized);

        // The owning helper waits out that teardown, so the endpoint it hands
        // back is usable at once: the first session is what makes it durable.
        await using OwnedServerScope scope = await Server.CreateOwnedAsync(
            IsolatedOptions(),
            token);
        Session created = await scope.Value.CreateSessionAsync(
            new NewSessionRequest { Name = "started" },
            token);
        Assert.Equal("started", created.Name);
        Assert.True(await scope.Value.IsAliveAsync(token));
    }

    [UnixFact]
    public async Task Killing_a_session_requires_its_exact_name()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        Session created = await server.CreateSessionAsync(new NewSessionRequest { Name = "doomed" }, token);
        Assert.Equal("doomed", created.Name);
        Assert.Equal(2, (await server.GetSessionsAsync(token)).Count);
        await server.KillSessionAsync("doomed", token);
        Assert.False(await server.HasSessionAsync("doomed", true, token));

        Session survivor = await server.CreateSessionAsync(new NewSessionRequest { Name = "doomsday" }, token);
        await Assert.ThrowsAsync<TmuxCommandException>(() => server.KillSessionAsync("doom", token));
        Assert.True(await server.HasSessionAsync("doomsday", true, token));
        await survivor.KillAsync(cancellationToken: token);
        Assert.False(await server.HasSessionAsync("doomsday", true, token));
    }

    [UnixFact]
    public async Task Killing_a_stopped_server_succeeds()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        await server.KillAsync(token);
        await server.KillAsync(token);
        Assert.False(await server.IsAliveAsync(token));
    }

    [UnixFact]
    public async Task Selecting_previous_and_next_windows_returns_to_the_selected_window()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        Session session = await TestHierarchy.RequireFirstSessionAsync(server, token);

        Window first = Assert.Single(await session.GetWindowsAsync(token));
        Assert.Single(await session.SearchWindowsAsync(new UnsafeTmuxFilter("1"), token));
        Assert.Single(await session.SearchPanesAsync(new UnsafeTmuxFilter("1"), token));
        Window second = await session.CreateWindowAsync(new NewWindowRequest { Name = "second" }, token);
        Assert.Equal("second", second.Snapshot?["window_name"]);
        await session.SelectWindowAsync("second", token);
        Assert.Equal(second.Id, (await session.RefreshAsync(token)).ActiveWindow.Value.Id);
        await session.SelectPreviousWindowAsync(token);
        Assert.Equal(first.Id, (await session.RefreshAsync(token)).ActiveWindow.Value.Id);
        await session.SelectNextWindowAsync(token);
        Assert.Equal(second.Id, (await session.RefreshAsync(token)).ActiveWindow.Value.Id);
        await session.KillWindowAsync("second", token);
        Assert.Equal(first.Id, Assert.Single(await session.GetWindowsAsync(token)).Id);
    }

    [UnixFact]
    public async Task Locking_an_unattached_session_preserves_it_and_client_operations_report_their_targets()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        Session session = await TestHierarchy.RequireFirstSessionAsync(server, token);

        await session.LockAsync(token);
        Assert.Equal(session.Id, (await session.RefreshAsync(token)).Id);
        TmuxCommandException detach = await Assert.ThrowsAsync<TmuxCommandException>(
            () => session.DetachClientAsync(cancellationToken: token));
        Assert.NotEqual(0, detach.Result.ExitCode);
        Assert.Equal(["detach-client", "-s", session.Id.ToString()], detach.Result.Arguments);
        TmuxCommandException change = await Assert.ThrowsAsync<TmuxCommandException>(
            () => session.SwitchClientAsync(token));
        Assert.Equal(["switch-client", "-t", session.Id.ToString()], change.Result.Arguments);
    }

    [UnixFact]
    public async Task Attaching_without_a_terminal_reports_the_same_target_through_the_server_and_session()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        Session session = await TestHierarchy.RequireFirstSessionAsync(server, token);

        TmuxCommandException viaServer = await Assert.ThrowsAsync<TmuxCommandException>(
            () => server.AttachSessionAsync(new AttachSessionRequest { Target = session.Id.ToString() }, token));
        TmuxCommandException viaSession = await Assert.ThrowsAsync<TmuxCommandException>(
            () => session.AttachAsync(cancellationToken: token));
        string[] expected = ["attach-session", "-t", session.Id.ToString()];
        Assert.Equal(expected, viaServer.Result.Arguments);
        Assert.Equal(expected, viaSession.Result.Arguments);
    }

    [Fact(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    public async Task Refresh_returns_replacement_and_owned_scope_cleans_up()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);

        SessionId ownedId;
        await using (OwnedSessionScope scope = await server.CreateOwnedSessionAsync(
            new NewSessionRequest { Name = "owned" },
            token))
        {
            ownedId = scope.Value.Id;
            Assert.Equal("owned", scope.Value.Name);

            Session renamed = await scope.Value.RenameAsync("renamed", token);

            // Handles are immutable: renaming yields a replacement and leaves
            // the original a truthful record of what was read.
            Assert.Equal("renamed", renamed.Name);
            Assert.Equal("owned", scope.Value.Name);
            Assert.Equal(scope.Value.Id, renamed.Id);
            Assert.Equal("renamed", (await scope.Value.RefreshAsync(token)).Name);
            Assert.True(await server.HasSessionAsync("renamed", true, token));

            // tmux 3.3a rewrites ':' to '_' and 3.7b stores it verbatim, so the
            // name is refused before either server sees it.
            await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Value.RenameAsync("a:b", token));
            await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Value.RenameAsync("a.b", token));
            Assert.Equal("renamed", (await scope.Value.RefreshAsync(token)).Name);
        }

        // Owning a session means disposing it removes it; a handle obtained
        // any other way would have left it running.
        Assert.DoesNotContain(
            await server.GetSessionsAsync(token),
            session => session.Id == ownedId);
    }

    [Fact(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    public async Task Disposing_an_owned_server_returns_once_its_process_has_exited()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        OwnedServerScope owned = await Server.CreateOwnedAsync(IsolatedOptions(), token);
        int processId;
        try
        {
            // Many panes make the server take longer to end after kill-server answers.
            Session session = await owned.Value.CreateSessionAsync(new NewSessionRequest { Name = "busy", Command = "exec sleep 60" }, token);
            for (int index = 0; index < 40; index++)
            {
                _ = await session.CreateWindowAsync(new NewWindowRequest { Command = "exec sleep 60" }, token);
            }

            TmuxCommandResult answer = await owned.Value.ExecuteCommandAsync(["display-message", "-p", "#{pid}"], token);
            processId = int.Parse(answer.StandardOutputLines[0], System.Globalization.CultureInfo.InvariantCulture);
        }
        finally
        {
            await owned.DisposeAsync();
        }

        Assert.Throws<ArgumentException>(() => System.Diagnostics.Process.GetProcessById(processId));
    }

    [UnixFact]
    public async Task Killing_an_ordinary_server_waits_for_exit_before_socket_reuse()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = Server.Open(new ServerConnectionOptions
        {
            TmuxBinaryPath = raw.TmuxBinaryPath,
            SocketPath = raw.SocketPath,
            ConfigurationFile = "/dev/null",
        });
        Session session = Assert.Single(await server.GetSessionsAsync(token));
        // Multiple panes keep tmux busy ending the old daemon after the client answers.
        for (int index = 0; index < 40; index++)
        {
            _ = await session.CreateWindowAsync(new NewWindowRequest { Command = "exec sleep 60" }, token);
        }

        RawTmuxResult answer = await RequireRawSuccessAsync(raw, ["display-message", "-p", "#{pid}"], token);
        using System.Diagnostics.Process original = System.Diagnostics.Process.GetProcessById(
            int.Parse(Assert.Single(answer.StandardOutputLines), System.Globalization.CultureInfo.InvariantCulture));

        await server.KillAsync(token);

        Assert.True(original.HasExited);
        Session replacement = await server.CreateSessionAsync(new NewSessionRequest { Name = "after-stop" }, token);
        Assert.Equal("after-stop", replacement.Name);

        await server.KillAsync(token);
        await server.KillAsync(token);
        Assert.False(await server.IsAliveAsync(token));
    }

    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Killing_a_server_leaves_a_replacement_that_arrived_before_dispatch_running(bool hookWaits)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        bool hasErrorHook = TmuxFeatureSupport.Version >= TmuxVersion.Parse("3.5");
        const string hookOutcome = "@stop-command-error";
        const string releaseHook = "release-stop-error-hook";
        Server server = Server.Open(new ServerConnectionOptions
        {
            TmuxBinaryPath = raw.TmuxBinaryPath,
            SocketPath = raw.SocketPath,
            ConfigurationFile = "/dev/null",
            Interceptor = async (invocation, next, cancellationToken) =>
            {
                if (invocation.Arguments.Contains("kill-server", StringComparer.Ordinal))
                {
                    await RequireRawSuccessAsync(raw, ["kill-server"], cancellationToken);
                    await raw.WaitForServerExitAsync(cancellationToken);
                    await RequireRawSuccessAsync(raw, ["new-session", "-d", "-s", "replacement"], cancellationToken);
                    if (hasErrorHook)
                    {
                        string hook = $"set-option -g {hookOutcome} fired"
                            + (hookWaits ? $" ; wait-for {releaseHook}" : string.Empty);
                        await RequireRawSuccessAsync(raw, ["set-hook", "-g", "command-error", hook], cancellationToken);
                    }
                }

                return await next(cancellationToken);
            },
        });

        try
        {
            await Assert.ThrowsAsync<StaleServerGenerationException>(() => server.KillAsync(token));
        }
        finally
        {
            if (hasErrorHook && hookWaits)
            {
                _ = await raw.ExecuteAsync(["wait-for", "-S", releaseHook], token);
            }
        }

        RawTmuxResult sessions = await RequireRawSuccessAsync(raw, ["list-sessions", "-F", "#{session_name}"], token);
        Assert.Equal("replacement", Assert.Single(sessions.StandardOutputLines));
        RawTmuxResult hookMarker = await RequireRawSuccessAsync(raw, ["show-options", "-gqv", hookOutcome], token);
        Assert.Empty(hookMarker.StandardOutputLines);
    }

    [UnixFact]
    public async Task Failed_owned_start_reports_the_original_failure_when_cleanup_finds_a_replacement()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        await RequireRawSuccessAsync(raw, ["kill-server"], token);
        await raw.WaitForServerExitAsync(token);
        var startupFailure = new LibTmuxException("Startup failed after tmux began serving.");
        var options = new ServerConnectionOptions
        {
            TmuxBinaryPath = raw.TmuxBinaryPath,
            SocketPath = raw.SocketPath,
            ConfigurationFile = "/dev/null",
            Interceptor = async (invocation, next, cancellationToken) =>
            {
                if (invocation.Arguments.Contains("start-server", StringComparer.Ordinal))
                {
                    await RequireRawSuccessAsync(raw, ["new-session", "-d", "-s", "started"], cancellationToken);
                    throw startupFailure;
                }

                if (invocation.Arguments.Contains("kill-server", StringComparer.Ordinal))
                {
                    RawTmuxResult pid = await RequireRawSuccessAsync(
                        raw, ["display-message", "-p", "#{pid}"], cancellationToken);
                    using Process started = Process.GetProcessById(
                        int.Parse(Assert.Single(pid.StandardOutputLines), CultureInfo.InvariantCulture));
                    await RequireRawSuccessAsync(raw, ["kill-server"], cancellationToken);
                    await started.WaitForExitAsync(cancellationToken);
                    await RequireRawSuccessAsync(raw, ["new-session", "-d", "-s", "replacement"], cancellationToken);
                }

                return await next(cancellationToken);
            },
        };

        LibTmuxException error = await Assert.ThrowsAsync<LibTmuxException>(() => Server.CreateOwnedAsync(options, token));

        Assert.Same(startupFailure, error);
        Assert.IsType<StaleServerGenerationException>(error.Data["LibTmux.CleanupFailure"]);
        RawTmuxResult sessions = await RequireRawSuccessAsync(raw, ["list-sessions", "-F", "#{session_name}"], token);
        Assert.Equal("replacement", Assert.Single(sessions.StandardOutputLines));
    }

    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task Stopping_server_respects_cancellation_and_deadline(bool acknowledge, bool cancel)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        RawTmuxResult answer = await RequireRawSuccessAsync(raw, ["display-message", "-p", ServerGeneration.DisplayFormat], token);
        var requested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Server server = Server.Open(new ServerConnectionOptions
        {
            TmuxBinaryPath = raw.TmuxBinaryPath,
            SocketPath = raw.SocketPath,
            ConfigurationFile = "/dev/null",
            Interceptor = async (invocation, next, cancellationToken) =>
            {
                if (!invocation.Arguments.Contains("kill-server", StringComparer.Ordinal))
                {
                    return await next(cancellationToken);
                }

                requested.SetResult();
                if (!acknowledge)
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                }

                // Acknowledge the stop while leaving the real daemon available to the wait.
                return new TmuxCommandResult(
                    invocation.Arguments, answer.ExitCode, answer.StandardOutput, answer.StandardError,
                    answer.StandardOutputLines, answer.StandardErrorLines);
            },
        });

        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        Task stopping = server.KillAsync(stop.Token);
        try
        {
            await requested.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
            if (cancel)
            {
                stop.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stopping.WaitAsync(TimeSpan.FromSeconds(10), token));
            }
            else
            {
                LibTmuxException expired = await Assert.ThrowsAsync<LibTmuxException>(() => stopping.WaitAsync(TimeSpan.FromSeconds(10), token));
                Assert.IsAssignableFrom<OperationCanceledException>(expired.InnerException);
            }
        }
        finally
        {
            await stop.CancelAsync();
        }

        await RequireRawSuccessAsync(raw, ["list-sessions"], token);
    }

    [Fact(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    public async Task Owned_server_handle_lists_what_it_started()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using OwnedServerScope owned = await Server.CreateOwnedAsync(IsolatedOptions(), token);
        Session session = await owned.Value.CreateSessionAsync(
            new NewSessionRequest { Name = "main" },
            token);

        // owned.Value stays the unmaterialized endpoint; every listing
        // through it must discover the live server and list what it owns
        // rather than throwing "no tmux version".
        Assert.False(owned.Value.IsMaterialized);
        IReadOnlyList<Session> sessions = await owned.Value.GetSessionsAsync(token);
        Session listed = Assert.Single(sessions);
        Assert.Equal(session.Id, listed.Id);
        Assert.True(listed.Server.IsMaterialized);
        IReadOnlyList<Window> windows = await owned.Value.GetWindowsAsync(token);
        Window window = Assert.Single(windows);
        IReadOnlyList<Pane> panes = await owned.Value.GetPanesAsync(token);
        Pane pane = Assert.Single(panes);
        Assert.Empty(await owned.Value.GetAttachedSessionsAsync(token));
        Assert.Single(await listed.GetWindowsAsync(token));

        // The same still-unmaterialized handle must discover the live server
        // from Find*Async and GetClientsAsync too, the way the four listings
        // above already do, rather than throwing InvalidOperationException or
        // IncompleteSnapshotException.
        Assert.False(owned.Value.IsMaterialized);
        Assert.Equal(session.Id, (await owned.Value.FindSessionAsync(session.Id, token))?.Id);
        Assert.Equal(window.Id, (await owned.Value.FindWindowAsync(window.Id, token))?.Id);
        Assert.Equal(pane.Id, (await owned.Value.FindPaneAsync(pane.Id, token))?.Id);
        Assert.Null(await owned.Value.FindSessionAsync(new SessionId(2147483647), token));
        Assert.Empty(await owned.Value.GetClientsAsync(token));
    }

    [Fact(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    public async Task Session_lookup_by_name_is_exact_and_string_overloads_work()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using OwnedServerScope owned = await Server.CreateOwnedAsync(
            IsolatedOptions(),
            token);
        Server server = owned.Value;

        Session workspace = await server.CreateSessionAsync("workspace", token);
        Assert.Null(await server.FindSessionAsync("work", token));
        await Assert.ThrowsAsync<TmuxObjectNotFoundException>(() => server.GetSessionAsync("work", token));

        Session work = await server.CreateSessionAsync("work", token);
        Assert.Equal(work.Id, (await server.FindSessionAsync("work", token))?.Id);
        Assert.Equal(workspace.Id, (await server.GetSessionAsync("workspace", token)).Id);
        Session dash = await server.CreateSessionAsync("-dash", token);
        Assert.Equal(dash.Id, (await server.FindSessionAsync("-dash", token))?.Id);
        // tmux resolves '=$0:' as session id $0 before checking names.
        Session dollar = await server.CreateSessionAsync("$0", token);
        Assert.Equal(dollar.Id, (await server.FindSessionAsync("$0", token))?.Id);
        await Assert.ThrowsAsync<ArgumentException>(() => server.FindSessionAsync("bad:name", token));

        Window initial = Assert.Single(await work.GetWindowsAsync(token));
        Window trailing = await work.CreateWindowAsync("editor", token);
        // Insert after the non-last window to prove WindowDirection.After bites.
        Window inserted = await initial.CreateWindowAsync("logs", token);
        Assert.Equal("editor", trailing.Name);
        Assert.Equal("logs", inserted.Name);
        Assert.Equal(initial.Index + 1, inserted.Index);
    }

    [Fact(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    public async Task New_session_flags_emit_exact_argv()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);

        Session created = await server.CreateSessionAsync(
            new NewSessionRequest
            {
                Name = "flags",
                StartDirectory = "/tmp",
                WindowName = "first",
                Width = "132",
                Height = "40",
                Environment = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["LIBTMUX_FLAG"] = "set",
                },
            },
            token);

        Assert.Equal("flags", created.Name);
        Assert.Equal("first", (await created.GetWindowsAsync(token))[0].Snapshot?["window_name"]);
        RawTmuxResult environment = await raw.ExecuteAsync(
            ["show-environment", "-t", created.Id.ToString(), "LIBTMUX_FLAG"],
            token);
        Assert.Equal("LIBTMUX_FLAG=set", environment.StandardOutputLines[0]);

        // The size and directory are read back off the server rather than
        // trusted. 132x40 is deliberately not tmux's 80x24 default for a
        // detached session, so these assertions fail if the flags never landed.
        RawTmuxResult shape = await RequireRawSuccessAsync(
            raw,
            [
                "display-message",
                "-p",
                "-t",
                created.Id.ToString(),
                "#{window_width} #{window_height} #{pane_current_path}",
            ],
            token);
        string[] observed = shape.StandardOutputLines[0].Split(' ');

        // tmux reports the resolved path, not the one requested -- on macOS
        // /tmp is a symlink to /private/tmp -- so both sides are resolved first.
        Assert.Equal(
            Path.GetFullPath(new DirectoryInfo("/tmp").ResolveLinkTarget(true)?.FullName ?? "/tmp"),
            Path.GetFullPath(new DirectoryInfo(observed[2]).ResolveLinkTarget(true)?.FullName ?? observed[2]));

        Assert.Equal(["132", "40"], observed[..2]);

        // tmux hands -c straight to chdir, so a surviving '~' would fail there
        // and silently drop the pane in the home directory instead.
        string home = System.Environment.GetFolderPath(
            System.Environment.SpecialFolder.UserProfile);
        Assert.Equal(Path.Join(home, "work"), StartDirectory.Resolve("~/work"));
        Assert.Equal(home, StartDirectory.Resolve("~"));
        Assert.Equal("/tmp", StartDirectory.Resolve("/tmp"));
        Assert.Null(StartDirectory.Resolve(string.Empty));

        // tmux parses ':' and '.' as target separators, so a name carrying one
        // would silently address a different object.
        await Assert.ThrowsAsync<ArgumentException>(
            () => server.CreateSessionAsync(new NewSessionRequest { Name = "a:b" }, token));

        // Taking a name twice is reported as such rather than as a bare
        // command failure, so a caller can pick another name.
        TmuxSessionExistsException taken = await Assert.ThrowsAsync<TmuxSessionExistsException>(
            () => server.CreateSessionAsync(new NewSessionRequest { Name = "flags" }, token));
        Assert.Equal("flags", taken.SessionName);

        // Replacing removes the old session rather than attaching to it: tmux
        // offers no replace flag, and its nearest offer needs a terminal.
        Session replaced = await server.CreateSessionAsync(
            new NewSessionRequest { Name = "flags", ReplaceExisting = true },
            token);
        Assert.Equal("flags", replaced.Name);
        Assert.NotEqual(created.Id, replaced.Id);
        Assert.Single(await server.GetSessionsAsync(token), session => session.Name == "flags");
    }

    [Fact(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    public async Task Session_selection_and_attachment_flags_emit_exact_argv()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        Session session = await TestHierarchy.RequireFirstSessionAsync(server, token);
        await session.CreateWindowAsync(new NewWindowRequest { Name = "second" }, token);

        WindowId second = (await session.GetWindowsAsync(token))
            .Single(window => window.Snapshot?["window_name"] == "second")
            .Id;

        // Selection reports the window tmux settled on, so the caller never has
        // to re-read the session to find out what it selected.
        Assert.Equal(second, (await session.SelectWindowAsync("second", token)).Id);
        Assert.NotEqual(second, (await session.SelectPreviousWindowAsync(token)).Id);
        Assert.Equal(second, (await session.SelectNextWindowAsync(token)).Id);
        Assert.Equal(second, (await session.RefreshAsync(token)).ActiveWindow.Value.Id);

        // tmux accepts ':' inside a window name, so the target stays anchored
        // to this session; tmux 3.7 alone refuses such a name (3.7a restored it).
        if (server.Version!.Value != TmuxVersion.Parse("3.7"))
        {
            await RequireRawSuccessAsync(
                raw,
                ["new-window", "-d", "-t", $"{session.Id}:", "-n", "a:b"],
                token);
            Window colon = await session.SelectWindowAsync("a:b", token);
            Assert.Equal("a:b", colon.Snapshot?["window_name"]);
        }

        // A server-level attach has no session to fall back to.
        await Assert.ThrowsAsync<ArgumentException>(
            () => server.AttachSessionAsync(new AttachSessionRequest(), token));

        // Client flags ride one comma-separated -f value: tmux reads the flag
        // once and keeps the last, so repeating it would discard all but one.
        TmuxCommandException attach = await Assert.ThrowsAsync<TmuxCommandException>(
            () => session.AttachAsync(
                new AttachSessionRequest { ClientFlags = ["no-output", "read-only"] },
                token));
        Assert.Contains("-f", attach.Result.Arguments);
        Assert.Contains("no-output,read-only", attach.Result.Arguments);
        Assert.Single(attach.Result.Arguments, argument => argument == "-f");
    }

    [Fact(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    public async Task Refresh_after_external_selection_captures_active_window_and_pane_relations()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        Session session = await TestHierarchy.RequireFirstSessionAsync(server, token);
        string target = session.Id.ToString();

        WindowId firstWindow = session.ActiveWindow.Value.Id;
        PaneId firstPane = session.ActivePane.Value.Id;

        // The change is made behind the library's back, so nothing the handle
        // did could have refreshed it as a side effect.
        await RequireRawSuccessAsync(raw, ["new-window", "-d", "-t", $"{target}:", "-n", "outside"], token);
        await RequireRawSuccessAsync(raw, ["split-window", "-d", "-t", $"{target}:outside"], token);
        await RequireRawSuccessAsync(raw, ["select-window", "-t", $"{target}:outside"], token);
        await RequireRawSuccessAsync(raw, ["select-pane", "-t", $"{target}:outside.1"], token);

        // The original handle is a record of what was read, not a live view.
        Assert.Equal(firstWindow, session.ActiveWindow.Value.Id);
        Assert.Equal(firstPane, session.ActivePane.Value.Id);

        Session refreshed = await session.RefreshAsync(token);

        Assert.Equal(session.Id, refreshed.Id);
        Assert.NotEqual(firstWindow, refreshed.ActiveWindow.Value.Id);
        Assert.NotEqual(firstPane, refreshed.ActivePane.Value.Id);

        // The refreshed relations name the objects tmux actually selected.
        RawTmuxResult active = await RequireRawSuccessAsync(
            raw,
            ["display-message", "-p", "-t", target, "#{window_id} #{pane_id}"],
            token);
        Assert.Equal(
            $"{refreshed.ActiveWindow.Value.Id} {refreshed.ActivePane.Value.Id}",
            active.StandardOutputLines[0]);
    }

    [Fact(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    public async Task KillSessionGroupVersionPolicy()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        RecordingLogger logger = new();
        Server server = await Server.ConnectAsync(
            new ServerConnectionOptions
            {
                TmuxBinaryPath = raw.TmuxBinaryPath,
                SocketPath = raw.SocketPath,
                ConfigurationFile = "/dev/null",
                Logger = logger,
            },
            token);

        // "member" joins "grouped"'s session group; "solo" stands apart, so a
        // group kill and a single kill leave different servers behind.
        await RequireRawSuccessAsync(raw, ["new-session", "-d", "-s", "grouped"], token);
        await RequireRawSuccessAsync(
            raw,
            ["new-session", "-d", "-s", "member", "-t", "grouped"],
            token);
        await RequireRawSuccessAsync(raw, ["new-session", "-d", "-s", "solo"], token);

        TmuxVersion version = Assert.NotNull(server.Version);
        bool supported = TmuxCapabilities.IsSupported(version, "kill_session_group");
        Session grouped = (await server.GetSessionsAsync(token))
            .Single(session => session.Name == "grouped");

        await grouped.KillAsync(group: true, cancellationToken: token);

        HashSet<string> remaining =
        [
            .. (await server.GetSessionsAsync(token)).Select(session => session.Name),
        ];

        // Either way the session that was named is gone, and the session that
        // was never in the group is untouched.
        Assert.DoesNotContain("grouped", remaining);
        Assert.Contains("solo", remaining);
        if (supported)
        {
            // tmux 3.7 carries -g, so one dispatch takes the whole group.
            Assert.DoesNotContain("member", remaining);
            Assert.Empty(logger.Warnings);
        }
        else
        {
            // Older tmux rejects -g and would then kill nothing at all, so the
            // flag is omitted and the named session dies on its own.
            Assert.Contains("member", remaining);
            Assert.Single(logger.Warnings);
        }
    }

    [Fact(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    public async Task Kill_detach_and_window_placement_flags_reach_tmux()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        Session session = await TestHierarchy.RequireFirstSessionAsync(server, token);

        // -E runs a command on the detached clients; it is not a client target,
        // and the session scope has to survive alongside it.
        TmuxCommandException detach = await Assert.ThrowsAsync<TmuxCommandException>(
            () => session.DetachClientAsync("true", token));
        Assert.Equal(
            ["detach-client", "-s", session.Id.ToString(), "-E", "true"],
            detach.Result.Arguments);

        // A window is placed relative to the window it names, not the session's
        // current one, so -a against "first" must land immediately after it.
        await session.CreateWindowAsync(new NewWindowRequest { Name = "first" }, token);
        await session.CreateWindowAsync(new NewWindowRequest { Name = "last" }, token);
        await session.SelectWindowAsync("last", token);
        Window inserted = await session.CreateWindowAsync(
            new NewWindowRequest
            {
                Name = "inserted",
                TargetWindow = "first",
                Direction = WindowDirection.After,
            },
            token);
        string[] order =
        [
            .. (await session.GetWindowsAsync(token))
                .OrderBy(window => int.Parse(
                    window.Snapshot?["window_index"] ?? "0",
                    System.Globalization.CultureInfo.InvariantCulture))
                .Select(window => window.Snapshot?["window_name"] ?? string.Empty),
        ];
        Assert.Equal("inserted", inserted.Snapshot?["window_name"]);
        Assert.Equal(
            Array.IndexOf(order, "first") + 1,
            Array.IndexOf(order, "inserted"));

        // An index and a target window both name a position, so asking for
        // both is rejected rather than silently resolved one way.
        await Assert.ThrowsAsync<ArgumentException>(
            () => session.CreateWindowAsync(
                new NewWindowRequest { Index = "3", TargetWindow = "first" },
                token));

        // -C clears alerts and leaves the session running; -a kills every other
        // session and leaves this one.
        Session spare = await server.CreateSessionAsync(new NewSessionRequest { Name = "spare" }, token);
        await session.KillAsync(clearAlerts: true, cancellationToken: token);
        Assert.True(await server.HasSessionAsync(session.Name, true, token));
        Assert.True(await server.HasSessionAsync("spare", true, token));

        await session.KillAsync(allExcept: true, cancellationToken: token);
        Assert.True(await server.HasSessionAsync(session.Name, true, token));
        Assert.False(await server.HasSessionAsync("spare", true, token));
        Assert.DoesNotContain(await server.GetSessionsAsync(token), other => other.Id == spare.Id);
    }

    private static Task<Server> ConnectAsync(
        RawTmuxTestContext raw,
        CancellationToken token) =>
        Server.ConnectAsync(
            new ServerConnectionOptions
            {
                TmuxBinaryPath = raw.TmuxBinaryPath,
                SocketPath = raw.SocketPath,
                ConfigurationFile = "/dev/null",
            },
            token);

    private static ServerConnectionOptions IsolatedOptions() =>
        new()
        {
            TmuxBinaryPath = RawTmuxTestContext.ConfiguredBinary,
            SocketName = $"ltcs-owned-{Guid.NewGuid():N}",
            ConfigurationFile = "/dev/null",
        };

    private static async Task<RawTmuxResult> RequireRawSuccessAsync(
        RawTmuxTestContext raw,
        IReadOnlyList<string> arguments,
        CancellationToken token)
    {
        RawTmuxResult result = await raw.ExecuteAsync(arguments, token);
        Assert.Equal(0, result.ExitCode);
        return result;
    }

    private sealed class RecordingLogger : ILogger
    {
        private readonly List<string> _warnings = [];

        public IReadOnlyList<string> Warnings => _warnings;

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
            // The dispatcher logs command failures at error level; these tests
            // only care about the warning a dropped flag produces.
            if (logLevel == LogLevel.Warning)
            {
                _warnings.Add(formatter(state, exception));
            }
        }
    }
}
