namespace LibTmux;

internal sealed class PendingControlModeCommand(
    TmuxCommand command,
    string sentinel,
    int? maxReplyStreamBytes = null)
{
#if NET9_0_OR_GREATER
    private readonly Lock _gate = new();
#else
    private readonly object _gate = new();
#endif
    private readonly TaskCompletionSource _enqueued =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _abandoned;
    private bool _failed;
    private bool _callerLimitExceeded;
    private int _replyBlocks;
    private int _replyBytes;
    private long _replyOutputStreamBytes;
    private long _replyErrorStreamBytes;
    private int _replyLines;
    private string? _overflow;

    internal TmuxCommand Command { get; } = command;

    private List<string> ErrorLines { get; } = [];

    private List<string> OutputLines { get; } = [];

    internal string Sentinel { get; } = sentinel;

    internal TaskCompletionSource<IReadOnlyList<string>> Completion { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal Task Enqueued => _enqueued.Task;

    internal void MarkEnqueued() => _enqueued.TrySetResult();

    internal void Abandon()
    {
        lock (_gate)
        {
            _abandoned = true;
            _failed = false;
            ErrorLines.Clear();
            OutputLines.Clear();
        }
    }

    internal void AddBlock(
        List<string> lines,
        int blockBytes,
        bool failed,
        ControlModeLimits limits)
    {
        lock (_gate)
        {
            if (!ReserveReply(lines.Count, blockBytes, failed, limits) || _abandoned)
            {
                return;
            }

            _failed |= failed;
            (failed ? ErrorLines : OutputLines).AddRange(lines);
        }
    }

    /// <summary>Records that a block of the reply was dropped for its size.</summary>
    /// <param name="reason">Which limit it passed.</param>
    /// <param name="callerLimitExceeded">True when the caller's own reply limit was exceeded rather than the session ceiling.</param>
    internal void Overflow(string reason, bool callerLimitExceeded = false)
    {
        lock (_gate)
        {
            if (_overflow is null)
            {
                _overflow = reason;
                _callerLimitExceeded = callerLimitExceeded;
            }
        }
    }

    internal void Complete()
    {
        lock (_gate)
        {
            if (_overflow is not null && !_abandoned)
            {
                Completion.TrySetException(new ControlModeReplyLimitException(_overflow, _callerLimitExceeded));
                return;
            }

            if (!_failed)
            {
                Completion.TrySetResult([.. OutputLines]);
                return;
            }

            string reported = string.Join('\n', ErrorLines);
            Completion.TrySetException(new ControlModeCommandException(
                reported.Length == 0 ? "The tmux command failed." : reported,
                Command,
                OutputLines,
                ErrorLines));
        }
    }

    // Returns false when the reply passed a limit and the session drops it
    // rather than ending; the command then fails with the reason.
    private bool ReserveReply(
        int lineCount,
        int bytes,
        bool failed,
        ControlModeLimits limits)
    {
        string? exceeded = null;
        if (_overflow is not null)
        {
            return false;
        }

        // Match TmuxProcessTransport byte accounting: each emitted line is
        // followed by a newline terminator on its own stream.
        long blockStreamBytes = (long)bytes + lineCount;
        long currentStreamBytes = failed ? _replyErrorStreamBytes : _replyOutputStreamBytes;
        bool callerExceeded = false;
        if (maxReplyStreamBytes is int callerLimit
            && blockStreamBytes > callerLimit - currentStreamBytes)
        {
            exceeded = $"A tmux output stream exceeded {callerLimit} bytes.";
            callerExceeded = true;
        }
        else if (++_replyBlocks > limits.MaxReplyBlocks)
        {
            exceeded = $"A control-mode reply exceeded its {limits.MaxReplyBlocks}-block limit.";
        }
        else if (lineCount > limits.MaxReplyLines - _replyLines)
        {
            exceeded = $"A control-mode reply exceeded its {limits.MaxReplyLines}-line limit.";
        }
        else if (bytes > limits.MaxReplyBytes - _replyBytes)
        {
            exceeded = $"A control-mode reply exceeded its {limits.MaxReplyBytes}-byte limit.";
        }

        if (exceeded is not null)
        {
            if (!limits.FailOnlyOversizedCommand)
            {
                throw new TmuxProtocolException(exceeded, TmuxDispatchState.Unknown);
            }

            _overflow = exceeded;
            _callerLimitExceeded = callerExceeded;
            return false;
        }

        _replyLines += lineCount;
        _replyBytes += bytes;
        if (failed)
        {
            _replyErrorStreamBytes += blockStreamBytes;
        }
        else
        {
            _replyOutputStreamBytes += blockStreamBytes;
        }

        return true;
    }
}

/// <summary>A command's reply passed a limit; the session dropped it and went on.</summary>
internal sealed class ControlModeReplyLimitException(
    string reason,
    bool callerLimitExceeded = false) : Exception(reason)
{
    /// <summary>Gets whether the limit exceeded was the caller's own output cap rather than the shared session's.</summary>
    internal bool CallerLimitExceeded { get; } = callerLimitExceeded;
}

/// <summary>Reports whether a request sent through <c>SendRawAsync</c> reached the point of being written.</summary>
internal sealed class ControlModeSendProbe
{
    internal PendingControlModeCommand? Pending { get; set; }

    /// <summary>Gets whether tmux may have received the request.</summary>
    /// <remarks>A request that never reached the write cannot have run, so it is safe to send again.</remarks>
    internal bool MayHaveRun => Pending is { Enqueued.IsCompleted: true };
}
