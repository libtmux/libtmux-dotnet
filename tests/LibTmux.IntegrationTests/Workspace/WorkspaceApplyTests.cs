using System.Runtime.Versioning;
using LibTmux.IntegrationTests.Infrastructure;
using LibTmux.IntegrationTests.Transport;
using LibTmux.Testing;
using LibTmux.Workspace;

namespace LibTmux.IntegrationTests;

[UnsupportedOSPlatform("windows")]
public sealed class WorkspaceApplyTests
{
    [UnixFact]
    public async Task Window_option_staging_preserves_geometry_and_isolates_startup_input()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using TemporaryServerScope scope = await new TmuxTestFactory().CreateServerAsync(Options(), token);
        string nonce = $"workspace-options-{Guid.NewGuid():N}";
        string endpoint = $"{ShellQuote(scope.Server.ConnectionOptions.TmuxBinaryPath)} -L {ShellQuote(scope.Server.ConnectionOptions.SocketName!)}";
        string receiver = $"stty -echo; {endpoint} wait-for -S \"$LIBTMUX_WORKSPACE_READY\"; "
            + "while IFS= read -r line; do printf '%s\\n' \"$line\"; "
            + $"if [ \"$line\" = BARRIER ]; then {endpoint} wait-for -S \"{nonce}-$TMUX_PANE\"; fi; done";
        string document = System.Text.Json.JsonSerializer.Serialize(new
        {
            session_name = "staged",
            global_options = new Dictionary<string, string> { ["default-shell"] = "/bin/sh", ["default-command"] = receiver },
            windows = new[]
            {
                new
                {
                    layout = "main-horizontal",
                    options = new Dictionary<string, string> { ["main-pane-height"] = "5" },
                    options_after = new Dictionary<string, string> { ["synchronize-panes"] = "on" },
                    panes = new[] { new { shell_command = "LEFT" }, new { shell_command = "RIGHT" } },
                },
            },
        });
        WorkspaceBuilder builder = new(scope.Server);
        WorkspacePlan plan = await builder.PlanAsync(WorkspaceFile.Parse(document), new()
        {
            Readiness = WorkspaceReadiness.Cooperative,
            ReadinessTimeout = TimeSpan.FromSeconds(1),
        }, token);
        WorkspaceResult result = await builder.ApplyAsync(plan, token);
        IReadOnlyList<Pane> panes = await Assert.Single(result.Windows).GetPanesAsync(token);
        Assert.Equal(5, panes[0].Height);
        Assert.Equal("on", (await result.Windows[0].Options.GetAsync("synchronize-panes", token))?.Value.Raw);
        await using TmuxWaitChannel left = scope.Server.OpenWaitChannel($"{nonce}-{panes[0].Id}");
        await using TmuxWaitChannel right = scope.Server.OpenWaitChannel($"{nonce}-{panes[1].Id}");
        await panes[0].SendKeysAsync(new() { Text = "BARRIER", Literal = true, Enter = true }, token);
        Assert.True(await left.WaitAsync(TimeSpan.FromSeconds(1), token));
        Assert.True(await right.WaitAsync(TimeSpan.FromSeconds(1), token));
        IReadOnlyList<string> leftText = await panes[0].CaptureAsync(cancellationToken: token);
        IReadOnlyList<string> rightText = await panes[1].CaptureAsync(cancellationToken: token);
        Assert.Contains("LEFT", leftText);
        Assert.DoesNotContain("RIGHT", leftText);
        Assert.Contains("RIGHT", rightText);
        Assert.DoesNotContain("LEFT", rightText);
    }

    [UnixFact]
    public async Task Application_uses_reviewed_actions_and_native_created_identities()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using TemporaryServerScope scope = await new TmuxTestFactory().CreateServerAsync(Options(), token);
        WorkspaceFile workspace = new("planned", options: new Dictionary<string, string>
        {
            ["default-command"] = "exec /bin/cat",
            ["base-index"] = "4",
        }, windows:
        [
            new WorkspaceWindow("editor", focus: true, panes:
            [new WorkspacePane(options: new Dictionary<string, string> { ["@role"] = "editor" }), new WorkspacePane(focus: true)]),
            new WorkspaceWindow("worker"),
        ]);
        WorkspaceBuilder builder = new(scope.Server);
        WorkspacePlan plan = await builder.PlanAsync(workspace, cancellationToken: token);
        WorkspaceResult result = await builder.ApplyAsync(plan, token);

        Assert.Equal(plan.Actions, result.Journal.Select(outcome => outcome.Action));
        Assert.All(result.Journal, outcome => Assert.Equal(WorkspaceActionState.Completed, outcome.State));
        Assert.All(result.CompensationJournal, outcome => Assert.Equal(WorkspaceActionState.NotStarted, outcome.State));
        Assert.Equal([4, 5], result.Windows.Select(window => window.Index));
        Session captured = result.Session;
        Assert.Same(captured, result.Windows[0].Session);
        Assert.Equal(2, captured.Windows.Count);
        Assert.Equal(result.Windows[0].Id, captured.ActiveWindow.Value.Id);
        IReadOnlyList<Pane> panes = await result.Windows[0].GetPanesAsync(token);
        Assert.Equal(2, panes.Count);
        Assert.Equal("editor", (await panes[0].Options.GetAsync("@role", token))?.Value.Raw);
        Assert.Equal(panes[1].Id, (await result.Windows[0].RefreshAsync(token)).ActivePane.Value.Id);
        Assert.Equal(2, (await result.Session.GetWindowsAsync(token)).Count);
        Assert.Throws<NotSupportedException>(() => ((IList<WorkspaceActionOutcome>)result.Journal).Clear());
    }

    [UnixFact]
    public async Task Append_failure_compensates_only_created_placements()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using TemporaryServerScope scope = await new TmuxTestFactory().CreateServerAsync(Options(), token);
        Session existing = await scope.Server.CreateSessionAsync(new NewSessionRequest() { Name = "planned", Command = "exec /bin/cat" }, token);
        Window original = (await existing.GetWindowsAsync(token)).Single();
        WorkspaceFile workspace = WorkspaceFile.Parse("""
            session_name: planned
            global_options:
              '@workspace-global': kept
            windows:
              - panes:
                  - options:
                      libtmux-invalid-option: fail
            """);
        WorkspaceBuilder builder = new(scope.Server);
        WorkspacePlan plan = await builder.PlanAsync(workspace, new()
        {
            ExistingSession = WorkspaceExistingSession.Append,
            CompensateOnFailure = true,
        }, token);
        WorkspaceBuildException failure = await Assert.ThrowsAsync<WorkspaceBuildException>(() => builder.ApplyAsync(plan, token));

        Assert.NotNull(failure.PartialResult);
        Assert.Equal(existing.Id, failure.PartialResult.Session.Id);
        Assert.Equal(original.Id, (await existing.GetWindowsAsync(token)).Single().Id);
        Assert.Equal(plan.Actions, failure.Journal.Select(outcome => outcome.Action));
        Assert.Contains(failure.Journal, outcome => outcome.Action.Kind == WorkspaceActionKind.CreateWindow && outcome.State == WorkspaceActionState.Completed);
        WorkspaceActionOutcome rejected = Assert.Single(failure.Journal, outcome => outcome.Action.Kind == WorkspaceActionKind.SetOption
            && outcome.State == WorkspaceActionState.Failed);
        Assert.Equal(WorkspaceActionState.Failed, rejected.State);
        Assert.Equal(TmuxDispatchState.Dispatched, rejected.Dispatch);
        Assert.Same(failure.InnerException, rejected.Failure);
        Assert.NotEqual(TmuxDispatchState.NotDispatched, failure.Dispatch);
        Assert.Equal(WorkspaceActionState.Completed, Assert.Single(failure.CompensationJournal).State);
        Assert.Equal("kept", Assert.Single(await existing.Options.GetAsync(
            new GetOptionRequest("@workspace-global") { Scope = OptionScope.Session, Global = true }, token)).Value.Raw);
        Assert.DoesNotContain(failure.CompensationJournal, outcome => outcome.Action.Kind == WorkspaceActionKind.SetOption);
    }

    [Theory(Skip = "Requires a Unix process environment.", SkipType = typeof(UnixTestEnvironment), SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Acknowledged_bootstrap_is_compensated_when_its_first_readback_fails(bool replace)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        bool applying = false;
        bool failReadback = false;
        var readFailure = new LibTmuxException("The bootstrap readback failed.", TmuxDispatchState.NotDispatched);
        TmuxInterceptor interceptor = async (invocation, next, cancellation) =>
        {
            if (failReadback && invocation.Arguments.Contains("list-windows", StringComparer.Ordinal))
            {
                failReadback = false;
                throw readFailure;
            }
            TmuxCommandResult result = await next(cancellation);
            if (applying && invocation.Arguments.Contains("new-session", StringComparer.Ordinal))
                failReadback = true;
            return result;
        };
        await using TemporaryServerScope scope = await new TmuxTestFactory().CreateServerAsync(Options(interceptor), token);
        Session original = await scope.Server.CreateSessionAsync(new NewSessionRequest()
        {
            Name = replace ? "planned" : "anchor",
            Command = "exec /bin/cat",
        }, token);
        Window originalWindow = Assert.Single(await original.GetWindowsAsync(token));
        WorkspaceBuilder builder = new(scope.Server);
        WorkspacePlan plan = await builder.PlanAsync(new("planned", windows: [new WorkspaceWindow()]), new()
        {
            ExistingSession = replace ? WorkspaceExistingSession.Replace : WorkspaceExistingSession.Error,
            CompensateOnFailure = !replace,
        }, token);
        applying = true;
        WorkspaceBuildException failure = await Assert.ThrowsAsync<WorkspaceBuildException>(() => builder.ApplyAsync(plan, token));

        Assert.Same(readFailure, failure.InnerException);
        Assert.Contains(failure.Journal, outcome => outcome.Action.Kind == WorkspaceActionKind.CreateSession
            && outcome.State == WorkspaceActionState.Completed);
        string bootstrap = replace ? "keepalive-bootstrap" : "bootstrap";
        WorkspaceActionOutcome cleanup = Assert.Single(failure.CompensationJournal, outcome => outcome.Action.Target == bootstrap);
        Assert.Equal(WorkspaceActionState.Completed, cleanup.State);
        Assert.Equal(original.Id, Assert.Single(await scope.Server.GetSessionsAsync(token)).Id);
        Assert.Equal(originalWindow.Id, Assert.Single(await original.GetWindowsAsync(token)).Id);
    }

    [UnixFact]
    public async Task Reuse_is_inert_and_replacement_preserves_the_reviewed_daemon()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using TemporaryServerScope scope = await new TmuxTestFactory().CreateServerAsync(Options(), token);
        Session existing = await scope.Server.CreateSessionAsync(new NewSessionRequest() { Name = "planned", Command = "exec /bin/cat" }, token);
        WorkspaceFile declaration = new("planned", options: new Dictionary<string, string> { ["default-command"] = "exec /bin/cat" },
            windows: [new WorkspaceWindow("replacement")]);
        WorkspaceBuilder builder = new(scope.Server);
        WorkspacePlan reused = await builder.PlanAsync(declaration, new() { ExistingSession = WorkspaceExistingSession.Reuse }, token);
        WorkspaceResult reuse = await builder.ApplyAsync(reused, token);
        Assert.Equal(existing.Id, reuse.Session.Id);
        Assert.Empty(reuse.Windows);
        Assert.Equal(WorkspaceActionKind.ReuseSession, Assert.Single(reuse.Journal).Action.Kind);

        WorkspacePlan replace = await builder.PlanAsync(declaration, new() { ExistingSession = WorkspaceExistingSession.Replace }, token);
        WorkspaceResult replaced = await builder.ApplyAsync(replace, token);
        Assert.Equal(existing.Generation, replaced.Session.Generation);
        Assert.NotEqual(existing.Id, replaced.Session.Id);
        Assert.Equal(replaced.Session.Id, Assert.Single(await scope.Server.GetSessionsAsync(token)).Id);
        Assert.Equal("replacement", Assert.Single(replaced.Windows).Name);
    }

    [UnixFact]
    public async Task Changed_session_name_refuses_replacement_before_any_action()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using TemporaryServerScope scope = await new TmuxTestFactory().CreateServerAsync(Options(), token);
        Session existing = await scope.Server.CreateSessionAsync(new NewSessionRequest() { Name = "planned", Command = "exec /bin/cat" }, token);
        WorkspaceBuilder builder = new(scope.Server);
        WorkspacePlan plan = await builder.PlanAsync(new("planned", windows: [new WorkspaceWindow()]),
            new() { ExistingSession = WorkspaceExistingSession.Replace, CompensateOnFailure = true }, token);
        _ = await existing.RenameAsync("changed", token);
        WorkspaceBuildException failure = await Assert.ThrowsAsync<WorkspaceBuildException>(() => builder.ApplyAsync(plan, token));
        Assert.Equal(TmuxDispatchState.NotDispatched, failure.Dispatch);
        Assert.All(failure.Journal, outcome => Assert.Equal(WorkspaceActionState.NotStarted, outcome.State));
        Assert.Equal(existing.Id, Assert.Single(await scope.Server.GetSessionsAsync(token)).Id);
    }

    [UnixFact]
    public async Task Workspace_names_are_literal_and_conflicts_use_the_same_names()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using TemporaryServerScope scope = await new TmuxTestFactory().CreateServerAsync(Options(), token);
        await scope.Server.CreateSessionAsync(new NewSessionRequest() { Name = "anchor", Command = "exec /bin/cat" }, token);
        const string name = "workspace-#{session_name}-#[bold]-##[literal]";
        WorkspaceFile declaration = new(name,
            options: new Dictionary<string, string> { ["default-command"] = "exec /bin/cat" },
            windows: [new WorkspaceWindow(name)]);
        WorkspaceBuilder builder = new(scope.Server);
        WorkspacePlan plan = await builder.PlanAsync(declaration, cancellationToken: token);
        WorkspaceResult created = await builder.ApplyAsync(plan, token);

        Assert.Equal(name, created.Session.Name);
        Assert.Equal(name, Assert.Single(created.Windows).Name);
        WorkspacePlan reuse = await builder.PlanAsync(declaration, new() { ExistingSession = WorkspaceExistingSession.Reuse }, token);
        Assert.Equal(WorkspaceActionKind.ReuseSession, Assert.Single(reuse.Actions).Kind);
        WorkspaceBuildException conflict = await Assert.ThrowsAsync<WorkspaceBuildException>(() => builder.ApplyAsync(plan, token));
        Assert.Equal(TmuxDispatchState.NotDispatched, conflict.Dispatch);
        Assert.All(conflict.Journal, outcome => Assert.Equal(WorkspaceActionState.NotStarted, outcome.State));
    }

    [UnixFact]
    public async Task Unknown_creation_is_reported_without_name_based_compensation()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        bool loseReply = false;
        TmuxInterceptor interceptor = async (invocation, next, cancellation) =>
        {
            TmuxCommandResult result = await next(cancellation);
            if (loseReply && invocation.Arguments.Contains("new-session", StringComparer.Ordinal))
            {
                loseReply = false;
                throw new LibTmuxException("The creation reply was lost.", TmuxDispatchState.Unknown);
            }
            return result;
        };
        await using TemporaryServerScope scope = await new TmuxTestFactory().CreateServerAsync(Options(interceptor), token);
        WorkspaceBuilder builder = new(scope.Server);
        WorkspacePlan plan = await builder.PlanAsync(new("planned", windows: [new WorkspaceWindow()]),
            new() { CompensateOnFailure = true }, token);
        loseReply = true;
        WorkspaceBuildException failure = await Assert.ThrowsAsync<WorkspaceBuildException>(() => builder.ApplyAsync(plan, token));
        Assert.Null(failure.PartialResult);
        Assert.Equal(WorkspaceActionState.Unknown, failure.Journal[0].State);
        Assert.Equal(TmuxDispatchState.Unknown, failure.Dispatch);
        Assert.All(failure.CompensationJournal, outcome => Assert.Equal(WorkspaceActionState.NotStarted, outcome.State));
        Assert.Equal("planned", Assert.Single(await scope.Server.GetSessionsAsync(token)).Name);
    }

    [UnixFact]
    public async Task A_substituted_initial_pane_never_receives_workspace_input()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        Server? actor = null;
        Pane? foreign = null;
        bool swap = false;
        TmuxInterceptor interceptor = async (invocation, next, cancellation) =>
        {
            TmuxCommandResult result = await next(cancellation);
            if (swap && invocation.Arguments.Contains("new-window", StringComparer.Ordinal))
            {
                swap = false;
                Window created = (await actor!.GetWindowsAsync(cancellation)).Single(window => window.Name == "created");
                Pane initial = (await created.GetPanesAsync(cancellation)).Single();
                await initial.SwapAsync(new() { Target = foreign!.Id.ToString(), Detach = true }, cancellation);
            }
            return result;
        };
        TmuxTestOptions options = Options(interceptor);
        await using TemporaryServerScope scope = await new TmuxTestFactory().CreateServerAsync(options, token);
        actor = Server.Open(scope.Server.ConnectionOptions with { Interceptor = null });
        Session origin = await actor.CreateSessionAsync(new NewSessionRequest() { Name = "origin", Command = "exec /bin/cat" }, token);
        foreign = (await origin.GetPanesAsync(token)).Single();
        WorkspaceFile declaration = new("planned", options: new Dictionary<string, string> { ["default-command"] = "exec /bin/cat" },
            windows: [new WorkspaceWindow("created", panes: [new WorkspacePane(["must-not-send"])])]);
        WorkspaceBuilder builder = new(scope.Server);
        WorkspacePlan plan = await builder.PlanAsync(declaration, new() { CompensateOnFailure = true }, token);
        swap = true;
        WorkspaceBuildException failure = await Assert.ThrowsAsync<WorkspaceBuildException>(() => builder.ApplyAsync(plan, token));

        Assert.False(swap);
        Assert.Contains(failure.Journal, outcome => outcome.Action.Kind == WorkspaceActionKind.CaptureFirstPane && outcome.Failure is not null);
        Assert.All(failure.Journal.Where(outcome => outcome.Action.Kind == WorkspaceActionKind.SendText),
            outcome => Assert.Equal(WorkspaceActionState.NotStarted, outcome.State));
        Assert.Equal(foreign.Id, (await actor.GetPaneAsync(foreign.Id, token)).Id);
        Assert.Contains(failure.CompensationJournal, outcome => outcome.Action.Target == "window:0" && outcome.Failure is not null);
    }

    [UnixFact]
    public async Task Cleanup_refuses_a_foreign_pane_inserted_after_its_membership_read()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        Server? actor = null;
        Pane? foreign = null;
        bool insert = false;
        TmuxInterceptor interceptor = async (invocation, next, cancellation) =>
        {
            if (insert && invocation.Arguments.Contains("unlink-window", StringComparer.Ordinal))
            {
                insert = false;
                Window created = (await actor!.GetWindowsAsync(cancellation)).Single(window => window.Name == "created");
                Pane initial = (await created.GetPanesAsync(cancellation)).Single();
                await foreign!.MoveAsync(new(initial.Id.ToString()), cancellation);
            }
            return await next(cancellation);
        };
        await using TemporaryServerScope scope = await new TmuxTestFactory().CreateServerAsync(Options(interceptor), token);
        actor = Server.Open(scope.Server.ConnectionOptions with { Interceptor = null });
        Session existing = await actor.CreateSessionAsync(new NewSessionRequest() { Name = "planned", Command = "exec /bin/cat" }, token);
        Pane seed = (await existing.GetPanesAsync(token)).Single();
        foreign = await seed.SplitAsync(new() { Command = "exec /bin/cat" }, token);
        WorkspaceFile declaration = new("planned", windows:
        [new WorkspaceWindow("created", panes: [new WorkspacePane(options: new Dictionary<string, string> { ["libtmux-invalid-option"] = "fail" })])]);
        WorkspaceBuilder builder = new(scope.Server);
        WorkspacePlan plan = await builder.PlanAsync(declaration, new()
        {
            ExistingSession = WorkspaceExistingSession.Append,
            CompensateOnFailure = true,
        }, token);
        insert = true;
        WorkspaceBuildException failure = await Assert.ThrowsAsync<WorkspaceBuildException>(() => builder.ApplyAsync(plan, token));

        Assert.False(insert);
        Assert.NotNull(Assert.Single(failure.CompensationJournal).Failure);
        Assert.Equal(foreign.Id, (await actor.GetPaneAsync(foreign.Id, token)).Id);
        Assert.Equal(2, (await existing.GetWindowsAsync(token)).Count);
    }

    [UnixFact]
    public async Task Cooperative_startup_signals_before_wait_and_each_application_owns_fresh_channels()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using TemporaryServerScope scope = await new TmuxTestFactory().CreateServerAsync(Options(), token);
        Session existing = await scope.Server.CreateSessionAsync(new NewSessionRequest() { Name = "planned", Command = "exec /bin/cat" }, token);
        string binary = ShellQuote(RawTmuxTestContext.ConfiguredBinary);
        await existing.Options.SetAsync("default-command", $"{binary} wait-for -S \"$LIBTMUX_WORKSPACE_READY\"; exec /bin/cat", token);
        WorkspaceBuilder builder = new(scope.Server);
        WorkspacePlan plan = await builder.PlanAsync(new("planned", windows:
            [new WorkspaceWindow(panes: [new WorkspacePane(), new WorkspacePane()])]), new()
            {
                ExistingSession = WorkspaceExistingSession.Append,
                Readiness = WorkspaceReadiness.Cooperative,
                ReadinessTimeout = TimeSpan.FromSeconds(1),
            }, token);

        WorkspaceResult first = await builder.ApplyAsync(plan, token);
        WorkspaceResult second = await builder.ApplyAsync(plan, token);
        WorkspaceActionOutcome[] opens = [.. first.Journal.Concat(second.Journal)
            .Where(outcome => outcome.Action.Kind == WorkspaceActionKind.OpenReadinessChannel)];
        Assert.Equal(4, opens.Length);
        Assert.Equal(4, opens.Select(outcome => Assert.IsType<string>(outcome.Result)).Distinct(StringComparer.Ordinal).Count());
        Assert.All(first.Journal.Concat(second.Journal), outcome => Assert.Equal(WorkspaceActionState.Completed, outcome.State));
        Assert.NotEqual(first.Windows[0].Id, second.Windows[0].Id);
        Assert.Equal(3, (await existing.GetWindowsAsync(token)).Count);
    }

    [Theory(Skip = "Requires a Unix process environment.", SkipType = typeof(UnixTestEnvironment), SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Split_refuses_a_moved_source_and_retains_a_moved_result(bool moveSource)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        Server? actor = null;
        Pane? foreign = null;
        bool move = false;
        TmuxInterceptor interceptor = async (invocation, next, cancellation) =>
        {
            if (!move || !invocation.Arguments.Contains("split-window", StringComparer.Ordinal))
                return await next(cancellation);
            move = false;
            Window created = (await actor!.GetWindowsAsync(cancellation)).Single(window => window.Name == "created");
            Pane initial = (await created.GetPanesAsync(cancellation)).Single();
            if (moveSource)
                await initial.MoveAsync(new(foreign!.Id.ToString()), cancellation);
            TmuxCommandResult result = await next(cancellation);
            if (!moveSource)
            {
                Pane added = (await created.GetPanesAsync(cancellation)).Single(pane => pane.Id != initial.Id);
                await added.MoveAsync(new(foreign!.Id.ToString()), cancellation);
            }
            return result;
        };
        await using TemporaryServerScope scope = await new TmuxTestFactory().CreateServerAsync(Options(interceptor), token);
        actor = Server.Open(scope.Server.ConnectionOptions with { Interceptor = null });
        Session anchor = await actor.CreateSessionAsync(new NewSessionRequest() { Name = "anchor", Command = "exec /bin/cat" }, token);
        foreign = (await anchor.GetPanesAsync(token)).Single();
        WorkspaceBuilder builder = new(scope.Server);
        WorkspacePlan plan = await builder.PlanAsync(new("planned",
            options: new Dictionary<string, string> { ["default-command"] = "exec /bin/cat" },
            windows: [new WorkspaceWindow("created", panes: [new WorkspacePane(), new WorkspacePane()])]),
            new() { CompensateOnFailure = true }, token);
        move = true;
        WorkspaceBuildException failure = await Assert.ThrowsAsync<WorkspaceBuildException>(() => builder.ApplyAsync(plan, token));

        Assert.False(move);
        Assert.Equal(2, (await anchor.GetPanesAsync(token)).Count);
        WorkspaceActionOutcome split = Assert.Single(failure.Journal, outcome => outcome.Action.Kind == WorkspaceActionKind.SplitPane);
        Assert.NotNull(split.Failure);
        if (moveSource)
            Assert.Null(split.Result);
        else
        {
            Assert.Equal(WorkspaceActionState.Unknown, split.State);
            Pane made = Assert.IsType<Pane>(split.Result);
            Assert.Equal(foreign.Window.Id, made.Window.Id);
            Assert.Contains(await anchor.GetPanesAsync(token), pane => pane.Id == made.Id);
        }
    }

    [UnixFact]
    public async Task Cancellation_between_actions_leaves_the_next_action_not_started()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        using CancellationTokenSource application = CancellationTokenSource.CreateLinkedTokenSource(token);
        int creations = 0;
        TmuxInterceptor interceptor = (invocation, next, cancellation) =>
        {
            if (invocation.Arguments.Contains("wait-for", StringComparer.Ordinal)
                && !invocation.Arguments.Contains("-S", StringComparer.Ordinal))
                application.Cancel();
            if (invocation.Arguments.Contains("new-window", StringComparer.Ordinal))
                creations++;
            return next(cancellation);
        };
        await using TemporaryServerScope scope = await new TmuxTestFactory().CreateServerAsync(Options(interceptor), token);
        Session existing = await scope.Server.CreateSessionAsync(new NewSessionRequest() { Name = "planned", Command = "exec /bin/cat" }, token);
        Window original = Assert.Single(await existing.GetWindowsAsync(token));
        WorkspaceBuilder builder = new(scope.Server);
        WorkspacePlan plan = await builder.PlanAsync(new("planned", windows: [new WorkspaceWindow()]), new()
        {
            ExistingSession = WorkspaceExistingSession.Append,
            Readiness = WorkspaceReadiness.Cooperative,
            CompensateOnFailure = true,
        }, token);

        Task<WorkspaceResult> applying = builder.ApplyAsync(plan, application.Token);
        WorkspaceOperationCanceledException failure = await Assert.ThrowsAsync<WorkspaceOperationCanceledException>(() => applying);

        Assert.IsAssignableFrom<OperationCanceledException>(failure.InnerException);
        Assert.Equal(existing.Id, Assert.IsType<WorkspaceResult>(failure.PartialResult).Session.Id);
        Assert.Equal(TmuxDispatchState.Dispatched, failure.Dispatch);
        Assert.Equal(WorkspaceActionKind.OpenReadinessChannel, failure.Journal[0].Action.Kind);
        Assert.Equal(WorkspaceActionState.Completed, failure.Journal[0].State);
        Assert.Equal(0, creations);
        Assert.All(failure.Journal.Skip(1), outcome => Assert.Equal(WorkspaceActionState.NotStarted, outcome.State));
        Assert.Equal(WorkspaceActionState.Completed, Assert.Single(failure.CompensationJournal,
            outcome => outcome.Action.Kind == WorkspaceActionKind.CloseReadinessChannel).State);
        Assert.Equal(original.Id, Assert.Single(await existing.GetWindowsAsync(token)).Id);
        Assert.Equal(application.Token, failure.CancellationToken);
        Assert.True(applying.IsCanceled);
    }

    [Theory(Skip = "Requires a Unix process environment.", SkipType = typeof(UnixTestEnvironment), SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Native_action_cancellation_preserves_dispatch_and_caller_classification(
        bool callerCancelled, bool callerCancelledDuringCleanup)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        using CancellationTokenSource application = CancellationTokenSource.CreateLinkedTokenSource(token);
        using CancellationTokenSource native = CancellationTokenSource.CreateLinkedTokenSource(application.Token);
        var operation = new TmuxOperationCanceledException("Injected native cancellation.", native.Token,
            commandMayHaveExecuted: true, clientProcessId: 123);
        int cleanupCancellations = 0;
        TmuxInterceptor interceptor = (invocation, next, cancellation) =>
        {
            if (callerCancelledDuringCleanup
                && invocation.Arguments.Contains("wait-for", StringComparer.Ordinal)
                && invocation.Arguments.Contains("-S", StringComparer.Ordinal))
            {
                Assert.True(native.IsCancellationRequested);
                Assert.False(application.IsCancellationRequested);
                Assert.NotEqual(application.Token, cancellation);
                cleanupCancellations++;
                application.Cancel();
            }
            if (!invocation.Arguments.Contains("new-window", StringComparer.Ordinal))
                return next(cancellation);
            if (callerCancelled)
                application.Cancel();
            else
                native.Cancel();
            return Task.FromException<TmuxCommandResult>(operation);
        };
        await using TemporaryServerScope scope = await new TmuxTestFactory().CreateServerAsync(Options(interceptor), token);
        Session existing = await scope.Server.CreateSessionAsync(new NewSessionRequest() { Name = "planned", Command = "exec /bin/cat" }, token);
        Window original = Assert.Single(await existing.GetWindowsAsync(token));
        WorkspaceBuilder builder = new(scope.Server);
        WorkspacePlan plan = await builder.PlanAsync(new("planned", windows: [new WorkspaceWindow()]), new()
        {
            ExistingSession = WorkspaceExistingSession.Append,
            Readiness = callerCancelledDuringCleanup ? WorkspaceReadiness.Cooperative : WorkspaceReadiness.Immediate,
            CompensateOnFailure = true,
        }, token);

        Task<WorkspaceResult> applying = builder.ApplyAsync(plan, application.Token);
        Exception? observed = await Record.ExceptionAsync(() => applying);
        IReadOnlyList<WorkspaceActionOutcome> journal;
        IReadOnlyList<WorkspaceActionOutcome> cleanup;
        if (callerCancelled)
        {
            WorkspaceOperationCanceledException failure = Assert.IsType<WorkspaceOperationCanceledException>(observed);
            Assert.Equal(application.Token, failure.CancellationToken);
            Assert.Equal(TmuxDispatchState.Unknown, failure.Dispatch);
            Assert.Equal(existing.Id, Assert.IsType<WorkspaceResult>(failure.PartialResult).Session.Id);
            Assert.True(applying.IsCanceled);
            journal = failure.Journal;
            cleanup = failure.CompensationJournal;
        }
        else
        {
            WorkspaceBuildException failure = Assert.IsType<WorkspaceBuildException>(observed);
            Assert.Equal(callerCancelledDuringCleanup, application.IsCancellationRequested);
            Assert.Equal(TmuxDispatchState.Unknown, failure.Dispatch);
            Assert.Equal(existing.Id, Assert.IsType<WorkspaceResult>(failure.PartialResult).Session.Id);
            Assert.True(applying.IsFaulted);
            journal = failure.Journal;
            cleanup = failure.CompensationJournal;
        }
        Assert.Same(operation, observed!.InnerException);
        Assert.True(native.IsCancellationRequested);
        WorkspaceActionOutcome interrupted = Assert.Single(journal,
            outcome => outcome.Action.Kind == WorkspaceActionKind.CreateWindow);
        Assert.Equal(WorkspaceActionState.Unknown, interrupted.State);
        Assert.Equal(TmuxDispatchState.Unknown, interrupted.Dispatch);
        Assert.Same(operation, interrupted.Failure);
        Assert.All(journal.SkipWhile(outcome => !ReferenceEquals(outcome, interrupted)).Skip(1),
            outcome => Assert.Equal(WorkspaceActionState.NotStarted, outcome.State));
        Assert.Equal(callerCancelledDuringCleanup ? 1 : 0, cleanupCancellations);
        if (callerCancelledDuringCleanup)
            Assert.Equal(WorkspaceActionState.Completed, Assert.Single(cleanup,
                outcome => outcome.Action.Kind == WorkspaceActionKind.CloseReadinessChannel).State);
        Assert.All(cleanup.Where(outcome => outcome.Action.Kind != WorkspaceActionKind.CloseReadinessChannel),
            outcome => Assert.Equal(WorkspaceActionState.NotStarted, outcome.State));
        Assert.Equal(original.Id, Assert.Single(await existing.GetWindowsAsync(token)).Id);
    }

    [UnixFact]
    public async Task Missing_cooperative_signal_sends_no_input_and_cleans_owned_resources()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using TemporaryServerScope scope = await new TmuxTestFactory().CreateServerAsync(Options(), token);
        Session anchor = await scope.Server.CreateSessionAsync(new NewSessionRequest() { Name = "anchor", Command = "exec /bin/cat" }, token);
        WorkspaceBuilder builder = new(scope.Server);
        WorkspacePlan plan = await builder.PlanAsync(new("planned",
            options: new Dictionary<string, string> { ["default-command"] = "exec /bin/cat" },
            windows: [new WorkspaceWindow(panes: [new WorkspacePane(["must-not-send"])])]), new()
            {
                Readiness = WorkspaceReadiness.Cooperative,
                ReadinessTimeout = TimeSpan.FromMilliseconds(100),
                CompensateOnFailure = true,
            }, token);
        WorkspaceBuildException failure = await Assert.ThrowsAsync<WorkspaceBuildException>(() => builder.ApplyAsync(plan, token));

        Assert.IsType<TmuxWaitTimeoutException>(failure.InnerException);
        Assert.All(failure.Journal.Where(outcome => outcome.Action.Kind == WorkspaceActionKind.SendText),
            outcome => Assert.Equal(WorkspaceActionState.NotStarted, outcome.State));
        Assert.All(failure.CompensationJournal, outcome => Assert.Equal(WorkspaceActionState.Completed, outcome.State));
        Assert.Equal(anchor.Id, Assert.Single(await scope.Server.GetSessionsAsync(token)).Id);
    }

    [Theory(Skip = "Requires a Unix process environment.", SkipType = typeof(UnixTestEnvironment), SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData(0)]
    [InlineData(7)]
    public async Task Host_action_output_and_failure_are_retained_in_the_reviewed_journal(int exitCode)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        string directory = Directory.CreateTempSubdirectory("libtmux-workspace-host-journal-").FullName;
        try
        {
            string sessionDirectory = Path.Combine(directory, "session");
            string paneDirectory = Path.Combine(sessionDirectory, "pane");
            Directory.CreateDirectory(paneDirectory);
            await using TemporaryServerScope scope = await new TmuxTestFactory().CreateServerAsync(Options(), token);
            Session anchor = await scope.Server.CreateSessionAsync(new NewSessionRequest() { Name = "anchor", Command = "exec /bin/cat" }, token);
            Window anchorWindow = Assert.Single(await anchor.GetWindowsAsync(token));
            Dictionary<string, string> environment = new()
            {
                ["MARK"] = "declared",
                ["PATH"] = Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin:/bin",
                ["TMUX_BINARY"] = scope.Server.ConnectionOptions.TmuxBinaryPath,
                ["TMUX_SOCKET"] = Assert.IsType<string>(scope.Server.ConnectionOptions.SocketName),
            };
            if (Environment.GetEnvironmentVariable("TMUX_TMPDIR") is { Length: > 0 } socketDirectory)
                environment.Add("TMUX_TMPDIR", socketDirectory);
            WorkspaceFile declaration = new WorkspaceFile("planned", startDirectory: "session",
                options: new Dictionary<string, string> { ["default-command"] = "exec /bin/cat" },
                windows: [new WorkspaceWindow(panes: [new WorkspacePane(startDirectory: "pane")])],
                beforeScript: $"\"$TMUX_BINARY\" -L \"$TMUX_SOCKET\" has-session -t planned || "
                    + $"{{ printf 'planned session missing' >&2; exit 41; }}; "
                    + $"printf '%s:%s' \"$MARK\" \"$PWD\"; printf diagnostic >&2; exit {exitCode}")
                .WithDefaults(environment: environment).Resolve(directory);
            WorkspaceBuilder builder = new(scope.Server);
            WorkspacePlan plan = await builder.PlanAsync(declaration,
                new() { AllowHostScripts = true, CompensateOnFailure = true }, token);
            Assert.Equal(anchor.Id, Assert.Single(await scope.Server.GetSessionsAsync(token)).Id);
            int hostIndex = plan.Actions.ToList().FindIndex(action => action.Kind == WorkspaceActionKind.RunHostScript);
            Assert.True(hostIndex >= 0);
            IReadOnlyList<WorkspaceActionOutcome> journal;
            if (exitCode == 0)
            {
                WorkspaceResult result = await builder.ApplyAsync(plan, token);
                journal = result.Journal;
                Assert.All(journal, outcome => Assert.Equal(WorkspaceActionState.Completed, outcome.State));
                Assert.Equal(2, (await scope.Server.GetSessionsAsync(token)).Count);
            }
            else
            {
                WorkspaceBuildException failure = await Assert.ThrowsAsync<WorkspaceBuildException>(() => builder.ApplyAsync(plan, token));
                journal = failure.Journal;
                Assert.Equal("planned", Assert.IsType<WorkspaceResult>(failure.PartialResult).Session.Name);
                Assert.Equal(TmuxDispatchState.Unknown, failure.Dispatch);
                Assert.All(journal.Take(hostIndex), outcome => Assert.Equal(WorkspaceActionState.Completed, outcome.State));
                Assert.Equal(WorkspaceActionState.Unknown, journal[hostIndex].State);
                Assert.All(journal.Skip(hostIndex + 1), outcome => Assert.Equal(WorkspaceActionState.NotStarted, outcome.State));
                Assert.Equal(WorkspaceActionState.Completed, Assert.Single(failure.CompensationJournal,
                    outcome => outcome.Action.Target == "bootstrap").State);
                Assert.Equal(anchor.Id, Assert.Single(await scope.Server.GetSessionsAsync(token)).Id);
                Assert.Equal(anchorWindow.Id, Assert.Single(await anchor.GetWindowsAsync(token)).Id);
            }
            Assert.Same(plan.Actions[hostIndex], journal[hostIndex].Action);
            Assert.Equal(sessionDirectory,
                Assert.IsType<WorkspaceAction<WorkspaceHostCommand>>(plan.Actions[hostIndex]).Request.WorkingDirectory);
            WorkspaceHostResult host = Assert.IsType<WorkspaceHostResult>(journal[hostIndex].Result);
            Assert.True(host.Started);
            Assert.Equal(exitCode, host.ExitCode);
            Assert.Equal($"declared:{PhysicalPath.Resolve(sessionDirectory)}", host.StandardOutput);
            Assert.Equal("diagnostic", host.StandardError);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [UnixFact]
    public async Task Failed_channel_cleanup_preserves_the_readiness_cause_and_remote_uncertainty()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        TmuxInterceptor interceptor = async (invocation, next, cancellation) =>
        {
            if (invocation.Arguments.Contains("wait-for", StringComparer.Ordinal)
                && invocation.Arguments.Contains("-S", StringComparer.Ordinal))
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellation);
            return await next(cancellation);
        };
        await using TemporaryServerScope scope = await new TmuxTestFactory().CreateServerAsync(Options(interceptor), token);
        await scope.Server.CreateSessionAsync(new NewSessionRequest() { Name = "anchor", Command = "exec /bin/cat" }, token);
        WorkspaceBuilder builder = new(scope.Server);
        WorkspacePlan plan = await builder.PlanAsync(new("planned",
            options: new Dictionary<string, string> { ["default-command"] = "exec /bin/cat" },
            windows: [new WorkspaceWindow()]), new()
            {
                Readiness = WorkspaceReadiness.Cooperative,
                ReadinessTimeout = TimeSpan.FromMilliseconds(100),
                CleanupTimeout = TimeSpan.FromMilliseconds(100),
                CompensateOnFailure = true,
            }, token);
        WorkspaceBuildException failure = await Assert.ThrowsAsync<WorkspaceBuildException>(() => builder.ApplyAsync(plan, token));

        Assert.IsType<TmuxWaitTimeoutException>(failure.InnerException);
        WorkspaceActionOutcome close = Assert.Single(failure.CompensationJournal,
            outcome => outcome.Action.Kind == WorkspaceActionKind.CloseReadinessChannel);
        Assert.Equal(WorkspaceActionState.Unknown, close.State);
        Assert.Equal(TmuxDispatchState.Unknown, close.Dispatch);
        Assert.NotNull(close.Failure);
        Assert.All(failure.CompensationJournal.Where(outcome => outcome.Action.Kind == WorkspaceActionKind.UnlinkWindow),
            outcome => Assert.Equal(TmuxDispatchState.NotDispatched, outcome.Dispatch));
        Assert.Equal(2, (await scope.Server.GetSessionsAsync(token)).Count);
    }

    private static string ShellQuote(string value) => "'" + value.Replace("'", "'\\''", StringComparison.Ordinal) + "'";

    private static TmuxTestOptions Options(TmuxInterceptor? interceptor = null) => new(new ServerConnectionOptions
    {
        TmuxBinaryPath = RawTmuxTestContext.ConfiguredBinary,
        SocketName = $"ltwa-{Guid.NewGuid():N}"[..20],
        ConfigurationFile = "/dev/null",
        ChildEnvironment = new Dictionary<string, string?> { ["SHELL"] = "/bin/sh", ["ENV"] = null, ["BASH_ENV"] = null },
        Interceptor = interceptor,
    });
}
