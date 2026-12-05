using System.Diagnostics;
using System.Runtime.Versioning;
using LibTmux.IntegrationTests.Transport;

namespace LibTmux.IntegrationTests.Connection;

// Creating executable wrappers must not overlap other fixtures' process forks.
[Collection("Process environment")]
[UnsupportedOSPlatform("windows")]
public sealed class LifecycleOwnershipTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    public static bool IsLinux => OperatingSystem.IsLinux();

    [UnixFact]
    public async Task Adopted_resources_retain_ids_after_rename_move_and_client_disposal()
    {
        await using var fixture = await Fixture.StartAsync();
        Server server = fixture.Server;
        Session source = await server.CreateSessionAsync(new() { Name = "source" }, Token);
        Session destination = await server.CreateSessionAsync(new() { Name = "destination" }, Token);
        await using (IControlModeSession client = await server.EnterControlModeAsync(source.Id.ToString(), Token))
        {
            Assert.NotNull(client);
        }
        Assert.NotNull(await server.FindSessionAsync(source.Id, Token));
        Window window = await source.CreateWindowAsync(new() { Name = "owned-window" }, Token);
        OwnedWindowScope windowOwner = await window.AdoptAsync(Token);
        await window.RenameAsync("renamed-window", Token);
        await RunAsync(server, ["move-window", "-s", window.Id.ToString(), "-t", destination.Id + ":"]);
        await RunAsync(server, ["link-window", "-s", window.Id.ToString(), "-t", source.Id + ":"]);
        Pane pane = await (await source.GetWindowsAsync(Token))[0].SplitPaneAsync(cancellationToken: Token);
        OwnedPaneScope paneOwner = await pane.AdoptAsync(Token);
        await RunAsync(server, ["join-pane", "-s", pane.Id.ToString(), "-t", window.Id.ToString()]);
        await paneOwner.DisposeAsync();
        await paneOwner.DisposeAsync();
        Assert.Null(await server.FindPaneAsync(pane.Id, Token));
        await windowOwner.DisposeAsync();
        await windowOwner.DisposeAsync();
        Assert.DoesNotContain(await server.GetWindowsAsync(Token), item => item.Id == window.Id);
        OwnedSessionScope sessionOwner = await source.AdoptAsync(Token);
        await source.RenameAsync("renamed-session", Token);
        await server.CreateSessionAsync(new() { Name = "source" }, Token);
        await sessionOwner.DisposeAsync();
        await sessionOwner.DisposeAsync();
        Assert.Null(await server.FindSessionAsync(source.Id, Token));
        Assert.True(await server.HasSessionAsync("source", cancellationToken: Token));
        OwnedServerScope adopted = await Server.Open(fixture.Options).AdoptAsync(Token);
        await adopted.DisposeAsync();
        await adopted.DisposeAsync();
        Assert.Null(await Server.Open(fixture.Options).InspectAsync(Token));
    }

    [UnixFact]
    public async Task Stale_server_owner_cannot_kill_a_replacement_and_success_does_not_run_twice()
    {
        await using var fixture = await Fixture.StartAsync();
        OwnedServerScope stale = await Server.Open(fixture.Options).AdoptAsync(Token);
        await fixture.Owner.DisposeAsync();
        await using OwnedServerScope replacement = await Server.CreateOwnedAsync(fixture.Options, Token);
        Assert.NotEqual(stale.Value.Generation, replacement.Value.Generation);
        await Assert.ThrowsAsync<StaleServerGenerationException>(() => stale.DisposeAsync().AsTask());
        Assert.Equal(replacement.Value.Generation, (await Server.Open(fixture.Options).InspectAsync(Token))!.Generation);
        await fixture.Owner.DisposeAsync();
        Assert.NotNull(await replacement.Value.InspectAsync(Token));
    }

    [Theory(Skip = "Requires the Linux Python wrapper used to force equal numeric identities.", SkipUnless = nameof(IsLinux))]
    [InlineData("server")]
    [InlineData("session")]
    [InlineData("window")]
    [InlineData("pane")]
    public async Task Equal_numeric_generation_with_a_different_token_rejects_every_owner(string kind)
    {
        await using var fixture = await Fixture.StartAsync();
        Session originalSession = await fixture.Server.CreateSessionAsync(new() { Name = "accepted" }, Token);
        Window originalWindow = await originalSession.CreateWindowAsync(new() { Name = "accepted-window" }, Token);
        Pane originalPane = await originalWindow.SplitPaneAsync(cancellationToken: Token);
        string forced = Path.Combine(fixture.Root, "forced-generation");
        string wrapper = Path.Combine(fixture.Root, "tmux-wrapper");
        string executable = System.Text.Json.JsonSerializer.Serialize(fixture.Options.TmuxBinaryPath);
        await File.WriteAllTextAsync(wrapper,
            "#!/usr/bin/python3\nimport os, pathlib, sys\n"
            + "forced = pathlib.Path(" + System.Text.Json.JsonSerializer.Serialize(forced) + ")\n"
            + "args = [a.replace('#{pid}:#{start_time}', forced.read_text()) for a in sys.argv[1:]] if forced.exists() else sys.argv[1:]\n"
            + "os.execv(" + executable + ", [" + executable + ", *args])\n", Token);
        File.SetUnixFileMode(wrapper, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Server accepted = await Server.ConnectAsync(fixture.Options with { TmuxBinaryPath = wrapper }, Token);
        IAsyncDisposable owner = kind switch
        {
            "server" => await accepted.AdoptAsync(Token),
            "session" => await (await accepted.GetSessionAsync(originalSession.Id, Token)).AdoptAsync(Token),
            "window" => await (await accepted.GetWindowAsync(originalWindow.Id, Token)).AdoptAsync(Token),
            _ => await (await accepted.GetPaneAsync(originalPane.Id, Token)).AdoptAsync(Token),
        };
        ServerGeneration numeric = accepted.Generation!.Value;
        await fixture.Owner.DisposeAsync();
        await using OwnedServerScope replacement = await Server.CreateOwnedAsync(fixture.Options, Token);
        Session replacementSession = await replacement.Value.CreateSessionAsync(new() { Name = "replacement" }, Token);
        Window replacementWindow = await replacementSession.CreateWindowAsync(new() { Name = "replacement-window" }, Token);
        Pane replacementPane = await replacementWindow.SplitPaneAsync(cancellationToken: Token);
        Assert.NotEqual(numeric, replacement.Value.Generation);
        Assert.Equal(originalSession.Id, replacementSession.Id);
        Assert.Equal(originalWindow.Id, replacementWindow.Id);
        Assert.Equal(originalPane.Id, replacementPane.Id);
        // The real replacement keeps its own token; only the numeric format is forced to collide.
        await File.WriteAllTextAsync(forced, FormattableString.Invariant($"{numeric.ProcessId}:{numeric.StartTime}"), Token);
        StaleServerGenerationException failure = await Assert.ThrowsAsync<StaleServerGenerationException>(() => owner.DisposeAsync().AsTask());
        Assert.Equal(failure.Expected, failure.Actual);
        Assert.NotNull(await replacement.Value.GetPaneAsync(replacementPane.Id, Token));
    }

    [UnixFact]
    public async Task Adoption_of_an_absent_daemon_does_not_start_one()
    {
        await using var fixture = new Fixture();
        await Assert.ThrowsAsync<TmuxObjectNotFoundException>(() => Server.Open(fixture.Options).AdoptAsync(Token));
        Assert.Null(await Server.Open(fixture.Options).InspectAsync(Token));
    }

    [Theory(Skip = "Requires a Unix process environment.", SkipType = typeof(UnixTestEnvironment), SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData("server")]
    [InlineData("session")]
    [InlineData("window")]
    [InlineData("pane")]
    public async Task Missing_socket_with_live_daemon_is_unknown_and_cleanup_can_retry(string kind)
    {
        await using var fixture = await Fixture.StartAsync();
        Session session = await fixture.Server.CreateSessionAsync(new() { Name = "accepted" }, Token);
        Window window = Assert.Single(await session.GetWindowsAsync(Token));
        Pane pane = await window.SplitPaneAsync(cancellationToken: Token);
        IAsyncDisposable owner = kind switch
        {
            "server" => await fixture.Server.AdoptAsync(Token),
            "session" => await session.AdoptAsync(Token),
            "window" => await window.AdoptAsync(Token),
            _ => await pane.AdoptAsync(Token),
        };
        string socket = fixture.Options.SocketPath!;
        using Process daemon = Process.GetProcessById(fixture.Server.Generation!.Value.ProcessId);
        File.Delete(socket);
        try
        {
            TmuxTransportException failure = await Assert.ThrowsAsync<TmuxTransportException>(() => owner.DisposeAsync().AsTask());
            Assert.Equal(TmuxDispatchState.Unknown, failure.Dispatch);
            Assert.False(daemon.HasExited);
        }
        finally
        {
            // SIGUSR1 restores this fixture's socket; the library never repairs an endpoint implicitly.
            using Process restore = Process.Start(new ProcessStartInfo("/bin/kill")
            {
                UseShellExecute = false,
                ArgumentList = { "-USR1", daemon.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) },
            })!;
            await restore.WaitForExitAsync(CancellationToken.None);
            Assert.Equal(0, restore.ExitCode);
            Server? restored = null;
            for (int attempt = 0; attempt < 200; attempt++)
            {
                restored = await Server.Open(fixture.Options).InspectAsync(CancellationToken.None);
                if (restored?.Generation == fixture.Server.Generation)
                {
                    break;
                }
                await Task.Delay(10, CancellationToken.None);
            }
            Assert.Equal(fixture.Server.Generation, restored?.Generation);
        }
        await owner.DisposeAsync();
        await owner.DisposeAsync();
        if (kind == "server")
        {
            Assert.Null(await Server.Open(fixture.Options).InspectAsync(Token));
        }
        else
        {
            Assert.Null(await fixture.Server.FindPaneAsync(pane.Id, Token));
        }
    }

    [Theory(Skip = "Requires a Unix process environment.", SkipType = typeof(UnixTestEnvironment), SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData("")]
    [InlineData("malformed")]
    public async Task Reserved_token_reuses_valid_metadata_and_rejects_malformed_metadata_before_creation(string invalid)
    {
        await using var fixture = await Fixture.StartAsync();
        Server server = fixture.Server;
        string original = Assert.Single((await server.ExecuteCommandAsync(["show-options", "-sv", "@libtmux_owner_generation"], Token)).StandardOutputLines);
        const string valid = "ABCDEF0123456789ABCDEF0123456789";
        try
        {
            await RunAsync(server, ["set-option", "-s", "@libtmux_owner_generation", valid]);
            _ = await Server.Open(fixture.Options).AdoptAsync(Token);
            Assert.Equal(valid, Assert.Single((await server.ExecuteCommandAsync(["show-options", "-sv", "@libtmux_owner_generation"], Token)).StandardOutputLines));
            await RunAsync(server, ["set-option", "-s", "@libtmux_owner_generation", invalid]);
            await Assert.ThrowsAsync<TmuxCommandException>(() => Server.Open(fixture.Options).AdoptAsync(Token));
            await Assert.ThrowsAsync<TmuxCommandException>(() => Server.Open(fixture.Options).CreateSessionAsync(new() { Name = "never-created" }, Token));
            TmuxCommandResult retained = await server.ExecuteCommandAsync(["show-options", "-sv", "@libtmux_owner_generation"], Token);
            Assert.Equal(0, retained.ExitCode);
            Assert.Equal(invalid, System.Text.Encoding.UTF8.GetString(retained.StandardOutput.Span).TrimEnd('\r', '\n'));
            Assert.False(await server.HasSessionAsync("never-created", cancellationToken: Token));
        }
        finally
        {
            await RunAsync(server, ["set-option", "-s", "@libtmux_owner_generation", original]);
        }
    }

    [UnixFact]
    public async Task Creation_receipt_token_is_not_replaced_by_later_readback_metadata()
    {
        bool armed = false;
        Fixture? current = null;
        await using var fixture = await Fixture.StartAsync(async (invocation, next, token) =>
        {
            TmuxCommandResult result = await next(token);
            if (armed && invocation.Arguments.Contains("new-session", StringComparer.Ordinal))
            {
                armed = false;
                await RunAsync(Server.Open(current!.Options with { Interceptor = null }), ["set-option", "-s", "@libtmux_owner_generation", Guid.NewGuid().ToString("N")]);
            }
            return result;
        });
        current = fixture;
        string original = Assert.Single((await fixture.Server.ExecuteCommandAsync(["show-options", "-sv", "@libtmux_owner_generation"], Token)).StandardOutputLines);
        IAsyncDisposable? recovery = null;
        try
        {
            armed = true;
            LibTmuxException failure = await Assert.ThrowsAsync<LibTmuxException>(() => fixture.Server.CreateOwnedSessionAsync(new() { Name = "created-before-change" }, Token));
            StaleServerGenerationException stale = Assert.IsType<StaleServerGenerationException>(failure.InnerException);
            Assert.Equal(stale.Expected, stale.Actual);
            Assert.IsType<StaleServerGenerationException>(OwnedScope.CleanupFailure(failure));
            recovery = Assert.Single(OwnedScope.CleanupOwners(failure));
            await Assert.ThrowsAsync<StaleServerGenerationException>(() => recovery.DisposeAsync().AsTask());
            Assert.True(await Server.Open(fixture.Options).HasSessionAsync("created-before-change", cancellationToken: Token));
        }
        finally
        {
            await RunAsync(Server.Open(fixture.Options), ["set-option", "-s", "@libtmux_owner_generation", original]);
        }
        await recovery!.DisposeAsync();
        Assert.False(await fixture.Server.HasSessionAsync("created-before-change", cancellationToken: Token));
    }

    [UnixFact]
    public async Task Startup_race_returns_the_unrelated_daemon_borrowed_without_changing_exit_empty()
    {
        await using var fixture = new Fixture();
        bool startCompetitor = true;
        OwnedServerScope? competitorOwner = null;
        try
        {
            Server endpoint = Server.Open(fixture.Options with
            {
                Interceptor = async (invocation, next, token) =>
                {
                    if (startCompetitor && invocation.Arguments.Contains("new-session", StringComparer.Ordinal))
                    {
                        startCompetitor = false;
                        Session session = await Server.Open(fixture.Options).CreateSessionAsync(new() { Name = "competitor" }, token);
                        competitorOwner = await session.Server.AdoptAsync(token);
                    }
                    return await next(token);
                },
            });
            await using FoundOrCreated<Server> found = await endpoint.FindOrCreateAsync(Token);
            Assert.False(found.Created);
            Assert.Null(found.Owner);
            Assert.Equal("competitor", Assert.Single(await found.Value.GetSessionsAsync(Token)).Name);
            TmuxCommandResult value = await found.Value.ExecuteCommandAsync(["show-options", "-sv", "exit-empty"], Token);
            Assert.Equal("on", Assert.Single(value.StandardOutputLines));
            await found.DisposeAsync();
            Assert.NotNull(await endpoint.InspectAsync(Token));
            await Assert.ThrowsAsync<InvalidOperationException>(() => Server.CreateOwnedAsync(fixture.Options, Token));
        }
        finally
        {
            if (competitorOwner is not null)
            {
                await competitorOwner.DisposeAsync();
            }
        }
    }

    [Theory(Skip = "Requires a Unix process environment.", SkipType = typeof(UnixTestEnvironment), SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData("normal")]
    [InlineData("body")]
    [InlineData("cancel")]
    [InlineData("cleanup")]
    [InlineData("both")]
    [InlineData("cancel-cleanup")]
    public async Task Callback_scope_preserves_failure_identity_and_cleanup_retries(string scenario)
    {
        bool failCleanup = false;
        await using var fixture = await Fixture.StartAsync(async (invocation, next, token) =>
        {
            if (failCleanup && invocation.Arguments.Contains("kill-session", StringComparer.Ordinal))
            {
                throw new IOException("Injected cleanup failure.");
            }
            return await next(token);
        });
        OwnedSessionScope owned = await fixture.Server.CreateOwnedSessionAsync(new() { Name = "scoped" }, Token);
        failCleanup = scenario.Contains("cleanup", StringComparison.Ordinal) || scenario == "both";
        var bodyFailure = new InvalidOperationException("Body failed.");
        using CancellationTokenSource canceled = new();
        canceled.Cancel();
        Task body = owned.UseAsync((_, _) => scenario switch
        {
            "body" or "both" => Task.FromException(bodyFailure),
            "cancel" or "cancel-cleanup" => Task.FromCanceled(canceled.Token),
            _ => Task.CompletedTask,
        }, Token);
        Exception? failure = await Record.ExceptionAsync(() => body);
        if (scenario is "body" or "both")
        {
            Assert.Same(bodyFailure, failure);
        }
        else if (scenario.StartsWith("cancel", StringComparison.Ordinal))
        {
            Assert.IsAssignableFrom<OperationCanceledException>(failure);
            Assert.Equal(canceled.Token, ((OperationCanceledException)failure!).CancellationToken);
            Assert.True(body.IsCanceled);
        }
        else if (scenario == "cleanup")
        {
            Assert.IsType<IOException>(failure);
            Assert.Same(owned, Assert.Single(OwnedScope.CleanupOwners(failure)));
        }
        else
        {
            Assert.Null(failure);
        }
        if (scenario is "both" or "cancel-cleanup")
        {
            Assert.IsType<IOException>(OwnedScope.CleanupFailure(failure!));
            Assert.Same(owned, Assert.Single(OwnedScope.CleanupOwners(failure!)));
        }
        Assert.Equal(failCleanup, await fixture.Server.HasSessionAsync("scoped", cancellationToken: Token));
        failCleanup = false;
        await owned.DisposeAsync();
        await owned.DisposeAsync();
        Assert.False(await fixture.Server.HasSessionAsync("scoped", cancellationToken: Token));
    }

    [UnixFact]
    public async Task Canceling_window_creation_reaps_before_a_receipt()
    {
        await using var fixture = await Fixture.StartAsync();
        Session keeper = await fixture.Server.CreateSessionAsync(new() { Name = "keeper" }, Token);
        WindowId existingWindow = Assert.Single(await keeper.GetWindowsAsync(Token)).Id;
        string wrapper = Path.Combine(fixture.Root, "hold-window");
        string clientPath = Path.Combine(fixture.Root, "client-pid");
        await File.WriteAllTextAsync(wrapper, """
            #!/bin/sh
            for argument do
                if [ "$argument" = new-window ]; then
                    printf '%s\n' "$$" > "$LIBTMUX_WINDOW_TEST_PID"
                    exec "$LIBTMUX_WINDOW_TEST_TMUX" -S "$LIBTMUX_WINDOW_TEST_SOCKET" \
                        wait-for -S window-create-ready ';' wait-for window-create-blocked
                fi
            done
            exec "$LIBTMUX_WINDOW_TEST_TMUX" "$@"
            """, Token);
        File.SetUnixFileMode(wrapper, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Server wrapped = Server.Open(fixture.Options with
        {
            TmuxBinaryPath = wrapper,
            ChildEnvironment = new Dictionary<string, string?>
            {
                ["LIBTMUX_WINDOW_TEST_PID"] = clientPath,
                ["LIBTMUX_WINDOW_TEST_SOCKET"] = fixture.Options.SocketPath,
                ["LIBTMUX_WINDOW_TEST_TMUX"] = fixture.Options.TmuxBinaryPath,
            },
        });
        Session session = await wrapped.GetSessionAsync(keeper.Id, Token);
        using var cancellation = new CancellationTokenSource();
        Task<WindowCreationResult> creation = session.CreateWindowWithReceiptAsync(
            new() { Name = "blocked" }, cancellation.Token);
        try
        {
            await RunAsync(fixture.Server, ["wait-for", "window-create-ready"]);
            using Process client = Process.GetProcessById(
                int.Parse(await File.ReadAllTextAsync(clientPath, Token), System.Globalization.CultureInfo.InvariantCulture));
            Assert.False(client.HasExited);

            await cancellation.CancelAsync();
            TmuxOperationCanceledException error = await Assert.ThrowsAsync<TmuxOperationCanceledException>(
                () => creation.WaitAsync(TimeSpan.FromSeconds(1), Token));
            Assert.True(creation.IsCanceled);
            Assert.Equal(cancellation.Token, error.CancellationToken);
            Assert.Equal(client.Id, error.ClientProcessId);
            Assert.True(error.CommandMayHaveExecuted);
            Assert.True(client.HasExited);
            Assert.Empty(OwnedScope.CleanupOwners(error));
            Assert.Equal(existingWindow, Assert.Single(await keeper.GetWindowsAsync(Token)).Id);
        }
        finally
        {
            await RunAsync(fixture.Server, ["wait-for", "-S", "window-create-blocked"]);
            await Record.ExceptionAsync(() => creation.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None));
        }
    }

    [Theory(Skip = "Requires a Unix process environment.", SkipType = typeof(UnixTestEnvironment), SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData("session", false, false)]
    [InlineData("window", false, false)]
    [InlineData("pane", false, false)]
    [InlineData("session", true, false)]
    [InlineData("window", true, false)]
    [InlineData("window-receipt", true, false)]
    [InlineData("pane", true, false)]
    [InlineData("session", false, true)]
    [InlineData("window", false, true)]
    [InlineData("pane", false, true)]
    [InlineData("session", true, true)]
    [InlineData("window", true, true)]
    [InlineData("window-receipt", true, true)]
    [InlineData("pane", true, true)]
    public async Task Known_creation_rolls_back_readback_failure_and_cancellation(string kind, bool cancel, bool cleanupFails)
    {
        bool armed = false;
        bool created = false;
        var readbackFailure = new IOException("Injected readback failure.");
        using CancellationTokenSource cancellation = new();
        string resource = kind == "window-receipt" ? "window" : kind;
        string create = resource switch { "session" => "new-session", "window" => "new-window", _ => "split-window" };
        await using var fixture = await Fixture.StartAsync(async (invocation, next, token) =>
        {
            if (armed && created && invocation.Arguments.Contains("kill-" + resource, StringComparer.Ordinal) && cleanupFails)
            {
                throw new IOException("Injected rollback failure.");
            }
            if (armed && created && (invocation.Arguments.Contains("list-" + resource + "s", StringComparer.Ordinal)
                || invocation.Arguments.Any(argument => argument.Contains("#{" + resource + "_id}", StringComparison.Ordinal))))
            {
                throw readbackFailure;
            }
            TmuxCommandResult result = await next(token);
            if (armed && invocation.Arguments.Contains(create, StringComparer.Ordinal))
            {
                created = true;
                if (cancel)
                {
                    cancellation.Cancel();
                }
            }
            return result;
        });
        Session session = await fixture.Server.CreateSessionAsync(new() { Name = "keeper" }, Token);
        Window window = Assert.Single(await session.GetWindowsAsync(Token));
        Pane pane = Assert.Single(await window.GetPanesAsync(Token));
        armed = true;
        Task acquisition = kind switch
        {
            "session" => fixture.Server.CreateOwnedSessionAsync(new() { Name = "rollback" }, cancellation.Token),
            "window" => session.CreateOwnedWindowAsync(new() { Name = "rollback" }, cancellation.Token),
            "window-receipt" => session.CreateWindowWithReceiptAsync(new() { Name = "rollback" }, cancellation.Token),
            _ => pane.SplitOwnedAsync(cancellationToken: cancellation.Token),
        };
        Exception? failure = await Record.ExceptionAsync(() => acquisition);
        Assert.NotNull(failure);
        Assert.True(created);
        if (cancel)
        {
            Assert.IsAssignableFrom<OperationCanceledException>(failure);
            Assert.Equal(cancellation.Token, ((OperationCanceledException)failure).CancellationToken);
            Assert.True(acquisition.IsCanceled);
        }
        else
        {
            Assert.Equal(TmuxDispatchState.Unknown, Assert.IsType<LibTmuxException>(failure).Dispatch);
            Assert.Same(readbackFailure, failure.InnerException);
        }
        if (cleanupFails)
        {
            Assert.IsType<IOException>(OwnedScope.CleanupFailure(failure));
        }
        armed = false;
        int count = resource switch
        {
            "session" => (await fixture.Server.GetSessionsAsync(Token)).Count,
            "window" => (await session.GetWindowsAsync(Token)).Count,
            _ => (await window.GetPanesAsync(Token)).Count,
        };
        Assert.Equal(cleanupFails ? 2 : 1, count);
        if (cleanupFails)
        {
            IAsyncDisposable recovery = Assert.Single(OwnedScope.CleanupOwners(failure));
            await recovery.DisposeAsync();
            await recovery.DisposeAsync();
            Assert.Single(await fixture.Server.GetSessionsAsync(Token));
            Assert.Single(await session.GetWindowsAsync(Token));
            Assert.Single(await window.GetPanesAsync(Token));
        }
        else
        {
            Assert.Empty(OwnedScope.CleanupOwners(failure));
        }
    }

    [UnixFact]
    public async Task An_unknown_initial_creation_result_is_exposed_without_guessing_ownership()
    {
        bool armed = false;
        await using var fixture = await Fixture.StartAsync(async (invocation, next, token) =>
        {
            TmuxCommandResult result = await next(token);
            if (armed && invocation.Arguments.Contains("new-session", StringComparer.Ordinal))
            {
                throw new TmuxTransportException("Creation reply was lost.", invocation.Arguments, TmuxDispatchState.Unknown);
            }
            return result;
        });
        armed = true;
        TmuxTransportException failure = await Assert.ThrowsAsync<TmuxTransportException>(() =>
            fixture.Server.CreateOwnedSessionAsync(new() { Name = "uncertain" }, Token));
        Assert.Equal(TmuxDispatchState.Unknown, failure.Dispatch);
        Assert.Null(OwnedScope.CleanupFailure(failure));
        Assert.Empty(OwnedScope.CleanupOwners(failure));
        Assert.True(await fixture.Server.HasSessionAsync("uncertain", cancellationToken: Token));
    }

    [Theory(Skip = "Requires a Unix process environment.", SkipType = typeof(UnixTestEnvironment), SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData("server", false, false)]
    [InlineData("session", false, false)]
    [InlineData("window", false, false)]
    [InlineData("pane", false, false)]
    [InlineData("server", true, false)]
    [InlineData("session", true, false)]
    [InlineData("window", true, false)]
    [InlineData("pane", true, false)]
    [InlineData("server", false, true)]
    [InlineData("session", false, true)]
    [InlineData("window", false, true)]
    [InlineData("pane", false, true)]
    [InlineData("receipt-window", false, false)]
    [InlineData("relative-window", false, false)]
    [InlineData("window-pane", false, false)]
    [InlineData("guarded-pane", false, false)]
    public async Task A_failed_completed_creation_retains_its_identity_before_rejecting_the_result(
        string operation, bool cleanupFails, bool unusable)
    {
        await using var fixture = new Fixture();
        string kind = operation.Contains("window", StringComparison.Ordinal) && !operation.EndsWith("pane", StringComparison.Ordinal)
            ? "window" : operation.EndsWith("pane", StringComparison.Ordinal) ? "pane" : operation;
        OwnedServerScope? parentOwner = kind == "server" ? null : await Server.CreateOwnedAsync(fixture.Options, Token);
        Process? daemon = null;
        bool armed = false;
        bool created = false;
        var rollbackFailure = new IOException("Injected rollback failure after a completed creation.");
        string command = kind switch { "window" => "new-window", "pane" => "split-window", _ => "new-session" };
        Server selected = Server.Open(fixture.Options with
        {
            Interceptor = async (invocation, next, token) =>
            {
                if (armed && created && cleanupFails && invocation.Arguments.Contains("kill-" + kind, StringComparer.Ordinal))
                {
                    throw rollbackFailure;
                }
                TmuxCommandResult result = await next(token);
                if (armed && !created && invocation.Arguments.Contains(command, StringComparer.Ordinal) && result.ExitCode == 0)
                {
                    created = true;
                    ServerGeneration generation = ServerGeneration.Parse(result.StandardOutputLines[0].Split('\t')[0]);
                    daemon = Process.GetProcessById(generation.ProcessId);
                    return FailedReceipt(result, unusable);
                }
                return result;
            },
        });
        try
        {
            Session? parent = kind == "server" ? null : await selected.CreateSessionAsync(new() { Name = "keeper" }, Token);
            Window? window = parent is null ? null : Assert.Single(await parent.GetWindowsAsync(Token));
            Pane? pane = window is null ? null : Assert.Single(await window.GetPanesAsync(Token));
            armed = true;
            Task acquisition = operation switch
            {
                "server" => selected.FindOrCreateAsync(Token),
                "session" => selected.CreateOwnedSessionAsync(new() { Name = "created" }, Token),
                "window" => parent!.CreateOwnedWindowAsync(new() { Name = "created" }, Token),
                "receipt-window" => parent!.CreateWindowWithReceiptAsync(new() { Name = "created" }, Token),
                "relative-window" => window!.CreateWindowAsync(new() { Name = "created", Direction = WindowDirection.After }, Token),
                "window-pane" => window!.SplitPaneAsync(cancellationToken: Token),
                "guarded-pane" => pane!.SplitOwnedAsync(new() { ExpectedWindowId = window!.Id }, Token),
                _ => pane!.SplitOwnedAsync(cancellationToken: Token),
            };
            Exception? error = await Record.ExceptionAsync(() => acquisition);
            Assert.NotNull(error);
            Assert.True(created);
            TmuxCommandException commandFailure;
            if (unusable)
            {
                commandFailure = Assert.IsType<TmuxCommandException>(error);
                Assert.NotEqual(TmuxDispatchState.NotDispatched, commandFailure.Dispatch);
            }
            else
            {
                Assert.Equal(TmuxDispatchState.Unknown, Assert.IsType<LibTmuxException>(error).Dispatch);
                commandFailure = Assert.IsType<TmuxCommandException>(error.InnerException);
            }
            Assert.Equal(77, commandFailure.Result.ExitCode);
            Assert.Contains("failure after creation receipt", commandFailure.Result.StandardErrorLines);
            Assert.Same(cleanupFails ? rollbackFailure : null, OwnedScope.CleanupFailure(error));
            armed = false;
            Server? current = await Server.Open(fixture.Options).InspectAsync(Token);
            if (kind == "server")
            {
                Assert.Equal(cleanupFails || unusable, current is not null);
                if (!cleanupFails && !unusable)
                {
                    Assert.True(daemon!.HasExited);
                }
            }
            else
            {
                int remaining = kind switch
                {
                    "session" => (await current!.GetSessionsAsync(Token)).Count,
                    "window" => (await current!.GetWindowsAsync(Token)).Count,
                    _ => (await current!.GetPanesAsync(Token)).Count,
                };
                Assert.Equal(cleanupFails || unusable ? 2 : 1, remaining);
            }
            if (cleanupFails)
            {
                IAsyncDisposable recovery = Assert.Single(OwnedScope.CleanupOwners(error));
                await recovery.DisposeAsync();
                await recovery.DisposeAsync();
                if (kind == "server")
                {
                    Assert.Null(await Server.Open(fixture.Options).InspectAsync(Token));
                }
                else
                {
                    Assert.Single(await current!.GetSessionsAsync(Token));
                    Assert.Single(await current.GetWindowsAsync(Token));
                    Assert.Single(await current.GetPanesAsync(Token));
                }
            }
            else
            {
                Assert.Empty(OwnedScope.CleanupOwners(error));
            }
        }
        finally
        {
            armed = false;
            if (parentOwner is not null)
            {
                await parentOwner.DisposeAsync();
            }
            else if (await Server.Open(fixture.Options).InspectAsync(Token) is { } remaining)
            {
                await (await remaining.AdoptAsync(Token)).DisposeAsync();
            }
            if (daemon is not null)
            {
                await daemon.WaitForExitAsync(Token).WaitAsync(TimeSpan.FromSeconds(5), Token);
                daemon.Dispose();
            }
        }
    }

    [Theory(Skip = "Requires a Unix process environment.", SkipType = typeof(UnixTestEnvironment), SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_failed_server_receipt_does_not_adopt_an_unrelated_starter(bool cleanupFails)
    {
        await using var fixture = new Fixture();
        OwnedServerScope? competitor = null;
        bool armed = true;
        bool rejectCleanup = cleanupFails;
        var rollback = new IOException("Injected rollback failure for the bootstrap session.");
        try
        {
            Server endpoint = Server.Open(fixture.Options with
            {
                Interceptor = async (invocation, next, token) =>
                {
                    if (rejectCleanup && invocation.Arguments.Contains("kill-session", StringComparer.Ordinal))
                    {
                        throw rollback;
                    }
                    if (armed && invocation.Arguments.Contains("new-session", StringComparer.Ordinal))
                    {
                        armed = false;
                        Session session = await Server.Open(fixture.Options).CreateSessionAsync(new() { Name = "competitor" }, token);
                        competitor = await session.Server.AdoptAsync(token);
                        return FailedReceipt(await next(token));
                    }
                    return await next(token);
                },
            });
            LibTmuxException error = await Assert.ThrowsAsync<LibTmuxException>(() => endpoint.FindOrCreateAsync(Token));
            Assert.Equal(77, Assert.IsType<TmuxCommandException>(error.InnerException).Result.ExitCode);
            Assert.Same(cleanupFails ? rollback : null, OwnedScope.CleanupFailure(error));
            if (cleanupFails)
            {
                IAsyncDisposable recovery = Assert.Single(OwnedScope.CleanupOwners(error));
                Assert.IsNotType<OwnedServerScope>(recovery);
                rejectCleanup = false;
                await recovery.DisposeAsync();
                await recovery.DisposeAsync();
            }
            else
            {
                Assert.Empty(OwnedScope.CleanupOwners(error));
            }
            Server? borrowed = await endpoint.InspectAsync(Token);
            Assert.NotNull(borrowed);
            Assert.Equal("competitor", Assert.Single(await borrowed.GetSessionsAsync(Token)).Name);
            Assert.Equal("on", Assert.Single((await borrowed.ExecuteCommandAsync(["show-options", "-sv", "exit-empty"], Token)).StandardOutputLines));
        }
        finally
        {
            if (competitor is not null)
            {
                await competitor.DisposeAsync();
            }
        }
    }

    [UnixFact]
    public async Task A_failed_server_receipt_retains_startup_verification_and_bootstrap_rollback_failures()
    {
        await using var fixture = new Fixture();
        bool created = false;
        bool rejectCleanup = true;
        int serverKills = 0;
        var verificationFailure = new IOException("Startup verification failed.");
        var rollbackFailure = new IOException("Bootstrap rollback failed.");
        Server endpoint = Server.Open(fixture.Options with
        {
            Interceptor = async (invocation, next, token) =>
            {
                if (created && invocation.Arguments.Contains("show-environment", StringComparer.Ordinal))
                {
                    throw verificationFailure;
                }
                if (created && rejectCleanup && invocation.Arguments.Contains("kill-session", StringComparer.Ordinal))
                {
                    throw rollbackFailure;
                }
                if (invocation.Arguments.Contains("kill-server", StringComparer.Ordinal))
                {
                    serverKills++;
                }
                TmuxCommandResult result = await next(token);
                if (invocation.Arguments.Contains("new-session", StringComparer.Ordinal))
                {
                    created = true;
                    return FailedReceipt(result);
                }
                return result;
            },
        });
        try
        {
            LibTmuxException error = await Assert.ThrowsAsync<LibTmuxException>(() => endpoint.FindOrCreateAsync(Token));
            Assert.Equal(77, Assert.IsType<TmuxCommandException>(error.InnerException).Result.ExitCode);
            AggregateException cleanup = Assert.IsType<AggregateException>(OwnedScope.CleanupFailure(error));
            Assert.Contains(verificationFailure, cleanup.InnerExceptions);
            Assert.Contains(rollbackFailure, cleanup.InnerExceptions);
            Assert.Equal(0, serverKills);
            IAsyncDisposable recovery = Assert.Single(OwnedScope.CleanupOwners(error));
            rejectCleanup = false;
            await recovery.DisposeAsync();
            await recovery.DisposeAsync();
            Assert.Equal(0, serverKills);
            Assert.Null(await Server.Open(fixture.Options).InspectAsync(Token));
        }
        finally
        {
            if (await Server.Open(fixture.Options).InspectAsync(Token) is { } remaining)
            {
                await (await remaining.AdoptAsync(Token)).DisposeAsync();
            }
        }
    }

    private static TmuxCommandResult FailedReceipt(TmuxCommandResult result, bool unusable = false) => new(
        result.Arguments, 77,
        unusable ? System.Text.Encoding.UTF8.GetBytes("unusable reply\n") : result.StandardOutput,
        System.Text.Encoding.UTF8.GetBytes("failure after creation receipt\n"),
        unusable ? ["unusable reply"] : result.StandardOutputLines, ["failure after creation receipt"]);

    [Theory(Skip = "Requires a Unix process environment.", SkipType = typeof(UnixTestEnvironment), SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData("server")]
    [InlineData("session")]
    [InlineData("window")]
    [InlineData("pane")]
    public async Task All_owners_share_concurrent_failure_and_allow_retry(string kind)
    {
        bool fail = false;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cleanupFailure = new IOException("Injected destroy failure.");
        await using var fixture = await Fixture.StartAsync(async (invocation, next, token) =>
        {
            if (fail && invocation.Arguments.Contains("kill-" + kind, StringComparer.Ordinal))
            {
                entered.TrySetResult();
                await release.Task.WaitAsync(token);
                throw cleanupFailure;
            }
            return await next(token);
        });
        Session session = await fixture.Server.CreateSessionAsync(new() { Name = "owned" }, Token);
        Window window = await session.CreateWindowAsync(cancellationToken: Token);
        Pane pane = await (await window.GetPanesAsync(Token))[0].SplitAsync(cancellationToken: Token);
        IAsyncDisposable owner = kind switch
        {
            "server" => await fixture.Server.AdoptAsync(Token),
            "session" => await session.AdoptAsync(Token),
            "window" => await window.AdoptAsync(Token),
            _ => await pane.AdoptAsync(Token),
        };
        fail = true;
        Task first = owner.DisposeAsync().AsTask();
        await entered.Task.WaitAsync(Token);
        Task second = owner.DisposeAsync().AsTask();
        Assert.Same(first, second);
        release.SetResult();
        Assert.Same(cleanupFailure, await Record.ExceptionAsync(() => first));
        Assert.Same(cleanupFailure, await Record.ExceptionAsync(() => second));
        Assert.NotNull(await fixture.Server.InspectAsync(Token));
        fail = false;
        await owner.DisposeAsync();
        await owner.DisposeAsync();
        if (kind == "server")
        {
            Assert.Null(await Server.Open(fixture.Options).InspectAsync(Token));
        }
        else
        {
            TmuxCommandResult remaining = await fixture.Server.ExecuteCommandAsync(
                ["list-" + kind + "s", "-F", "#{" + kind + "_id}"], Token);
            Assert.DoesNotContain(kind switch { "session" => session.Id.ToString(), "window" => window.Id.ToString(), _ => pane.Id.ToString() }, remaining.StandardOutputLines);
        }
    }

    [UnixFact]
    public async Task Server_acquisition_cancellation_after_creation_still_destroys_the_proven_daemon()
    {
        await using var fixture = new Fixture();
        using CancellationTokenSource cancellation = new();
        bool created = false;
        Server endpoint = Server.Open(fixture.Options with
        {
            Interceptor = async (invocation, next, token) =>
            {
                TmuxCommandResult result = await next(token);
                if (invocation.Arguments.Contains("new-session", StringComparer.Ordinal))
                {
                    created = true;
                    cancellation.Cancel();
                }
                return result;
            },
        });
        Task acquisition = endpoint.FindOrCreateAsync(cancellation.Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => acquisition);
        Assert.True(created);
        Assert.True(acquisition.IsCanceled);
        Assert.Null(await Server.Open(fixture.Options).InspectAsync(Token));
    }

    [Theory(Skip = "Requires a Unix process environment.", SkipType = typeof(UnixTestEnvironment), SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData("configure", false)]
    [InlineData("initialize", false)]
    [InlineData("cancel", false)]
    [InlineData("initialize", true)]
    public async Task Failed_server_acquisition_exposes_only_its_accepted_retry_owner(string stage, bool replace)
    {
        await using var fixture = new Fixture();
        using CancellationTokenSource cancellation = new();
        var original = new IOException("Injected acquisition failure.");
        var rollback = new IOException("Injected rollback failure.");
        bool rejectCleanup = true;
        Server endpoint = Server.Open(fixture.Options with
        {
            InitializeAsync = (_, _) =>
            {
                if (stage == "cancel")
                {
                    cancellation.Cancel();
                    return ValueTask.CompletedTask;
                }
                return ValueTask.FromException(original);
            },
            Interceptor = (invocation, next, token) =>
            {
                if (rejectCleanup && invocation.Arguments.Contains("kill-server", StringComparer.Ordinal))
                {
                    return Task.FromException<TmuxCommandResult>(rollback);
                }
                if (stage == "configure" && invocation.Arguments.Contains("exit-empty", StringComparer.Ordinal))
                {
                    return Task.FromException<TmuxCommandResult>(original);
                }
                return next(token);
            },
        });
        Task acquisition = endpoint.FindOrCreateAsync(cancellation.Token);
        Exception? error = await Record.ExceptionAsync(() => acquisition);
        Assert.NotNull(error);
        if (stage == "cancel")
        {
            Assert.Equal(cancellation.Token, Assert.IsAssignableFrom<OperationCanceledException>(error).CancellationToken);
            Assert.True(acquisition.IsCanceled);
        }
        else
        {
            Assert.Same(original, error);
        }
        Assert.Same(rollback, OwnedScope.CleanupFailure(error));
        OwnedServerScope recovery = Assert.IsType<OwnedServerScope>(Assert.Single(OwnedScope.CleanupOwners(error)));
        Assert.NotNull(await recovery.Value.InspectAsync(Token));
        rejectCleanup = false;
        try
        {
            if (replace)
            {
                await (await recovery.Value.AdoptAsync(Token)).DisposeAsync();
                await using OwnedServerScope replacement = await Server.CreateOwnedAsync(fixture.Options, Token);
                Session sentinel = await replacement.Value.CreateSessionAsync(new() { Name = "preserved" }, Token);
                await Assert.ThrowsAsync<StaleServerGenerationException>(() => recovery.DisposeAsync().AsTask());
                Assert.Equal(sentinel.Id, Assert.Single(await replacement.Value.GetSessionsAsync(Token)).Id);
            }
            else
            {
                await recovery.DisposeAsync();
                await recovery.DisposeAsync();
                Assert.Null(await Server.Open(fixture.Options).InspectAsync(Token));
            }
        }
        finally
        {
            if (!replace)
            {
                await recovery.DisposeAsync();
            }
        }
        Assert.Same(rollback, OwnedScope.CleanupFailure(error));
    }

    [UnixFact]
    public async Task Fixture_retains_root_when_startup_and_rollback_fail_before_owner_handoff()
    {
        var acquisitionFailure = new IOException("Injected fixture initialization failure.");
        var cleanupFailure = new IOException("Injected fixture rollback failure.");
        Server? accepted = null;
        Process? daemon = null;
        string? root = null;
        bool rejectCleanup = false;
        try
        {
            Exception? failure = await Record.ExceptionAsync(() => Fixture.StartAsync(
                (invocation, next, token) => rejectCleanup && invocation.Arguments.Any(argument => argument.Contains("kill-server", StringComparison.Ordinal))
                    ? Task.FromException<TmuxCommandResult>(cleanupFailure) : next(token),
                (server, _) =>
                {
                    accepted = server;
                    daemon = Process.GetProcessById(server.Generation!.Value.ProcessId);
                    root = Path.GetDirectoryName(server.ConnectionOptions.SocketPath!)!;
                    rejectCleanup = true;
                    return ValueTask.FromException(acquisitionFailure);
                }));
            Assert.Same(acquisitionFailure, failure);
            Assert.Same(cleanupFailure, OwnedScope.CleanupFailure(acquisitionFailure));
            Assert.Equal(root, acquisitionFailure.Data["LibTmux.TestRoot"]);
            Assert.True(Directory.Exists(root));
            Assert.False(daemon!.HasExited);
            Assert.NotNull(await accepted!.InspectAsync(Token));
        }
        finally
        {
            rejectCleanup = false;
            if (accepted is not null && daemon is not null)
            {
                try
                {
                    OwnedServerScope recovery = await accepted.AdoptAsync(CancellationToken.None);
                    await recovery.DisposeAsync();
                    await daemon.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
                    Assert.True(daemon.HasExited);
                    Directory.Delete(root!, recursive: true);
                }
                finally
                {
                    daemon.Dispose();
                }
            }
        }
    }

    [UnixFact]
    public async Task Fixture_without_an_owner_retains_its_root_on_disposal()
    {
        var fixture = new Fixture();
        try
        {
            await fixture.DisposeAsync();
            Assert.True(Directory.Exists(fixture.Root));
        }
        finally
        {
            // This fixture was never used to dispatch a command or start a daemon.
            if (Directory.Exists(fixture.Root))
            {
                Directory.Delete(fixture.Root);
            }
        }
    }

    internal static async Task RunAsync(Server server, IReadOnlyList<string> args)
    {
        TmuxCommandResult result = await server.ExecuteCommandAsync(args, Token);
        Assert.Equal(0, result.ExitCode);
    }

    internal sealed class Fixture : IAsyncDisposable
    {
        internal Fixture()
        {
            Root = Path.Combine("/tmp/libtmux-dotnet-test", "lifecycle-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Options = new ServerConnectionOptions
            {
                SocketPath = Path.Combine(Root, "socket"),
                TmuxBinaryPath = Environment.GetEnvironmentVariable("LIBTMUX_TMUX") ?? "/usr/bin/tmux",
                ConfigurationFile = "/dev/null",
                CommandTimeout = TimeSpan.FromSeconds(3),
            };
        }

        internal string Root { get; }
        internal ServerConnectionOptions Options { get; }
        internal OwnedServerScope Owner { get; private set; } = null!;
        internal Server Server => Owner.Value;

        internal static async Task<Fixture> StartAsync(
            TmuxInterceptor? interceptor = null, Func<Server, CancellationToken, ValueTask>? initialize = null)
        {
            var fixture = new Fixture();
            try
            {
                fixture.Owner = await Server.CreateOwnedAsync(fixture.Options with
                {
                    Interceptor = interceptor,
                    InitializeAsync = initialize,
                }, Token);
                return fixture;
            }
            catch (Exception failure)
            {
                failure.Data["LibTmux.TestRoot"] = fixture.Root;
                Console.Error.WriteLine($"Retained fixture root after incomplete acquisition: {fixture.Root}");
                throw;
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (Owner is null)
            {
                Console.Error.WriteLine($"Retained fixture root without an acquired owner: {Root}");
                return;
            }
            await Owner.DisposeAsync();
            Directory.Delete(Root, recursive: true);
        }
    }
}
