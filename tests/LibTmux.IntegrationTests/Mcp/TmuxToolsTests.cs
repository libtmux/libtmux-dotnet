using System.Runtime.Versioning;
using LibTmux.IntegrationTests.Infrastructure;
using LibTmux.IntegrationTests.Transport;
using LibTmux.Internal;
using LibTmux.Mcp;
using LibTmux.Testing;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;

namespace LibTmux.IntegrationTests;

/// <summary>What the tools do to a real tmux server.</summary>
[Collection("tmux control clients")]
[UnsupportedOSPlatform("windows")]
public sealed class TmuxToolsTests
{
    [UnixFact]
    public async Task An_attached_human_client_blocks_every_pane_input_tool()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        await using PtyAttachedClientScope client = await PtyAttachedClientScope.StartAsync(
            raw,
            token);
        TmuxTestOptions options = new(new ServerConnectionOptions
        {
            TmuxBinaryPath = raw.TmuxBinaryPath,
            SocketPath = raw.SocketPath,
            ConfigurationFile = "/dev/null",
        });
        await using McpToolFixture mcp = McpToolFixture.Create(options);
        string pane = Assert.Single(await mcp.Read.ListPanesAsync(cancellationToken: token)).PaneId;
        string marker = $"attended-{Guid.NewGuid():N}";

        McpException send = await Assert.ThrowsAsync<McpException>(() =>
            mcp.Capabilities.SendKeysAsync(marker, pane, cancellationToken: token));
        McpException paste = await Assert.ThrowsAsync<McpException>(() =>
            mcp.Capabilities.PasteTextAsync(marker, pane, cancellationToken: token));
        McpException run = await Assert.ThrowsAsync<McpException>(() =>
            mcp.Capabilities.RunShellCommandAsync(marker, pane, cancellationToken: token));
        PaneInputBatchResult batch = await mcp.Capabilities.SendKeysBatchAsync(
            [new PaneInputOperation(marker, pane)],
            cancellationToken: token);

        Assert.All([send, paste, run], refusal =>
            Assert.Contains($"attended pane {pane}", refusal.Message, StringComparison.Ordinal));
        Assert.Contains(
            $"attended pane {pane}",
            Assert.Single(batch.Results).Error,
            StringComparison.Ordinal);
        RawTmuxResult capture = await raw.ExecuteAsync(
            ["capture-pane", "-p", "-t", pane],
            token);
        Assert.DoesNotContain(marker, capture.StandardOutputText, StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task An_omitted_target_is_what_the_first_session_shows()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);

        // tmux marks one pane active in every window, so the first window's
        // pane still reads as active, and lists first, once a later one shows.
        ActionResult window = await mcp.Capabilities.CreateWindowAsync(
            scope.Session.Id.ToString(), cancellationToken: token);
        ActionResult split = await mcp.Capabilities.SplitWindowAsync(
            window.PaneId, cancellationToken: token);
        _ = await mcp.Capabilities.SelectWindowAsync(window.WindowId!, token);
        _ = await mcp.Capabilities.SelectPaneAsync(split.PaneId!, token);

        // A session created later, but named to sort after, is not the first.
        _ = await mcp.Capabilities.CreateSessionAsync("zz-later", cancellationToken: token);
        Server server = await mcp.Connection.GetAsync(cancellationToken: token);

        Assert.Equal(split.PaneId, (await TmuxTargets.PaneAsync(server, null, token)).Id.ToString());
        Assert.Equal(window.WindowId, (await TmuxTargets.WindowAsync(server, null, token)).Id.ToString());
    }

    [UnixFact]
    public async Task A_synchronized_cohort_reports_configured_membership()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string first = scope.Pane.Id.ToString();
        ActionResult second = await mcp.Capabilities.SplitWindowAsync(
            first, cancellationToken: token);
        ActionResult third = await mcp.Capabilities.SplitWindowAsync(
            first, cancellationToken: token);
        await mcp.Capabilities.SetSynchronizePanesAsync(true, cancellationToken: token);

        // User prompt hooks can change the signed foreground command between preflights.
        _ = await scope.Server.ExecuteCommandAsync(
            ["set-option", "-g", "default-shell", "/bin/sh"], token);
        foreach (string id in new[] { first, second.PaneId!, third.PaneId! })
        {
            _ = await scope.Server.ExecuteCommandAsync(
                ["respawn-pane", "-k", "-t", id, "PS1='$ ' ENV= BASH_ENV= exec /bin/sh -i"],
                token);
        }

        await WaitForShellsAsync(mcp, token, first, second.PaneId!, third.PaneId!);

        PaneInputResult all = await mcp.Capabilities.SendKeysAsync(
            "# all", first, enter: true, cancellationToken: token);
        Assert.Equal(3, all.TargetPaneIds.Count);
        Assert.Contains(second.PaneId!, all.TargetPaneIds);
        Assert.Contains(third.PaneId!, all.TargetPaneIds);

        McpException scoped = await Assert.ThrowsAsync<McpException>(() =>
            mcp.Capabilities.RunShellCommandAsync(
                "echo must-not-run",
                first,
                timeoutSeconds: 20,
                cancellationToken: token));
        Assert.Contains("exactly one", scoped.Message, StringComparison.Ordinal);

        // Zoom affects tmux delivery, not configured membership. The result
        // deliberately does not claim which delivery filters fired.
        Server server = scope.Server;
        _ = await server.ExecuteCommandAsync(["resize-pane", "-Z", "-t", first], token);

        PaneInputResult zoomed = await mcp.Capabilities.SendKeysAsync(
            "# zoomed", first, enter: true, cancellationToken: token);
        Assert.Equal(3, zoomed.TargetPaneIds.Count);
        Assert.DoesNotContain("delivered", zoomed.Changed, StringComparison.Ordinal);

        McpException zoomedRun = await Assert.ThrowsAsync<McpException>(() =>
            mcp.Capabilities.RunShellCommandAsync(
                "echo still-must-not-run",
                first,
                timeoutSeconds: 20,
                cancellationToken: token));
        Assert.Contains("exactly one", zoomedRun.Message, StringComparison.Ordinal);

        _ = await server.ExecuteCommandAsync(["resize-pane", "-Z", "-t", first], token);
        PaneInputResult restored = await mcp.Capabilities.SendKeysAsync(
            "# restored", first, enter: true, cancellationToken: token);
        Assert.Equal(3, restored.TargetPaneIds.Count);
        Assert.Contains("synchronize", restored.Changed, StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task Pane_input_accepts_one_window_linked_twice_into_one_session()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        int secondIndex = scope.Window.Index == 7 ? 8 : 7;
        await scope.Window.LinkAsync(
            new LinkWindowRequest(scope.Session.Id.ToString())
            {
                TargetIndex = secondIndex.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Detach = true,
            },
            token);

        PaneInputResult sent = await mcp.Capabilities.SendKeysAsync(
            "# linked twice",
            scope.Pane.Id.ToString(),
            enter: true,
            cancellationToken: token);

        Assert.Equal([scope.Pane.Id.ToString()], sent.TargetPaneIds);
        Assert.Equal(
            2,
            (await scope.Session.GetWindowsAsync(token)).Count(window =>
                window.Id == scope.Window.Id));
    }

    [UnixFact]
    public async Task Run_shell_command_preserves_inherited_shell_state()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string pane = scope.Pane.Id.ToString();
        string suffix = Guid.NewGuid().ToString("N");
        string debugOut = $"debug-out-{suffix}";
        string debugError = $"debug-error-{suffix}";
        string errorOut = $"error-out-{suffix}";
        string errorError = $"error-error-{suffix}";
        string parentExit = Path.Combine(Path.GetTempPath(), $"libtmux-parent-exit-{suffix}");
        string intercepted = Path.Combine(Path.GetTempPath(), $"libtmux-intercepted-{suffix}");
        string decoyRoot = Directory.CreateTempSubdirectory("libtmux-route-decoy-").FullName;
        await scope.Pane.RespawnAsync(
            new RespawnRequest { Command = "exec /bin/bash --noprofile --norc", KillExistingProcess = true },
            token);
        string ready = $"shell-state-ready-{suffix}";
        string setup = $"function {mcp.Options.ConnectionOptions.TmuxBinaryPath} "
            + $"{{ command printf x > {ShellQuote(intercepted)}; }}; "
            + $"TMUX_TMPDIR={ShellQuote(decoyRoot)}; "
            + "printf() { :; }; alias printf=:; "
            + "readonly __lt=human __lt_errexit=human; "
            + $"trap 'command printf x > {parentExit}' EXIT; "
            + $"trap 'command printf \"{debugOut}\\n\"; "
            + $"command printf \"{debugError}\\n\" >&2' DEBUG; "
            + $"trap 'command printf \"{errorOut}\\n\"; "
            + $"command printf \"{errorError}\\n\" >&2' ERR; "
            + $"set -E; set -T; set -e; set -x; set -C; echo {ready}";
        await scope.Pane.SendKeysAsync(new SendKeysRequest { Text = setup, Literal = true }, token);
        _ = await mcp.Capabilities.WaitForTextAsync(
            pane,
            [ready],
            timeoutSeconds: 5,
            cancellationToken: token);

        string successMarker = $"success-{suffix}";
        RunResult success = await mcp.Capabilities.RunShellCommandAsync(
            $"command printf '{successMarker}\\n'",
            pane,
            timeoutSeconds: 5,
            cancellationToken: token);
        string unreachable = $"unreachable-{suffix}";
        RunResult failed = await mcp.Capabilities.RunShellCommandAsync(
            $"false; command printf '{unreachable}\\n'",
            pane,
            timeoutSeconds: 5,
            cancellationToken: token);
        RunResult exited = await mcp.Capabilities.RunShellCommandAsync(
            "exit 23",
            pane,
            timeoutSeconds: 5,
            cancellationToken: token);
        RunResult state = await mcp.Capabilities.RunShellCommandAsync(
            "case $- in *e*) : ;; *) exit 91 ;; esac; "
                + "case $- in *x*) : ;; *) exit 92 ;; esac; "
                + "case $- in *C*) : ;; *) exit 93 ;; esac; "
                + "command printf 'options-kept\\n'",
            pane,
            timeoutSeconds: 5,
            cancellationToken: token);

        Assert.Equal(0, success.ExitStatus);
        Assert.Contains(successMarker, success.Output.Lines);
        // That the trap fired is the contract; how many times is the shell's.
        // bash fires DEBUG twice for `command printf x`, once for the
        // `command` and once for the `printf` it dispatches to, where other
        // shells fire once. Both firings belong to the caller's own command --
        // no wrapper command fires it inside the window, which is what this
        // test is protecting.
        Assert.Contains(debugOut, success.Output.Lines);
        Assert.Contains(debugError, success.Output.Lines);
        Assert.NotEqual(0, failed.ExitStatus);
        Assert.DoesNotContain(unreachable, failed.Output.Lines);
        Assert.Equal(1, failed.Output.Lines.Count(line => line == errorOut));
        Assert.Equal(1, failed.Output.Lines.Count(line => line == errorError));
        Assert.Equal(23, exited.ExitStatus);
        Assert.True(exited.Started);
        Assert.Equal(0, state.ExitStatus);
        Assert.True(state.Started);
        Assert.Contains("options-kept", state.Output.Lines);
        Assert.False(File.Exists(parentExit));
        Assert.False(File.Exists(intercepted));
        Directory.Delete(decoyRoot, recursive: true);
    }

    [UnixFact]
    public async Task Run_shell_command_preserves_options_across_accepted_shells()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        foreach ((string name, string arguments) in new[]
        {
            ("bash", "--noprofile --norc"),
            ("zsh", "-f"),
            ("dash", string.Empty),
            ("sh", string.Empty),
        })
        {
            string? executable = FindExecutable(name);
            if (executable is null)
            {
                continue;
            }

            await using McpToolFixture mcp = McpToolFixture.Create();
            await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
            string pane = scope.Pane.Id.ToString();
            await scope.Pane.RespawnAsync(
                new RespawnRequest
                {
                    Command = $"exec {ShellQuote(executable)} {arguments}",
                    KillExistingProcess = true,
                },
                token);
            string suffix = Guid.NewGuid().ToString("N");
            string ready = $"shell-ready-{name}-{suffix}";
            // Split the marker in the command text so terminal echo cannot
            // satisfy WaitForTextAsync before the respawned shell executes it.
            string setup = "printf() { :; }; alias printf=:; "
                + "readonly __lt=human __lt_errexit=human; "
                + $"set -e; set -x; set -C; echo shell-ready-{name}-\"{suffix}\"";
            await scope.Pane.SendKeysAsync(new SendKeysRequest { Text = setup, Literal = true }, token);
            _ = await mcp.Capabilities.WaitForTextAsync(
                pane,
                [ready],
                timeoutSeconds: 5,
                cancellationToken: token);

            string marker = $"options-{name}-{suffix}";
            RunResult state = await mcp.Capabilities.RunShellCommandAsync(
                "case $- in *e*) : ;; *) exit 91 ;; esac; "
                    + "case $- in *x*) : ;; *) exit 92 ;; esac; "
                    + "case $- in *C*) : ;; *) exit 93 ;; esac; "
                    + $"command printf '{marker}\\n'",
                pane,
                timeoutSeconds: 5,
                cancellationToken: token);
            RunResult exited = await mcp.Capabilities.RunShellCommandAsync(
                "exit 23",
                pane,
                timeoutSeconds: 5,
                cancellationToken: token);

            Assert.True(state.Started, name);
            Assert.Equal(0, state.ExitStatus);
            Assert.Contains(marker, state.Output.Lines);
            Assert.True(exited.Started, name);
            Assert.Equal(23, exited.ExitStatus);
        }
    }

    [UnixFact]
    public async Task Run_shell_command_rejects_oversized_inherited_traps()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string pane = scope.Pane.Id.ToString();
        await scope.Pane.RespawnAsync(
            new RespawnRequest { Command = "exec /bin/bash --noprofile --norc", KillExistingProcess = true },
            token);
        string suffix = Guid.NewGuid().ToString("N");
        string ready = $"oversized-trap-ready-{suffix}";
        string sideEffect = Path.Combine(Path.GetTempPath(), $"libtmux-ran-{suffix}");
        string setup = "trap_action=\": x$(command printf '%070000d' 0)\"; "
            + "trap \"$trap_action\" ERR; unset trap_action; "
            + $"echo {ready}";
        await scope.Pane.SendKeysAsync(new SendKeysRequest { Text = setup, Literal = true }, token);
        _ = await mcp.Capabilities.WaitForTextAsync(
            pane,
            [ready],
            timeoutSeconds: 5,
            cancellationToken: token);

        RunResult refused = await mcp.Capabilities.RunShellCommandAsync(
            $"command printf x > {ShellQuote(sideEffect)}",
            pane,
            timeoutSeconds: 5,
            cancellationToken: token);

        Assert.True(refused.Started);
        Assert.Equal(125, refused.ExitStatus);
        Assert.False(File.Exists(sideEffect));
    }

    [UnixFact]
    public async Task A_timed_out_run_blocks_retry_until_real_completion()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string pane = scope.Pane.Id.ToString();

        RunResult timedOut = await mcp.Capabilities.RunShellCommandAsync(
            "sleep 2",
            pane,
            timeoutSeconds: 0.1,
            cancellationToken: token);
        Assert.True(timedOut.TimedOut);

        McpException refused = await Assert.ThrowsAsync<McpException>(() =>
            mcp.Capabilities.RunShellCommandAsync(
                "echo too-soon",
                pane,
                timeoutSeconds: 5,
                cancellationToken: token));
        Assert.Contains("still active", refused.Message, StringComparison.Ordinal);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        while (true)
        {
            try
            {
                RunResult after = await mcp.Capabilities.RunShellCommandAsync(
                    "true",
                    pane,
                    timeoutSeconds: 5,
                    cancellationToken: deadline.Token);
                Assert.Equal(0, after.ExitStatus);
                break;
            }
            catch (McpException error) when (error.Message.Contains(
                "still active",
                StringComparison.Ordinal))
            {
                await Task.Delay(25, deadline.Token);
            }
        }
    }

    [UnixFact]
    public async Task An_empty_identifier_is_refused_rather_than_read_as_the_current_one()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string session = scope.Session.Id.ToString();
        ActionResult extra = await mcp.Capabilities.CreateWindowAsync(
            session, cancellationToken: token);
        int before = (await mcp.Read.ListWindowsAsync(session, cancellationToken: token)).Count;

        // A caller that mangles an id into "" used to destroy the ACTIVE window
        // rather than be told the id was empty.
        McpException empty = await Assert.ThrowsAsync<McpException>(
            () => mcp.Capabilities.KillWindowAsync(string.Empty, token));
        Assert.Contains("empty windowId", empty.Message, StringComparison.Ordinal);
        Assert.Equal(
            before,
            (await mcp.Read.ListWindowsAsync(session, cancellationToken: token)).Count);

        McpException blank = await Assert.ThrowsAsync<McpException>(
            () => mcp.Capabilities.RenameWindowAsync("renamed", "   ", token));
        Assert.Contains("list_windows", blank.Message, StringComparison.Ordinal);

        // The pane-input tools resolve their own source pane, so the guard on
        // the shared resolver missed exactly the three that type into a shell.
        // find_pane_by_position takes its window as a required id and passes it
        // to a listing where empty means every window, so every window's pane
        // at index 0 matched and the pick threw onto the backstop.
        McpException everyWindow = await Assert.ThrowsAsync<McpException>(
            () => mcp.Capabilities.FindPaneByPositionAsync(string.Empty, 0, token));
        Assert.Contains("list_windows", everyWindow.Message, StringComparison.Ordinal);
        Assert.Null(await mcp.Capabilities.FindPaneByPositionAsync(
            scope.Window.Id.ToString(), 99, token));

        McpException typed = await Assert.ThrowsAsync<McpException>(
            () => mcp.Capabilities.SendKeysAsync("echo no", string.Empty, cancellationToken: token));
        Assert.Contains("empty paneId", typed.Message, StringComparison.Ordinal);
        McpException ran = await Assert.ThrowsAsync<McpException>(
            () => mcp.Capabilities.RunShellCommandAsync(
                "echo no", "   ", timeoutSeconds: 20, cancellationToken: token));
        Assert.Contains("list_panes", ran.Message, StringComparison.Ordinal);

        // Omission still means the current one, which is the behaviour the
        // empty string was being mistaken for.
        ActionResult renamed = await mcp.Capabilities.RenameWindowAsync(
            "still-works", cancellationToken: token);
        Assert.StartsWith("Renamed window", renamed.Changed, StringComparison.Ordinal);

        ActionResult killed = await mcp.Capabilities.KillWindowAsync(
            extra.WindowId!, token);
        Assert.Contains(extra.WindowId!, killed.Changed, StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task Every_settable_option_is_one_this_tmux_refuses_a_command_for()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        int known = 0;

        // The allow-list was read off tmux's own option types at one revision.
        // This asks the tmux actually under test, on every matrix version, and
        // it has to answer in both directions: the option takes its own value
        // back, and refuses both a bare word and a real tmux command.
        foreach (string name in InertOptions.Names)
        {
            RawTmuxResult current = await raw.ExecuteAsync(
                ["show-options", "-gv", name], token);
            if (current.ExitCode != 0)
            {
                Assert.Contains("option", current.StandardErrorText, StringComparison.Ordinal);
                continue;
            }

            known++;
            // tmux prints "none" for an unset colour and refuses it as input,
            // so its own round-trip is lossy for exactly those two options.
            string value = current.StandardOutputText.TrimEnd('\n');
            if (value.Length > 0 && !string.Equals(value, "none", StringComparison.Ordinal))
            {
                RawTmuxResult restored = await raw.ExecuteAsync(
                    ["set-option", "-g", name, value], token);
                Assert.Equal(0, restored.ExitCode);
            }

            foreach (string probe in new[] { "zzz", "display-message zzz" })
            {
                RawTmuxResult refused = await raw.ExecuteAsync(
                    ["set-option", "-g", name, probe], token);

                // A refusal for "no such option" would prove nothing about the
                // option's type, which is the whole claim being tested.
                Assert.NotEqual(0, refused.ExitCode);
                Assert.DoesNotContain(
                    "option", refused.StandardErrorText, StringComparison.Ordinal);
            }
        }

        // The oldest supported tmux knows fewer of them than 3.7a, which knows
        // all of them, so a floor here catches a list that stopped matching tmux without pinning a version.
        Assert.InRange(known, 50, InertOptions.Names.Count);
    }

    [UnixFact]
    public async Task A_wait_streams_from_tmux_rather_than_falling_back_to_polling()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await RawTmuxTestContext.SkipBelowControlClientAsync(token);
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);

        Assert.False(mcp.Activity.IsStreaming);
        IAsyncDisposable lease = await mcp.Activity.WatchAsync(scope.Pane, cancellationToken: token);
        Assert.True(mcp.Activity.IsStreaming);

        await lease.DisposeAsync();
        Assert.False(mcp.Activity.IsStreaming);
    }

    [UnixFact]
    public async Task An_idle_text_wait_does_not_poll_pane_contents() =>
        await AssertIdleWaitAsync(timerFiresEarly: false);

    [UnixFact]
    public async Task A_text_wait_timeout_does_not_read_again_when_its_timer_expires_early() =>
        await AssertIdleWaitAsync(timerFiresEarly: true);

    // The wait reads three times however long the hub took to attach: the
    // pane as it entered, once for what followed, and the grid at the end. Its
    // clock is the test's, so the attach cannot use up the observation window
    // and cost the middle read; time moves once the wait reports it is
    // subscribed.
    private static async Task AssertIdleWaitAsync(bool timerFiresEarly)
    {
        TmuxFeatureSupport.RequireControl();
        var clock = new ControlledClock();
        CancellationToken token = TestContext.Current.CancellationToken;
        await RawTmuxTestContext.SkipBelowControlClientAsync(token);
        await using McpToolFixture mcp = McpToolFixture.Create();
        // An interactive shell can print after its creation command returns.
        // Keep this fixture silent while the wait observes its deadline.
        TmuxTestOptions options = new(mcp.Options.ConnectionOptions with
        {
            ChildEnvironment = new Dictionary<string, string?>
            {
                ["SHELL"] = "/bin/sh",
                ["ENV"] = null,
                ["BASH_ENV"] = null,
            },
        });
        await using TemporaryServerScope scope = await new TmuxTestFactory()
            .CreateServerAsync(options, token);
        Session session = await scope.Server.CreateSessionAsync(
            new NewSessionRequest { Name = "idle-observation", Command = "exec /bin/cat" }, token);
        Pane pane = Assert.Single(await session.GetPanesAsync(token));
        CaptureLogger logger = new();
        await using PaneActivityHub activity = new(
            static (observed, cancellation) => observed.Server.EnterControlModeAsync(
                observed.Session.Id.ToString(), cancellation),
            timeProvider: clock,
            deadlineClock: clock);
        using TmuxConnectionAccessor connection = new(Server.Open(
            scope.Server.ConnectionOptions with { Logger = logger }));
        ReadTools reads = new(connection, new ServerPolicy(), activity);
        TaskCompletionSource subscribed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TimeSpan window = TimeSpan.FromMilliseconds(650);
        TimeSpan reserve = TimeSpan.FromMilliseconds(100);
        TimeSpan timeout = TimeSpan.FromMilliseconds(750);
        Task<ControlledClock.ArmedTimer> observing = clock.NextArmedAsync(span => span == window);

        Task<WaitResult> waiting = reads.WaitForTextAsync(
            pane.Id.ToString(),
            ["NEVER_APPEARS_ANYWHERE"],
            timeoutSeconds: 0.75,
            progress: new Progress<ProgressNotificationValue>(_ => subscribed.TrySetResult()),
            cancellationToken: token);
        await Task.WhenAny(subscribed.Task, waiting).WaitAsync(token);
        Assert.False(waiting.IsCompleted);

        // The observation window ends: by the time passing, or by its timer
        // firing before its time.
        ControlledClock.ArmedTimer observation = await ArmedBeforeEndAsync(observing, waiting, token);
        Task<ControlledClock.ArmedTimer> finishing = clock.NextArmedAsync(
            span => span == (timerFiresEarly ? timeout : reserve));
        if (timerFiresEarly)
        {
            observation.FireEarly();
        }
        else
        {
            clock.Advance(window);
        }

        // The grid is read once more, and then only the reserve is left.
        ControlledClock.ArmedTimer last = await ArmedBeforeEndAsync(finishing, waiting, token);
        Assert.Equal(3 * CapturesPerRead, logger.Captures);
        if (timerFiresEarly)
        {
            last.FireEarly();
        }

        clock.Advance(timerFiresEarly ? timeout : reserve);
        WaitResult result = await waiting.WaitAsync(token);

        Assert.Equal(WaitOutcome.Timeout, result.Outcome);
        Assert.False(result.PollingFallback);
        Assert.Equal(3 * CapturesPerRead, logger.Captures);
        Assert.False(activity.IsStreaming);
    }

    // The wait is on the test's clock, so it ends only when the test moves it.
    private static async Task<ControlledClock.ArmedTimer> ArmedBeforeEndAsync(
        Task<ControlledClock.ArmedTimer> armed,
        Task<WaitResult> waiting,
        CancellationToken token)
    {
        await Task.WhenAny(armed, waiting).WaitAsync(token);
        Assert.True(armed.IsCompleted, "the wait ended on a clock the test does not hold");
        return await armed;
    }

    [UnixFact]
    public async Task A_text_wait_refreshes_after_notification_loss_and_discloses_it()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await RawTmuxTestContext.SkipBelowControlClientAsync(token);
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await new TmuxTestFactory()
            .CreateHierarchyAsync(mcp.Options, token);
        await scope.Pane.RespawnAsync(
            new RespawnRequest { Command = "exec cat", KillExistingProcess = true }, token);
        using TmuxConnectionAccessor connection = new(Server.Open(
            scope.Server.ConnectionOptions with { ControlModeEventBufferMaxBytes = 1 }));
        ReadTools reads = new(connection, new ServerPolicy(), mcp.Activity);
        TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        const string Marker = "観測-notification-loss";
        Task<WaitResult> waiting = reads.WaitForTextAsync(
            scope.Pane.Id.ToString(), [Marker], timeoutSeconds: 1,
            progress: new Progress<ProgressNotificationValue>(_ => ready.TrySetResult()),
            cancellationToken: token);
        await Task.WhenAny(ready.Task, waiting).WaitAsync(token);
        Assert.False(waiting.IsCompleted);

        await scope.Pane.SendTextAsync(Marker, enter: false, cancellationToken: token);
        WaitResult result = await waiting;

        Assert.Equal(WaitOutcome.Matched, result.Outcome);
        Assert.True(result.EventsDropped > 0);
        Assert.False(result.PollingFallback);
        Assert.False(mcp.Activity.IsStreaming);
    }

    // A read captures the rows, and again with wrapped lines joined.
    private const int CapturesPerRead = 2;

    private sealed class CaptureLogger : ILogger
    {
        private int _captures;

        internal int Captures => Volatile.Read(ref _captures);

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (eventId.Id == 100
                && state is IEnumerable<KeyValuePair<string, object?>> fields
                && fields.Any(field => field.Key == "TmuxSubcommand"
                    && field.Value is "capture-pane"))
            {
                Interlocked.Increment(ref _captures);
            }
        }
    }

    [UnixFact]
    public async Task A_read_sees_the_options_a_server_was_actually_configured_with()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);

        // set -g is where nearly all tmux configuration lives, and a read
        // without inherited values answers nothing for it at any narrower
        // scope, so a normally configured server looked unconfigured.
        _ = await scope.Server.ExecuteCommandAsync(
            ["set-option", "-g", "base-index", "5"], token);

        OptionEntry global = Assert.Single(await mcp.Read.ShowOptionsAsync(
            "base-index", OptionScope.Session, cancellationToken: token));
        Assert.Equal("5", global.Value);
        Assert.True(global.Inherited);

        // Set where it was asked, the same read reports it as this scope's own.
        await mcp.Capabilities.SetOptionAsync(
            "base-index", "7", OptionScope.Session, cancellationToken: token);
        OptionEntry own = Assert.Single(await mcp.Read.ShowOptionsAsync(
            "base-index", OptionScope.Session, cancellationToken: token));
        Assert.Equal("7", own.Value);
        Assert.False(own.Inherited);
    }

    [UnixFact]
    public async Task Setting_an_option_refuses_every_name_that_carries_code()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);

        await mcp.Capabilities.SetOptionAsync(
            "status-position", "top", OptionScope.Session, cancellationToken: token);
        IReadOnlyList<OptionEntry> read = await mcp.Read.ShowOptionsAsync(
            "status-position", OptionScope.Session, cancellationToken: token);
        Assert.Equal("top", Assert.Single(read).Value);

        // default-command is a command option and status-left is a format, so
        // either would run code on panes this call never named.
        foreach (string name in new[] { "default-command", "status-left", "after-new-session" })
        {
            McpException refused = await Assert.ThrowsAsync<McpException>(
                () => mcp.Capabilities.SetOptionAsync(name, "on", cancellationToken: token));
            Assert.Contains("show_option", refused.Message, StringComparison.Ordinal);
        }

        // An allowed name still cannot carry a format, so a misclassification
        // in the list alone is not enough to reach tmux's format engine.
        McpException format = await Assert.ThrowsAsync<McpException>(
            () => mcp.Capabilities.SetOptionAsync(
                "status-position", "#(id)", cancellationToken: token));
        Assert.Contains("inert", format.Message, StringComparison.Ordinal);

        McpException owned = await Assert.ThrowsAsync<McpException>(
            () => mcp.Capabilities.SetOptionAsync("mouse", "on", cancellationToken: token));
        Assert.Contains("set_mouse_enabled", owned.Message, StringComparison.Ordinal);

        // Excluding tmux's string and command types stops a value carrying
        // code and is blind to a flag tmux acts on itself: these three end
        // sessions or the server, so they answer to the teardown gate.
        McpException lethal = await Assert.ThrowsAsync<McpException>(
            () => mcp.Capabilities.SetOptionAsync(
                "exit-unattached", "on", OptionScope.Server, cancellationToken: token));
        Assert.Contains("end the server", lethal.Message, StringComparison.Ordinal);

        await using McpToolFixture managed = McpToolFixture.Create(
            registry: CapabilityRegistry.Select(CapabilitySelection.WithoutTeardown));
        McpException gated = await Assert.ThrowsAsync<McpException>(
            () => managed.Capabilities.SetOptionAsync(
                "destroy-unattached", "off", OptionScope.Session, cancellationToken: token));
        Assert.Contains("kill_session", gated.Message, StringComparison.Ordinal);

        // The gate reads the name, so the harmless value still proves it opens.
        ActionResult allowed = await mcp.Capabilities.SetOptionAsync(
            "destroy-unattached", "off", OptionScope.Session, cancellationToken: token);
        Assert.Contains("destroy-unattached", allowed.Changed, StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_pane_that_never_existed_is_refused_by_name()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);

        McpException missing = await Assert.ThrowsAsync<McpException>(
            () => mcp.Read.CapturePaneAsync("%999", cancellationToken: token));
        Assert.Contains("%999", missing.Message, StringComparison.Ordinal);

        // The message has to say what to do next, or a model retries the same
        // call until it runs out of turn.
        Assert.Contains("list_panes", missing.Message, StringComparison.Ordinal);

        McpException malformed = await Assert.ThrowsAsync<McpException>(
            () => mcp.Read.CapturePaneAsync("not-a-pane", cancellationToken: token));
        Assert.Contains("%1", malformed.Message, StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task Running_a_command_reports_its_real_exit_status()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string pane = scope.Pane.Id.ToString();

        RunResult ok = await mcp.Write.RunAsync(
            "echo mcp-ran",
            pane,
            timeoutSeconds: 20,
            cancellationToken: token);
        Assert.Equal(0, ok.ExitStatus);
        Assert.False(ok.TimedOut);
        Assert.Contains(ok.Output.Lines, line => line.Contains("mcp-ran", StringComparison.Ordinal));

        // The status comes from the shell rather than from reading the screen,
        // so a command that prints nothing still reports what it did.
        RunResult failed = await mcp.Write.RunAsync(
            "exit 42",
            pane,
            timeoutSeconds: 20,
            cancellationToken: token);
        Assert.Equal(42, failed.ExitStatus);
    }

    [UnixFact]
    public async Task A_pane_can_be_promoted_to_its_own_window_and_brought_back()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string first = scope.Pane.Id.ToString();
        ActionResult split = await mcp.Capabilities.SplitWindowAsync(
            first, cancellationToken: token);
        string moved = split.PaneId!;

        // Splitting then promoting is the workflow the surface had no path
        // for: a pane that turned out to matter could not leave the window it
        // was split from.
        ActionResult broken = await mcp.Capabilities.BreakPaneAsync(
            moved, cancellationToken: token);
        Assert.NotEqual(scope.Window.Id.ToString(), broken.WindowId);
        PaneInfo promoted = await mcp.Capabilities.GetPaneInfoAsync(moved, token);
        Assert.Equal(broken.WindowId, promoted.WindowId);

        // The pane keeps its identity across the move, which is what makes it
        // safe to promote something already running.
        ActionResult joined = await mcp.Capabilities.JoinPaneAsync(
            moved, first, cancellationToken: token);
        Assert.Equal(scope.Window.Id.ToString(), joined.WindowId);
        Assert.Equal(
            scope.Window.Id.ToString(),
            (await mcp.Capabilities.GetPaneInfoAsync(moved, token)).WindowId);

        // tmux does not break the only pane out of its window: 3.7 answers with
        // the id the caller already had, and 3.3a prints no id and fails. The
        // pane already has that window to itself either way.
        // Joining into a synchronized window enrols the pane in its input
        // cohort, which changes the blast radius of every later send_keys
        // there. Said only when it is true.
        Assert.DoesNotContain("synchronizes input", joined.Changed, StringComparison.Ordinal);
        await mcp.Capabilities.SetSynchronizePanesAsync(
            true, scope.Window.Id.ToString(), cancellationToken: token);
        ActionResult outsider = await mcp.Capabilities.CreateWindowAsync(
            scope.Session.Id.ToString(), cancellationToken: token);
        ActionResult enrolled = await mcp.Capabilities.JoinPaneAsync(
            outsider.PaneId!, first, cancellationToken: token);
        Assert.Contains("synchronizes input", enrolled.Changed, StringComparison.Ordinal);
        await mcp.Capabilities.SetSynchronizePanesAsync(
            false, scope.Window.Id.ToString(), cancellationToken: token);

        ActionResult solo = await mcp.Capabilities.CreateSessionAsync(
            "solo", cancellationToken: token);
        McpException already = await Assert.ThrowsAsync<McpException>(
            () => mcp.Capabilities.BreakPaneAsync(solo.PaneId!, cancellationToken: token));
        Assert.Contains("already the only pane", already.Message, StringComparison.Ordinal);

        McpException itself = await Assert.ThrowsAsync<McpException>(
            () => mcp.Capabilities.JoinPaneAsync(moved, moved, cancellationToken: token));
        Assert.Contains("itself", itself.Message, StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_run_reports_what_the_command_printed_and_not_the_command()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string pane = scope.Pane.Id.ToString();

        // A shell echoes what is pasted into it, and a multi-line command
        // echoes as several lines carrying none of this server's markers, so
        // the caller read its own command back as output — prompt, subshell
        // paren and continuation lines included.
        RunResult many = await mcp.Write.RunAsync(
            "for i in 1 2 3\ndo\n  echo \"line $i\"\ndone",
            pane,
            timeoutSeconds: 20,
            cancellationToken: token);
        Assert.Equal(0, many.ExitStatus);
        Assert.Equal(
            ["line 1", "line 2", "line 3"],
            many.Output.Lines.Where(line => line.StartsWith("line ", StringComparison.Ordinal)));
        Assert.DoesNotContain(
            many.Output.Lines,
            line => line.Contains("for i in", StringComparison.Ordinal));

        // A command that prints nothing answers nothing, rather than two lines
        // a caller cannot tell from output.
        RunResult silent = await mcp.Write.RunAsync(
            "true", pane, timeoutSeconds: 20, cancellationToken: token);
        Assert.Equal(0, silent.ExitStatus);
        Assert.Empty(silent.Output.Lines);

        // A pane held by something that re-emits its input cannot be made to
        // look like a run that started. awk printing the last field of every
        // line turned the payload's own echo into a bare marker line, so the
        // marker is assembled from halves the payload never spells together.
        // awk runs under a shell that cannot exec it away (the trailing `:`),
        // so the pane's foreground command stays a shell whether or not awk has
        // started by the time the run checks it; otherwise a slow runner sees
        // awk in front and refuses the pane before the payload is typed.
        ActionResult held = await mcp.Capabilities.SplitWindowAsync(
            pane, cancellationToken: token);
        await mcp.WaitForShellsAsync(token, held.PaneId!);
        await mcp.Write.SendKeysAsync(
            "sh -c \"awk '{print \\$NF}'; :\"", held.PaneId, enter: true, cancellationToken: token);
        RunResult never = await mcp.Write.RunAsync(
            "echo x", held.PaneId, timeoutSeconds: 4, cancellationToken: token);
        Assert.True(never.TimedOut);
        Assert.False(never.Started);
    }

    [UnixFact]
    public async Task A_run_reports_no_prompt_the_shell_drew_after_the_command()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string pane = scope.Pane.Id.ToString();

        // A pane's own shell decides this: CI runs bash, whose default prompt
        // carries the working directory and so wraps once the path is deep,
        // while a developer machine may run a shell this never reproduces on.
        // Pin both the shell and the prompt rather than inheriting either.
        // It is bash and not sh because only bash is guaranteed to take PS1
        // from the environment under --norc. Were it absent the shell would
        // exit and the runs below would time out, which fails loudly.
        const string tail = "ionTests/bin/Release/net10.0$";
        string longPrompt = "runner@runnervmejwal:~/work/libtmux-dotnet/libtmux-dotnet/"
            + "tests/LibTmux.IntegrationTests/bin/Release/net10.0$ ";
        await mcp.Write.SendKeysAsync(
            $"exec env PS1='{longPrompt}' bash --norc --noprofile -i",
            pane,
            enter: true,
            cancellationToken: token);

        // Wait for the prompt to be the one drawn, not merely echoed: a run
        // that started against the old short prompt would pass the assertions
        // below without proving anything.
        string? last = null;
        for (int attempt = 0; attempt < 100 && last?.EndsWith(tail, StringComparison.Ordinal) != true; attempt++)
        {
            await Task.Delay(100, token);
            CaptureResult seen = await mcp.Read.CapturePaneAsync(
                pane, includeHistory: true, cancellationToken: token);
            last = seen.Content.Lines.LastOrDefault(line => line.Length > 0);
        }

        Assert.EndsWith(tail, last);

        RunResult many = await mcp.Write.RunAsync(
            "for i in 1 2 3\ndo\n  echo \"line $i\"\ndone",
            pane,
            timeoutSeconds: 20,
            cancellationToken: token);
        Assert.Equal(["line 1", "line 2", "line 3"], many.Output.Lines);

        RunResult silent = await mcp.Write.RunAsync(
            "true", pane, timeoutSeconds: 20, cancellationToken: token);
        Assert.Equal(0, silent.ExitStatus);
        Assert.Empty(silent.Output.Lines);

        // A command whose last write has no trailing newline leaves the cursor
        // mid-row, so the end marker is printed from there.
        RunResult partial = await mcp.Write.RunAsync(
            "printf abc", pane, timeoutSeconds: 20, cancellationToken: token);
        Assert.Equal(["abc"], partial.Output.Lines);

        CaptureResult captured = await mcp.Read.CapturePaneAsync(
            pane, includeHistory: true, cancellationToken: token);
        Assert.DoesNotContain(captured.Content.Lines, l => l.Contains("lt_e_", StringComparison.Ordinal));
    }

    [UnixFact]
    public async Task A_run_leaves_none_of_its_own_bookkeeping_on_screen()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string pane = scope.Pane.Id.ToString();

        await mcp.Write.RunAsync("echo first", pane, timeoutSeconds: 20, cancellationToken: token);
        RunResult second = await mcp.Write.RunAsync(
            "echo second",
            pane,
            timeoutSeconds: 20,
            cancellationToken: token);

        // The shell echoes the rendezvous like anything else typed, and it
        // stays on screen. A later read must not show an earlier run's, or a
        // reader concludes the command printed tmux commands it never ran.
        Assert.DoesNotContain(second.Output.Lines, line => line.Contains("lt_r_", StringComparison.Ordinal));

        CaptureResult captured = await mcp.Read.CapturePaneAsync(
            pane,
            includeHistory: true,
            cancellationToken: token);
        Assert.DoesNotContain(captured.Content.Lines, line => line.Contains("lt_r_", StringComparison.Ordinal));
        Assert.DoesNotContain(captured.Content.Lines, line => line.Contains("@lt_s_", StringComparison.Ordinal));

        // The begin marker is spelled in halves in the payload, so the shell
        // echoes a five-digit form as well as the ten-digit one the command
        // prints. A scrubber anchored to the full length leaves the half on
        // screen, where every later read of the pane shows it.
        Assert.DoesNotContain(captured.Content.Lines, line => line.Contains("lt_b_", StringComparison.Ordinal));

        // And the price of catching it is not a caller's own text. Lowering
        // the digit minimum would have deleted this line from the output and
        // from every later read, reporting no loss in any of the three fields
        // that exist to report one.
        RunResult lookalike = await mcp.Write.RunAsync(
            "echo 'ref=lt_b_abcde note=matters'",
            pane,
            timeoutSeconds: 20,
            cancellationToken: token);
        Assert.Contains("ref=lt_b_abcde note=matters", lookalike.Output.Lines);
    }

    [UnixFact]
    public async Task Public_pane_run_source_line_is_hidden_from_later_mcp_capture()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);

        PaneRunResult run = await scope.Pane.RunAsync(
            "printf 'public-visible\\n'",
            TimeSpan.FromSeconds(10),
            cancellationToken: token);
        Assert.Equal(0, run.ExitStatus);

        CaptureResult captured = await mcp.Read.CapturePaneAsync(
            scope.Pane.Id.ToString(),
            includeHistory: true,
            cancellationToken: token);
        Assert.Contains("public-visible", captured.Content.Lines);
        Assert.DoesNotContain(captured.Content.Lines, line =>
            line.Contains("libtmux-run-", StringComparison.Ordinal));
    }

    [UnixFact]
    public async Task A_wide_prompt_does_not_swallow_what_the_command_printed()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string pane = scope.Pane.Id.ToString();

        // A prompt this wide leaves the run's own bookkeeping wrapping across
        // rows, which is the shape that made an earlier scrubber read one long
        // joined line as continued and take the next line with it. A macOS
        // runner reaches it without being asked: its hostname is 61 characters.
        await mcp.Write.SendKeysAsync(
            "PS1=$(printf 'x%.0s' $(seq 70))",
            pane,
            enter: true,
            cancellationToken: token);

        RunResult ran = await mcp.Write.RunAsync(
            "echo wide-prompt-marker",
            pane,
            timeoutSeconds: 20,
            cancellationToken: token);

        Assert.Equal(0, ran.ExitStatus);
        Assert.Contains(
            ran.Output.Lines,
            line => line.Contains("wide-prompt-marker", StringComparison.Ordinal));
        Assert.DoesNotContain(ran.Output.Lines, line => line.Contains("lt_r_", StringComparison.Ordinal));
    }

    [UnixFact]
    public async Task Tailing_answers_only_what_is_new()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string pane = scope.Pane.Id.ToString();

        // A first read establishes a position and spends nothing.
        TailResult start = await mcp.Read.TailPaneAsync(pane, cancellationToken: token);
        Assert.Empty(start.Content.Lines);
        Assert.False(start.LinesMissed);

        await mcp.Write.RunAsync("echo tail-one", pane, timeoutSeconds: 20, cancellationToken: token);
        TailResult first = await mcp.Read.TailPaneAsync(
            pane,
            start.Cursor,
            cancellationToken: token);
        Assert.Contains(first.Content.Lines, line => line.Contains("tail-one", StringComparison.Ordinal));

        // The same cursor advanced past that text, so asking again answers
        // nothing rather than the same lines a second time.
        TailResult again = await mcp.Read.TailPaneAsync(
            pane,
            first.Cursor,
            cancellationToken: token);
        Assert.DoesNotContain(again.Content.Lines, line => line.Contains("tail-one", StringComparison.Ordinal));
    }

    [UnixFact]
    public async Task A_cursor_from_another_pane_is_refused_rather_than_guessed_at()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);

        await Assert.ThrowsAsync<McpException>(
            () => mcp.Read.TailPaneAsync(
                scope.Pane.Id.ToString(),
                "not-a-cursor",
                cancellationToken: token));
    }

    [UnixFact]
    public async Task Waiting_ends_on_the_text_it_was_told_to_wait_for()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string channel = $"qa-ready-{Guid.NewGuid():N}";
        Window output = await scope.Session.CreateWindowAsync(
            new NewWindowRequest
            {
                Command = $"tmux wait-for {channel}; echo READY_MARKER; exec cat",
            },
            token);
        string pane = (await output.GetPanesAsync(token))[0].Id.ToString();

        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<WaitResult> waiting = mcp.Read.WaitForTextAsync(
            pane,
            ["READY_MARKER"],
            timeoutSeconds: 20,
            progress: new Progress<ProgressNotificationValue>(_ => ready.TrySetResult()),
            cancellationToken: token);
        await Task.WhenAny(ready.Task, waiting).WaitAsync(token);
        Assert.False(waiting.IsCompleted);
        await scope.Server.ExecuteCommandAsync(["wait-for", "-S", channel], token);
        WaitResult matched = await waiting;
        Assert.Equal(WaitOutcome.Matched, matched.Outcome);
        Assert.Equal("READY_MARKER", matched.MatchedPattern);
    }

    [UnixFact]
    public async Task An_unmodelled_key_fails_open_on_a_readline_redraw_of_pending_input()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);

        // A readline redraw needs a real line editor, which the scope's
        // default shell is not guaranteed to have.
        Window shell = await scope.Session.CreateWindowAsync(
            new NewWindowRequest { Command = "bash --norc --noprofile -i" },
            token);
        string pane = (await shell.GetPanesAsync(token))[0].Id.ToString();

        await mcp.Write.SendKeysAsync(
            "echo BASH_READY_MARKER",
            pane,
            enter: true,
            literal: true,
            cancellationToken: token);
        WaitResult ready = await mcp.Read.WaitForTextAsync(
            pane,
            ["BASH_READY_MARKER"],
            timeoutSeconds: 10,
            cancellationToken: token);

        // Whether the reply landed before or after the wait attached, either
        // outcome proves bash ran the command and is reading again.
        Assert.True(
            ready.Outcome is WaitOutcome.Matched or WaitOutcome.PresentAtEntry,
            $"Expected Matched or PresentAtEntry, got {ready.Outcome}.");

        string marker = $"QAMARK{Guid.NewGuid():N}"[..16];
        await mcp.Write.SendKeysAsync(
            $"echo {marker}",
            pane,
            enter: false,
            literal: true,
            cancellationToken: token);

        var waitingReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<WaitResult> waiting = mcp.Read.WaitForTextAsync(
            pane,
            [marker],
            timeoutSeconds: 2,
            progress: new Progress<ProgressNotificationValue>(_ => waitingReady.TrySetResult()),
            cancellationToken: token);

        // Ctrl-L is unmodelled, so it fails open (clears the pending line)
        // rather than keep discounting text this server can no longer vouch
        // for; readline's redraw of it then matches, the tolerated trade-off
        // in the echo contract's S6.
        await Task.WhenAny(waitingReady.Task, waiting).WaitAsync(token);
        Assert.False(waiting.IsCompleted);
        await mcp.Write.SendKeysAsync(
            "C-l",
            pane,
            literal: false,
            cancellationToken: token);

        WaitResult result = await waiting;
        Assert.True(
            result.Outcome == WaitOutcome.Matched,
            $"Expected redraw match, got {result.Outcome} after "
            + $"{result.ElapsedSeconds}s. Tail: {string.Join(" | ", result.Tail.Lines)}");
        Assert.Equal(marker, result.MatchedPattern);
    }

    [UnixFact]
    public async Task A_wait_that_finds_nothing_says_so_and_says_how_long_it_waited()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);

        WaitResult timedOut = await mcp.Read.WaitForTextAsync(
            scope.Pane.Id.ToString(),
            ["NEVER_APPEARS_ANYWHERE"],
            timeoutSeconds: 2,
            cancellationToken: token);

        Assert.Equal(WaitOutcome.Timeout, timedOut.Outcome);

        // An over-large request is lowered rather than refused, so the result
        // has to report what was actually used or the policy is invisible.
        Assert.Equal(2, timedOut.EffectiveTimeoutSeconds);
    }

    [UnixFact]
    public async Task An_over_large_timeout_is_lowered_to_the_ceiling()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create(new ServerPolicy
        {
            WaitCeiling = TimeSpan.FromSeconds(2),
        });
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);

        WaitResult capped = await mcp.Read.WaitForTextAsync(
            scope.Pane.Id.ToString(),
            ["NEVER_APPEARS_ANYWHERE"],
            timeoutSeconds: 600,
            cancellationToken: token);

        Assert.Equal(2, capped.EffectiveTimeoutSeconds);
    }

    [UnixFact]
    public async Task Searching_finds_a_pane_by_what_it_is_showing()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string pane = scope.Pane.Id.ToString();

        await mcp.Write.RunAsync(
            "echo NEEDLE_IN_PANE",
            pane,
            timeoutSeconds: 20,
            cancellationToken: token);

        SearchResult found = await mcp.Read.SearchPanesAsync(
            "NEEDLE_IN_PANE",
            cancellationToken: token);
        Assert.Contains(found.Panes, match => match.PaneId == pane);
    }

    [UnixFact]
    public async Task A_pattern_that_cannot_be_compiled_is_refused_before_it_runs()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);

        McpException bad = await Assert.ThrowsAsync<McpException>(
            () => mcp.Read.SearchPanesAsync("([unclosed", cancellationToken: token));
        Assert.Contains("regular expression", bad.Message, StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task Building_a_workspace_answers_the_ids_the_next_call_needs()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);

        ActionResult split = await mcp.Write.SplitPaneAsync(
            scope.Pane.Id.ToString(),
            PaneDirection.Below,
            cancellationToken: token);

        // The new pane's id comes back, so laying out a workspace does not
        // need a listing between every step.
        Assert.NotNull(split.PaneId);
        Assert.NotEqual(scope.Pane.Id.ToString(), split.PaneId);

        IReadOnlyList<PaneInfo> panes = await mcp.Read.ListPanesAsync(
            windowId: scope.Window.Id.ToString(),
            cancellationToken: token);
        Assert.Equal(2, panes.Count);
    }

    [UnixFact]
    public async Task Killing_removes_what_it_names_and_nothing_else()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);

        ActionResult split = await mcp.Write.SplitPaneAsync(
            scope.Pane.Id.ToString(),
            cancellationToken: token);
        await mcp.Capabilities.KillPaneAsync(split.PaneId!, cancellationToken: token);

        IReadOnlyList<PaneInfo> left = await mcp.Read.ListPanesAsync(
            windowId: scope.Window.Id.ToString(),
            cancellationToken: token);
        Assert.Single(left);
        Assert.Equal(scope.Pane.Id.ToString(), left[0].PaneId);
    }

    [UnixFact]
    public async Task A_snapshot_describes_the_cursor_and_the_text_together()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);

        PaneSnapshot snapshot = await mcp.Read.SnapshotPaneAsync(
            scope.Pane.Id.ToString(),
            cancellationToken: token);

        Assert.Equal(scope.Pane.Id.ToString(), snapshot.Pane.PaneId);
        Assert.NotNull(snapshot.CursorY);
        Assert.False(snapshot.AlternateScreen);
    }

    [UnixFact]
    public async Task A_capture_keeps_the_newest_lines_and_reports_the_rest()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string pane = scope.Pane.Id.ToString();

        await mcp.Write.RunAsync("seq 1 300", pane, timeoutSeconds: 30, cancellationToken: token);

        CaptureResult small = await mcp.Read.CapturePaneAsync(
            pane,
            includeHistory: true,
            maxLines: 10,
            cancellationToken: token);

        Assert.Equal(10, small.Content.Lines.Count);
        Assert.True(small.Content.Truncated);
        Assert.True(small.Content.DroppedLines > 0);

        // A terminal's newest line is the one that says what happened, so a
        // budget that kept the oldest would answer the wrong question.
        Assert.Contains(small.Content.Lines, line => line.Contains("300", StringComparison.Ordinal));
    }

    [UnixFact]
    public async Task The_environment_answers_names_and_withholds_credential_values()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);

        Server server = await mcp.Connection.GetAsync(cancellationToken: token);
        await server.Environment.SetAsync("LIBTMUX_PROBE_PLAIN", "plain-value", cancellationToken: token);
        await server.Environment.SetAsync("LIBTMUX_PROBE_API_KEY", "not-a-real-key", cancellationToken: token);

        IReadOnlyList<EnvironmentEntry> listed = await mcp.Read.ShowEnvironmentAsync(
            cancellationToken: token);

        // A listing is the easy call, so it is the one that must never carry a
        // value: the server environment is where exported API keys accumulate.
        Assert.All(listed, entry => Assert.Null(entry.Value));
        EnvironmentEntry plain = Assert.Single(listed, entry => entry.Name == "LIBTMUX_PROBE_PLAIN");
        Assert.True(plain.HasValue);
        Assert.True(plain.Withheld);

        IReadOnlyList<EnvironmentEntry> named = await mcp.Read.ShowEnvironmentAsync(
            "LIBTMUX_PROBE_PLAIN",
            cancellationToken: token);
        Assert.Equal("plain-value", Assert.Single(named).Value);

        IReadOnlyList<EnvironmentEntry> secret = await mcp.Read.ShowEnvironmentAsync(
            "LIBTMUX_PROBE_API_KEY",
            cancellationToken: token);
        EnvironmentEntry withheld = Assert.Single(secret);
        Assert.Null(withheld.Value);
        Assert.True(withheld.HasValue);
        Assert.True(withheld.Withheld);
    }

    [UnixFact]
    public async Task Server_info_stops_reporting_a_version_once_its_server_exits()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        TmuxTestFactory factory = new();
        TemporaryHierarchyScope scope = await factory.CreateHierarchyAsync(mcp.Options, token);

        // The connection accessor caches this materialized handle for the
        // life of the process, so this call is what plants the stale Version
        // the regression reads back below.
        TmuxServerInfo before = await mcp.Read.ServerInfoAsync(cancellationToken: token);
        Assert.NotNull(before.Version);
        Assert.Equal(1, before.SessionCount);

        await scope.DisposeAsync();

        // Version is captured once, at connect, so it must read null once
        // the server has exited rather than go on reporting the tmux that
        // ran it -- otherwise indistinguishable from a live, empty server.
        TmuxServerInfo after = await mcp.Read.ServerInfoAsync(cancellationToken: token);
        Assert.Null(after.Version);
        Assert.Equal(0, after.SessionCount);
        Assert.Equal(0, after.WindowCount);
        Assert.Equal(0, after.PaneCount);
    }

    [UnixFact]
    public async Task Server_info_names_a_path_selected_socket_by_its_path_not_a_name()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        TmuxTestOptions options = new(new ServerConnectionOptions
        {
            TmuxBinaryPath = raw.TmuxBinaryPath,
            SocketPath = raw.SocketPath,
            ConfigurationFile = "/dev/null",
        });
        await using McpToolFixture mcp = McpToolFixture.Create(options);

        // A path-selected socket has no -L name of its own, so SocketName
        // must read null rather than the path's file name: passed back as
        // socketName that would resolve a different, name-addressed socket.
        TmuxServerInfo info = await mcp.Read.ServerInfoAsync(cancellationToken: token);
        Assert.Null(info.SocketName);
        Assert.Equal(raw.SocketPath, info.SocketPath);
    }

    [UnixFact]
    public async Task List_sessions_excludes_this_servers_own_observation_from_attached()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await RawTmuxTestContext.SkipBelowControlClientAsync(token);
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string pane = scope.Pane.Id.ToString();

        Assert.False(Assert.Single(await mcp.Read.ListSessionsAsync(cancellationToken: token)).Attached);

        Task<WaitResult> waiting = mcp.Read.WaitForTextAsync(
            pane,
            ["NEVER_APPEARS_ANYWHERE"],
            timeoutSeconds: 5,
            cancellationToken: token);

        // Poll rather than sleep a fixed amount: the control client attaches
        // asynchronously, and this is the observable signal it is live.
        DateTimeOffset deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(5);
        while (!mcp.Activity.IsStreaming && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), token);
        }

        Assert.True(mcp.Activity.IsStreaming);

        // tmux counts this server's own wait_for_text control client the
        // same way it counts a human's, so a session must not read as
        // attached merely because an observation is in flight.
        SessionInfo duringWait = Assert.Single(
            await mcp.Read.ListSessionsAsync(cancellationToken: token));
        Assert.False(duringWait.Attached);

        WaitResult result = await waiting;
        Assert.Equal(WaitOutcome.Timeout, result.Outcome);
    }

    [UnixFact]
    public async Task An_empty_but_running_server_answers_zero_rather_than_refusing()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        Server setup = Server.Open(mcp.Options.ConnectionOptions);
        try
        {
            // The state between the last kill and the next create. tmux reaps a
            // server that holds nothing, so exit-empty off is what holds it in
            // the state a caller reaches by closing their last session.
            await setup.ExecuteCommandAsync(["new-session", "-d", "-s", "seed"], token);
            await setup.ExecuteCommandAsync(["set-option", "-s", "exit-empty", "off"], token);
            await setup.ExecuteCommandAsync(["kill-session", "-t", "seed"], token);

            TmuxServerInfo info = await mcp.Read.ServerInfoAsync(cancellationToken: token);
            Assert.Equal(0, info.SessionCount);
            Assert.Equal(0, info.WindowCount);
            Assert.Equal(0, info.PaneCount);

            // "Is anything running, and what am I talking to?" is the question
            // asked against an empty server, so the half that stays knowable
            // has to survive the zero counts.
            Assert.NotNull(info.Version);
            Assert.NotNull(info.SocketName);

            Assert.Empty(await mcp.Read.ListSessionsAsync(cancellationToken: token));
            Assert.Empty(await mcp.Read.ListWindowsAsync(cancellationToken: token));
            Assert.Empty(await mcp.Read.ListPanesAsync(cancellationToken: token));

            // tmux refuses a server-wide listing here with "no current target",
            // which must not reach a caller as a raw command failure.
            McpException absent = await Assert.ThrowsAsync<McpException>(
                () => mcp.Read.CapturePaneAsync(cancellationToken: token));
            Assert.Contains("create_session", absent.Message, StringComparison.Ordinal);
        }
        finally
        {
            await setup.ExecuteCommandAsync(["kill-server"], token);
        }
    }

    [UnixFact]
    public async Task The_caller_pane_is_only_recognised_on_its_own_socket()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string pane = scope.Pane.Id.ToString();

        Server server = await mcp.Connection.GetAsync(cancellationToken: token);
        TmuxCommandResult where = await server.ExecuteCommandAsync(
            ["display-message", "-p", "#{socket_path}"],
            token);
        string socketPath = where.StandardOutputLines[0];

        string? priorServer = System.Environment.GetEnvironmentVariable("TMUX");
        string? priorPane = System.Environment.GetEnvironmentVariable("TMUX_PANE");
        try
        {
            System.Environment.SetEnvironmentVariable("TMUX_PANE", pane);

            System.Environment.SetEnvironmentVariable("TMUX", $"{socketPath},1,0");
            Assert.True((await mcp.Read.ListPanesAsync(cancellationToken: token))
                .Single(each => each.PaneId == pane).IsCaller);
            Assert.Null((await mcp.Read.ServerInfoAsync(cancellationToken: token))
                .CallerPaneSocket);

            // tmux numbers panes per server, so the same id on another socket
            // is an unrelated pane. Believing it would mark a scratch pane as
            // the terminal the conversation runs through.
            System.Environment.SetEnvironmentVariable("TMUX", "/tmp/tmux-1000/not-this-one,1,0");
            Assert.False((await mcp.Read.ListPanesAsync(cancellationToken: token))
                .Single(each => each.PaneId == pane).IsCaller);

            TmuxServerInfo info = await mcp.Read.ServerInfoAsync(cancellationToken: token);
            Assert.Null(info.CallerPaneId);

            // A bare null reads as "could not determine". Naming the socket the
            // caller is actually on says the stronger and more useful thing:
            // no listing from this server can ever contain that pane.
            Assert.Equal("/tmp/tmux-1000/not-this-one", info.CallerPaneSocket);
        }
        finally
        {
            System.Environment.SetEnvironmentVariable("TMUX", priorServer);
            System.Environment.SetEnvironmentVariable("TMUX_PANE", priorPane);
        }
    }

    [UnixFact]
    public async Task Replacing_a_window_answers_to_the_teardown_gate()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create(
            registry: CapabilityRegistry.Select(CapabilitySelection.WithoutTeardown));
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);

        // move-window -k kills whatever holds the destination index, so the
        // default toolset could destroy a window without kill_window.
        McpException refused = await Assert.ThrowsAsync<McpException>(
            () => mcp.Capabilities.MoveWindowAsync(
                scope.Window.Id.ToString(),
                destination: "0",
                replaceExisting: true,
                cancellationToken: token));
        Assert.Contains("kill_window", refused.Message, StringComparison.Ordinal);
        Assert.Contains("teardown", refused.Message, StringComparison.Ordinal);

        // The move itself stays available without teardown.
        ActionResult moved = await mcp.Capabilities.MoveWindowAsync(
            scope.Window.Id.ToString(),
            cancellationToken: token);
        Assert.Contains("Moved window", moved.Changed, StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_spawn_says_where_it_landed_when_tmux_ignored_the_directory()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);

        // tmux does not refuse a directory it cannot enter; it falls back to
        // HOME and reports success, so the caller has to be told.
        ActionResult missing = await mcp.Write.CreateWindowAsync(
            scope.Session.Id.ToString(),
            startDirectory: "/nonexistent-libtmux-probe",
            cancellationToken: token);
        Assert.Contains("It started in ", missing.Changed, StringComparison.Ordinal);

        // The same directory spelled with . and .. segments is still honoured.
        ActionResult honoured = await mcp.Write.CreateWindowAsync(
            scope.Session.Id.ToString(),
            startDirectory: "/tmp/../tmp/./",
            cancellationToken: token);
        Assert.Equal("Created window ", honoured.Changed[..15]);
        Assert.DoesNotContain("It started in", honoured.Changed, StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_start_directory_is_judged_by_the_rule_tmux_applies_and_not_by_where_the_pane_is_yet()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        Server server = await mcp.Connection.GetAsync(cancellationToken: token);
        string home = (await server.ExecuteCommandAsync(["show-environment", "-g", "HOME"], token))
            .StandardOutputLines.Single()["HOME=".Length..];
        DirectoryInfo enterable = Directory.CreateTempSubdirectory("ltm-start-");
        DirectoryInfo sealedOff = Directory.CreateTempSubdirectory("ltm-sealed-");
        try
        {
            File.SetUnixFileMode(sealedOff.FullName, UnixFileMode.None);

            // The pane is somewhere else, as a pane read part way through its
            // start is; a directory it could enter is still honoured.
            Assert.Equal(string.Empty, await TmuxTargets.StartDirectoryNoteAsync(scope.Pane, enterable.FullName, token));

            // One it cannot enter falls back to HOME, however the pane reads,
            // except on tmux 3.3 and 3.3a, which keep the server's directory.
            TmuxVersion version = server.Version ?? throw new InvalidOperationException("tmux version unknown");
            string fallback = !version.IsAtLeast(TmuxVersion.Parse("3.4"))
                ? "It started in the tmux server's working directory;"
                : $"It started in {home};";
            string missing = await TmuxTargets.StartDirectoryNoteAsync(scope.Pane, "/nonexistent-libtmux-probe", token);
            Assert.Contains(fallback, missing, StringComparison.Ordinal);
            if (Environment.UserName != "root")
            {
                Assert.Contains(
                    fallback,
                    await TmuxTargets.StartDirectoryNoteAsync(scope.Pane, sealedOff.FullName, token),
                    StringComparison.Ordinal);
            }
        }
        finally
        {
            File.SetUnixFileMode(sealedOff.FullName, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            enterable.Delete();
            sealedOff.Delete();
        }
    }

    [UnixFact]
    public async Task The_test_pane_is_handed_over_only_once_its_shell_has_started()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;

        // A control: an ordinary shell is the pane's command when it is handed
        // over. tmux names the binary, and macOS /bin/sh is bash.
        string[] shells = ["sh", "bash"];
        await using (McpToolFixture plain = McpToolFixture.Create())
        {
            await using TemporaryHierarchyScope ready = await plain.CreateReadyHierarchyAsync(token);
            Assert.Contains(await TmuxTargets.DisplayAsync(ready.Pane, "#{pane_current_command}", token), shells);
        }

        // A shell whose startup runs another command until it is released, as a
        // login profile runs locale: the pane reads as that command until then.
        string directory = Directory.CreateTempSubdirectory("ltm-park-").FullName;
        string shell = Path.Combine(directory, "parked-shell");
        string release = Path.Combine(directory, "release");
        try
        {
            using (System.Diagnostics.Process made = System.Diagnostics.Process.Start("mkfifo", release)!)
            {
                await made.WaitForExitAsync(token);
            }

            await TestExecutable.WriteAsync(
                shell,
                "#!/bin/sh\ncat < \"$LT_RELEASE\" > /dev/null\nexec /bin/sh \"$@\"\n",
                token);
            await using McpToolFixture slow = McpToolFixture.Create(childEnvironment: new Dictionary<string, string?>
            {
                ["SHELL"] = shell,
                ["LT_RELEASE"] = release,
                ["ENV"] = null,
                ["BASH_ENV"] = null,
            });

            // The pane is handed over only after the wait found it blank; that
            // is when the startup command is let go.
            int waited = 0;
            slow.WhenPaneHasNotDrawn = () =>
            {
                if (Interlocked.Exchange(ref waited, 1) == 0)
                {
                    File.WriteAllText(release, "go\n");
                }
            };
            await using TemporaryHierarchyScope scope = await slow.CreateReadyHierarchyAsync(token);
            Assert.Equal(1, Volatile.Read(ref waited));
            Assert.Contains(await TmuxTargets.DisplayAsync(scope.Pane, "#{pane_current_command}", token), shells);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [UnixFact]
    public async Task Every_declared_format_literalization_is_proven_to_bite()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        Server server = await mcp.Connection.GetAsync(cancellationToken: token);

        const string Injection = "INJ#{session_name}END";
        string root = Path.Combine(Path.GetTempPath(), $"ltm-fmt-{Guid.NewGuid():N}"[..24]);
        string literalDirectory = Path.Combine(root, Injection);
        Directory.CreateDirectory(literalDirectory);

        // A value tmux has not set yet prints as no line at all.
        async Task<string?> ReadAsync(string target, string format)
        {
            TmuxCommandResult read = await server.ExecuteCommandAsync(
                ["display-message", "-p", "-t", target, format],
                token);
            return read.StandardOutputLines.Count > 0 ? read.StandardOutputLines[0] : null;
        }

        // A pane that starts in a directory whose NAME contains a format is the
        // decisive proof: tmux can only chdir there if the request was never
        // expanded. An expanded one silently lands in HOME instead.
        async Task StartsInLiteralDirectoryAsync(Func<string, Task<ActionResult>> spawn)
        {
            ActionResult spawned = await spawn(literalDirectory);

            // Settled, not sampled. pane_current_path follows the process, and
            // a respawn under load is read part way through its chdir — the
            // answer is then an ancestor of the target, which looks exactly
            // like the fallback this proof exists to rule out.
            // By identity, not by spelling. macOS reaches its temporary
            // directory through a symlink, so a pane that chdir'd exactly
            // where it was asked reports the resolved name and never equals
            // the requested one.
            string? settled = await TmuxWait.UntilAsync(
                cancellation => ReadAsync(spawned.PaneId!, "#{pane_current_path}"),
                path => path is not null
                    && PaneInputEndpoint.SameDirectory(path, literalDirectory),
                TestBudget.Settle,
                TimeSpan.FromMilliseconds(20),
                token);
            Assert.True(
                settled is not null
                    && PaneInputEndpoint.SameDirectory(settled, literalDirectory),
                $"expected {literalDirectory}, settled in {settled}");
        }

        Dictionary<(string Tool, string Field), Func<Task>> proofs = new()
        {
            [("rename_session", "name")] = async () =>
            {
                await mcp.Capabilities.RenameSessionAsync(Injection, cancellationToken: token);
                Assert.Equal(Injection, await ReadAsync(scope.Session.Id.ToString(), "#{session_name}"));
            },
            [("rename_window", "name")] = async () =>
            {
                await mcp.Capabilities.RenameWindowAsync(Injection, cancellationToken: token);
                Assert.Equal(Injection, await ReadAsync(scope.Window.Id.ToString(), "#{window_name}"));
            },
            [("set_pane_title", "title")] = async () =>
            {
                await mcp.Capabilities.SetPaneTitleAsync(Injection, cancellationToken: token);
                Assert.Equal(Injection, await ReadAsync(scope.Pane.Id.ToString(), "#{pane_title}"));
            },
            [("create_session", "name")] = async () =>
            {
                ActionResult made = await mcp.Capabilities.CreateSessionAsync(
                    $"{Injection}-s", cancellationToken: token);
                Assert.Equal($"{Injection}-s", await ReadAsync(made.SessionId!, "#{session_name}"));
            },
            [("create_window", "name")] = async () =>
            {
                ActionResult made = await mcp.Capabilities.CreateWindowAsync(
                    scope.Session.Id.ToString(), $"{Injection}-w", cancellationToken: token);
                Assert.Equal($"{Injection}-w", await ReadAsync(made.WindowId!, "#{window_name}"));
            },
            [("create_session", "startDirectory")] = () => StartsInLiteralDirectoryAsync(
                directory => mcp.Capabilities.CreateSessionAsync(
                    null, directory, cancellationToken: token)),
            [("create_window", "startDirectory")] = () => StartsInLiteralDirectoryAsync(
                directory => mcp.Capabilities.CreateWindowAsync(
                    scope.Session.Id.ToString(), null, directory, cancellationToken: token)),
            [("split_window", "startDirectory")] = () => StartsInLiteralDirectoryAsync(
                directory => mcp.Capabilities.SplitWindowAsync(
                    scope.Pane.Id.ToString(), startDirectory: directory, cancellationToken: token)),
            [("respawn_pane", "startDirectory")] = () => StartsInLiteralDirectoryAsync(
                async directory =>
                {
                    ActionResult host = await mcp.Capabilities.SplitWindowAsync(
                        scope.Pane.Id.ToString(), cancellationToken: token);
                    return await mcp.Capabilities.RespawnPaneAsync(
                        host.PaneId, directory, killExistingProcess: true, cancellationToken: token);
                }),
            [("get_tmux_variables", "names")] = async () =>
            {
                // Validated rather than escaped: a name that is not a variable
                // name never reaches a format string at all.
                McpException refused = await Assert.ThrowsAsync<McpException>(
                    () => mcp.Capabilities.GetTmuxVariablesAsync(
                        [Injection], cancellationToken: token));
                Assert.Contains("session_name", refused.Message, StringComparison.Ordinal);
            },
        };

        try
        {
            // The capability model is the source of truth: a field that declares
            // a literalization without a proof here fails rather than shipping
            // an injection defence nobody ever exercised.
            Assert.Equal(
                CapabilityRegistry.Manifest
                    .SelectMany(tool => tool.InputLiteralization.Keys
                        .Select(field => $"{tool.Name}.{field}"))
                    .Order(StringComparer.Ordinal),
                proofs.Keys.Select(key => $"{key.Tool}.{key.Field}").Order(StringComparer.Ordinal));

            foreach (Func<Task> proof in proofs.Values)
            {
                await proof();
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [UnixFact]
    public async Task A_capture_never_carries_raw_terminal_control_bytes()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string pane = scope.Pane.Id.ToString();

        await mcp.Write.RunAsync(
            @"printf 'ESCPROBE_\033[31mRED\033[0m_END\n'",
            pane,
            timeoutSeconds: 20,
            cancellationToken: token);

        CaptureResult captured = await mcp.Read.CapturePaneAsync(
            pane,
            includeHistory: true,
            cancellationToken: token);

        // Pane text reaches a model's context. A capture that preserved escape
        // sequences would let anything running in a pane write terminal
        // control codes straight into it.
        Assert.Contains(
            captured.Content.Lines,
            line => line.Contains("ESCPROBE_", StringComparison.Ordinal)
                && line.Contains("RED", StringComparison.Ordinal));
        void HasNoControlBytes(IReadOnlyList<string> lines) =>
            Assert.All(lines, line => Assert.DoesNotContain('\u001b', line));

        HasNoControlBytes(captured.Content.Lines);

        // capture_pane builds its own request; snapshot_pane and capture_since
        // go through PaneReader, which builds a second one. Two constructions
        // of the same defence can drift, so both are pinned here.
        PaneSnapshot snapshot = await mcp.Read.SnapshotPaneAsync(
            pane,
            cancellationToken: token);
        HasNoControlBytes(snapshot.Content.Lines);

        TailResult baseline = await mcp.Read.TailPaneAsync(pane, cancellationToken: token);
        HasNoControlBytes(baseline.Content.Lines);

        await mcp.Write.RunAsync(
            @"printf 'DELTAPROBE_\033[35mMAG\033[0m_END\n'",
            pane,
            timeoutSeconds: 20,
            cancellationToken: token);
        TailResult delta = await mcp.Read.TailPaneAsync(
            pane,
            baseline.Cursor,
            cancellationToken: token);

        // A delta returning nothing would also contain no control bytes, so
        // the new text has to be present for this to mean anything.
        Assert.Contains(
            delta.Content.Lines,
            line => line.Contains("DELTAPROBE_", StringComparison.Ordinal)
                && line.Contains("MAG", StringComparison.Ordinal));
        HasNoControlBytes(delta.Content.Lines);
    }

    [UnixFact]
    public async Task A_read_batch_holds_its_declared_bounds_and_its_declared_tools()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);

        ReadToolCall Listing() => new("list_sessions", null);
        Task<ReadToolBatchResult> RunAsync(int count) =>
            mcp.Capabilities.CallReadToolsBatchAsync(
                [.. Enumerable.Range(0, count).Select(_ => Listing())],
                cancellationToken: token);

        // Both sides of both bounds, because an off-by-one here either refuses
        // a legal batch or accepts an unbounded one.
        await Assert.ThrowsAsync<McpException>(() => RunAsync(0));
        Assert.Equal(1, (await RunAsync(1)).Succeeded);
        Assert.Equal(16, (await RunAsync(16)).Succeeded);
        await Assert.ThrowsAsync<McpException>(() => RunAsync(17));

        // Every tool the batch declares it can nest must actually dispatch.
        // A name in that set that the dispatcher rejects is a surface that
        // advertises more than it can do.
        ToolDefinition batch = CapabilityRegistry.All().ByName["call_read_tools_batch"];
        ReadToolBatchResult every = await mcp.Capabilities.CallReadToolsBatchAsync(
            [.. batch.NestedAuthority.Order(StringComparer.Ordinal)
                .Select(name => new ReadToolCall(name, null))],
            onError: "continue",
            cancellationToken: token);

        Assert.Equal(batch.NestedAuthority.Count, every.Results.Count);
        Assert.All(
            every.Results,
            result => Assert.DoesNotContain(
                "not an enabled batch-eligible inspect tool",
                result.Error ?? string.Empty,
                StringComparison.Ordinal));
    }

    [UnixFact]
    public async Task Every_declared_input_bound_is_enforced_on_both_sides()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string pane = scope.Pane.Id.ToString();

        static string Filler(int bytes) => new('a', bytes);
        static Task Refuses(Func<Task> call) => Assert.ThrowsAsync<McpException>(call);

        // A bound is only a bound if the value at the limit is accepted and
        // the next one is not. Half of that is a limit nobody can rely on.
        Task Wait(IReadOnlyList<string> patterns) =>
            mcp.Capabilities.WaitForTextAsync(pane, patterns, timeoutSeconds: 0.2, cancellationToken: token);

        await Wait([.. Enumerable.Repeat("zz", 32)]);
        await Refuses(() => Wait([.. Enumerable.Repeat("zz", 33)]));
        await Wait([Filler(999)]);
        await Refuses(() => Wait([Filler(1000)]));
        string[] totalPatternBoundary =
            [.. Enumerable.Repeat(Filler(999), 16), Filler(400)];
        await Wait(totalPatternBoundary);
        await Refuses(() => Wait([.. totalPatternBoundary, "z"]));

        Task Variables(int count) => mcp.Capabilities.GetTmuxVariablesAsync(
            [.. Enumerable.Repeat("session_name", count)], pane, cancellationToken: token);

        await Variables(1);
        await Variables(64);
        await Refuses(() => Variables(0));
        await Refuses(() => Variables(65));

        Task Keys(int steps, int delay) => mcp.Capabilities.SendKeysBatchAsync(
            [.. Enumerable.Range(0, steps).Select(_ =>
                new PaneInputOperation("", pane, DelayMilliseconds: delay))],
            cancellationToken: token);

        await Keys(64, 0);
        await Refuses(() => Keys(65, 0));
        await Refuses(() => Keys(1, 2001));

        await mcp.Capabilities.SearchPanesAsync(Filler(999), cancellationToken: token);
        await Refuses(() => mcp.Capabilities.SearchPanesAsync(
            Filler(1000), cancellationToken: token));

        await Refuses(() => mcp.Capabilities.WaitForChannelAsync(
            Filler(4097), cancellationToken: token));
    }

    [UnixFact]
    public async Task Every_enumerated_parameter_value_is_answerable()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string pane = scope.Pane.Id.ToString();

        // Driven off the enums themselves, so a value added later is swept
        // without anybody remembering to add it here.
        foreach (OptionScope level in Enum.GetValues<OptionScope>())
        {
            Assert.NotNull(await mcp.Capabilities.ShowOptionAsync(
                "history-limit", level, pane, cancellationToken: token));
            Assert.NotNull(await mcp.Capabilities.ShowHooksAsync(
                level, pane, cancellationToken: token));
        }

        HashSet<string> made = [];
        foreach (PaneDirection direction in Enum.GetValues<PaneDirection>())
        {
            ActionResult split = await mcp.Capabilities.SplitWindowAsync(
                pane, direction, cancellationToken: token);
            Assert.True(made.Add(split.PaneId!), $"{direction} reused a pane id");
        }

        foreach (bool history in (bool[])[false, true])
        {
            foreach (bool joined in (bool[])[false, true])
            {
                CaptureResult read = await mcp.Read.CapturePaneAsync(
                    pane,
                    includeHistory: history,
                    joinWrappedLines: joined,
                    cancellationToken: token);
                Assert.Equal(pane, read.PaneId);
            }
        }

        foreach (bool enter in (bool[])[false, true])
        {
            foreach (bool literal in (bool[])[false, true])
            {
                PaneInputResult sent = await mcp.Capabilities.SendKeysAsync(
                    literal ? "x" : "Escape",
                    pane,
                    enter: enter,
                    literal: literal,
                    cancellationToken: token);
                Assert.Contains(pane, sent.Changed, StringComparison.Ordinal);
            }
        }
    }

    [UnixFact]
    public async Task Modal_panes_refuse_input_without_reaching_the_workload()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string paneId = scope.Pane.Id.ToString();
        string marker = $"modal-input-{Guid.NewGuid():N}";

        await scope.Pane.EnterCopyModeAsync(cancellationToken: token);
        try
        {
            List<(string Tool, Exception? Error)> refusals = [];
            foreach ((string tool, Func<Task> call) in new (string, Func<Task>)[]
            {
                ("send_keys", async () => _ = await mcp.Capabilities.SendKeysAsync(
                    $"echo {marker}-send", paneId, enter: true, cancellationToken: token)),
                ("paste_text", async () => _ = await mcp.Capabilities.PasteTextAsync(
                    $"echo {marker}-paste\n", paneId, bracketed: false, cancellationToken: token)),
                ("run_shell_command", async () => _ = await mcp.Capabilities.RunShellCommandAsync(
                    $"echo {marker}-run", paneId, timeoutSeconds: 0.2, cancellationToken: token)),
            })
            {
                refusals.Add((tool, await Record.ExceptionAsync(call)));
            }

            PaneInputBatchResult batch = await mcp.Capabilities.SendKeysBatchAsync(
                [new PaneInputOperation($"echo {marker}-batch", paneId, Enter: true)],
                cancellationToken: token);

            foreach ((string tool, Exception? error) in refusals)
            {
                McpException refused = Assert.IsType<McpException>(error);
                Assert.Contains(tool, refused.Message, StringComparison.Ordinal);
                Assert.Contains(paneId, refused.Message, StringComparison.Ordinal);
                Assert.Contains("human-owned", refused.Message, StringComparison.Ordinal);
            }

            PaneInputOperationResult refusal = Assert.Single(batch.Results);
            Assert.False(refusal.Success);
            Assert.Contains("send_keys_batch", refusal.Error, StringComparison.Ordinal);
            Assert.Contains(paneId, refusal.Error, StringComparison.Ordinal);
            Assert.Contains("human-owned", refusal.Error, StringComparison.Ordinal);
            Assert.Contains("capture_pane", refusal.Error, StringComparison.Ordinal);
            Assert.Contains("snapshot_pane", refusal.Error, StringComparison.Ordinal);
            Assert.Contains("wait", refusal.Error, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("exit", refusal.Error, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("cancel", refusal.Error, StringComparison.OrdinalIgnoreCase);
            Pane fresh = await FreshPaneAsync(scope.Pane, token);
            Assert.Equal("1", fresh.RawFormatFields["pane_in_mode"]);
            await AssertMarkerAbsentAsync(mcp, paneId, marker, token);
        }
        finally
        {
            await scope.Pane.EnterCopyModeAsync(new CopyModeRequest { Cancel = true }, token);
        }
    }

    [UnixFact]
    public async Task Synchronized_input_refuses_when_a_sibling_is_human_owned()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string target = scope.Pane.Id.ToString();
        ActionResult split = await mcp.Capabilities.SplitWindowAsync(target, cancellationToken: token);
        string sibling = split.PaneId!;
        await mcp.WaitForShellsAsync(token, sibling);
        Server server = await mcp.Connection.GetAsync(cancellationToken: token);
        Pane modal = await TmuxTargets.PaneAsync(server, sibling, token);
        string marker = $"synchronized-modal-{Guid.NewGuid():N}";

        await mcp.Capabilities.SetSynchronizePanesAsync(
            true,
            scope.Window.Id.ToString(),
            token);
        await modal.EnterCopyModeAsync(cancellationToken: token);
        try
        {
            List<(string Tool, Exception? Error)> refusals = [];
            foreach ((string tool, Func<Task> call) in new (string, Func<Task>)[]
            {
                ("send_keys", async () => _ = await mcp.Capabilities.SendKeysAsync(
                    $"echo {marker}-send", target, enter: true, cancellationToken: token)),
                ("run_shell_command", async () => _ = await mcp.Capabilities.RunShellCommandAsync(
                    $"echo {marker}-run", target, timeoutSeconds: 0.2, cancellationToken: token)),
            })
            {
                refusals.Add((tool, await Record.ExceptionAsync(call)));
            }

            foreach ((string tool, Exception? error) in refusals)
            {
                McpException refused = Assert.IsType<McpException>(error);
                Assert.Contains(tool, refused.Message, StringComparison.Ordinal);
                Assert.Contains(sibling, refused.Message, StringComparison.Ordinal);
                Assert.Contains("human-owned", refused.Message, StringComparison.Ordinal);
            }

            await AssertMarkerAbsentAsync(mcp, target, marker, token);
            await AssertMarkerAbsentAsync(mcp, sibling, marker, token);
        }
        finally
        {
            await modal.EnterCopyModeAsync(new CopyModeRequest { Cancel = true }, token);
        }
    }

    [UnixFact]
    public async Task An_effective_on_pane_cohort_refuses_modal_members_before_input()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string source = scope.Pane.Id.ToString();
        ActionResult split = await mcp.Capabilities.SplitWindowAsync(source, cancellationToken: token);
        string peerId = split.PaneId!;
        Server server = await mcp.Connection.GetAsync(cancellationToken: token);
        Pane peer = await TmuxTargets.PaneAsync(server, peerId, token);
        string marker = $"effective-on-modal-{Guid.NewGuid():N}";
        string deliveredMarker = $"effective-on-delivered-{Guid.NewGuid():N}";

        await WaitForShellsAsync(mcp, token, source, peerId);
        _ = await scope.Window.Options.SetAsync(
            new SetOptionRequest("synchronize-panes", "off"), token);
        await SetPaneSynchronizationAsync(scope.Pane, "on", token);
        await SetPaneSynchronizationAsync(peer, "on", token);
        PaneInputResult delivered = await mcp.Capabilities.SendKeysAsync(
            $"echo {deliveredMarker}", source, enter: true, cancellationToken: token);
        Assert.Equal(new[] { source, peerId }.Order(StringComparer.Ordinal), delivered.TargetPaneIds);
        _ = await mcp.Capabilities.WaitForTextAsync(
            source, [deliveredMarker], timeoutSeconds: 5, cancellationToken: token);
        _ = await mcp.Capabilities.WaitForTextAsync(
            peerId, [deliveredMarker], timeoutSeconds: 5, cancellationToken: token);

        await peer.EnterCopyModeAsync(cancellationToken: token);
        try
        {
            List<(string Tool, Exception? Error)> refusals = [];
            foreach ((string tool, Func<Task> call) in new (string, Func<Task>)[]
            {
                ("send_keys", async () => _ = await mcp.Capabilities.SendKeysAsync(
                    $"echo {marker}-send", source, enter: true, cancellationToken: token)),
                ("run_shell_command", async () => _ = await mcp.Capabilities.RunShellCommandAsync(
                    $"echo {marker}-run", source, timeoutSeconds: 0.2, cancellationToken: token)),
            })
            {
                refusals.Add((tool, await Record.ExceptionAsync(call)));
            }

            PaneInputBatchResult batch = await mcp.Capabilities.SendKeysBatchAsync(
                [new PaneInputOperation($"echo {marker}-batch", source, Enter: true)],
                cancellationToken: token);

            foreach ((string tool, Exception? error) in refusals)
            {
                McpException refusal = Assert.IsType<McpException>(error);
                Assert.Contains(tool, refusal.Message, StringComparison.Ordinal);
                Assert.Contains(peerId, refusal.Message, StringComparison.Ordinal);
                Assert.Contains("human-owned", refusal.Message, StringComparison.Ordinal);
            }

            PaneInputOperationResult batchRefusal = Assert.Single(batch.Results);
            Assert.False(batchRefusal.Success);
            Assert.Contains("send_keys_batch", batchRefusal.Error, StringComparison.Ordinal);
            Assert.Contains(peerId, batchRefusal.Error, StringComparison.Ordinal);
            await AssertMarkerAbsentAsync(mcp, source, marker, token);
            await AssertMarkerAbsentAsync(mcp, peerId, marker, token);
            Pane freshPeer = await FreshPaneAsync(peer, token);
            Assert.Equal("1", freshPeer.RawFormatFields["pane_in_mode"]);
        }
        finally
        {
            await peer.EnterCopyModeAsync(new CopyModeRequest { Cancel = true }, token);
        }
    }

    [UnixFact]
    public async Task Pane_overrides_limit_input_to_the_source_effective_cohort()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string source = scope.Pane.Id.ToString();
        ActionResult split = await mcp.Capabilities.SplitWindowAsync(source, cancellationToken: token);
        string peerId = split.PaneId!;
        Server server = await mcp.Connection.GetAsync(cancellationToken: token);
        Pane peer = await TmuxTargets.PaneAsync(server, peerId, token);

        _ = await scope.Window.Options.SetAsync(
            new SetOptionRequest("synchronize-panes", "on"), token);

        await WaitForShellsAsync(mcp, token, source, peerId);
        await SetPaneSynchronizationAsync(scope.Pane, "on", token);
        await SetPaneSynchronizationAsync(peer, "off", token);
        await AssertSourceOnlyInputAsync("source-on-peer-off", source, peerId, mcp, token);

        await SetPaneSynchronizationAsync(scope.Pane, "off", token);
        await peer.Options.UnsetAsync(new UnsetOptionRequest("synchronize-panes"), token);
        await AssertSourceOnlyInputAsync("source-off-peer-on", source, peerId, mcp, token);
    }

    [UnixFact]
    public async Task Paste_text_remains_target_only_when_a_synchronized_sibling_is_human_owned()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string target = scope.Pane.Id.ToString();
        ActionResult split = await mcp.Capabilities.SplitWindowAsync(target, cancellationToken: token);
        string sibling = split.PaneId!;
        await mcp.WaitForShellsAsync(token, sibling);
        Server server = await mcp.Connection.GetAsync(cancellationToken: token);
        Pane modal = await TmuxTargets.PaneAsync(server, sibling, token);
        string marker = $"target-only-paste-{Guid.NewGuid():N}";

        _ = await scope.Window.Options.SetAsync(
            new SetOptionRequest("synchronize-panes", "off"), token);
        await SetPaneSynchronizationAsync(scope.Pane, "on", token);
        await SetPaneSynchronizationAsync(modal, "on", token);
        await modal.EnterCopyModeAsync(cancellationToken: token);
        try
        {
            _ = await mcp.Capabilities.PasteTextAsync(
                $"echo {marker}\n",
                target,
                bracketed: false,
                cancellationToken: token);

            CaptureResult captured = await mcp.Read.CapturePaneAsync(
                target,
                includeHistory: true,
                cancellationToken: token);
            Assert.Contains(captured.Content.Lines, line => line.Contains(marker, StringComparison.Ordinal));
            await AssertMarkerAbsentAsync(mcp, sibling, marker, token);
        }
        finally
        {
            await modal.EnterCopyModeAsync(new CopyModeRequest { Cancel = true }, token);
        }
    }

    [UnixFact]
    public async Task Batch_dispatch_rechecks_a_pane_that_enters_mode_after_preflight()
    {
        TmuxFeatureSupport.RequireControl();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpToolFixture mcp = McpToolFixture.Create();
        await using TemporaryHierarchyScope scope = await mcp.CreateReadyHierarchyAsync(token);
        string paneId = scope.Pane.Id.ToString();
        Server server = await mcp.Connection.GetAsync(cancellationToken: token);
        Pane preflight = await TmuxTargets.PaneAsync(server, paneId, token);
        Assert.Equal("0", preflight.RawFormatFields["pane_in_mode"]);

        await scope.Pane.EnterCopyModeAsync(cancellationToken: token);
        try
        {
            McpException refusal = await Assert.ThrowsAsync<McpException>(
                () => WriteTools.SendKeysToPaneAsync(
                    preflight,
                    "echo stale-snapshot-marker",
                    enter: true,
                    literal: true,
                    suppressHistory: false,
                    toolName: "send_keys_batch",
                    cancellationToken: token));

            Assert.Contains("send_keys_batch", refusal.Message, StringComparison.Ordinal);
            Assert.Contains(paneId, refusal.Message, StringComparison.Ordinal);
            Assert.Contains("human-owned", refusal.Message, StringComparison.Ordinal);
            Assert.Contains("capture_pane", refusal.Message, StringComparison.Ordinal);
            Assert.Contains("snapshot_pane", refusal.Message, StringComparison.Ordinal);
            Assert.Contains("wait", refusal.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("exit", refusal.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("cancel", refusal.Message, StringComparison.OrdinalIgnoreCase);
            await AssertMarkerAbsentAsync(mcp, paneId, "stale-snapshot-marker", token);
        }
        finally
        {
            await scope.Pane.EnterCopyModeAsync(new CopyModeRequest { Cancel = true }, token);
        }
    }

    private static async Task<Pane> FreshPaneAsync(Pane pane, CancellationToken cancellationToken) =>
        (await pane.Window.GetPanesAsync(cancellationToken).ConfigureAwait(false))
            .Single(candidate => candidate.Id == pane.Id);

    private static string? FindExecutable(string name)
    {
        string? path = System.Environment.GetEnvironmentVariable("PATH");
        return path?.Split(Path.PathSeparator)
            .Select(directory => Path.Combine(directory, name))
            .FirstOrDefault(File.Exists);
    }

    private static string ShellQuote(string value) =>
        $"'{value.Replace("'", "'\\''", StringComparison.Ordinal)}'";

    private static async Task SetPaneSynchronizationAsync(
        Pane pane,
        string value,
        CancellationToken cancellationToken) =>
        _ = await pane.Options.SetAsync(
            new SetOptionRequest("synchronize-panes", value), cancellationToken);

    private static async Task AssertSourceOnlyInputAsync(
        string name,
        string source,
        string peer,
        McpToolFixture mcp,
        CancellationToken cancellationToken)
    {
        string marker = $"{name}-{Guid.NewGuid():N}";
        PaneInputResult sent = await mcp.Capabilities.SendKeysAsync(
            $"echo {marker}", source, enter: true, cancellationToken: cancellationToken);
        Assert.Equal([source], sent.TargetPaneIds);
        _ = await mcp.Capabilities.WaitForTextAsync(
            source, [marker], timeoutSeconds: 5, cancellationToken: cancellationToken);
        await AssertMarkerAbsentAsync(mcp, peer, marker, cancellationToken);
    }

    // The input preflight reads each pane's running command twice and refuses
    // if it changed, as it does while a shell is still starting.
    private static Task WaitForShellsAsync(
        McpToolFixture mcp,
        CancellationToken cancellationToken,
        params string[] paneIds) =>
        mcp.WaitForShellsAsync(cancellationToken, paneIds);

    private static async Task AssertMarkerAbsentAsync(
        McpToolFixture mcp,
        string paneId,
        string marker,
        CancellationToken cancellationToken)
    {
        CaptureResult captured = await mcp.Read.CapturePaneAsync(
            paneId,
            includeHistory: true,
            cancellationToken: cancellationToken);
        Assert.DoesNotContain(
            captured.Content.Lines,
            line => line.Contains(marker, StringComparison.Ordinal));
    }
}
