using System.Runtime.Versioning;
using System.Threading.Channels;

namespace LibTmux.UnitTests.ControlMode;

[UnsupportedOSPlatform("windows")]
public sealed class ControlModeCorrelationTests
{
    [Fact]
    public async Task A_request_owns_every_flagged_block_through_its_fence()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        string[] sentinels = ["libtmux-control-first", "libtmux-control-following"];
        int sentinelIndex = 0;
        var process = new ScriptedProcess(expectedWrites: 2);
        await using var session = new ControlModeSession(
            process,
            sentinelFactory: () => sentinels[sentinelIndex++]);
        await session.WaitForReadyAsync(token);

        Task<IReadOnlyList<string>> first = session.SendAsync(
            TmuxCommand.Create("libtmux-expand"),
            token);
        Task<IReadOnlyList<string>> following = session.SendAsync(
            TmuxCommand.Create("display-message", "-p", "following"),
            token);
        await process.WritesObserved.Task.WaitAsync(token);

        Assert.Equal(
            [
                "'libtmux-expand'\nlibtmux-control-first",
                "'display-message' '-p' 'following'\nlibtmux-control-following",
            ],
            process.Writes);

        process.EmitBlock(number: 10, flags: 1, failed: false, "one");
        process.EmitBlock(number: 11, flags: 0, failed: false, "hook-output");
        process.EmitBlock(number: 12, flags: 1, failed: false, "two");
        process.EmitFence(number: 13, sentinels[0]);
        process.EmitBlock(number: 14, flags: 1, failed: false, "following");
        process.EmitFence(number: 15, sentinels[1]);

        Assert.Equal(["one", "two"], await first);
        Assert.Equal(["following"], await following);
    }

    [Theory]
    [InlineData("break-pane", "-d")]
    [InlineData("breakp", "-d")]
    [InlineData("break-p", "-d")]
    [InlineData("br", "-d")]
    public async Task A_session_attached_to_exact_3_7_refuses_an_unnamed_break_pane_and_writes_nothing(
        string name,
        string flag)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        var process = new ScriptedProcess(expectedWrites: 0);
        await using var session = new ControlModeSession(process) { ServerVersion = TmuxVersion.Parse("3.7") };
        await session.WaitForReadyAsync(token);

        await Assert.ThrowsAsync<TmuxVersionTooLowException>(
            async () => await session.SendAsync(TmuxCommand.Create(name, flag), token)
                .WaitAsync(TimeSpan.FromSeconds(5), token));
        await Assert.ThrowsAsync<TmuxVersionTooLowException>(
            async () => await session.SendAsync(TmuxCommand.Create("list-sessions", ";", name, flag), token)
                .WaitAsync(TimeSpan.FromSeconds(5), token));

        Assert.Empty(process.Writes);
    }

    [Fact]
    public async Task Output_carries_a_typed_pane_id_and_never_faults_on_a_bad_one()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        var process = new ScriptedProcess(expectedWrites: 0);
        await using var session = new ControlModeSession(process);
        await session.WaitForReadyAsync(token);

        process.EmitNotification("output", "%7", "hello");

        // tmux will not write these, but the pump reads whatever arrives on a
        // pipe. Parsing must degrade, not throw: a faulted Events stream loses
        // every later event too.
        process.EmitNotification("output", "not-a-pane-id", "hostile");
        process.EmitNotification("output", "%", "truncated");
        process.EmitNotification("output", "%99999999999999999999", "overflow");
        process.EmitNotification("output", "@3", "wrong-prefix");
        process.EmitNotification("window-add", "@1");
        process.CloseInput();

        List<TmuxEvent> observed = [];
        await foreach (TmuxEvent each in session.Events.WithCancellation(token))
        {
            observed.Add(each);
        }

        TmuxOutputEvent output = Assert.Single(observed.OfType<TmuxOutputEvent>());
        Assert.Equal(new PaneId(7), output.PaneId);
        Assert.Equal("hello", output.Data);

        // Everything unparsable arrived, named but not interpreted.
        string[] unparsed =
        [
            .. observed.OfType<TmuxNotificationEvent>()
                .Where(each => string.Equals(each.Name, "output", StringComparison.Ordinal))
                .Select(each => each.Arguments[0]),
        ];
        Assert.Equal(
            ["not-a-pane-id", "%", "%99999999999999999999", "@3"],
            unparsed);
    }

    [Fact]
    public void Notification_TryParse_decodes_all_tmux_notifications_and_rejects_malformed()
    {
        static TmuxNotification Parse(string name, params string[] args)
        {
            var raw = new TmuxNotificationEvent(name, args);
            Assert.True(raw.TryParse(out TmuxNotification? parsed), $"Expected '{name}' to parse.");
            return parsed;
        }

        Assert.Equal(new TmuxPaneModeChangedNotification(new PaneId(3)), Parse("pane-mode-changed", "%3"));
        Assert.Equal(
            new TmuxWindowPaneChangedNotification(new WindowId(1), new PaneId(2)),
            Parse("window-pane-changed", "@1", "%2"));
        Assert.Equal(new TmuxWindowAddedNotification(new WindowId(4), true), Parse("window-add", "@4"));
        Assert.Equal(new TmuxWindowAddedNotification(new WindowId(4), false), Parse("unlinked-window-add", "@4"));
        Assert.Equal(new TmuxWindowClosedNotification(new WindowId(5), true), Parse("window-close", "@5"));
        Assert.Equal(new TmuxWindowClosedNotification(new WindowId(5), false), Parse("unlinked-window-close", "@5"));
        Assert.Equal(
            new TmuxWindowRenamedNotification(new WindowId(6), "my editor", true),
            Parse("window-renamed", "@6", "my", "editor"));
        Assert.Equal(
            new TmuxWindowRenamedNotification(new WindowId(6), "off screen", false),
            Parse("unlinked-window-renamed", "@6", "off", "screen"));
        Assert.Equal(
            new TmuxLayoutChangedNotification(new WindowId(7), "lay1", "vis1", "*"),
            Parse("layout-change", "@7", "lay1", "vis1", "*"));
        Assert.Equal(
            new TmuxLayoutChangedNotification(new WindowId(7), "lay1", "vis1", string.Empty),
            Parse("layout-change", "@7", "lay1", "vis1"));
        Assert.Equal(
            new TmuxLayoutChangedNotification(new WindowId(7), "lay1", "vis1", string.Empty),
            Parse("layout-change", "@7", "lay1", "vis1", string.Empty));
        Assert.Equal(
            new TmuxWindowRenamedNotification(new WindowId(6), "a  b", true),
            Parse("window-renamed", "@6", "a", string.Empty, "b"));
        Assert.Equal(
            new TmuxSessionChangedNotification(new SessionId(8), "dev box"),
            Parse("session-changed", "$8", "dev", "box"));
        Assert.Equal(
            new TmuxClientSessionChangedNotification("/dev/pts/1", new SessionId(8), "dev box"),
            Parse("client-session-changed", "/dev/pts/1", "$8", "dev", "box"));
        Assert.Equal(new TmuxClientDetachedNotification("/dev/pts/2"), Parse("client-detached", "/dev/pts/2"));
        Assert.Equal(
            new TmuxSessionRenamedNotification(new SessionId(9), "new name"),
            Parse("session-renamed", "$9", "new", "name"));
        Assert.Equal(new TmuxSessionsChangedNotification(), Parse("sessions-changed"));
        Assert.Equal(
            new TmuxSessionWindowChangedNotification(new SessionId(9), new WindowId(2)),
            Parse("session-window-changed", "$9", "@2"));
        Assert.Equal(new TmuxPasteBufferChangedNotification("buf one"), Parse("paste-buffer-changed", "buf", "one"));
        Assert.Equal(new TmuxPasteBufferDeletedNotification("buf one"), Parse("paste-buffer-deleted", "buf", "one"));
        Assert.Equal(
            new TmuxSubscriptionChangedNotification("sub", new SessionId(1), new WindowId(2), 3, new PaneId(4), "a b"),
            Parse("subscription-changed", "sub", "$1", "@2", "3", "%4", ":", "a", "b"));
        Assert.Equal(
            new TmuxSubscriptionChangedNotification("sub", new SessionId(1), null, null, null, "val"),
            Parse("subscription-changed", "sub", "$1", "-", "-", "-", ":", "val"));
        Assert.Equal(
            new TmuxSubscriptionChangedNotification("sub", new SessionId(1), null, null, null, string.Empty),
            Parse("subscription-changed", "sub", "$1", "-", "-", "-", ":"));
        Assert.Equal(
            new TmuxSubscriptionChangedNotification("sub", new SessionId(1), null, null, null, string.Empty),
            Parse("subscription-changed", "sub", "$1", "-", "-", "-", ":", string.Empty));

        Assert.False(new TmuxNotificationEvent("unknown-event", []).TryParse(out _));
        Assert.False(new TmuxNotificationEvent("sessions-changed", ["extra"]).TryParse(out _));
        Assert.False(new TmuxNotificationEvent("window-add", ["not-a-window"]).TryParse(out _));
        Assert.False(new TmuxNotificationEvent("window-add", ["%1"]).TryParse(out _));
        Assert.False(new TmuxNotificationEvent("window-renamed", ["@1"]).TryParse(out _));
        Assert.False(new TmuxNotificationEvent("window-renamed", ["@1", null!]).TryParse(out _));
        Assert.False(new TmuxNotificationEvent("layout-change", ["@1", "only-two"]).TryParse(out _));
        Assert.False(new TmuxNotificationEvent("layout-change", ["@1", string.Empty, "vis"]).TryParse(out _));
        Assert.False(new TmuxNotificationEvent("layout-change", ["@1", "lay", "vis", "*", "extra"]).TryParse(out _));
        Assert.False(new TmuxNotificationEvent("subscription-changed", ["sub", "$1", "-", "-", "-", "!", "x"]).TryParse(out _));
        Assert.False(new TmuxNotificationEvent("subscription-changed", ["sub", "$1", "-", "-1", "-", ":", "x"]).TryParse(out _));
        Assert.False(new TmuxNotificationEvent("subscription-changed", ["sub", "$1", "-", "abc", "-", ":", "x"]).TryParse(out _));
        Assert.False(new TmuxNotificationEvent("client-detached", []).TryParse(out _));
        Assert.False(new TmuxNotificationEvent("client-detached", [string.Empty]).TryParse(out _));
        Assert.False(new TmuxNotificationEvent("paste-buffer-changed", [string.Empty]).TryParse(out _));
        Assert.False(new TmuxNotificationEvent(string.Empty, []).TryParse(out _));
    }

    [Fact]
    public async Task A_failed_command_keeps_its_typed_diagnostics()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        const string Sentinel = "libtmux-control-failure";
        var process = new ScriptedProcess(expectedWrites: 1);
        await using var session = new ControlModeSession(
            process,
            sentinelFactory: () => Sentinel);
        await session.WaitForReadyAsync(token);
        TmuxCommand command = TmuxCommand.Create("no-such-command");

        Task<IReadOnlyList<string>> send = session.SendAsync(command, token);
        await process.WritesObserved.Task.WaitAsync(token);
        process.EmitBlock(number: 10, flags: 1, failed: false, "before-error");
        process.EmitBlock(number: 11, flags: 1, failed: true, "unknown command");
        process.EmitFence(number: 12, Sentinel);

        ControlModeCommandException error =
            await Assert.ThrowsAsync<ControlModeCommandException>(async () => await send);
        Assert.Same(command, error.Command);
        Assert.Equal(["before-error"], error.OutputLines);
        Assert.Equal(["unknown command"], error.ErrorLines);
    }

    [Theory]
    [InlineData("run-shell")]
    [InlineData("run")]
    [InlineData("run-s")]
    [InlineData("run-shel")]
    public async Task A_foreground_shell_is_rejected_before_dispatch(string name)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        const string Sentinel = "libtmux-control-following";
        var process = new ScriptedProcess(expectedWrites: 1);
        await using var session = new ControlModeSession(
            process,
            sentinelFactory: () => Sentinel);
        await session.WaitForReadyAsync(token);

        NotSupportedException error = Assert.Throws<NotSupportedException>(() =>
        {
            _ = session.SendAsync(TmuxCommand.Create(name, "printf '%s\\n' '%exit'"), token);
        });
        Assert.Contains("Server.RunShellAsync", error.Message, StringComparison.Ordinal);
        Assert.Empty(process.Writes);
        Assert.True(session.IsRunning);

        Task<IReadOnlyList<string>> following = session.SendAsync(
            TmuxCommand.Create("display-message", "-p", "following"), token);
        await process.WritesObserved.Task.WaitAsync(token);
        process.EmitBlock(number: 10, flags: 1, failed: false, "following");
        process.EmitFence(number: 11, Sentinel);
        Assert.Equal(["following"], await following);
    }

    [Theory]
    [InlineData("--", "-b")]
    [InlineData("-c", "-b")]
    [InlineData("-b", "-C")]
    public async Task An_unsupported_shell_shape_is_rejected_before_dispatch(
        string first,
        string second)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        var process = new ScriptedProcess(expectedWrites: 0);
        await using var session = new ControlModeSession(process);
        await session.WaitForReadyAsync(token);

        _ = Assert.Throws<NotSupportedException>(() =>
        {
            _ = session.SendAsync(TmuxCommand.Create(
                "run-shell", first, second, "printf markers"), token);
        });
        Assert.Empty(process.Writes);
        Assert.True(session.IsRunning);
    }

    [Theory]
    [InlineData("run-shell")]
    [InlineData("run")]
    [InlineData("run-s")]
    public async Task An_explicit_background_shell_is_dispatched(string name)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        const string Sentinel = "libtmux-control-background";
        var process = new ScriptedProcess(expectedWrites: 1);
        await using var session = new ControlModeSession(
            process,
            sentinelFactory: () => Sentinel);
        await session.WaitForReadyAsync(token);

        Task<IReadOnlyList<string>> result = session.SendAsync(
            TmuxCommand.Create(name, "-b", "--", "printf markers"), token);
        await process.WritesObserved.Task.WaitAsync(token);
        Assert.Single(process.Writes);
        process.EmitBlock(number: 10, flags: 1, failed: false);
        process.EmitFence(number: 11, Sentinel);
        Assert.Empty(await result);
        Assert.True(session.IsRunning);
    }

    [Fact]
    public async Task Pending_admission_rejects_without_dispatching_past_its_limit()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        string[] sentinels =
        [
            "libtmux-control-first",
            "libtmux-control-third",
        ];
        int sentinelIndex = 0;
        var process = new ScriptedProcess(expectedWrites: 1);
        await using var session = new ControlModeSession(
            process,
            sentinelFactory: () => sentinels[sentinelIndex++],
            limits: new ControlModeLimits(maxPendingCommands: 1));
        await session.WaitForReadyAsync(token);

        Task<IReadOnlyList<string>> first = session.SendAsync(TmuxCommand.Create("first"), token);
        await process.WritesObserved.Task.WaitAsync(token);
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(
            () =>
            {
                _ = session.SendAsync(TmuxCommand.Create("second"), token);
            });
        Assert.Contains("1-command pending limit", error.Message, StringComparison.Ordinal);
        Assert.Single(process.Writes);

        process.EmitFence(number: 10, sentinels[0]);
        Assert.Empty(await first);
        Task<IReadOnlyList<string>> third = session.SendAsync(TmuxCommand.Create("third"), token);
        Assert.Equal(2, process.Writes.Count);
        process.EmitFence(number: 11, sentinels[1]);
        Assert.Empty(await third);
    }

    [Fact]
    public async Task A_request_beyond_its_byte_limit_is_not_dispatched()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        var process = new ScriptedProcess(expectedWrites: 1);
        await using var session = new ControlModeSession(
            process,
            sentinelFactory: () => "f",
            limits: new ControlModeLimits(maxPendingCommands: 1, maxRequestBytes: 8));
        await session.WaitForReadyAsync(token);
        using var requestBudget = CancellationTokenSource.CreateLinkedTokenSource(token);
        requestBudget.CancelAfter(TimeSpan.FromMilliseconds(100));

        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
            () => session.SendAsync(
                TmuxCommand.Create("display-message"),
                requestBudget.Token));

        Assert.Equal("command", error.ParamName);
        Assert.Contains("8-byte limit", error.Message, StringComparison.Ordinal);
        Assert.Empty(process.Writes);
        Assert.True(session.IsRunning);

        Task<IReadOnlyList<string>> following = session.SendAsync(TmuxCommand.Create("x"), token);
        await process.WritesObserved.Task.WaitAsync(token);
        process.EmitFence(number: 10, "f");
        Assert.Empty(await following);
    }

    [Fact]
    public async Task Placement_guards_count_against_the_request_budget_before_any_write()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        var process = new ScriptedProcess(expectedWrites: 0);
        await using var session = new ControlModeSession(
            process,
            sentinelFactory: () => "f",
            limits: new ControlModeLimits(maxRequestBytes: 100));
        await session.WaitForReadyAsync(token);
        TmuxCommand command = TmuxCommand.Create("move-window", "-s", "$1:5", "-t", "$1:3") with
        {
            RequiredWindowPlacement = new WindowEntityKey(new SessionId(1), new WindowId(2), 5),
        };
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(token);
        budget.CancelAfter(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAsync<ArgumentException>(() => session.SendAsync(command, budget.Token));

        Assert.Empty(process.Writes);
        Assert.True(session.IsRunning);
    }

    [Fact]
    public async Task An_oversized_newline_request_is_counted_before_it_is_rendered()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        const int TokenLength = 256 * 1024;
        var process = new ScriptedProcess(expectedWrites: 0);
        await using var session = new ControlModeSession(
            process,
            sentinelFactory: () => "f",
            limits: new ControlModeLimits(maxRequestBytes: 8));
        await session.WaitForReadyAsync(token);
        TmuxCommand command = TmuxCommand.Create(
            "display-message",
            new string('\n', TokenLength));

        long before = GC.GetAllocatedBytesForCurrentThread();
        Task<IReadOnlyList<string>> send = session.SendAsync(command, token);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        await Assert.ThrowsAsync<ArgumentException>(async () => await send);
        Assert.True(
            allocated < TokenLength,
            $"Rejecting the request allocated {allocated} bytes before returning.");
        Assert.Empty(process.Writes);
    }

    [Fact]
    public async Task A_canceled_request_keeps_its_slot_until_its_fence()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        string[] sentinels = ["libtmux-control-canceled", "libtmux-control-following"];
        int sentinelIndex = 0;
        var process = new ScriptedProcess(expectedWrites: 1);
        await using var session = new ControlModeSession(
            process,
            sentinelFactory: () => sentinels[sentinelIndex++],
            limits: new ControlModeLimits(maxPendingCommands: 1, maxReplyBytes: 20));
        await session.WaitForReadyAsync(token);
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(token);

        Task<IReadOnlyList<string>> abandoned = session.SendAsync(
            TmuxCommand.Create("first"),
            canceled.Token);
        await process.WritesObserved.Task.WaitAsync(token);
        canceled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await abandoned);
        InvalidOperationException full = Assert.Throws<InvalidOperationException>(
            () =>
            {
                _ = session.SendAsync(TmuxCommand.Create("too-early"), token);
            });
        Assert.Contains("1-command pending limit", full.Message, StringComparison.Ordinal);
        Assert.Single(process.Writes);

        await using IAsyncEnumerator<TmuxEvent> events =
            session.Events.GetAsyncEnumerator(token);
        process.EmitBlock(number: 10, flags: 1, failed: false, "discard-me");
        process.EmitFence(number: 11, sentinels[0]);
        process.EmitNotification("test-fence-drained");
        Assert.True(await events.MoveNextAsync());
        Task<IReadOnlyList<string>> following = session.SendAsync(
            TmuxCommand.Create("following"),
            token);
        Assert.Equal(2, process.Writes.Count);
        process.EmitBlock(number: 12, flags: 1, failed: false, "ok");
        process.EmitFence(number: 13, sentinels[1]);

        Assert.Equal(["ok"], await following);
    }

    [Fact]
    public async Task A_canceled_request_still_enforces_aggregate_reply_limits()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        const string Sentinel = "libtmux-control-canceled-bounded";
        var process = new ScriptedProcess(expectedWrites: 1);
        var session = new ControlModeSession(
            process,
            sentinelFactory: () => Sentinel,
            limits: new ControlModeLimits(maxReplyBytes: 5));
        await session.WaitForReadyAsync(token);
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(token);

        Task<IReadOnlyList<string>> abandoned = session.SendAsync(
            TmuxCommand.Create("bounded"),
            canceled.Token);
        await process.WritesObserved.Task.WaitAsync(token);
        canceled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await abandoned);

        process.EmitBlock(number: 10, flags: 1, failed: false, "123");
        process.EmitBlock(number: 11, flags: 1, failed: false, "456");

        TmuxProtocolException error = await Assert.ThrowsAsync<TmuxProtocolException>(
            () => session.DisposeAsync().AsTask());
        Assert.Equal("A control-mode reply exceeded its 5-byte limit.", error.Message);
    }

    [Theory]
    [InlineData(ReplyLimit.Bytes)]
    [InlineData(ReplyLimit.Lines)]
    [InlineData(ReplyLimit.Blocks)]
    public async Task Aggregate_reply_limits_fail_the_session(ReplyLimit limit)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        const string Sentinel = "libtmux-control-bounded";
        ControlModeLimits limits = limit switch
        {
            ReplyLimit.Bytes => new ControlModeLimits(maxReplyBytes: 5),
            ReplyLimit.Lines => new ControlModeLimits(maxReplyLines: 1),
            ReplyLimit.Blocks => new ControlModeLimits(maxReplyBlocks: 1),
            _ => throw new ArgumentOutOfRangeException(nameof(limit)),
        };
        var process = new ScriptedProcess(expectedWrites: 1);
        var session = new ControlModeSession(
            process,
            sentinelFactory: () => Sentinel,
            limits: limits);
        await session.WaitForReadyAsync(token);
        Task<IReadOnlyList<string>> send = session.SendAsync(TmuxCommand.Create("bounded"), token);
        await process.WritesObserved.Task.WaitAsync(token);

        switch (limit)
        {
            case ReplyLimit.Bytes:
                process.EmitBlock(number: 10, flags: 1, failed: false, "123");
                process.EmitBlock(number: 11, flags: 1, failed: false, "456");
                break;
            case ReplyLimit.Lines:
                process.EmitBlock(number: 10, flags: 1, failed: false, string.Empty);
                process.EmitBlock(number: 11, flags: 1, failed: false, string.Empty);
                break;
            case ReplyLimit.Blocks:
                process.EmitBlock(number: 10, flags: 1, failed: false);
                process.EmitBlock(number: 11, flags: 1, failed: false);
                break;
        }

        process.EmitFence(number: 12, Sentinel);
        TmuxProtocolException error = await Assert.ThrowsAsync<TmuxProtocolException>(
            async () => await send);
        LibTmuxException disposal = await Assert.ThrowsAsync<TmuxProtocolException>(
            () => session.DisposeAsync().AsTask());
        string unit = limit switch
        {
            ReplyLimit.Bytes => "5-byte",
            ReplyLimit.Lines => "1-line",
            ReplyLimit.Blocks => "1-block",
            _ => throw new ArgumentOutOfRangeException(nameof(limit)),
        };
        Assert.Equal($"A control-mode reply exceeded its {unit} limit.", error.Message);
        Assert.Same(error, disposal);
    }

    [Theory]
    [InlineData(BlockLimit.Bytes)]
    [InlineData(BlockLimit.Lines)]
    public async Task Hook_block_limits_fail_the_session(BlockLimit limit)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        ControlModeLimits limits = limit == BlockLimit.Bytes
            ? new ControlModeLimits(maxBlockBytes: 5)
            : new ControlModeLimits(maxBlockLines: 1);
        var process = new ScriptedProcess(expectedWrites: 0);
        var session = new ControlModeSession(process, limits: limits);
        await session.WaitForReadyAsync(token);

        process.EmitBlock(
            number: 10,
            flags: 0,
            failed: false,
            limit == BlockLimit.Bytes ? ["123456"] : ["one", "two"]);

        TmuxProtocolException error = await Assert.ThrowsAsync<TmuxProtocolException>(
            () => session.DisposeAsync().AsTask());
        string unit = limit == BlockLimit.Bytes ? "5-byte" : "1-line";
        Assert.Equal($"A control-mode block exceeded its {unit} limit.", error.Message);
    }

    [Fact]
    public async Task An_empty_error_block_does_not_invent_a_reported_line()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        const string Sentinel = "libtmux-control-empty-error";
        var process = new ScriptedProcess(expectedWrites: 1);
        await using var session = new ControlModeSession(
            process,
            sentinelFactory: () => Sentinel);
        await session.WaitForReadyAsync(token);

        Task<IReadOnlyList<string>> send = session.SendAsync(
            TmuxCommand.Create("empty-error"),
            token);
        await process.WritesObserved.Task.WaitAsync(token);
        process.EmitBlock(number: 10, flags: 1, failed: true);
        process.EmitFence(number: 11, Sentinel);

        ControlModeCommandException error =
            await Assert.ThrowsAsync<ControlModeCommandException>(async () => await send);
        Assert.Equal("The tmux command failed.", error.Message);
        Assert.Empty(error.ErrorLines);
    }

    [Fact]
    public async Task Output_outside_a_block_fails_the_session()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        var process = new ScriptedProcess(expectedWrites: 0);
        var session = new ControlModeSession(process);
        await session.WaitForReadyAsync(token);

        process.EmitProtocolLine("unexpected output");

        TmuxProtocolException error = await Assert.ThrowsAsync<TmuxProtocolException>(
            () => session.DisposeAsync().AsTask());
        Assert.Equal("The tmux control client sent output outside a block.", error.Message);
    }

    [Theory]
    [InlineData("%begin")]
    [InlineData("%begin malformed")]
    [InlineData("%end 2 2 0")]
    [InlineData("%error 2 2 1")]
    public async Task A_reserved_guard_outside_a_block_fails_the_session(string line)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        var process = new ScriptedProcess(expectedWrites: 0);
        var session = new ControlModeSession(process);
        await session.WaitForReadyAsync(token);

        process.EmitProtocolLine(line);

        TmuxProtocolException error = await Assert.ThrowsAsync<TmuxProtocolException>(
            () => session.DisposeAsync().AsTask());
        Assert.Contains("block guard", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Guard_looking_output_inside_a_block_remains_data()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        const string Sentinel = "libtmux-control-guard-data";
        var process = new ScriptedProcess(expectedWrites: 1);
        await using var session = new ControlModeSession(
            process,
            sentinelFactory: () => Sentinel);
        await session.WaitForReadyAsync(token);

        Task<IReadOnlyList<string>> send = session.SendAsync(
            TmuxCommand.Create("guard-looking-output"),
            token);
        await process.WritesObserved.Task.WaitAsync(token);
        process.EmitBlock(
            number: 10,
            flags: 1,
            failed: false,
            "%begin 9 9 1",
            "%begin 2 10 1",
            "%end 9 9 1",
            "%begin malformed",
            "%error 9 9 1");
        process.EmitFence(number: 11, Sentinel);

        Assert.Equal(
            [
                "%begin 9 9 1",
                "%begin 2 10 1",
                "%end 9 9 1",
                "%begin malformed",
                "%error 9 9 1",
            ],
            await send);
    }

    [Fact]
    public async Task A_stale_command_is_rejected_before_dispatch()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        var attached = new ServerGeneration(processId: 10, startTime: 20);
        var process = new ScriptedProcess(expectedWrites: 0);
        await using var session = new ControlModeSession(process, generation: attached);
        await session.WaitForReadyAsync(token);
        TmuxCommand command = TmuxCommand.Create("display-message") with
        {
            RequiredGeneration = new ServerGeneration(processId: 11, startTime: 21),
        };

        StaleServerGenerationException error =
            await Assert.ThrowsAsync<StaleServerGenerationException>(
                () => session.SendAsync(command, token));

        Assert.Equal(command.RequiredGeneration, error.Expected);
        Assert.Equal(attached, error.Actual);
        Assert.Empty(process.Writes);
    }

    [Fact]
    public async Task Attached_generation_probe_uses_an_alias_resistant_parser_condition()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        var expected = new ServerGeneration(processId: 10, startTime: 20);
        const string Fence = "libtmux-control-generation-match";
        var process = new ScriptedProcess(expectedWrites: 1);
        await using var session = new ControlModeSession(
            process,
            generation: expected,
            sentinelFactory: () => Fence);
        await session.WaitForReadyAsync(token);

        Task probe = session.VerifyAttachedGenerationAsync(token);
        await process.WritesObserved.Task.WaitAsync(token);

        string[] requestLines = Assert.Single(process.Writes).Split('\n');
        Assert.Equal(2, requestLines.Length);
        Assert.StartsWith(
            "%if \"#{!=:#{pid}:#{start_time},10:20}\" libtmux-generation-",
            requestLines[0],
            StringComparison.Ordinal);
        Assert.EndsWith(" %endif", requestLines[0], StringComparison.Ordinal);
        Assert.Equal(Fence, requestLines[1]);

        process.EmitFence(number: 10, Fence);
        await probe;
    }

    [Fact]
    public async Task Generation_mismatch_does_not_invent_the_attached_identity()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        var expected = new ServerGeneration(processId: 10, startTime: 20);
        const string Fence = "libtmux-control-generation-mismatch";
        var process = new ScriptedProcess(expectedWrites: 1);
        await using var session = new ControlModeSession(
            process,
            generation: expected,
            sentinelFactory: () => Fence);
        await session.WaitForReadyAsync(token);

        Task probe = session.VerifyAttachedGenerationAsync(token);
        await process.WritesObserved.Task.WaitAsync(token);
        string condition = Assert.Single(process.Writes).Split('\n')[0];
        string mismatchMarker = condition.Split(' ')[2];
        process.EmitBlock(
            number: 10,
            flags: 1,
            failed: true,
            $"parse error: unknown command: {mismatchMarker}");
        process.EmitFence(number: 11, Fence);

        StaleServerGenerationException error =
            await Assert.ThrowsAsync<StaleServerGenerationException>(async () => await probe);
        Assert.Equal(expected, error.Expected);
        Assert.Null(error.Actual);
        ControlModeCommandException cause =
            Assert.IsType<ControlModeCommandException>(error.InnerException);
        Assert.Equal(mismatchMarker, cause.Command.Name);
        Assert.Empty(cause.Command.Arguments);
    }

    [Fact]
    public async Task Generation_probe_rejects_unexpected_command_output()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        var expected = new ServerGeneration(processId: 10, startTime: 20);
        const string Fence = "libtmux-control-generation-output";
        var process = new ScriptedProcess(expectedWrites: 1);
        await using var session = new ControlModeSession(
            process,
            generation: expected,
            sentinelFactory: () => Fence);
        await session.WaitForReadyAsync(token);

        Task probe = session.VerifyAttachedGenerationAsync(token);
        await process.WritesObserved.Task.WaitAsync(token);
        process.EmitBlock(number: 10, flags: 1, failed: false, "unexpected");
        process.EmitFence(number: 11, Fence);

        LibTmuxException error =
            await Assert.ThrowsAsync<TmuxProtocolException>(async () => await probe);
        Assert.Equal("The generation probe returned unexpected output.", error.Message);
    }

    [Fact]
    public void Typed_arguments_render_without_a_second_physical_line()
    {
        TmuxCommand command = TmuxCommand.Create(
            "display-message",
            "-p",
            "a'b; $HOME \\ π\r\nend");

        string rendered = ControlModeCommandRenderer.Render(command);

        Assert.DoesNotContain('\r', rendered);
        Assert.DoesNotContain('\n', rendered);
        Assert.Contains("\\015\\012", rendered, StringComparison.Ordinal);
        Assert.EndsWith("\\145\\156\\144", rendered, StringComparison.Ordinal);
    }

    [Fact]
    public void Rendered_byte_count_matches_the_physical_utf8_line()
    {
        TmuxCommand command = TmuxCommand.Create(
            "display-message",
            "-p",
            "a'b π",
            "line\r\nend");

        string rendered = ControlModeCommandRenderer.Render(command);

        Assert.Equal(
            System.Text.Encoding.UTF8.GetByteCount(rendered),
            ControlModeCommandRenderer.GetRenderedByteCount(command));
    }

    public enum BlockLimit
    {
        Bytes,
        Lines,
    }

    public enum ReplyLimit
    {
        Bytes,
        Lines,
        Blocks,
    }

    private sealed class ScriptedProcess : IControlModeProcess
    {
        private readonly Channel<string> _output = Channel.CreateUnbounded<string>();
        private readonly TaskCompletionSource _exited = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly int _expectedWrites;
        private readonly List<string> _writes = [];
        private int _hasExited;

        internal ScriptedProcess(int expectedWrites)
        {
            _expectedWrites = expectedWrites;
            _output.Writer.TryWrite("%begin 1 1 0");
            _output.Writer.TryWrite("%end 1 1 0");
            if (expectedWrites == 0)
            {
                WritesObserved.TrySetResult();
            }
        }

        internal IReadOnlyList<string> Writes
        {
            get
            {
                lock (_writes)
                {
                    return [.. _writes];
                }
            }
        }

        internal TaskCompletionSource WritesObserved { get; } = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public bool HasExited => Volatile.Read(ref _hasExited) != 0;

        public Task WriteLineAsync(
            ReadOnlyMemory<char> command,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (_writes)
            {
                _writes.Add(command.ToString());
                if (_writes.Count == _expectedWrites)
                {
                    WritesObserved.TrySetResult();
                }
            }

            return Task.CompletedTask;
        }

        public Task FlushAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        public async Task<string?> ReadLineAsync()
        {
            while (await _output.Reader.WaitToReadAsync())
            {
                if (_output.Reader.TryRead(out string? line))
                {
                    return line;
                }
            }

            return null;
        }

        public void CloseInput() => Stop("%exit");

        public void Kill() => Stop("%exit killed");

        public Task WaitForExitAsync(CancellationToken cancellationToken = default) =>
            _exited.Task.WaitAsync(cancellationToken);

        public void Dispose() => Stop("%exit disposed");

        internal void EmitBlock(int number, int flags, bool failed, params string[] lines)
        {
            string suffix = $"2 {number} {flags}";
            _output.Writer.TryWrite($"%begin {suffix}");
            foreach (string line in lines)
            {
                _output.Writer.TryWrite(line);
            }

            _output.Writer.TryWrite($"%{(failed ? "error" : "end")} {suffix}");
        }

        internal void EmitFence(int number, string sentinel) =>
            EmitBlock(
                number,
                flags: 1,
                failed: true,
                $"parse error: unknown command: {sentinel}");

        internal void EmitNotification(string name, params string[] arguments) =>
            _output.Writer.TryWrite(
                arguments.Length == 0
                    ? $"%{name}"
                    : $"%{name} {string.Join(' ', arguments)}");

        internal void EmitProtocolLine(string line) => _output.Writer.TryWrite(line);

        private void Stop(string exit)
        {
            if (Interlocked.Exchange(ref _hasExited, 1) != 0)
            {
                return;
            }

            _output.Writer.TryWrite(exit);
            _output.Writer.TryComplete();
            _exited.TrySetResult();
        }
    }
}
