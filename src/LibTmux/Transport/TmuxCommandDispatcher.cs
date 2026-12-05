using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;

namespace LibTmux.Internal;

internal sealed class TmuxCommandDispatcher
{
    private readonly Func<IReadOnlyList<string>, CancellationToken, Task<TmuxCommandResult>> _execute;

    // Grouping needs a real transport: tmux splits the commands itself, and a
    // joined semicolon would just be data. A stub executor leaves this null.
    private readonly Func<
        IReadOnlyList<IReadOnlyList<string>>,
        CancellationToken,
        Task<TmuxCommandResult>>? _executeGroup;

    private readonly TmuxCommandContext? _context;

    [UnsupportedOSPlatform("windows")]
    internal TmuxCommandDispatcher(TmuxProcessTransport transport)
    {
        ArgumentNullException.ThrowIfNull(transport);
        _execute = transport.ExecuteAsync;
        _executeGroup = (commands, cancellationToken) => transport.ExecuteAsync(
            TmuxCommandRequest.Group([.. commands]),
            cancellationToken);
    }

    internal TmuxCommandDispatcher(
        Func<IReadOnlyList<string>, CancellationToken, Task<TmuxCommandResult>> execute,
        TmuxCommandContext? context = null,
        Func<
            IReadOnlyList<IReadOnlyList<string>>,
            CancellationToken,
            Task<TmuxCommandResult>>? executeGroup = null)
    {
        ArgumentNullException.ThrowIfNull(execute);
        _execute = execute;
        _executeGroup = executeGroup;
        _context = context;
    }

    [UnsupportedOSPlatform("windows")]
    internal Task<TmuxCommandResult> ExecuteGroupAsync(
        IReadOnlyList<IReadOnlyList<string>> commands,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(commands);
        if (_executeGroup is null)
        {
            throw new NotSupportedException(
                "This dispatcher cannot run a grouped command.");
        }

        return ExecuteGroupAsync(commands, _executeGroup, cancellationToken);
    }

    /// <summary>Runs a group through an executor of the caller's choosing.</summary>
    /// <remarks>
    /// A chain that carries an entity's generation runs through the guard
    /// rather than this dispatcher's own executor. It is still one tmux
    /// command, so it gets the same span, measurement, log and timeout.
    /// </remarks>
    [UnsupportedOSPlatform("windows")]
    internal async Task<TmuxCommandResult> ExecuteGroupAsync(
        IReadOnlyList<IReadOnlyList<string>> commands,
        Func<
            IReadOnlyList<IReadOnlyList<string>>,
            CancellationToken,
            Task<TmuxCommandResult>> executeGroup,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(executeGroup);
        foreach (IReadOnlyList<string> command in commands)
        {
            ValidateArguments(command);
        }

        // A group is one tmux run, so it is recorded once, under the arguments
        // tmux actually received.
        string[] flattened = [.. commands.SelectMany(static c => c)];
        string? socket = _context?.Socket;
        using Activity? activity = TmuxInstrumentation.StartCommand(flattened, socket);
        using var deadline = new Deadline(_context?.CommandTimeout, cancellationToken);
        long started = Stopwatch.GetTimestamp();
        TmuxCommandResult result;
        try
        {
            result = await executeGroup(commands, deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException error)
            when (deadline.Expired && !cancellationToken.IsCancellationRequested)
        {
            TmuxTransportException expired = Timeout(flattened);
            TmuxInstrumentation.Fail(activity, started, flattened, socket, expired);
            throw new TmuxTransportException(
                expired.Message,
                flattened,
                TmuxDispatchState.Unknown,
                error);
        }
        catch (Exception error)
        {
            TmuxInstrumentation.Fail(activity, started, flattened, socket, error);
            throw;
        }

        TmuxInstrumentation.Complete(activity, started, flattened, socket, result.ExitCode);
        TmuxLog.CommandCompleted(_context, flattened, result);
        return result;
    }

    /// <summary>Gets how long one command may take, or null when it is not bounded.</summary>
    internal TimeSpan? CommandTimeout => _context?.CommandTimeout;

    [UnsupportedOSPlatform("windows")]
    internal Task<TmuxCommandResult> ExecuteAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default,
        CancellationToken callerCancellationToken = default) =>
        ExecuteWithinAsync(arguments, _context?.CommandTimeout, cancellationToken, callerCancellationToken);

    /// <summary>Runs a command that waits for another client by design, outside the command timeout.</summary>
    /// <param name="arguments">The command, such as a blocking <c>wait-for</c>.</param>
    /// <param name="cancellationToken">Cancels the command.</param>
    /// <returns>The command's result.</returns>
    [UnsupportedOSPlatform("windows")]
    internal Task<TmuxCommandResult> ExecuteBlockingAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default) =>
        ExecuteWithinAsync(arguments, limit: null, cancellationToken);

    [UnsupportedOSPlatform("windows")]
    private async Task<TmuxCommandResult> ExecuteWithinAsync(
        IReadOnlyList<string> arguments,
        TimeSpan? limit,
        CancellationToken cancellationToken,
        CancellationToken callerCancellationToken = default)
    {
        ValidateArguments(arguments);
        string[] copy = [.. arguments];
        string? socket = _context?.Socket;
        using Activity? activity = TmuxInstrumentation.StartCommand(copy, socket);
        using var deadline = new Deadline(limit, cancellationToken);
        long started = Stopwatch.GetTimestamp();
        TmuxCommandResult result;
        try
        {
            result = await _execute(copy, deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException error) when (callerCancellationToken.IsCancellationRequested
            && error.CancellationToken == deadline.Token && error.CancellationToken != callerCancellationToken)
        {
            OperationCanceledException canceled = TmuxOperationCanceledException.WithCallerToken(error, callerCancellationToken);
            TmuxInstrumentation.Fail(activity, started, copy, socket, canceled);
            throw canceled;
        }
        catch (OperationCanceledException error) when (deadline.Expired
            && !cancellationToken.IsCancellationRequested && !callerCancellationToken.IsCancellationRequested)
        {
            TmuxTransportException expired = Timeout(copy);
            TmuxInstrumentation.Fail(activity, started, copy, socket, expired);
            throw new TmuxTransportException(
                expired.Message,
                copy,
                TmuxDispatchState.Unknown,
                error);
        }
        catch (Exception error)
        {
            TmuxInstrumentation.Fail(activity, started, copy, socket, error);
            throw;
        }

        TmuxInstrumentation.Complete(activity, started, copy, socket, result.ExitCode);
        TmuxLog.CommandCompleted(_context, copy, result);

        // Only the subcommand counts: the text has-session typed into a pane
        // is not a question about a session.
        if (copy.Length > 0
            && string.Equals(copy[0], "has-session", StringComparison.Ordinal)
            && result.StandardOutputLines.Count == 0
            && result.StandardErrorLines.Count > 0)
        {
            return new TmuxCommandResult(
                result.Arguments,
                result.ExitCode,
                result.StandardOutput,
                result.StandardError,
                [result.StandardErrorLines[0]],
                result.StandardErrorLines);
        }

        return result;
    }

    /// <summary>Bounds one command by the connection's timeout, if it set one.</summary>
    /// <remarks>
    /// The caller's own cancellation keeps its meaning: only an expiry this
    /// source raised is reported as a timeout, so a caller who cancels still
    /// sees cancellation.
    /// </remarks>
    [SuppressMessage(
        "Design",
        "CA1001:Types that own disposable fields should be disposable",
        Justification = "It is disposable; the rule does not see a struct's own Dispose.")]
    internal readonly struct Deadline : IDisposable
    {
        private readonly CancellationTokenSource? _expiry;
        private readonly CancellationTokenSource? _linked;

        internal Deadline(TimeSpan? limit, CancellationToken cancellationToken)
        {
            if (limit is not TimeSpan span)
            {
                _expiry = null;
                _linked = null;
                Token = cancellationToken;
                return;
            }

            _expiry = new CancellationTokenSource(span);
            _linked = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                _expiry.Token);
            Token = _linked.Token;
        }

        internal CancellationToken Token { get; }

        internal bool Expired => _expiry?.IsCancellationRequested ?? false;

        public void Dispose()
        {
            _linked?.Dispose();
            _expiry?.Dispose();
        }
    }

    private TmuxTransportException Timeout(IReadOnlyList<string> arguments) =>
        new(
            $"tmux did not answer within {_context?.CommandTimeout}.",
            arguments,
            TmuxDispatchState.Unknown);

    internal static void ValidateArguments(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (arguments.Count == 0)
        {
            throw new ArgumentException("At least one tmux argument is required.", nameof(arguments));
        }

        if (arguments.Any(static argument => argument is null))
        {
            throw new ArgumentException("Tmux arguments cannot be null.", nameof(arguments));
        }
    }
}
