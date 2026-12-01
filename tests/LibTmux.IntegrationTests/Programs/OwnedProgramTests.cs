using System.Runtime.Versioning;
using LibTmux.IntegrationTests.Infrastructure;
using LibTmux.IntegrationTests.Transport;
using LibTmux.Support;

namespace LibTmux.IntegrationTests.Programs;

[UnsupportedOSPlatform("windows")]
public sealed class OwnedProgramTests
{
    [UnixFact]
    public async Task Cancelling_one_wait_leaves_the_program_and_other_observers_running()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await StartAsync(token);
        Server server = Open(raw);
        await using IControlModeSession control = await server.EnterControlModeAsync(raw.SessionName, token);
        var options = new LibTmux.ProgramOptions(
            "/bin/sh", ["-c", "printf 'ready\\n'; IFS= read -r line; printf '<%s>\\n' \"$line\"; exit 7"]);

        await using (LibTmux.Program program = await server.RunProgramAsync(options, token))
        {
            Task<ProgramResult> secondObserver = program.WaitAsync(token);
            using var firstStop = new CancellationTokenSource();
            Task<ProgramResult> firstObserver = program.WaitAsync(firstStop.Token);
            firstStop.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => firstObserver);
            Assert.False(secondObserver.IsCompleted);

            await program.SendTextAsync("雪; $(printf nope)", pressEnter: true, token);
            ProgramResult result = await secondObserver;
            Assert.Equal(ProgramExitKind.Exited, result.Kind);
            Assert.Equal(7, result.ExitCode);
            Assert.Contains("<雪; $(printf nope)>", result.Screen);
            Assert.Same(result, await program.WaitAsync(token));
            Assert.Equal(result.Screen, await program.ReadScreenAsync(token));
        }

        Assert.Equal([raw.SessionName], await NamesAsync(raw, token));
        Assert.Equal([raw.SessionName], await control.SendAsync(TmuxChaining.Command(["display-message", "-p", "#{session_name}"]), token));
    }

    [UnixFact]
    public async Task Rapid_exit_retains_the_last_burst_and_literal_argv_and_environment()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await StartAsync(token);
        Server server = Open(raw);
        var options = new LibTmux.ProgramOptions(
            "/bin/sh",
            [
                "-c",
                """
                i=0
                while [ "$i" -lt 900 ]; do
                  printf 'row-%03d abcdefghijklmnopqrstuv\n' "$i"
                  i=$((i+1))
                done
                printf 'cwd=%s\n' "$PWD"
                printf 'env=<%s>\n' "$LIBTMUX_PROGRAM_LITERAL"
                printf '<%s>\n' "$@"
                printf final-no-newline
                exit 42
                """,
                "label", "", "雪", "hi;", "select-layout", "{}", "$(printf executed)", "line\\;",
            ],
            workingDirectory: "/",
            environment: new Dictionary<string, string> { ["LIBTMUX_PROGRAM_LITERAL"] = "yes #{};" },
            width: 72,
            height: 12);

        await using LibTmux.Program program = await server.RunProgramAsync(options, token);
        ProgramResult result = await program.WaitAsync(token);
        Assert.Equal(ProgramExitKind.Exited, result.Kind);
        Assert.Equal(42, result.ExitCode);
        Assert.Contains("row-899 abcdefghijklmnopqrstuv", result.Screen);
        Assert.Contains("cwd=/", result.Screen);
        Assert.Contains("env=<yes #{};>", result.Screen);
        Assert.Contains("<>", result.Screen);
        Assert.Contains("<雪>", result.Screen);
        Assert.Contains("<hi;>", result.Screen);
        Assert.Contains("<select-layout>", result.Screen);
        Assert.Contains("<{}>", result.Screen);
        Assert.Contains("<$(printf executed)>", result.Screen);
        Assert.Contains("<line\\;>", result.Screen);
        Assert.Equal("final-no-newline", result.Screen[^1]);
        Assert.InRange(result.Screen.Count, 10, 140);
        Assert.Equal("72x12", (await raw.ExecuteAsync(
            ["display-message", "-p", "-t", program.PaneId.ToString(), "#{pane_width}x#{pane_height}"],
            token)).StandardOutputText.Trim());
    }

    [UnixFact]
    public async Task Launch_failures_are_distinct_from_application_exit_127_and_zero_argv_works()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await StartAsync(token);
        Server server = Open(raw);

        async Task<ProgramResult> RunAsync(ProgramOptions options) =>
            await server.WithProgramAsync(options, static (program, wait) => program.WaitAsync(wait), cancellationToken: token);

        Assert.Equal(ProgramExitKind.SetupFailed,
            (await RunAsync(new ProgramOptions("/bin/true", workingDirectory: "/not-a-libtmux-directory"))).Kind);
        Assert.Equal(ProgramExitKind.ExecFailed,
            (await RunAsync(new ProgramOptions("/not-a-libtmux-executable"))).Kind);

        ProgramResult failure = await RunAsync(new ProgramOptions("/bin/sh", ["-c", "exit 127"]));
        Assert.Equal((ProgramExitKind.Exited, 127), (failure.Kind, failure.ExitCode));
        ProgramResult zero = await RunAsync(new ProgramOptions("/bin/true"));
        Assert.Equal((ProgramExitKind.Exited, 0), (zero.Kind, zero.ExitCode));
        Assert.Equal([raw.SessionName], await NamesAsync(raw, token));
    }

    [UnixFact]
    public async Task Explicit_termination_waits_for_a_program_that_ignores_terminal_signals()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await StartAsync(token);
        Server server = Open(raw);
        var options = new ProgramOptions(
            "/bin/sh", ["-c", "trap '' HUP INT TERM; printf 'ignoring\\n'; IFS= read -r line"]);

        await using (LibTmux.Program program = await server.RunProgramAsync(options, token))
        {
            for (int attempt = 0; attempt < 60; attempt++)
            {
                if ((await program.ReadScreenAsync(token)).Contains("ignoring"))
                {
                    break;
                }

                await Task.Delay(20, token);
            }

            Assert.Contains("ignoring", await program.ReadScreenAsync(token));
            ProgramResult killed = await program.TerminateAsync(token);
            Assert.Equal(ProgramExitKind.Signaled, killed.Kind);
            Assert.False(string.IsNullOrEmpty(killed.Signal));
            Assert.Contains("ignoring", killed.Screen);
        }

        Assert.Equal([raw.SessionName], await NamesAsync(raw, token));
    }

    [UnixFact]
    public async Task Owning_cancellation_awaits_cleanup_and_leaves_borrowed_session()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await StartAsync(token);
        Server server = Open(raw);
        var options = new ProgramOptions("/bin/sh", ["-c", "IFS= read -r line"]);

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => server.RunProgramAsync(options, cancelled.Token));
        Assert.Equal([raw.SessionName], await NamesAsync(raw, token));

        for (int attempt = 0; attempt < 12; attempt++)
        {
            using var owner = CancellationTokenSource.CreateLinkedTokenSource(token);
            var acquired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Task<ProgramResult> operation = server.WithProgramAsync(
                options,
                (program, wait) =>
                {
                    acquired.SetResult();
                    return program.WaitAsync(wait);
                },
                cancellationToken: owner.Token);
            await acquired.Task.WaitAsync(token);
            owner.Cancel();
            OperationCanceledException error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation);
            Assert.True(error.Data["LibTmux.CleanupFailure"] is null, error.Data["LibTmux.CleanupFailure"]?.ToString());
            Assert.Equal([raw.SessionName], await NamesAsync(raw, token));
        }
    }

    [UnixFact]
    public async Task The_older_daemon_refuses_before_creating_a_second_session()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        TmuxVersion version = await TmuxVersion.DetectAsync(raw.TmuxBinaryPath, token);
        Assert.SkipWhen(version >= TmuxVersion.Parse("3.7"), "Requires a tmux daemon older than 3.7.");
        string? newerClient = Environment.GetEnvironmentVariable("LIBTMUX_PROGRAM_NEWER_CLIENT");
        Server server = Open(raw, client: newerClient);

        TmuxVersionTooLowException refusal = await Assert.ThrowsAsync<TmuxVersionTooLowException>(
            () => server.RunProgramAsync(new ProgramOptions("/bin/true"), token));
        Assert.Equal(version, refusal.ActualVersion);
        Assert.Equal(Server.ProgramCapabilityId, refusal.CapabilityId);
        Assert.Equal(TmuxDispatchState.NotDispatched, refusal.Dispatch);
        Assert.Equal([raw.SessionName], await NamesAsync(raw, token));
    }

    [UnixFact]
    public async Task A_closed_terminal_can_still_be_waiting_for_its_exit()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await StartAsync(token);
        TmuxVersion version = await TmuxVersion.DetectAsync(raw.TmuxBinaryPath, token);
        Assert.SkipWhen(version < TmuxVersion.Parse("3.8"), "Requires tmux 3.8's blank PID during terminal close.");
        var stateRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        string? paneTarget = null;
        Server server = Open(raw, async (invocation, next, cancellationToken) =>
        {
            TmuxCommandResult result = await next(cancellationToken);
            if (paneTarget is not null
                && invocation.Arguments.Contains(paneTarget)
                && invocation.Arguments.Any(static argument => argument.Contains("#{pane_dead_time}", StringComparison.Ordinal)))
            {
                stateRead.TrySetResult();
            }

            return result;
        });

        string gate = Path.Combine(Path.GetTempPath(), $"libtmux-program-test-{Guid.NewGuid():N}");
        var options = new ProgramOptions(
            "/bin/sh",
            [
                "-c",
                """
                trap '' HUP
                exec 0<&- 1>&- 2>&-
                while [ ! -f "$1" ]; do /bin/sleep 0.025; done
                exit 23
                """,
                "test", gate,
            ]);
        try
        {
            await using LibTmux.Program program = await server.RunProgramAsync(options, token);
            try
            {
                string pane = program.PaneId.ToString();
                string? report = null;
                for (int attempt = 0; attempt < 60; attempt++)
                {
                    report = (await raw.ExecuteAsync(
                        ["display-message", "-p", "-t", pane, "#{pane_dead}|#{pane_pid}"],
                        token)).StandardOutputText.Trim();
                    if (report == "0|")
                    {
                        break;
                    }

                    await Task.Delay(20, token);
                }

                Assert.Equal("0|", report);
                paneTarget = $"{program.SessionId}:.{program.PaneId}";
                Task<ProgramResult> wait = program.WaitAsync(token);
                await stateRead.Task.WaitAsync(token);
                await File.WriteAllTextAsync(gate, string.Empty, token);
                Assert.Equal(23, (await wait).ExitCode);
            }
            finally
            {
                await File.WriteAllTextAsync(gate, string.Empty, CancellationToken.None);
            }
        }
        finally
        {
            File.Delete(gate);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Closing_the_terminal_does_not_prevent_owned_cleanup(bool disposeDirectly)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Requires a POSIX terminal.");
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await StartAsync(token);
        TmuxVersion version = await TmuxVersion.DetectAsync(raw.TmuxBinaryPath, token);
        Assert.SkipWhen(version < TmuxVersion.Parse("3.8"), "Requires tmux 3.8's blank PID during terminal close.");
        Server server = Open(raw);
        string rescue = Path.Combine(Path.GetTempPath(), $"libtmux-program-rescue-{Guid.NewGuid():N}");
        var options = new ProgramOptions(
            "/bin/sh",
            [
                "-c",
                """
                trap '' HUP INT TERM
                exec 0<&- 1>&- 2>&-
                while [ ! -f "$1" ]; do /bin/sleep 0.025; done
                exit 23
                """,
                "test", rescue,
            ]);

        LibTmux.Program program = await server.RunProgramAsync(options, token);
        try
        {
            string pane = program.PaneId.ToString();
            string? report = null;
            for (int attempt = 0; attempt < 60; attempt++)
            {
                report = (await raw.ExecuteAsync(
                    ["display-message", "-p", "-t", pane, "#{pane_dead}|#{pane_pid}"],
                    token)).StandardOutputText.Trim();
                if (report == "0|")
                {
                    break;
                }

                await Task.Delay(20, token);
            }

            Assert.Equal("0|", report);
            if (disposeDirectly)
            {
                await program.DisposeAsync();
            }
            else
            {
                using var bound = CancellationTokenSource.CreateLinkedTokenSource(token);
                bound.CancelAfter(TimeSpan.FromSeconds(2));
                ProgramResult observed = await program.TerminateAsync(bound.Token);
                Assert.Equal(ProgramExitKind.Signaled, observed.Kind);
                await program.DisposeAsync();
            }

            Assert.False(File.Exists(rescue));
            Assert.Equal(ProgramExitKind.Signaled, (await program.WaitAsync(token)).Kind);
            Assert.Equal([raw.SessionName], await NamesAsync(raw, token));
        }
        finally
        {
            await File.WriteAllTextAsync(rescue, string.Empty, CancellationToken.None);
            await program.DisposeAsync();
            File.Delete(rescue);
        }
    }

    [UnixFact]
    public async Task Cancellation_before_the_launch_gate_cleans_up_without_executing_the_application()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await StartAsync(token);
        using var owner = CancellationTokenSource.CreateLinkedTokenSource(token);
        bool creationObserved = false;
        Server server = Open(raw, async (invocation, next, cancellationToken) =>
        {
            TmuxCommandResult result = await next(cancellationToken);
            if (result.ExitCode == 0 && invocation.Arguments.Contains("new-session"))
            {
                creationObserved = true;
                await owner.CancelAsync();
            }

            return result;
        });
        string effect = Path.Combine(Path.GetTempPath(), $"libtmux-program-effect-{Guid.NewGuid():N}");
        var options = new ProgramOptions(
            "/bin/sh", ["-c", "printf launched > \"$1\"", "test", effect]);
        try
        {
            OperationCanceledException error = await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => server.RunProgramAsync(options, owner.Token));
            Assert.True(creationObserved);
            Assert.Null(error.Data["LibTmux.CleanupFailure"]);
            Assert.False(File.Exists(effect));
            Assert.Equal([raw.SessionName], await NamesAsync(raw, token));
        }
        finally
        {
            File.Delete(effect);
        }
    }

    [UnixFact]
    public async Task Cleanup_failure_retains_the_primary_error_and_a_retryable_program()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await StartAsync(token);
        var primary = new InvalidOperationException("The caller failed.");
        var cleanup = new InvalidOperationException("The cleanup transport failed.");
        bool refuse = true;
        Server server = Open(raw, (invocation, next, cancellationToken) =>
        {
            if (refuse && invocation.Arguments.Contains("kill-session"))
            {
                refuse = false;
                return Task.FromException<TmuxCommandResult>(cleanup);
            }

            return next(cancellationToken);
        });

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => server.WithProgramAsync(
                new ProgramOptions("/bin/true"),
                (_, _) => Task.FromException<int>(primary),
                cancellationToken: token));
        Assert.Same(primary, error);
        Assert.Same(cleanup, error.Data["LibTmux.CleanupFailure"]);
        var program = Assert.IsType<LibTmux.Program>(error.Data["LibTmux.Program"]);
        await program.DisposeAsync();
        Assert.Equal([raw.SessionName], await NamesAsync(raw, token));
    }

    [UnixFact]
    public async Task A_lost_creation_receipt_leaves_only_the_borrowed_session()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await StartAsync(token);
        Server server = Open(raw, async (invocation, next, cancellationToken) =>
        {
            TmuxCommandResult result = await next(cancellationToken);
            if (result.ExitCode == 0 && invocation.Arguments.Contains("new-session"))
            {
                throw new TmuxTransportException(
                    "The creation receipt was lost.", invocation.Arguments, TmuxDispatchState.Unknown);
            }

            return result;
        });

        TmuxTransportException error = await Assert.ThrowsAsync<TmuxTransportException>(
            () => server.RunProgramAsync(new ProgramOptions("/bin/true"), token));
        Assert.Equal(TmuxDispatchState.Unknown, error.Dispatch);
        Assert.Null(error.Data["LibTmux.CleanupFailure"]);
        Assert.Equal([raw.SessionName], await NamesAsync(raw, token));
    }

    [UnixFact]
    public async Task Teardown_reconciles_a_lost_receipt_after_session_removal()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await StartAsync(token);
        bool receiptLost = false;
        Server server = Open(raw, async (invocation, next, cancellationToken) =>
        {
            TmuxCommandResult result = await next(cancellationToken);
            if (!receiptLost && result.ExitCode == 0 && invocation.Arguments.Contains("kill-session"))
            {
                receiptLost = true;
                throw new TmuxTransportException(
                    "The teardown receipt was lost.", invocation.Arguments, TmuxDispatchState.Unknown);
            }

            return result;
        });

        LibTmux.Program program = await server.RunProgramAsync(new ProgramOptions("/bin/true"), token);
        Assert.Equal(0, (await program.WaitAsync(token)).ExitCode);
        await program.DisposeAsync();
        Assert.True(receiptLost);
        await program.DisposeAsync();
        Assert.Equal([raw.SessionName], await NamesAsync(raw, token));
    }

    [Theory]
    [InlineData("pane")]
    [InlineData("daemon")]
    [InlineData("stopped")]
    public async Task Stale_ownership_releases_local_resources_and_preserves_replacements(string change)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Requires a POSIX terminal.");
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await StartAsync(token);
        string? programDirectory = null;
        Server server = Open(raw, (invocation, next, cancellationToken) =>
        {
            string[] arguments = invocation.Arguments.ToArray();
            int launcher = Array.IndexOf(arguments, LibTmux.Program.Launcher);
            if (launcher >= 0)
            {
                programDirectory = arguments[launcher + 1];
            }

            return next(cancellationToken);
        });

        string rescue = Path.Combine(Path.GetTempPath(), $"libtmux-program-rescue-{Guid.NewGuid():N}");
        var options = new ProgramOptions(
            "/bin/sh",
            [
                "-c",
                """
                trap '' HUP INT TERM
                printf 'original ready\n'
                remaining=400
                while [ ! -f "$1" ] && [ "$remaining" -gt 0 ]; do
                  remaining=$((remaining-1))
                  /bin/sleep 0.025
                done
                """,
                "test", rescue,
            ]);

        LibTmux.Program program = await server.RunProgramAsync(options, token);
        string staging = Assert.IsType<string>(programDirectory);
        try
        {
            for (int attempt = 0; attempt < 60; attempt++)
            {
                if ((await program.ReadScreenAsync(token)).Contains("original ready"))
                {
                    break;
                }

                await Task.Delay(20, token);
            }

            Assert.Contains("original ready", await program.ReadScreenAsync(token));
            Assert.True(File.Exists(Path.Combine(staging, "guardian", "ready")));
            if (change is "daemon" or "stopped")
            {
                Assert.Equal(0, (await raw.ExecuteAsync(["kill-server"], token)).ExitCode);
                await raw.WaitForServerExitAsync(token);
                if (change == "daemon")
                {
                    Assert.Equal(0, (await raw.ExecuteAsync(["new-session", "-d", "-s", raw.SessionName], token)).ExitCode);
                    Assert.Equal(0, (await raw.ExecuteAsync(
                        ["new-session", "-d", "-s", "replacement", "--", "/bin/sh", "-c", "IFS= read -r line"],
                        token)).ExitCode);
                }
            }
            else
            {
                Assert.Equal(0, (await raw.ExecuteAsync(
                    ["respawn-pane", "-k", "-t", program.PaneId.ToString(), "--", "/bin/sh", "-c", "IFS= read -r line"],
                    token)).ExitCode);
            }

            string? replacementPid = null;
            if (change != "stopped")
            {
                replacementPid = await ReplacementPidAsync();
                Assert.NotEmpty(replacementPid);
            }

            Exception? error = await Record.ExceptionAsync(() => program.DisposeAsync().AsTask());
            Assert.NotNull(error);
            switch (change)
            {
                case "pane":
                    Assert.IsType<TmuxPaneException>(error);
                    break;
                case "daemon":
                    Assert.IsType<StaleServerGenerationException>(error);
                    break;
                case "stopped":
                    Assert.IsType<TmuxCommandException>(error);
                    break;
            }

            Assert.Null(error.Data["LibTmux.CleanupFailure"]);
            Assert.False(Directory.Exists(staging));
            await program.DisposeAsync();
            if (replacementPid is not null)
            {
                Assert.Contains(raw.SessionName, await NamesAsync(raw, token));
                Assert.Equal(replacementPid, await ReplacementPidAsync());
            }
            else
            {
                Assert.NotEqual(0, (await raw.ExecuteAsync(["list-sessions"], token)).ExitCode);
            }

            async Task<string> ReplacementPidAsync() => Assert.Single((await raw.ExecuteAsync(
                ["display-message", "-p", "-t", program.PaneId.ToString(), "#{pane_pid}"], token)).StandardOutputLines);
        }
        finally
        {
            await File.WriteAllTextAsync(rescue, string.Empty, CancellationToken.None);
            if (Directory.Exists(staging))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(300), CancellationToken.None);
                Directory.Delete(staging, recursive: true);
            }

            File.Delete(rescue);
        }
    }

    [UnixFact]
    public async Task Cancellation_during_cleanup_waits_for_the_private_session_to_be_removed()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await StartAsync(token);
        using var owner = CancellationTokenSource.CreateLinkedTokenSource(token);
        var cleaning = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var proceed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Server server = Open(raw, async (invocation, next, cancellationToken) =>
        {
            if (invocation.Arguments.Contains("kill-session"))
            {
                cleaning.SetResult();
                await proceed.Task.WaitAsync(cancellationToken);
            }

            return await next(cancellationToken);
        });

        Task<ProgramResult> operation = server.WithProgramAsync(
            new ProgramOptions("/bin/true"),
            static (program, wait) => program.WaitAsync(wait),
            cancellationToken: owner.Token);
        await cleaning.Task.WaitAsync(token);
        owner.Cancel();
        Assert.False(operation.IsCompleted);
        proceed.SetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation);
        Assert.Equal([raw.SessionName], await NamesAsync(raw, token));
    }

    [UnixFact]
    public async Task An_owning_timeout_ends_a_running_program_and_removes_its_session()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await StartAsync(token);
        Server server = Open(raw);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<ProgramResult> running = server.WithProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", "IFS= read -r line"]),
            (program, owningToken) =>
            {
                entered.SetResult();
                return program.WaitAsync(owningToken);
            },
            TimeSpan.FromSeconds(3),
            token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(3), token);
        TimeoutException timeout = await Assert.ThrowsAsync<TimeoutException>(() => running);
        Assert.IsAssignableFrom<OperationCanceledException>(timeout.InnerException);
        Assert.Null(timeout.Data["LibTmux.CleanupFailure"]);
        Assert.Equal([raw.SessionName], await NamesAsync(raw, token));
    }

    private static async Task<RawTmuxTestContext> StartAsync(CancellationToken token)
    {
        TmuxVersion version = await TmuxVersion.DetectAsync(RawTmuxTestContext.ConfiguredBinary, token);
        Assert.SkipWhen(version < Capabilities.SinceOf(Server.ProgramCapabilityId), "Requires a supported owned-program daemon.");
        return await RawTmuxTestContext.StartAsync(token);
    }

    private static Server Open(RawTmuxTestContext raw, TmuxInterceptor? interceptor = null, string? client = null) =>
        Server.Open(new ServerConnectionOptions
        {
            SocketPath = raw.SocketPath,
            TmuxBinaryPath = client ?? raw.TmuxBinaryPath,
            Interceptor = interceptor,
        });

    private static async Task<IReadOnlyList<string>> NamesAsync(RawTmuxTestContext raw, CancellationToken token) =>
        (await raw.ExecuteAsync(["list-sessions", "-F", "#{session_name}"], token)).StandardOutputLines;
}
