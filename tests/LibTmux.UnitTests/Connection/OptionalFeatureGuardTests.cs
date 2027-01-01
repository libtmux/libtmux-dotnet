using System.Runtime.Versioning;
using LibTmux.Internal;
using LibTmux.Support;

namespace LibTmux.UnitTests.Connection;

[UnsupportedOSPlatform("windows")]
public sealed class OptionalFeatureGuardTests
{
    private static readonly TmuxVersion V33a = TmuxVersion.Parse("3.3a");

    [Theory]
    [InlineData("3.7", new[] { "break-pane", "-d", "-s", "%1" })]
    [InlineData("3.7", new[] { "breakp", "-P", "-F", "#{window_id}", "-s", "%1" })]
    [InlineData("3.7", new[] { "break-p", "-s", "%1" })]
    public void An_unnamed_break_pane_is_refused_on_exact_3_7(string version, string[] command)
    {
        TmuxVersionTooLowException refusal = Assert.Throws<TmuxVersionTooLowException>(
            () => TmuxFeatureGuard.Check(TmuxVersion.Parse(version), [command]));

        Assert.Equal(TmuxVersion.Parse("3.7a"), refusal.RequiredVersion);
        Assert.Equal(TmuxDispatchState.NotDispatched, refusal.Dispatch);
    }

    [Theory]
    [InlineData("3.7", new[] { "break-pane", "-n", "wanted", "-s", "%1" })]
    [InlineData("3.7", new[] { "break-pane", "-dn", "wanted", "-s", "%1" })]
    [InlineData("3.7", new[] { "break-pane", "-nwanted", "-s", "%1" })]
    [InlineData("3.7a", new[] { "break-pane", "-s", "%1" })]
    [InlineData("3.6b", new[] { "break-pane", "-s", "%1" })]
    [InlineData("3.3a", new[] { "break-pane", "-s", "%1" })]
    [InlineData("next-3.7", new[] { "break-pane", "-s", "%1" })]
    public void A_break_pane_that_cannot_crash_is_sent(string version, string[] command) =>
        TmuxFeatureGuard.Check(TmuxVersion.Parse(version), [command]);

    [Theory]
    [InlineData("3.3a", new[] { "run-shell", "echo hi" })]
    [InlineData("3.4", new[] { "run", "echo hi" })]
    [InlineData("3.4", new[] { "run-shell", "-d", "1", "echo hi" })]
    [InlineData("3.3a", new[] { "run-shell", "--", "echo hi" })]
    public void A_foreground_run_shell_naming_no_pane_is_refused_below_3_5(string version, string[] command)
    {
        TmuxVersionTooLowException refusal = Assert.Throws<TmuxVersionTooLowException>(
            () => TmuxFeatureGuard.Check(TmuxVersion.Parse(version), [command]));

        Assert.Equal(TmuxVersion.Parse("3.5"), refusal.RequiredVersion);
        Assert.Equal(TmuxDispatchState.NotDispatched, refusal.Dispatch);
    }

    [Theory]
    [InlineData("3.3a", new[] { "run-shell", "-b", "echo hi" })]
    [InlineData("3.3a", new[] { "run-shell", "-C", "display-message hi" })]
    [InlineData("3.4", new[] { "run-shell", "-t", "%1", "echo hi" })]
    [InlineData("3.4", new[] { "run-shell", "-bd", "1", "echo hi" })]
    [InlineData("3.5", new[] { "run-shell", "echo hi" })]
    [InlineData("3.7d", new[] { "run-shell", "echo hi" })]
    public void A_run_shell_that_returns_its_output_or_shows_none_is_sent(string version, string[] command) =>
        TmuxFeatureGuard.Check(TmuxVersion.Parse(version), [command]);

    [Theory]
    [InlineData("3.3a", new[] { "delete-buffer", "-b", "named" })]
    [InlineData("3.3a", new[] { "deleteb", "-b", "named" })]
    [InlineData("3.3a", new[] { "delete-b", "-bnamed" })]
    [InlineData("3.3a", new[] { "set-buffer", "-b", "old", "-n", "new" })]
    [InlineData("3.3a", new[] { "setb", "-b", "old", "-nnew" })]
    public void Naming_a_buffer_to_delete_or_rename_is_refused_below_3_4(string version, string[] command)
    {
        TmuxVersionTooLowException refusal = Assert.Throws<TmuxVersionTooLowException>(
            () => TmuxFeatureGuard.Check(TmuxVersion.Parse(version), [command]));

        Assert.Equal(TmuxVersion.Parse("3.4"), refusal.RequiredVersion);
        Assert.Equal(TmuxDispatchState.NotDispatched, refusal.Dispatch);
    }

    [Theory]
    [InlineData("3.4", new[] { "delete-buffer", "-b", "named" })]
    [InlineData("3.8", new[] { "set-buffer", "-b", "old", "-n", "new" })]
    [InlineData("3.3a", new[] { "delete-buffer" })]
    [InlineData("3.3a", new[] { "set-buffer", "-b", "named", "data" })]
    [InlineData("3.3a", new[] { "paste-buffer", "-d", "-b", "named", "-t", "%1" })]
    [InlineData("3.3a", new[] { "show-buffer", "-b", "named" })]
    public void Buffer_commands_that_find_their_target_exactly_are_sent(string version, string[] command) =>
        TmuxFeatureGuard.Check(TmuxVersion.Parse(version), [command]);

    [Theory]
    [InlineData("3.4")]
    public void A_literal_percentage_split_is_refused_on_3_4(string version)
    {
        Assert.Throws<TmuxVersionTooLowException>(() => TmuxFeatureGuard.Check(
            TmuxVersion.Parse(version),
            [["split-window", "-p", "30", "-t", "%1"]]));
        Assert.Throws<TmuxVersionTooLowException>(() => TmuxFeatureGuard.Check(
            TmuxVersion.Parse(version),
            [["splitw", "-hp30"]]));
    }

    [Theory]
    [InlineData("3.3a", new[] { "split-window", "-p", "30" })]
    [InlineData("3.5", new[] { "split-window", "-p", "30" })]
    [InlineData("3.4", new[] { "split-window", "-l", "30%" })]
    [InlineData("3.4", new[] { "split-window", "-c", "-p", "-t", "%1" })]
    public void Splits_that_avoid_the_defect_are_sent(string version, string[] command) =>
        TmuxFeatureGuard.Check(TmuxVersion.Parse(version), [command]);

    [Theory]
    [InlineData("bogus")]
    [InlineData("main")]
    [InlineData("0000,80x24,0,0,1")]
    public void An_invalid_layout_is_refused_before_3_4(string layout)
    {
        TmuxUnsupportedOnReleaseException refusal = Assert.Throws<TmuxUnsupportedOnReleaseException>(
            () => TmuxFeatureGuard.Check(V33a, [["select-layout", "-t", "@1", layout]]));
        Assert.Throws<TmuxUnsupportedOnReleaseException>(
            () => TmuxFeatureGuard.Check(V33a, [["selectl", layout]]));

        Assert.Equal("layout-without-checksum", refusal.CapabilityId);
        Assert.Equal("select-layout", refusal.Command);
        Assert.Equal("3.4 or newer", refusal.SafeReleases);
        Assert.Equal(V33a, refusal.ActualVersion);
        Assert.Equal(TmuxDispatchState.NotDispatched, refusal.Dispatch);
    }

    [Theory]
    [InlineData("3.3a", "main-horizontal-mirrored", "layout-mirrored-main", "3.5 or newer")]
    [InlineData("3.3a", "main-horizontal-m", "layout-mirrored-main", "3.5 or newer")]
    [InlineData("3.3a", "main-vertical-", "layout-mirrored-main", "3.5 or newer")]
    [InlineData("3.4", "main-vertical-mirrored", "layout-mirrored-main", "3.5 or newer")]
    [InlineData("next-3.5", "main-horizontal-mirrored", "layout-mirrored-main", "3.5 or newer")]
    [InlineData("3.3a", "{\"V\":2,\"L\":{\"t\":\"p\"}}", "layout-json", "3.8 or newer")]
    [InlineData("3.3a", "{not-a-layout}x", "layout-json", "3.8 or newer")]
    [InlineData("3.7c", "{\"V\":2,\"L\":{\"t\":\"p\"}}", "layout-json", "3.8 or newer")]
    public void A_raw_layout_is_refused_when_its_form_is_newer_than_the_daemon(
        string version, string layout, string capability, string safeReleases)
    {
        IReadOnlyList<IReadOnlyList<string>>[] requests =
        [
            [["select-layout", "-t", "@1", layout]],
            [["selectl", "-t@1", layout]],
            [["list-sessions", ";", "select-layout", "--", layout]],
            [["list-sessions;", "select-l", layout]],
            [["list-sessions"], ["select-layout", layout]],
        ];

        foreach (IReadOnlyList<IReadOnlyList<string>> commands in requests)
        {
            TmuxUnsupportedOnReleaseException refusal = Assert.Throws<TmuxUnsupportedOnReleaseException>(
                () => TmuxFeatureGuard.Check(TmuxVersion.Parse(version), commands));

            Assert.Equal(capability, refusal.CapabilityId);
            Assert.Equal("select-layout", refusal.Command);
            Assert.Equal(safeReleases, refusal.SafeReleases);
            Assert.Equal(TmuxVersion.Parse(version), refusal.ActualVersion);
            Assert.Equal(TmuxDispatchState.NotDispatched, refusal.Dispatch);
        }
    }

    [Theory]
    [InlineData("3.3a", "b25d,80x24,0,0,0")]
    [InlineData("3.3a", "main-h")]
    [InlineData("3.5", "main-horizontal-mirrored")]
    [InlineData("3.5-rc1", "main-vertical-mirrored")]
    [InlineData("3.5", "main-horizontal-m")]
    [InlineData("3.8", "{\"V\":2,\"L\":{\"t\":\"p\"}}")]
    public void A_layout_supported_by_the_daemon_is_not_refused(string version, string layout) =>
        TmuxFeatureGuard.Check(TmuxVersion.Parse(version), [["select-layout", "-t", "@1", layout]]);

    [Theory]
    [InlineData("tiled")]
    [InlineData("til")]
    [InlineData("even-h")]
    [InlineData("main-v")]
    public void A_preset_or_its_unique_prefix_is_sent_before_3_4(string layout) =>
        TmuxFeatureGuard.Check(V33a, [["select-layout", "-t", "@1", layout]]);

    [Fact]
    public void A_layout_that_cycles_or_has_none_is_sent_before_3_4()
    {
        TmuxFeatureGuard.Check(V33a, [["select-layout", "-t", "@1"]]);
        TmuxFeatureGuard.Check(V33a, [["select-layout", "-n", "-t", "@1"]]);
        TmuxFeatureGuard.Check(V33a, [["select-layout", "-p"]]);
        TmuxFeatureGuard.Check(V33a, [["select-layout", "-E", "-t", "@1"]]);
    }

    [Theory]
    [InlineData("-n")]
    [InlineData("-p")]
    [InlineData("-o")]
    [InlineData("-E")]
    public void A_layout_option_that_ignores_its_argument_is_not_refused(string option)
    {
        TmuxFeatureGuard.Check(V33a, [["select-layout", option, "main-horizontal-mirrored"]]);
        TmuxFeatureGuard.Check(V33a, [["select-layout", option, "{\"V\":2,\"L\":{\"t\":\"p\"}}"]]);
    }

    [Fact]
    public void An_invalid_layout_is_left_to_tmux_from_3_4() =>
        TmuxFeatureGuard.Check(TmuxVersion.Parse("3.4"), [["select-layout", "-t", "@1", "bogus"]]);

    [Theory]
    [InlineData(new object[] { new[] { "new-window", "-n", "a:b" } })]
    [InlineData(new object[] { new[] { "neww", "-t", "$1:", "-na.b" } })]
    [InlineData(new object[] { new[] { "new-session", "-d", "-s", "x.y" } })]
    [InlineData(new object[] { new[] { "new-session", "-d", "-n", "x:y", "-s", "ok" } })]
    [InlineData(new object[] { new[] { "rename-window", "-t", "@1", "a.b" } })]
    [InlineData(new object[] { new[] { "rename-session", "-t", "$1", "a:b" } })]
    [InlineData(new object[] { new[] { "break-pane", "-n", "a:b", "-s", "%1" } })]
    public void A_name_with_a_colon_or_dot_is_refused_on_exact_3_7(string[] command)
    {
        TmuxUnsupportedOnReleaseException refusal = Assert.Throws<TmuxUnsupportedOnReleaseException>(
            () => TmuxFeatureGuard.Check(TmuxVersion.Parse("3.7"), [command]));

        Assert.Equal("name-separators-rejected", refusal.CapabilityId);
        Assert.Equal("earlier than 3.7, or 3.7a or newer", refusal.SafeReleases);
        Assert.Equal(TmuxDispatchState.NotDispatched, refusal.Dispatch);
    }

    [Fact]
    public void A_floor_refusal_is_both_the_old_type_and_the_common_one()
    {
        TmuxUnsupportedOnReleaseException refusal = Assert.Throws<TmuxVersionTooLowException>(
            () => TmuxFeatureGuard.Check(V33a, [["delete-buffer", "-b", "named"]]));

        Assert.Equal("buffer-delete-named", refusal.CapabilityId);
        Assert.Equal("delete-buffer", refusal.Command);
        Assert.Equal("3.4 or newer", refusal.SafeReleases);
    }

    [Fact]
    public void A_break_pane_refusal_names_the_releases_that_are_safe()
    {
        TmuxUnsupportedOnReleaseException refusal = Assert.Throws<TmuxVersionTooLowException>(
            () => TmuxFeatureGuard.Check(TmuxVersion.Parse("3.7"), [["break-pane", "-s", "%1"]]));

        Assert.Equal("break-pane-misnames-windows", refusal.CapabilityId);
        Assert.Equal("earlier than 3.7, or 3.7a or newer", refusal.SafeReleases);
    }

    [Theory]
    [InlineData("3.7a")]
    [InlineData("3.6b")]
    [InlineData("3.3a")]
    [InlineData("3.8")]
    public void The_same_name_is_sent_on_other_releases(string version)
    {
        TmuxFeatureGuard.Check(TmuxVersion.Parse(version), [["new-window", "-n", "a:b"]]);
        TmuxFeatureGuard.Check(TmuxVersion.Parse(version), [["rename-window", "-t", "@1", "a.b"]]);
    }

    [Fact]
    public void A_name_that_is_a_target_is_not_a_window_name_on_3_7()
    {
        TmuxFeatureGuard.Check(TmuxVersion.Parse("3.7"), [["new-window", "-t", "$1:2", "-n", "plain"]]);
        TmuxFeatureGuard.Check(TmuxVersion.Parse("3.7"), [["rename-window", "-t", "@1.0", "plain"]]);
    }

    [Fact]
    public async Task A_raw_command_is_refused_before_the_daemon_runs_anything()
    {
        var daemon = new MinimumTmuxVersionTests.FakeDaemon("3.3a");

        await Assert.ThrowsAsync<TmuxVersionTooLowException>(
            () => daemon.Server.ExecuteCommandAsync(
                ["delete-buffer", "-b", "named"],
                TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<TmuxUnsupportedOnReleaseException>(
            () => daemon.Server.ExecuteCommandAsync(
                ["select-layout", "bogus"],
                TestContext.Current.CancellationToken));

        Assert.Empty(daemon.Commands);
        await daemon.Server.ExecuteCommandAsync(["delete-buffer"], TestContext.Current.CancellationToken);
        Assert.Single(daemon.Commands);
    }

    [Theory]
    [InlineData("main-horizontal-mirrored", false)]
    [InlineData("main-horizontal-mirrored", true)]
    [InlineData("{\"V\":2,\"L\":{\"t\":\"p\"}}", false)]
    [InlineData("{\"V\":2,\"L\":{\"t\":\"p\"}}", true)]
    public async Task A_raw_layout_refusal_prevents_the_entire_dispatch(string layout, bool chained)
    {
        var daemon = new MinimumTmuxVersionTests.FakeDaemon("3.3a");
        CancellationToken token = TestContext.Current.CancellationToken;

        TmuxUnsupportedOnReleaseException refusal = await Assert.ThrowsAsync<TmuxUnsupportedOnReleaseException>(() =>
            chained
                ? daemon.Server.Chain()
                    .Then("set-option", "-g", "@changed", "yes")
                    .Then("select-layout", "-t", "@1", layout)
                    .ExecuteAsync(token)
                : daemon.Server.ExecuteCommandAsync(["select-layout", "-t", "@1", layout], token));

        Assert.Equal(TmuxDispatchState.NotDispatched, refusal.Dispatch);
        Assert.Empty(daemon.Commands);
    }

    [Fact]
    public void A_nested_command_is_not_read_so_the_documented_limit_holds()
    {
        TmuxVersion exact37 = TmuxVersion.Parse("3.7");

        Assert.Throws<TmuxVersionTooLowException>(
            () => TmuxFeatureGuard.Check(exact37, [["break-pane", "-d"]]));
        TmuxFeatureGuard.Check(exact37, [["if-shell", "-F", "1", "break-pane -d"]]);
    }

    [Fact]
    public async Task A_batch_is_refused_whole_when_one_command_is_unsafe()
    {
        var daemon = new MinimumTmuxVersionTests.FakeDaemon("3.7");

        await Assert.ThrowsAsync<TmuxVersionTooLowException>(
            () => daemon.Server.Chain()
                .Then(TmuxChaining.Command(["rename-session", "-t", "$1", "fine"]))
                .Then(TmuxChaining.Command(["break-pane", "-s", "%1"]))
                .ExecuteAsync(TestContext.Current.CancellationToken));

        Assert.Empty(daemon.Commands);
    }

    [Fact]
    public async Task A_control_client_is_refused_below_3_7_before_it_attaches()
    {
        var daemon = new MinimumTmuxVersionTests.FakeDaemon("3.6b");
        Server connected = await daemon.Server.ConnectAsync(TestContext.Current.CancellationToken);
        int before = daemon.Requests.Count;

        TmuxVersionTooLowException refusal = await Assert.ThrowsAsync<TmuxVersionTooLowException>(
            () => connected.EnterControlModeAsync(cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(TmuxVersion.Parse("3.7"), refusal.RequiredVersion);
        Assert.Equal(TmuxVersion.Parse("3.6b"), refusal.ActualVersion);
        Assert.Equal(TmuxDispatchState.NotDispatched, refusal.Dispatch);
        Assert.Equal("control-mode", refusal.CapabilityId);
        Assert.Equal("attach-session", refusal.Command);
        Assert.Equal("3.7 or newer", refusal.SafeReleases);
        Assert.Equal(before, daemon.Requests.Count);
    }

    [Theory]
    [InlineData("3.3a")]
    [InlineData("3.5a")]
    public async Task A_program_is_refused_below_3_6_before_a_session_exists(string version)
    {
        var daemon = new MinimumTmuxVersionTests.FakeDaemon(version);
        Server connected = await daemon.Server.ConnectAsync(TestContext.Current.CancellationToken);
        int before = daemon.Requests.Count;

        TmuxVersionTooLowException refusal = await Assert.ThrowsAsync<TmuxVersionTooLowException>(
            () => connected.RunProgramAsync(
                new ProgramOptions("true"), TestContext.Current.CancellationToken));

        // A handle that has asked the daemon nothing yet reads its version first.
        await Assert.ThrowsAsync<TmuxVersionTooLowException>(
            () => daemon.Server.WithProgramAsync(
                new ProgramOptions("true"),
                static (_, _) => Task.FromResult(0),
                TestContext.Current.CancellationToken));

        Assert.Equal(TmuxVersion.Parse("3.6"), refusal.RequiredVersion);
        Assert.Equal(TmuxVersion.Parse(version), refusal.ActualVersion);
        Assert.Equal(TmuxDispatchState.NotDispatched, refusal.Dispatch);
        Assert.Equal("program-owned", refusal.CapabilityId);
        Assert.Null(refusal.Command);
        Assert.Equal("3.6 or newer", refusal.SafeReleases);
        Assert.Equal(before, daemon.Requests.Count);
    }

    [Fact]
    public async Task A_program_is_refused_when_an_older_server_took_the_socket()
    {
        var daemon = new MinimumTmuxVersionTests.FakeDaemon("3.8");
        Server connected = await daemon.Server.ConnectAsync(TestContext.Current.CancellationToken);
        daemon.Version = "3.5a";

        TmuxVersionTooLowException refusal = await Assert.ThrowsAsync<TmuxVersionTooLowException>(
            () => connected.RunProgramAsync(
                new ProgramOptions("true"), TestContext.Current.CancellationToken));

        Assert.Equal(TmuxVersion.Parse("3.5a"), refusal.ActualVersion);
        Assert.DoesNotContain(daemon.Commands, static command => command[0] == "new-session");
    }

    [Theory]
    [InlineData("3.6")]
    [InlineData("3.6b")]
    [InlineData("3.8")]
    public void A_program_is_allowed_from_3_6_and_both_entries_name_that_release(string version)
    {
        OwnedProgram.Require(TmuxVersion.Parse(version));

        Assert.Equal(TmuxVersion.Parse("3.6"), Capabilities.SinceOf("program-owned"));
        Assert.Equal(Capabilities.SinceOf("program-owned"), Capabilities.SinceOf("program-argv"));
    }

    [Theory]
    [InlineData("3.3a")]
    [InlineData("3.4")]
    public async Task Captured_shell_output_is_refused_where_tmux_shows_it_in_a_pane(string version)
    {
        var daemon = new MinimumTmuxVersionTests.FakeDaemon(version);
        Server connected = await daemon.Server.ConnectAsync(TestContext.Current.CancellationToken);

        TmuxVersionTooLowException refusal = await Assert.ThrowsAsync<TmuxVersionTooLowException>(
            () => connected.RunShellAsync(
                new RunShellRequest("echo hi"),
                TestContext.Current.CancellationToken));

        Assert.Equal("run-shell-output-in-copy-mode", refusal.CapabilityId);
        Assert.Equal("run-shell", refusal.Command);
        Assert.Equal("3.5 or newer", refusal.SafeReleases);
        Assert.DoesNotContain(daemon.Commands, command => command[0] == "run-shell");
        _ = await connected.RunShellAsync(
            new RunShellRequest("echo hi") { Background = true },
            TestContext.Current.CancellationToken);
        _ = await connected.RunShellAsync(
            new RunShellRequest("echo hi") { TargetPane = "%1" },
            TestContext.Current.CancellationToken);
        Assert.Equal(2, daemon.Commands.Count(command => command[0] == "run-shell"));
    }

    [Fact]
    public async Task Captured_shell_output_is_sent_from_3_5()
    {
        var daemon = new MinimumTmuxVersionTests.FakeDaemon("3.5") { Output = "hi\n" };
        Server connected = await daemon.Server.ConnectAsync(TestContext.Current.CancellationToken);

        IReadOnlyList<string>? output = await connected.RunShellAsync(
            new RunShellRequest("echo hi"),
            TestContext.Current.CancellationToken);

        Assert.Equal(["hi"], output);
    }

    [Fact]
    public async Task Staging_a_named_buffer_is_refused_before_3_4()
    {
        var daemon = new MinimumTmuxVersionTests.FakeDaemon("3.3a");
        Server connected = await daemon.Server.ConnectAsync(TestContext.Current.CancellationToken);

        TmuxVersionTooLowException refusal = await Assert.ThrowsAsync<TmuxVersionTooLowException>(
            () => connected.RequireBufferStagingAsync("paste_text", TestContext.Current.CancellationToken));

        Assert.Equal(TmuxVersion.Parse("3.4"), refusal.RequiredVersion);
        await new MinimumTmuxVersionTests.FakeDaemon("3.4").Server
            .ConnectAsync(TestContext.Current.CancellationToken)
            .ContinueWith(
                static server => server.Result.RequireBufferStagingAsync(
                    "paste_text",
                    CancellationToken.None),
                TaskScheduler.Default)
            .Unwrap();
    }

    // One refused form per guarded command, on a release that mishandles it;
    // the arguments are joined with a bar.
    public static TheoryData<string, string, string> RefusedForms => new()
    {
        { "break-pane", "3.7", "-s|%1" },
        { "delete-buffer", "3.3a", "-b|victim" },
        { "set-buffer", "3.3a", "-b|victim|-n|renamed|x" },
        { "run-shell", "3.3a", "echo hi" },
        { "split-window", "3.4", "-p|30" },
        { "select-layout", "3.3a", "garbage" },
        { "new-window", "3.7", "-n|a:b" },
        { "new-session", "3.7", "-s|a:b" },
        { "rename-window", "3.7", "a:b" },
        { "rename-session", "3.7", "a:b" },
        { "refresh-client", "3.3a", "-l" },
    };

    // The refusal ids the forms above exercise; the rest are refused by a typed call.
    private static readonly Dictionary<string, string> RefusedIds = new()
    {
        ["break-pane"] = "break-pane-misnames-windows",
        ["delete-buffer"] = "buffer-delete-named",
        ["set-buffer"] = "buffer-rename",
        ["run-shell"] = "run-shell-output-in-copy-mode",
        ["split-window"] = "split-window-percent-size",
        ["select-layout"] = "layout-without-checksum",
        ["new-window"] = "name-separators-rejected",
        ["new-session"] = "name-separators-rejected",
        ["rename-window"] = "name-separators-rejected",
        ["rename-session"] = "name-separators-rejected",
        ["refresh-client"] = "clipboard-query",
    };

    private static readonly string[] TypedIds =
    [
        "control-mode", "layout-mirrored-main", "layout-json", "program-argv", "program-owned",
    ];

    [Theory]
    [MemberData(nameof(RefusedForms))]
    public void A_raw_refusal_throws_the_type_and_data_its_manifest_entry_names(
        string command,
        string release,
        string joined)
    {
        string id = RefusedIds[command];
        string? error = Capabilities.All.Where(claim => claim.Id == id).Select(claim => claim.Error)
            .Concat(Capabilities.Workarounds.Where(claim => claim.Id == id).Select(claim => claim.Error))
            .Single();
        string safe = Capabilities.All.Where(claim => claim.Id == id).Select(claim => claim.SafeReleases)
            .Concat(Capabilities.Workarounds.Where(claim => claim.Id == id).Select(claim => claim.SafeReleases))
            .Single();

        TmuxUnsupportedOnReleaseException refusal = Assert.ThrowsAny<TmuxUnsupportedOnReleaseException>(
            () => TmuxFeatureGuard.Check(TmuxVersion.Parse(release), [[command, .. joined.Split('|')]]));

        Assert.Equal(error, refusal.GetType().FullName);
        Assert.Equal(id, refusal.CapabilityId);
        Assert.Equal(command, refusal.Command);
        Assert.Equal(safe, refusal.SafeReleases);
        Assert.Equal(TmuxDispatchState.NotDispatched, refusal.Dispatch);
    }

    [Fact]
    public void Every_refusing_claim_is_exercised_by_a_raw_form_or_a_typed_test()
    {
        string[] refusing =
        [
            .. Capabilities.All.Where(claim => claim.Handling == ClaimHandling.Refuse).Select(claim => claim.Id),
            .. Capabilities.Workarounds.Where(claim => claim.Handling == ClaimHandling.Refuse).Select(claim => claim.Id),
        ];

        Assert.All(refusing, id => Assert.True(
            RefusedIds.ContainsValue(id) || TypedIds.Contains(id), id));
    }

    [Theory]
    [MemberData(nameof(RefusedForms))]
    public void Every_word_tmux_resolves_to_a_guarded_command_is_refused(
        string command,
        string release,
        string joined)
    {
        string[] arguments = joined.Split('|');
        TmuxVersion version = TmuxVersion.Parse(release);
        string[] words = [.. Enumerable.Range(1, command.Length)
            .Select(length => command[..length])
            .Append(TmuxCommandNames.Listed(version).Single(entry => entry.Name == command).Alias ?? command)
            .Where(word => TmuxCommandNames.Resolve(version, word) == command)];

        Assert.Contains(command, words);
        Assert.True(words.Length > 1, "an alias or a shorter prefix resolves too");
        Assert.All(
            words,
            word => Assert.NotNull(Record.Exception(
                () => TmuxFeatureGuard.Check(version, [[word, .. arguments]]))));
    }

    [Theory]
    [MemberData(nameof(RefusedForms))]
    public void A_refused_command_is_refused_inside_a_semicolon_list(
        string command,
        string release,
        string joined)
    {
        string[] arguments = joined.Split('|');
        TmuxVersion version = TmuxVersion.Parse(release);

        Assert.NotNull(Record.Exception(
            () => TmuxFeatureGuard.Check(version, [["list-sessions", ";", command, .. arguments]])));
        Assert.NotNull(Record.Exception(
            () => TmuxFeatureGuard.Check(version, [["list-sessions;", command, .. arguments]])));
        Assert.NotNull(Record.Exception(
            () => TmuxFeatureGuard.Check(version, [["list-sessions"], [command, .. arguments]])));
    }

    [Fact]
    public void A_word_ending_in_a_semicolon_is_an_argument_in_a_group_sent_word_for_word()
    {
        TmuxVersion version = TmuxVersion.Parse("3.3a");
        string[] program = ["respawn-pane", "-k", "--", "printf", "ends;", "run-shell", "text"];

        TmuxFeatureGuard.CheckGroup(version, [program]);

        Assert.Throws<TmuxVersionTooLowException>(() => TmuxFeatureGuard.Check(version, [program]));
        Assert.Throws<TmuxVersionTooLowException>(
            () => TmuxFeatureGuard.CheckGroup(version, [program, ["run-shell", "text"]]));
    }

    [Fact]
    public void A_word_that_is_ambiguous_or_unknown_runs_nothing_and_is_not_refused()
    {
        TmuxFeatureGuard.Check(V33a, [["r", "-b", "echo hi"]]);
        TmuxFeatureGuard.Check(V33a, [["s", "-b", "x"]]);
        TmuxFeatureGuard.Check(V33a, [["not-a-command", "-b", "x"]]);
    }

    [Theory]
    [InlineData("3.3a", new[] { "refresh-client", "-l" })]
    [InlineData("3.3a", new[] { "refresh-client", "-t", "/dev/pts/1", "-l" })]
    [InlineData("3.3a", new[] { "refresh-c", "-Sl" })]
    [InlineData("3.4", new[] { "refresh-client", "-l" })]
    [InlineData("3.5", new[] { "refresh-client", "-t", "/dev/pts/1", "-l" })]
    [InlineData("3.5a", new[] { "refresh-client", "-l" })]
    [InlineData("3.6", new[] { "refresh-client", "-l" })]
    public void A_clipboard_query_is_refused_before_3_6a(string version, string[] command)
    {
        TmuxVersionTooLowException refusal = Assert.Throws<TmuxVersionTooLowException>(
            () => TmuxFeatureGuard.Check(TmuxVersion.Parse(version), [command]));

        Assert.Equal(TmuxVersion.Parse("3.6a"), refusal.RequiredVersion);
        Assert.Equal(TmuxDispatchState.NotDispatched, refusal.Dispatch);
        Assert.Equal("clipboard-query", refusal.CapabilityId);
        Assert.Equal("refresh-client", refusal.Command);
        Assert.Equal("3.6a or newer", refusal.SafeReleases);
    }

    [Theory]
    [InlineData("3.6a", new[] { "refresh-client", "-l" })]
    [InlineData("3.8", new[] { "refresh-client", "-t", "c", "-l" })]
    [InlineData("3.4", new[] { "refresh-client", "-S" })]
    [InlineData("3.3a", new[] { "refresh-client", "-S" })]
    [InlineData("3.3a", new[] { "refresh-client", "-t", "-l" })]
    [InlineData("3.3a", new[] { "refresh-client", "-C", "80x24" })]
    public void A_refresh_without_a_clipboard_query_is_sent(string version, string[] command) =>
        TmuxFeatureGuard.Check(TmuxVersion.Parse(version), [command]);
}
