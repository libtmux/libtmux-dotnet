using System.Diagnostics;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using LibTmux.Internal;

namespace LibTmux;

/// <summary>Reads one tmux control client and correlates what it says.</summary>
/// <remarks>
/// tmux answers on one stream that carries two different things: blocks that
/// answer a command, and notifications nobody asked for. A single reader owns
/// the stream and splits them, because two readers on one pipe would interleave
/// and neither would see a whole block.
/// </remarks>
[UnsupportedOSPlatform("windows")]
internal sealed class ControlModeSession : IControlModeSession, IControlModeEventWatermarkSource
{
    private readonly IControlModeProcess _process;
    private readonly ServerGeneration? _generation;
    private readonly TimeSpan _disposalBudget;
    private readonly ControlModeLimits _limits;
    private readonly Func<string> _sentinelFactory;
    private readonly TimeProvider _timeProvider;
    /// <summary>How many unread events are held before the oldest output is dropped.</summary>
    /// <remarks>
    /// A pane can outpace any reader, and a caller may never read
    /// <see cref="Events"/> at all, so unbounded buffering has no ceiling.
    /// The buffer drops the flooding pane's oldest output instead of blocking,
    /// since blocking would also stall the reader that completes commands, and
    /// the session then pauses that pane in tmux until the reader catches up.
    /// </remarks>
    internal const int EventBufferCapacity = 512;

    private readonly ControlModeEventBuffer _events;
    private readonly ControlModePaneFlow _flow;

    private readonly Queue<PendingControlModeCommand> _pending = new();
    private readonly SemaphoreSlim _pendingSlots;
    private readonly SemaphoreSlim _writeLock;
#if NET9_0_OR_GREATER
    private readonly Lock _disposeGate = new();
#else
    private readonly object _disposeGate = new();
#endif
    private readonly TaskCompletionSource _ready =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly Task _pump;
    private Task? _disposeTask;
    private int _stopRequested;
    private StartupTerminal? _startupTerminal;

    /// <summary>How long disposal awaits cleanup work.</summary>
    /// <remarks>
    /// Process state, close, kill, and dispose calls are synchronous. This
    /// bounds the waits they begin; it cannot preempt a synchronous process API.
    /// </remarks>
    private static readonly TimeSpan DefaultDisposalBudget = TimeSpan.FromSeconds(5);

    internal ControlModeSession(
        IControlModeProcess process,
        SemaphoreSlim? writeLock = null,
        TimeSpan? disposalBudget = null,
        ServerGeneration? generation = null,
        Func<string>? sentinelFactory = null,
        ControlModeLimits? limits = null,
        TimeProvider? timeProvider = null,
        int? eventBufferCapacity = null,
        int? eventBufferMaxBytes = null)
    {
        _process = process ?? throw new ArgumentNullException(nameof(process));
        int capacity = eventBufferCapacity ?? EventBufferCapacity;
        _flow = new ControlModePaneFlow(SendFlowCommandAsync, capacity);
        _events = new ControlModeEventBuffer(
            capacity, _flow.Dequeued, _flow.OutputDiscarded,
            maxBytes: eventBufferMaxBytes ?? ControlModeEventBuffer.DefaultMaxBytes);
        _generation = generation;
        _limits = limits ?? new ControlModeLimits();
        _pendingSlots = new SemaphoreSlim(
            _limits.MaxPendingCommands,
            _limits.MaxPendingCommands);
        _writeLock = writeLock ?? new SemaphoreSlim(1, 1);
        _disposalBudget = disposalBudget ?? DefaultDisposalBudget;
        _sentinelFactory = sentinelFactory ?? CreateSentinel;
        _timeProvider = timeProvider ?? TimeProvider.System;
        if (_disposalBudget <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(disposalBudget));
        }

        _pump = Task.Run(PumpAsync);
    }

    public IAsyncEnumerable<TmuxEvent> Events => _events.ReadAllAsync();

    long IControlModeEventWatermarkSource.CaptureEventWatermark() => _events.CaptureWatermark();

    ControlModeEventBuffer.Reader IControlModeEventWatermarkSource.CreateEventReader(
        CancellationToken cancellationToken) => _events.CreateReader(cancellationToken);

    /// <summary>Gets the process id tmux reports as this client's <c>client_pid</c>, when known.</summary>
    internal int? ClientProcessId => _process.ProcessId;

    /// <summary>Gets or sets the version of the server this session is attached to.</summary>
    /// <remarks>
    /// Set once the version has been checked. A session that has one refuses
    /// the commands that version mishandles, as the one-shot transport does;
    /// a session built without one, as a test double is, sends them all.
    /// </remarks>
    internal TmuxVersion? ServerVersion { get; set; }

    public bool IsRunning => Volatile.Read(ref _stopRequested) == 0 && !_process.HasExited;

    [UnsupportedOSPlatform("windows")]
    internal static ControlModeSession Start(
        string tmuxBinaryPath,
        IReadOnlyList<string> prefixArguments,
        string? target,
        ServerGeneration? generation,
        Action<ProcessStartInfo> configureEnvironment,
        int? eventBufferCapacity = null,
        int? eventBufferMaxBytes = null,
        string? attachFlags = null,
        bool preventServerStart = false,
        ControlModeLimits? limits = null)
    {
        ProcessStartInfo startInfo = new(tmuxBinaryPath)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        if (preventServerStart)
        {
            startInfo.ArgumentList.Add("-N");
        }

        foreach (string argument in prefixArguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        startInfo.ArgumentList.Add("-C");

        // Attaching is not decoration. A control client that never attaches is
        // told about the hierarchy but not about pane output, so %output never
        // arrives and the stream looks mysteriously quiet.
        startInfo.ArgumentList.Add("attach-session");
        if (attachFlags is not null)
        {
            startInfo.ArgumentList.Add("-f");
            startInfo.ArgumentList.Add(attachFlags);
        }

        if (target is not null)
        {
            startInfo.ArgumentList.Add("-t");
            startInfo.ArgumentList.Add(target);
        }

        configureEnvironment(startInfo);
        Process process = Process.Start(startInfo)
            ?? throw new TmuxTransportException(
                "The tmux control client did not start.",
                startInfo.ArgumentList,
                TmuxDispatchState.NotDispatched);
        limits ??= new ControlModeLimits();
        return new ControlModeSession(
            new SystemControlModeProcess(process, limits),
            generation: generation,
            limits: limits,
            eventBufferCapacity: eventBufferCapacity,
            eventBufferMaxBytes: eventBufferMaxBytes);
    }

    /// <summary>Waits until tmux has answered its own attach.</summary>
    internal Task WaitForReadyAsync(CancellationToken cancellationToken) =>
        _ready.Task.WaitAsync(cancellationToken);

    internal async Task<Exception> EnrichStartupFailureAsync(
        Exception startupFailure, CancellationToken cancellationToken)
    {
        StartupTerminal? terminal = Volatile.Read(ref _startupTerminal);
        if (terminal is null || startupFailure is OperationCanceledException)
        {
            return startupFailure;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return new OperationCanceledException(
                "Starting the tmux control client was canceled.", startupFailure, cancellationToken);
        }

        using var deadline = new CancellationTokenSource(_disposalBudget, _timeProvider);
        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        ControlModeExitDiagnostics diagnostics;
        try
        {
            diagnostics = await _process.ReadExitedDiagnosticsAsync(bounded.Token).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            diagnostics = new ControlModeExitDiagnostics(null, _process.StandardErrorTail, false, error);
        }

        string message = terminal.RawEof
            ? "The tmux control stream ended without an %exit notification."
            : "The tmux control client exited before it finished attaching.";
        if (!terminal.RawEof && terminal.Reason is not null)
        {
            message += $"\nExit notification: {terminal.Reason}";
        }

        string code = diagnostics.ExitCode?.ToString(CultureInfo.InvariantCulture) ?? "unavailable";
        message += $"\nExit code: {code}";
        if (!diagnostics.StandardErrorComplete)
        {
            message += "\nStandard error: incomplete.";
        }

        if (!string.IsNullOrWhiteSpace(diagnostics.StandardErrorTail))
        {
            message += $"\nStandard error:\n{diagnostics.StandardErrorTail.Trim()}";
        }

        Exception enriched = cancellationToken.IsCancellationRequested
            ? new OperationCanceledException(
                "Starting the tmux control client was canceled.", startupFailure, cancellationToken)
            : terminal.RawEof
                ? new EndOfStreamException(message, startupFailure)
                : new InvalidOperationException(message, startupFailure);
        foreach (object key in startupFailure.Data.Keys)
        {
            enriched.Data[key] = startupFailure.Data[key];
        }

        enriched.Data["LibTmux.ControlModeStandardErrorComplete"] = diagnostics.StandardErrorComplete;
        if (diagnostics.Failure is not null)
        {
            enriched.Data["LibTmux.ControlModeDiagnosticsFailure"] = diagnostics.Failure;
        }

        return enriched;
    }

    private sealed record StartupTerminal(bool RawEof, string? Reason);

    internal async Task VerifyAttachedGenerationAsync(CancellationToken cancellationToken)
    {
        ServerGeneration expected = _generation
            ?? throw new InvalidOperationException(
                "The control client has no expected server generation.");
        string mismatchMarker = CreateGenerationMismatchMarker();
        string expectedText = expected.ProcessId.ToString(CultureInfo.InvariantCulture)
            + ':'
            + expected.StartTime.ToString(CultureInfo.InvariantCulture);
        // Full command names can be replaced by command-alias. Parser conditions
        // expand formats first, so only a mismatch exposes this random command.
        string renderedProbe =
            $"%if \"#{{!=:{TmuxConnection.GenerationFormat},{expectedText}}}\" {mismatchMarker} %endif";
        TmuxCommand mismatchCommand = TmuxCommand.Create(mismatchMarker);

        try
        {
            IReadOnlyList<string> output = await SendCoreAsync(
                    mismatchCommand,
                    renderedProbe,
                    Encoding.UTF8.GetByteCount(renderedProbe),
                    cancellationToken)
                .ConfigureAwait(false);
            if (output.Count != 0)
            {
                throw new TmuxProtocolException(
                    "The generation probe returned unexpected output.",
                    TmuxDispatchState.Unknown);
            }
        }
        catch (ControlModeCommandException error)
            when (IsGenerationMismatch(error, mismatchMarker))
        {
            throw new StaleServerGenerationException(
                "The control client attached to a different tmux server generation.",
                expected,
                error);
        }
    }

    public Task<IReadOnlyList<string>> SendAsync(
        TmuxCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ValidateGeneration(command);
        if (ServerVersion is TmuxVersion version)
        {
            TmuxFeatureGuard.Check(version, [command.ToArguments()]);
        }

        if (IsUnsupportedRunShell(command))
        {
            throw new NotSupportedException(
                "The control session supports only direct background run-shell commands; use Server.RunShellAsync.");
        }

        // Newlines expand fourfold, so enforce the byte budget before rendering.
        return TmuxDispatchLedger.TrackAsync(SendCoreAsync(
            command,
            renderedCommand: null,
            ControlModeCommandRenderer.GetRenderedByteCount(command),
            cancellationToken));
    }

    /// <summary>Sends already-split commands as one control-input line for the one-shot transport.</summary>
    /// <param name="commands">The commands, each as its argument vector.</param>
    /// <param name="probe">Receives the request's state, so a failure can say whether tmux may have run it.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <param name="maxReplyStreamBytes">Optional per-caller reply byte limit, capped by the session limit.</param>
    /// <returns>The lines tmux printed.</returns>
    internal Task<IReadOnlyList<string>> SendRawAsync(
        IReadOnlyList<IReadOnlyList<string>> commands,
        ControlModeSendProbe probe,
        CancellationToken cancellationToken,
        int? maxReplyStreamBytes = null)
    {
        IReadOnlyList<string> first = commands[0];
        var placeholder = TmuxCommand.Create(first[0], [.. first.Skip(1)]);
        string rendered = ControlModeCommandRenderer.Render(commands);
        ThrowIfStopping();
        if (_process.HasExited)
        {
            throw new InvalidOperationException("The tmux control client has exited.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!_pendingSlots.Wait(0, CancellationToken.None))
        {
            throw new InvalidOperationException(
                $"The control-mode session reached its {_limits.MaxPendingCommands}-command pending limit.");
        }

        return SendAdmittedAsync(
            placeholder,
            rendered,
            Encoding.UTF8.GetByteCount(rendered),
            cancellationToken,
            probe,
            maxReplyStreamBytes);
    }

    private Task<IReadOnlyList<string>> SendFlowCommandAsync(TmuxCommand command) =>
        SendCoreAsync(
            command,
            renderedCommand: null,
            ControlModeCommandRenderer.GetRenderedByteCount(command),
            CancellationToken.None);

    private static bool IsUnsupportedRunShell(TmuxCommand command)
    {
        // tmux accepts unique prefixes such as run-s as run-shell.
        if (!"run-shell".StartsWith(command.Name, StringComparison.Ordinal))
        {
            return false;
        }

        IReadOnlyList<string> arguments = command.Arguments;
        bool background = false;
        for (int index = 0; index < arguments.Count; index++)
        {
            string argument = arguments[index];
            if (string.Equals(argument, "--", StringComparison.Ordinal)
                || argument.Length < 2
                || argument[0] != '-')
            {
                break;
            }

            for (int flagIndex = 1; flagIndex < argument.Length; flagIndex++)
            {
                switch (argument[flagIndex])
                {
                    case 'b':
                        background = true;
                        break;
                    case 'C':
                        return true;
                    case 'E':
                        break;
                    case 'c':
                    case 'd':
                    case 't':
                        if (flagIndex != argument.Length - 1 || ++index >= arguments.Count)
                        {
                            return true;
                        }

                        break;
                    default:
                        return true;
                }
            }
        }

        return !background;
    }

    private Task<IReadOnlyList<string>> SendCoreAsync(
        TmuxCommand command,
        string? renderedCommand,
        long renderedByteCount,
        CancellationToken cancellationToken)
    {
        ThrowIfStopping();
        if (_process.HasExited)
        {
            throw new InvalidOperationException("The tmux control client has exited.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!_pendingSlots.Wait(0, CancellationToken.None))
        {
            throw new InvalidOperationException(
                $"The control-mode session reached its {_limits.MaxPendingCommands}-command pending limit.");
        }

        return SendAdmittedAsync(
            command,
            renderedCommand,
            renderedByteCount,
            cancellationToken);
    }

    private async Task<IReadOnlyList<string>> SendAdmittedAsync(
        TmuxCommand command,
        string? renderedCommand,
        long renderedByteCount,
        CancellationToken cancellationToken,
        ControlModeSendProbe? probe = null,
        int? maxReplyStreamBytes = null)
    {
        bool transferredSlot = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            string sentinel = _sentinelFactory();
            if (string.IsNullOrEmpty(sentinel)
                || sentinel.Contains('\0', StringComparison.Ordinal)
                || sentinel.Contains('\r', StringComparison.Ordinal)
                || sentinel.Contains('\n', StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "The control-mode request fence is invalid.");
            }

            long requestBytes = renderedByteCount
                + Encoding.UTF8.GetByteCount(sentinel)
                + 2L;
            if (requestBytes > _limits.MaxRequestBytes)
            {
                throw new ArgumentException(
                    $"The control-mode request exceeds its {_limits.MaxRequestBytes}-byte limit.",
                    nameof(command));
            }

            renderedCommand ??= ControlModeCommandRenderer.Render(command);
            var pending = new PendingControlModeCommand(command, sentinel, maxReplyStreamBytes);
            if (probe is not null)
            {
                probe.Pending = pending;
            }

            Task<IReadOnlyList<string>> transaction = DispatchAndWaitAsync(
                renderedCommand,
                pending,
                cancellationToken);
            transferredSlot = true;
            return cancellationToken.CanBeCanceled
                ? await WaitForCallerAsync(transaction, pending, cancellationToken)
                    .ConfigureAwait(false)
                : await transaction.ConfigureAwait(false);
        }
        finally
        {
            if (!transferredSlot)
            {
                _pendingSlots.Release();
            }
        }
    }

    private async Task<IReadOnlyList<string>> DispatchAndWaitAsync(
        string renderedCommand,
        PendingControlModeCommand pending,
        CancellationToken cancellationToken)
    {
        Exception? dispatchFailure = null;
        bool ownsPendingSlot = true;

        try
        {
            // Queueing and writing happen together under one lock. tmux answers in
            // the order it was asked, so a caller that queued second and wrote
            // first would be handed the other caller's answer.
            await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                lock (_pending)
                {
                    ThrowIfStopping();
                    if (_process.HasExited)
                    {
                        throw new InvalidOperationException(
                            "The tmux control client has exited.");
                    }

                    // Queued before the write: a command such as kill-server can end
                    // the client as its own answer, and the pump's exit sweep must
                    // find this waiter already queued to fail it.
                    _pending.Enqueue(pending);
                    ownsPendingSlot = false;
                    pending.MarkEnqueued();
                }

                try
                {
                    await WriteRequestAsync(renderedCommand, pending.Sentinel)
                        .ConfigureAwait(false);
                }
                catch (Exception error)
                {
                    // A failed pipe write may have dispatched any prefix, including
                    // the whole command. No later reply can be correlated safely.
                    Volatile.Write(ref _stopRequested, 1);
                    dispatchFailure = error;
                    FailPending(new InvalidOperationException(
                        "The control client lost command alignment after an ambiguous write failure.",
                        error));
                    _ = pending.Completion.Task.Exception;
                }
            }
            finally
            {
                _writeLock.Release();
            }

            if (dispatchFailure is not null)
            {
                try
                {
                    await DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception cleanupFailure)
                {
                    dispatchFailure.Data["LibTmux.ControlModeCleanupFailure"] = cleanupFailure;
                }

                ExceptionDispatchInfo.Capture(dispatchFailure).Throw();
            }

            return await pending.Completion.Task.ConfigureAwait(false);
        }
        finally
        {
            if (ownsPendingSlot)
            {
                _pendingSlots.Release();
            }
        }
    }

    private async Task WriteRequestAsync(string renderedCommand, string sentinel)
    {
        string framedCommand = $"{renderedCommand}\n{sentinel}";
        await _process.WriteLineAsync(framedCommand.AsMemory(), CancellationToken.None)
            .ConfigureAwait(false);
        await _process.FlushAsync(CancellationToken.None).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<string>> WaitForCallerAsync(
        Task<IReadOnlyList<string>> transaction,
        PendingControlModeCommand pending,
        CancellationToken cancellationToken)
    {
        try
        {
            return await transaction.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            pending.Abandon();
            await Task.WhenAny(transaction, pending.Enqueued).ConfigureAwait(false);
            _ = transaction.ContinueWith(
                static completed => _ = completed.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted
                    | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            throw;
        }
    }

    private void ValidateGeneration(TmuxCommand command)
    {
        if (command.RequiredGeneration is not ServerGeneration expected)
        {
            return;
        }

        if (_generation is not ServerGeneration actual)
        {
            throw new InvalidOperationException(
                "The control client has no server generation to validate the command against.");
        }

        if (expected != actual)
        {
            throw new StaleServerGenerationException(
                "The command targets a different tmux server generation.",
                expected,
                actual);
        }
    }

    private static string CreateSentinel() =>
        $"libtmux-control-{Convert.ToHexString(RandomNumberGenerator.GetBytes(32))}";

    private static string CreateGenerationMismatchMarker() =>
        $"libtmux-generation-{Convert.ToHexString(RandomNumberGenerator.GetBytes(32))}";

    private static bool IsGenerationMismatch(
        ControlModeCommandException error,
        string mismatchMarker) =>
        error.OutputLines.Count == 0
        && error.ErrorLines.Count == 1
        && string.Equals(
            error.ErrorLines[0],
            $"parse error: unknown command: {mismatchMarker}",
            StringComparison.Ordinal);

    public async ValueTask DisposeAsync()
    {
        Task disposal;
        lock (_disposeGate)
        {
            Volatile.Write(ref _stopRequested, 1);
            disposal = _disposeTask ??= DisposeCoreAsync();
        }

        _flow.Stop();

        await disposal.ConfigureAwait(false);
    }

    private Task DisposeCoreAsync() => new ControlModeDisposer(
        _process,
        _writeLock,
        _pump,
        _disposalBudget,
        _timeProvider).DisposeAsync();

    private void ThrowIfStopping() =>
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _stopRequested) != 0, this);

    private async Task PumpAsync()
    {
        bool sawExit = false;
        string? exitReason = null;
        Exception? pumpFailure = null;
        try
        {
            while (await _process.ReadLineAsync().ConfigureAwait(false) is string line)
            {
                if (ControlModeGuard.TryParse(line, out ControlModeGuard guard))
                {
                    if (guard.Kind != ControlModeGuardKind.Begin)
                    {
                        throw new TmuxProtocolException(
                            "The tmux control client sent a block guard outside a block.",
                            TmuxDispatchState.Unknown);
                    }

                    await ReadBlockAsync(guard).ConfigureAwait(false);
                    continue;
                }

                if (ControlModeGuard.HasReservedName(line))
                {
                    throw new TmuxProtocolException(
                        "The tmux control client sent a malformed block guard.",
                        TmuxDispatchState.Unknown);
                }

                if (!line.StartsWith('%'))
                {
                    throw new TmuxProtocolException(
                        "The tmux control client sent output outside a block.",
                        TmuxDispatchState.Unknown);
                }

                (string name, IReadOnlyList<string> arguments) = SplitNotification(line);
                if (string.Equals(name, "exit", StringComparison.Ordinal))
                {
                    sawExit = true;
                    exitReason = arguments.Count == 0 ? null : string.Join(' ', arguments);
                    if (!_ready.Task.IsCompleted)
                    {
                        Volatile.Write(ref _startupTerminal, new StartupTerminal(false, exitReason));
                    }

                    break;
                }

                _events.TryWrite(ToEvent(name, arguments));
            }

            if (!sawExit && Volatile.Read(ref _stopRequested) == 0)
            {
                if (!_ready.Task.IsCompleted)
                {
                    Volatile.Write(ref _startupTerminal, new StartupTerminal(true, null));
                }

                throw new EndOfStreamException(WithStandardError(
                    "The tmux control stream ended without an %exit notification."));
            }
        }
        catch (Exception error)
        {
            pumpFailure = error;
            throw;
        }
        finally
        {
            if (pumpFailure is null)
            {
                _events.TryWrite(new TmuxExitEvent(exitReason));
            }

            _flow.Stop();
            _events.Complete(pumpFailure);
            string terminalMessage = _ready.Task.IsCompletedSuccessfully
                ? "The tmux control client exited before answering a pending command."
                : "The tmux control client exited before it finished attaching.";
            Exception terminalFailure = pumpFailure ?? new InvalidOperationException(
                WithStandardError(terminalMessage));
            _ready.TrySetException(terminalFailure);
            StopAndFailPending(terminalFailure);
        }
    }

    private async Task ReadBlockAsync(ControlModeGuard begin)
    {
        // Only a matching %end or %error terminates a block; output may start with %.
        List<string> lines = [];
        int blockBytes = 0;
        bool failed = false;
        bool terminated = false;

        string? overflow = null;
        while (true)
        {
            string? line;
            try
            {
                line = await _process.ReadLineAsync().ConfigureAwait(false);
            }
            catch (ControlModeOversizedLineException error)
            {
                // Read to the end of the line, so the block's own end is still found.
                overflow ??= error.Message;
                continue;
            }

            if (line is null)
            {
                break;
            }

            if (ControlModeGuard.TryParse(line, out ControlModeGuard guard)
                && guard.Matches(begin))
            {
                if (guard.Kind == ControlModeGuardKind.End)
                {
                    terminated = true;
                    break;
                }

                if (guard.Kind == ControlModeGuardKind.Error)
                {
                    failed = true;
                    terminated = true;
                    break;
                }
            }

            if (overflow is not null)
            {
                continue;
            }

            if (lines.Count >= _limits.MaxBlockLines)
            {
                overflow = $"A control-mode block exceeded its {_limits.MaxBlockLines}-line limit.";
                if (!_limits.FailOnlyOversizedCommand)
                {
                    throw new TmuxProtocolException(overflow, TmuxDispatchState.Unknown);
                }

                continue;
            }

            int lineBytes = Encoding.UTF8.GetByteCount(line);
            if (lineBytes > _limits.MaxBlockBytes - blockBytes)
            {
                overflow = $"A control-mode block exceeded its {_limits.MaxBlockBytes}-byte limit.";
                if (!_limits.FailOnlyOversizedCommand)
                {
                    throw new TmuxProtocolException(overflow, TmuxDispatchState.Unknown);
                }

                continue;
            }

            lines.Add(line);
            blockBytes += lineBytes;
        }

        if (!terminated)
        {
            throw new TmuxProtocolException(
                "The tmux control client ended before its command block was terminated.",
                TmuxDispatchState.Unknown);
        }

        // Attach's reply is the readiness block; enqueuing it shifts every later reply.
        InvalidOperationException? attachFailure = failed
            ? new InvalidOperationException(WithStandardError(
                lines.Count == 0 ? "The tmux attach failed." : string.Join('\n', lines)))
            : null;
        bool completedReadiness = attachFailure is null
            ? _ready.TrySetResult()
            : _ready.TrySetException(attachFailure);
        if (completedReadiness)
        {
            return;
        }

        // Hooks use flag 0 and may interleave with the caller's work. Only
        // control-input commands use flag 1 and belong to a pending request.
        if (begin.Flags != 1)
        {
            return;
        }

        if (overflow is not null)
        {
            lock (_pending)
            {
                if (_pending.Count > 0)
                {
                    _pending.Peek().Overflow(overflow);
                }
            }

            return;
        }

        PendingControlModeCommand? pending;
        lock (_pending)
        {
            pending = _pending.Count == 0 ? null : _pending.Peek();
        }

        if (pending is null)
        {
            throw new TmuxProtocolException(
                "The tmux control client sent a command block with no pending request.",
                TmuxDispatchState.Unknown);
        }

        string sentinelError = $"parse error: unknown command: {pending.Sentinel}";
        if (failed && lines.Count == 1 && string.Equals(
            lines[0],
            sentinelError,
            StringComparison.Ordinal))
        {
            CompletePending(pending);
            return;
        }

        if (failed && lines.Any(line => line.Contains(
            pending.Sentinel,
            StringComparison.Ordinal)))
        {
            throw new TmuxProtocolException(
                "The tmux control client returned an unrecognized request fence.",
                TmuxDispatchState.Unknown);
        }

        // tmux accepts refresh and any unique prefix as refresh-client.
        if (!failed
            && pending.Command.Name.Length >= 3
            && "refresh-client".StartsWith(pending.Command.Name, StringComparison.Ordinal))
        {
            PublishPaneFlow(lines);
        }

        pending.AddBlock(lines, blockBytes, failed, _limits);
    }

    // tmux writes the %pause or %continue a refresh-client -A causes inside
    // that command's own reply block, not as a notification of its own.
    private void PublishPaneFlow(List<string> lines)
    {
        foreach (string line in lines)
        {
            if (!line.StartsWith('%'))
            {
                continue;
            }

            (string name, IReadOnlyList<string> arguments) = SplitNotification(line);
            if (ToEvent(name, arguments) is TmuxPanePausedEvent or TmuxPaneContinuedEvent)
            {
                _events.TryWrite(ToEvent(name, arguments));
            }
        }
    }

    private void CompletePending(PendingControlModeCommand pending)
    {
        lock (_pending)
        {
            if (_pending.Count == 0 || !ReferenceEquals(_pending.Peek(), pending))
            {
                throw new TmuxProtocolException(
                    "The tmux control client lost its request boundary.",
                    TmuxDispatchState.Unknown);
            }

            _pending.Dequeue();
        }

        _pendingSlots.Release();
        pending.Complete();
    }

    private static (string Name, IReadOnlyList<string> Arguments) SplitNotification(string line)
    {
        string body = line[1..];
        int separator = body.IndexOf(' ', StringComparison.Ordinal);
        return separator < 0
            ? (body, [])
            : (body[..separator], body[(separator + 1)..].Split(' '));
    }

    private static TmuxEvent ToEvent(string name, IReadOnlyList<string> arguments)
    {
        if (arguments is [string paneText] && PaneId.TryParse(paneText, out PaneId flowPane))
        {
            switch (name)
            {
                case "pause":
                    return new TmuxPanePausedEvent(flowPane);
                case "continue":
                    return new TmuxPaneContinuedEvent(flowPane);
            }
        }

        if (!string.Equals(name, "output", StringComparison.Ordinal)
            || arguments.Count == 0
            || !PaneId.TryParse(arguments[0], out PaneId pane))
        {
            // The pump must not throw: a hostile or unrecognized %output line
            // arrives named but unparsed rather than faulting the whole stream.
            return new TmuxNotificationEvent(name, arguments);
        }

        // Only the pane id is a word. Everything after the first space is the
        // payload, which may hold spaces of its own.
        string payload = arguments.Count == 1
            ? string.Empty
            : string.Join(' ', arguments.Skip(1));
        return new TmuxOutputEvent(pane, DecodeOutput(payload));
    }

    // control.c writes a byte below 0x20, or a backslash, as \ooo and every
    // other byte as itself, so octal is the only escape in %output. Any other
    // backslash came from projecting bytes that were not UTF-8, and stays.
    private static string DecodeOutput(string payload)
    {
        if (!payload.Contains('\\', StringComparison.Ordinal))
        {
            return payload;
        }

        StringBuilder text = new(payload.Length);
        for (int index = 0; index < payload.Length; index++)
        {
            if (payload[index] == '\\'
                && index + 3 < payload.Length
                && IsOctal(payload[index + 1])
                && IsOctal(payload[index + 2])
                && IsOctal(payload[index + 3]))
            {
                text.Append((char)(((payload[index + 1] - '0') * 64)
                    + ((payload[index + 2] - '0') * 8)
                    + (payload[index + 3] - '0')));
                index += 3;
                continue;
            }

            text.Append(payload[index]);
        }

        return text.ToString();

        static bool IsOctal(char digit) => digit is >= '0' and <= '7';
    }

    private string WithStandardError(string message)
    {
        string standardError = _process.StandardErrorTail.Trim();
        return standardError.Length == 0
            ? message
            : $"{message}\nStandard error:\n{standardError}";
    }

    private void FailPending(Exception? failure = null)
    {
        failure ??= new InvalidOperationException(
            "The tmux control client exited before answering.");
        int released = 0;
        lock (_pending)
        {
            while (_pending.Count > 0)
            {
                _pending.Dequeue().Completion.TrySetException(failure);
                released++;
            }
        }

        if (released > 0)
        {
            _pendingSlots.Release(released);
        }
    }

    private void StopAndFailPending(Exception failure)
    {
        int released = 0;
        lock (_pending)
        {
            Volatile.Write(ref _stopRequested, 1);
            while (_pending.Count > 0)
            {
                _pending.Dequeue().Completion.TrySetException(failure);
                released++;
            }
        }

        if (released > 0)
        {
            _pendingSlots.Release(released);
        }
    }

}
