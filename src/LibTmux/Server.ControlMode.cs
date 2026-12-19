using System.Runtime.Versioning;
using LibTmux.Internal;

namespace LibTmux;

// Opens a live control client on this server.
public sealed partial class Server
{
    /// <summary>Starts a tmux control client and keeps it running.</summary>
    /// <param name="target">
    /// The session to attach to, or <see langword="null" /> to let tmux pick
    /// the most recently used one.
    /// </param>
    /// <param name="cancellationToken">Cancels starting the client.</param>
    /// <returns>A session that reports what tmux does until it is disposed.</returns>
    /// <remarks>
    /// This is the streaming counterpart to the one-shot methods, not a mode
    /// they can be switched into. The one-shot methods send their commands over
    /// a control client of their own, which the library keeps on each server
    /// and leaves out of every listing; it reports nothing and is not the
    /// client returned here. Hold the returned session and read
    /// <see cref="IControlModeSession.Events" /> to see what tmux does.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The handle has no connection.</exception>
    /// <exception cref="StaleServerGenerationException">
    /// The endpoint changed servers while the control client was attaching.
    /// </exception>
    /// <exception cref="TmuxVersionTooLowException">
    /// The server is older than tmux 3.7, which a control client can crash
    /// while it attaches. Nothing is attached.
    /// </exception>
    [UnsupportedOSPlatform("windows")]
    public Task<IControlModeSession> EnterControlModeAsync(
        string? target = null,
        CancellationToken cancellationToken = default) =>
        EnterControlModeAsync(target, attachFlags: null, cancellationToken);

    // Client flags given here are set by the attach itself, before tmux can
    // queue any pane output for the client.
    [UnsupportedOSPlatform("windows")]
    internal async Task<IControlModeSession> EnterControlModeAsync(
        string? target,
        string? attachFlags,
        CancellationToken cancellationToken)
    {
        TmuxConnection connection = _connection
            ?? throw new InvalidOperationException("The server handle has no connection.");

        // Attaching needs a session to attach to, and a server with none exits
        // the moment it is started. Discovering first turns "no server" into
        // the ordinary connection error rather than a client that dies at once.
        Server live = await RediscoverCurrentGenerationAsync(cancellationToken, _generation)
            .ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (!connection.SupportsControlMode)
        {
            throw new NotSupportedException(
                connection.ControlModeUnsupportedMessage
                ?? "This multiplexer dialect does not support control mode.");
        }

        // Decided on the checked daemon before any client attaches: a control
        // client that attaches to a server older than this can crash it.
        TmuxVersion daemon = live.Version
            ?? throw new TmuxProtocolException(
                "The server reported no version.",
                TmuxDispatchState.NotDispatched);
        if (daemon < TmuxControlTransport.FirstSafeVersion)
        {
            throw new TmuxVersionTooLowException(
                $"A library-managed control client needs tmux {TmuxControlTransport.FirstSafeVersion}: "
                + $"earlier servers can crash while it attaches; detected {daemon}.",
                TmuxControlTransport.FirstSafeVersion,
                daemon,
                TmuxDispatchState.NotDispatched,
                "control-mode",
                "attach-session");
        }

        ControlModeSession session = ControlModeSession.Start(
            connection.Options.TmuxBinaryPath,
            connection.PrefixArguments,
            target,
            live.Generation!.Value,
            startInfo => TmuxConnection.ApplyChildEnvironment(
                startInfo,
                connection.Options.ChildEnvironment),
            connection.Options.ControlModeEventBufferCapacity,
            connection.Options.ControlModeEventBufferMaxBytes,
            attachFlags,
            // The daemon's version was just checked, so a client that finds it gone
            // must not start another one.
            preventServerStart: true);
        session.ServerVersion = daemon;

        // Attaching is asynchronous, and a caller who sends a command before
        // tmux has answered its own attach would be handed that answer.
        try
        {
            await session.WaitForReadyAsync(cancellationToken).ConfigureAwait(false);
            await session.VerifyAttachedGenerationAsync(cancellationToken).ConfigureAwait(false);

            // A control client keeps the classic window_layout form unless
            // told otherwise, disagreeing with the JSON form a plain
            // client's snapshot reads on tmux 3.8+ (the shape the Go and
            // TypeScript ports also measured); earlier tmux ignores the flag.
            await session
                .SendAsync(TmuxCommand.Create("refresh-client", "-f", "new-layouts"), cancellationToken)
                .ConfigureAwait(false);
            return session;
        }
        catch (Exception startupFailure)
        {
            Exception reported = await session.EnrichStartupFailureAsync(startupFailure, cancellationToken)
                .ConfigureAwait(false);
            try
            {
                await session.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception cleanupFailure)
            {
                reported.Data["LibTmux.ControlModeCleanupFailure"] = cleanupFailure;
            }

            if (ReferenceEquals(reported, startupFailure))
            {
                throw;
            }

            throw reported;
        }
    }
}
