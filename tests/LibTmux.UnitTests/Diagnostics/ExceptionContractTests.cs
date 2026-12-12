using LibTmux.Internal;

namespace LibTmux.UnitTests.Diagnostics;

public sealed class ExceptionContractTests
{
    [Fact]
    public void Command_specific_errors_preserve_typed_context()
    {
        TmuxCommandResult result = new(
            ["new-session", "-s", "taken"],
            1,
            ReadOnlyMemory<byte>.Empty,
            "duplicate session: taken"u8.ToArray(),
            [],
            ["duplicate session: taken"]);

        // A failure a caller can act on says which thing it was about, not just
        // that something went wrong.
        TmuxSessionExistsException taken = new("duplicate session: taken", "taken");
        Assert.Equal("taken", taken.SessionName);
        Assert.IsAssignableFrom<LibTmuxException>(taken);

        TmuxOptionException option = new("unknown option: nope", "nope");
        Assert.Equal("nope", option.OptionName);
        Assert.IsAssignableFrom<LibTmuxException>(option);
        Assert.Equal(TmuxDispatchState.Unknown, option.Dispatch);

        // tmux answered a refused option command, so the command ran, and a
        // caller deciding whether to send it again is told so.
        TmuxOptionException refused = Assert.Throws<TmuxOptionException>(() => OptionFailure.ThrowIfFailed(
            new TmuxCommandResult(
                ["set-option", "history-limit", "-1"],
                1,
                ReadOnlyMemory<byte>.Empty,
                ReadOnlyMemory<byte>.Empty,
                [],
                ["value is too small: -1"]),
            "history-limit"));
        Assert.Equal(TmuxDispatchState.Dispatched, refused.Dispatch);

        // A client that finds no server listening sent the command nowhere, so
        // it may be sent again; a permission error reaches a live server.
        TmuxCommandResult Failed(params string[] errors) => new(
            ["list-sessions"],
            1,
            ReadOnlyMemory<byte>.Empty,
            ReadOnlyMemory<byte>.Empty,
            [],
            [.. errors]);
        Assert.Equal(
            [TmuxDispatchState.NotDispatched, TmuxDispatchState.NotDispatched, TmuxDispatchState.Dispatched],
            [
                new TmuxCommandException("failed", Failed("no server running on /tmp/x")).Dispatch,
                new TmuxCommandException("failed", Failed("error connecting to /tmp/x (No such file or directory)")).Dispatch,
                new TmuxCommandException("failed", Failed("error connecting to /tmp/x (Permission denied)")).Dispatch,
            ]);

        // tmux echoes user text in its own errors, and a group that printed
        // anything reached a server, so neither reads as a missing server.
        TmuxCommandResult answered = new(
            ["display-message", "-p", "#{pid}", ";", "new-window"],
            1,
            "17:9001\n"u8.ToArray(),
            ReadOnlyMemory<byte>.Empty,
            ["17:9001"],
            ["no server running on /tmp/x"]);
        Assert.Equal(
            [TmuxDispatchState.Dispatched, TmuxDispatchState.Dispatched, TmuxDispatchState.Dispatched],
            [
                new TmuxCommandException("failed", Failed("unknown value: no server running on /tmp/x")).Dispatch,
                new TmuxCommandException("failed", Failed("can't find pane: x", "no server running on /tmp/x")).Dispatch,
                new TmuxCommandException("failed", answered).Dispatch,
            ]);
        Assert.Equal(
            TmuxDispatchState.NotDispatched,
            Assert.Throws<TmuxOptionException>(() => OptionFailure.ThrowIfFailed(
                Failed("no server running on /tmp/x"),
                "history-limit")).Dispatch);

        TmuxVersionTooLowException old = new(
            "needs 3.3a",
            TmuxVersion.Parse("3.3a"),
            TmuxVersion.Parse("3.2a"));
        Assert.Equal(TmuxVersion.Parse("3.3a"), old.RequiredVersion);
        Assert.Equal(TmuxVersion.Parse("3.2a"), old.ActualVersion);

        // A command failure carries what tmux was asked and what it answered,
        // so a caller need not have kept the request to make sense of it.
        TmuxCommandException failed = new("new-session failed", result);
        Assert.Equal(1, failed.Result.ExitCode);
        Assert.Equal(["new-session", "-s", "taken"], failed.Result.Arguments);
    }

    [Fact]
    public void Rejected_option_results_preserve_known_dispatch()
    {
        TmuxCommandResult result = new(
            ["set-option", "nope", "value"], 1,
            ReadOnlyMemory<byte>.Empty, ReadOnlyMemory<byte>.Empty,
            [], ["invalid option: nope"]);

        TmuxOptionException failure = Assert.Throws<TmuxOptionException>(
            () => OptionFailure.ThrowIfFailed(result, "nope"));

        Assert.Equal(TmuxDispatchState.Dispatched, failure.Dispatch);
        Assert.Equal("nope", failure.OptionName);
        Assert.Equal("invalid option: nope", failure.Message);
    }

    [Fact]
    public void Cancellation_and_cleanup_failures_preserve_distinct_state()
    {
        using CancellationTokenSource source = new();
        source.Cancel();

        // Cancelling after tmux started is not the same as cancelling before,
        // because the command may already have taken effect.
        TmuxOperationCanceledException cancelled = new(
            "cancelled after the client started",
            source.Token,
            commandMayHaveExecuted: true,
            clientProcessId: 4321);
        Assert.True(cancelled.CommandMayHaveExecuted);
        Assert.Equal(4321, cancelled.ClientProcessId);
        Assert.IsAssignableFrom<OperationCanceledException>(cancelled);

        // A failure while tidying up after a cancellation keeps both: the
        // cancellation that started it and the failure that happened instead.
        TmuxCleanupException cleanup = new(
            "the temporary server would not die",
            cancelled,
            4321,
            new InvalidOperationException("kill-server refused"));
        Assert.Same(cancelled, cleanup.OriginalCancellation);
        Assert.Equal(4321, cleanup.ClientProcessId);
        Assert.IsType<InvalidOperationException>(cleanup.CleanupFailure);
        Assert.IsAssignableFrom<LibTmuxException>(cleanup);

        // A handle held across a server restart is stale rather than missing.
        StaleServerGenerationException stale = new(
            "the server has restarted",
            new ServerGeneration(11, 22),
            new ServerGeneration(33, 44));
        Assert.NotEqual(stale.Expected, stale.Actual);
    }

    [Fact]
    public void Every_exported_exception_has_the_expected_base_type()
    {
        // Every libtmux failure shares one base, except a stale handle (an
        // InvalidOperationException) and a timed-out wait (a TimeoutException).
        Dictionary<string, Type> byDesign = new(StringComparer.Ordinal)
        {
            [nameof(StaleServerGenerationException)] = typeof(InvalidOperationException),
            [nameof(TmuxWaitTimeoutException)] = typeof(TimeoutException),
        };

        foreach (Type type in typeof(LibTmuxException).Assembly.GetExportedTypes()
            .Where(candidate => candidate.IsSubclassOf(typeof(Exception))))
        {
            if (byDesign.TryGetValue(type.Name, out Type? expected))
            {
                Assert.True(
                    expected.IsAssignableFrom(type),
                    $"{type.Name} no longer answers to {expected.Name}.");
                continue;
            }

            Assert.True(
                typeof(LibTmuxException).IsAssignableFrom(type)
                    || typeof(OperationCanceledException).IsAssignableFrom(type),
                $"{type.Name} is neither a libtmux failure nor a cancellation.");
        }
    }

    [Fact]
    public void Session_names_reject_separators_and_control_characters()
    {
        // tmux reads a colon or a full stop in a target as a separator, so a
        // session named with one only resolves with an explicit terminator
        // this library never emits.
        Assert.Throws<ArgumentException>(() => SessionName.Validate("has:colon"));
        Assert.Throws<ArgumentException>(() => SessionName.Validate("has.dot"));
        Assert.Throws<ArgumentException>(() => SessionName.Validate(" "));
        Assert.Throws<ArgumentNullException>(() => SessionName.Validate(null));
        // NUL cannot appear in a process argument, and every other control
        // character reads as blank or garbled wherever the name is displayed.
        Assert.Throws<ArgumentException>(() => SessionName.Validate("has\ncontrol"));
        Assert.Equal("ordinary", SessionName.Validate("ordinary"));
    }
}
