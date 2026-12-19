using System.Globalization;
using System.Runtime.Versioning;
using LibTmux.Internal;

namespace LibTmux;

public sealed partial class Server
{
    /// <summary>Builds the arguments a shell request sends.</summary>
    /// <remarks>
    /// Three of these flags arrived at different tmux versions, so this stays
    /// on the server that knows which one is answering rather than becoming a
    /// helper a caller could reach without that knowledge.
    /// </remarks>
    internal List<string> BuildRunShellArguments(
        RunShellRequest request,
        TmuxVersion? version = null,
        string? rawVersion = null)
    {
        TmuxVersion? effectiveVersion = version ?? Version;
        string? effectiveRawVersion = rawVersion ?? RawVersion;
        List<string> arguments = ["run-shell"];
        ServerUtilities.AddFlag(arguments, request.Background, "-b");
        ServerUtilities.AddFlag(arguments, request.AsTmuxCommand, "-C");
        if (request.ShowStandardError
            && RequiresCapability(
                effectiveVersion,
                effectiveRawVersion,
                ServerUtilities.RunShellStandardErrorCapability,
                LogRunShellStandardError))
        {
            arguments.Add("-E");
        }

        if (request.WorkingDirectory is not null
            && RequiresCapability(
                effectiveVersion,
                effectiveRawVersion,
                ServerUtilities.RunShellWorkingDirectoryCapability,
                LogRunShellWorkingDirectory))
        {
            ServerUtilities.AddValue(arguments, "-c", request.WorkingDirectory);
        }

        ServerUtilities.AddValue(
            arguments,
            "-d",
            // tmux reads the delay as a decimal number of seconds.
            request.Delay is TimeSpan delay
                ? delay.TotalSeconds.ToString("0.######", CultureInfo.InvariantCulture)
                : null);
        ServerUtilities.AddValue(arguments, "-t", request.TargetPane);
        ServerUtilities.EndOptions(arguments);
        arguments.Add(request.Command);
        if (request.Arguments is { Count: > 0 } extra
            && RequiresCapability(
                effectiveVersion,
                effectiveRawVersion,
                ServerUtilities.RunShellArgumentsCapability,
                LogRunShellArguments))
        {
            arguments.AddRange(extra);
        }

        return arguments;
    }

    /// <summary>Runs a shell command and reports what it printed.</summary>
    /// <param name="request">What to run, and how.</param>
    /// <param name="cancellationToken">
    /// Cancels waiting for tmux's reply. The spawned command continues in tmux.
    /// </param>
    /// <returns>
    /// The output lines (empty when the command printed nothing), or
    /// <see langword="null" /> when <see cref="RunShellRequest.Background" />
    /// prevented tmux from capturing output.
    /// </returns>
    /// <remarks>
    /// The directory flag arrived in tmux 3.4, the error-output flag in 3.6,
    /// and passing arguments without a shell in 3.7.
    /// A foreground request that names no pane needs tmux 3.5: on 3.3a and 3.4
    /// the shell's text goes to a pane in view mode and cannot be returned.
    /// A foreground job can delay daemon exit during <see cref="KillAsync" />.
    /// </remarks>
    /// <exception cref="TmuxVersionTooLowException">
    /// The request waits for output, names no pane, and tmux is older than 3.5.
    /// </exception>
    [UnsupportedOSPlatform("windows")]
    public async Task<IReadOnlyList<string>?> RunShellAsync(
        RunShellRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        bool needsOutputCheck = !request.Background && !request.AsTmuxCommand && request.TargetPane is null;
        bool needsCapabilityCheck = request.ShowStandardError
            || request.WorkingDirectory is not null
            || request.Arguments is { Count: > 0 };
        (TmuxVersion? resolvedVersion, string? resolvedRawVersion) =
            await ResolveCapabilityVersionAsync(needsOutputCheck || needsCapabilityCheck, cancellationToken)
                .ConfigureAwait(false);

        // tmux 3.3a and 3.4 send a foreground job's output to a view-mode
        // pane unless a pane is named, so there is nothing to capture.
        if (needsOutputCheck && resolvedVersion is TmuxVersion running)
        {
            Support.WorkaroundClaim captured = Support.Capabilities.Workaround("run-shell-output-in-copy-mode");
            if (captured.Affects(running))
            {
                throw new TmuxVersionTooLowException(
                    $"Captured run-shell output needs tmux {captured.Until}: earlier releases "
                    + $"show it in a pane instead of returning it; detected {running}.",
                    captured.Until,
                    running,
                    TmuxDispatchState.NotDispatched,
                    captured.Id,
                    "run-shell",
                    captured.SafeReleases);
            }
        }

        List<string> arguments = BuildRunShellArguments(request, resolvedVersion, resolvedRawVersion);

        TmuxCommandResult result = await _commandDispatcher
            .ExecuteAsync(arguments, cancellationToken)
            .ConfigureAwait(false);
        TmuxCommandFailure.ThrowIfFailed(result, "run-shell");

        // Nothing has run yet when tmux was told not to wait, so there is
        // nothing it could report.
        return request.Background ? null : result.StandardOutputLines;
    }

    /// <summary>Runs one tmux command or another depending on a shell command.</summary>
    /// <param name="request">What to test, and what to run either way.</param>
    /// <param name="cancellationToken">Cancels the tmux command.</param>
    [UnsupportedOSPlatform("windows")]
    public Task IfShellAsync(IfShellRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return RunUtilityAsync(BuildIfShellArguments(request), cancellationToken);
    }

    internal static List<string> BuildIfShellArguments(IfShellRequest request)
    {
        List<string> arguments = ["if-shell"];
        ServerUtilities.AddFlag(arguments, request.Background, "-b");
        ServerUtilities.AddValue(arguments, "-t", request.TargetPane);
        ServerUtilities.EndOptions(arguments);
        arguments.Add(request.ShellCommand);
        arguments.Add(ControlModeCommandRenderer.Render([request.ThenCommand]));
        if (request.ElseCommand is { Count: > 0 } otherwise)
        {
            arguments.Add(ControlModeCommandRenderer.Render([otherwise]));
        }

        return arguments;
    }

    /// <summary>Waits on, signals, locks, or unlocks a tmux channel.</summary>
    /// <param name="request">Which channel, and what to do with it.</param>
    /// <param name="cancellationToken">
    /// Cancels waiting for tmux's reply. For <see cref="TmuxWaitMode.Wait" />
    /// this kills the client, and tmux before 3.8 keeps its queue entry, which
    /// takes the next signal: a signal sent while nothing else waits is then
    /// spent on that entry instead of waking the next wait. Prefer
    /// <see cref="OpenWaitChannel" /> whenever a <see cref="TmuxWaitMode.Wait" />
    /// needs a deadline. For
    /// <see cref="TmuxWaitMode.Lock" /> cancelling never kills the client, since
    /// tmux hands a released lock to whichever queued client is still alive: the
    /// client keeps running, and a lock it goes on to acquire is released again
    /// automatically once this call has already given up on it. A lock that is
    /// never released therefore keeps one tmux client queued per cancelled call.
    /// </param>
    /// <remarks>
    /// Waiting blocks until something else signals the channel, so a call that
    /// waits does not return on its own. A wait or a lock is not bounded by
    /// <see cref="ServerConnectionOptions.CommandTimeout" />: it waits for another
    /// client by design, and ending it would leave tmux holding its place.
    /// </remarks>
    [UnsupportedOSPlatform("windows")]
    public Task WaitForAsync(WaitForRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Mode switch
        {
            TmuxWaitMode.Lock => WaitForLockAsync(request, cancellationToken),
            TmuxWaitMode.Wait => WaitForSignalAsync(request, cancellationToken),
            _ => RunUtilityAsync(BuildWaitForArguments(request), cancellationToken),
        };
    }

    // A wait blocks until another client signals, so the command timeout
    // would kill it while tmux keeps its place in the queue.
    [UnsupportedOSPlatform("windows")]
    private async Task WaitForSignalAsync(WaitForRequest request, CancellationToken cancellationToken)
    {
        List<string> arguments = BuildWaitForArguments(request);
        TmuxCommandResult result = await _commandDispatcher
            .ExecuteBlockingAsync(arguments, cancellationToken)
            .ConfigureAwait(false);
        TmuxCommandFailure.ThrowIfFailed(result, arguments[0]);
    }

    // A killed locker leaves its queue entry behind, and tmux hands the lock
    // to it forever, so a Lock request is never cancelled once dispatched --
    // only this attempt's own wait for it is. A lock the abandoned request
    // goes on to acquire is released again here instead.
    [UnsupportedOSPlatform("windows")]
    private async Task WaitForLockAsync(WaitForRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        List<string> arguments = BuildWaitForArguments(request);
        Task<TmuxCommandResult> locking = _commandDispatcher.ExecuteBlockingAsync(arguments, CancellationToken.None);
        try
        {
            TmuxCommandResult result = await locking.WaitAsync(cancellationToken).ConfigureAwait(false);
            TmuxCommandFailure.ThrowIfFailed(result, arguments[0]);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _ = ReleaseIfAcquiredAsync(locking, request.Channel);
            throw;
        }
    }

    [UnsupportedOSPlatform("windows")]
    private async Task ReleaseIfAcquiredAsync(Task<TmuxCommandResult> locking, string channel)
    {
        TmuxCommandResult result;
        try
        {
            result = await locking.ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Every way this dispatch can fail means the lock request never
            // reached the server or the server rejected it, so this abandoned
            // caller is holding nothing that needs releasing.
            return;
        }

        if (result.ExitCode != 0 || result.StandardErrorLines.Count > 0)
        {
            return;
        }

        try
        {
            await RunUtilityAsync(
                    BuildWaitForArguments(new WaitForRequest(channel, TmuxWaitMode.Unlock)),
                    CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (TmuxCommandException)
        {
            // Best effort: the server may be gone, or another release already
            // cleared it.
        }
    }

    /// <summary>Opens a wait on a channel that survives a timed attempt.</summary>
    /// <param name="channel">The channel to wait on.</param>
    /// <returns>The open wait, which must be disposed to withdraw it.</returns>
    /// <remarks>
    /// Prefer this to <see cref="WaitForAsync" /> whenever the wait has a
    /// deadline. Cancelling a waiting <c>wait-for</c> kills its client, and tmux
    /// before 3.8 keeps the registration, which takes the next signal.
    /// </remarks>
    [UnsupportedOSPlatform("windows")]
    public TmuxWaitChannel OpenWaitChannel(string channel) => new(this, channel);

    internal static List<string> BuildWaitForArguments(WaitForRequest request)
    {
        List<string> arguments = ["wait-for"];
        if (ServerUtilities.GetWaitModeFlag(request.Mode) is string flag)
        {
            arguments.Add(flag);
        }

        ServerUtilities.EndOptions(arguments);
        arguments.Add(request.Channel);
        return arguments;
    }
}
