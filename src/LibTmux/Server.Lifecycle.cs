using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using LibTmux.Internal;

namespace LibTmux;

// Liveness may answer false; teardown failures propagate because command
// delivery is part of the answer.
public sealed partial class Server
{
    private const int SettleAttempts = 200;
    private static readonly TimeSpan SettleInterval = TimeSpan.FromMilliseconds(5);
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Starts the tmux server without creating a session.</summary>
    /// <param name="cancellationToken">Cancels the tmux command.</param>
    /// <remarks>
    /// No handle comes back because there may be nothing to describe: a tmux
    /// server holding no sessions exits as soon as it starts. Materialize with
    /// <see cref="ConnectAsync(CancellationToken)" /> once a session exists.
    /// </remarks>
    [UnsupportedOSPlatform("windows")]
    public async Task StartServerAsync(CancellationToken cancellationToken = default)
    {
        TmuxCommandResult result = await Dispatch(["start-server"], cancellationToken)
            .ConfigureAwait(false);
        TmuxCommandFailure.ThrowIfFailed(result, "start-server");
    }

    /// <summary>Reports whether a tmux server is answering.</summary>
    /// <param name="cancellationToken">Cancels the tmux command.</param>
    /// <returns>True when the server responded.</returns>
    /// <remarks>A probe may answer no when no server is there or it fails to answer.</remarks>
    /// <exception cref="TmuxVersionTooLowException">
    /// The daemon, or the executable that would start one, is below the minimum
    /// tmux or reports a version this library cannot rank. Nothing was sent.
    /// </exception>
    [UnsupportedOSPlatform("windows")]
    public async Task<bool> IsAliveAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            TmuxCommandResult result = await Dispatch(["list-sessions"], cancellationToken)
                .ConfigureAwait(false);
            return result.ExitCode == 0;
        }
        catch (LibTmuxException error) when (error is not TmuxVersionTooLowException)
        {
            // A daemon below the minimum is answering; reporting it as absent
            // would hide that it was refused.
            return false;
        }
    }

    /// <summary>Throws unless a tmux server is answering.</summary>
    /// <param name="cancellationToken">Cancels the tmux command.</param>
    [UnsupportedOSPlatform("windows")]
    public async Task ThrowIfDeadAsync(CancellationToken cancellationToken = default)
    {
        TmuxCommandResult result = await Dispatch(["list-sessions"], cancellationToken)
            .ConfigureAwait(false);
        TmuxCommandFailure.ThrowIfFailed(result, "list-sessions");
    }

    /// <summary>Stops the tmux server.</summary>
    /// <param name="cancellationToken">Cancels the command or the wait for exit.</param>
    /// <remarks>
    /// An absent daemon succeeds. The operation selects the daemon listening
    /// when the stop begins and waits for it to exit before the socket can be reused.
    /// tmux can wait for foreground <c>run-shell</c> jobs before it exits.
    /// After tmux accepts the stop, a deadline or caller cancellation ends the
    /// wait while tmux continues shutting down.
    /// If tmux is already shutting down and cannot report its generation,
    /// the stop probe fails.
    /// </remarks>
    /// <exception cref="StaleServerGenerationException">A replacement took over the socket after the stop selected a daemon.</exception>
    /// <exception cref="LibTmuxException">The stop failed or did not complete within five seconds.</exception>
    [UnsupportedOSPlatform("windows")]
    public async Task KillAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var deadline = new TmuxCommandDispatcher.Deadline(StopTimeout, cancellationToken, ConnectionOptions.Clock);
        bool stopSent = false;
        try
        {
            var identity = await ReadStopIdentityAsync(deadline.Token).ConfigureAwait(false);
            deadline.Token.ThrowIfCancellationRequested();
            if (identity is not { } selected)
            {
                if (Connection is { } absentConnection)
                {
                    await TmuxControlClient.EvictAsync(absentConnection.GetEndpointFingerprint()).ConfigureAwait(false);
                }

                return;
            }

            var process = IdentifyDaemonProcess(selected.Generation.ProcessId);
            await SendKillAsync(deadline.Token, selected).ConfigureAwait(false);
            stopSent = true;
            if (process is { } daemon)
            {
                await WaitForDaemonExitAsync(daemon, deadline.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException error) when (deadline.Expired && !cancellationToken.IsCancellationRequested)
        {
            throw new LibTmuxException("Stopping the tmux server did not complete within five seconds.", error);
        }
        finally
        {
            if (stopSent && Connection is { } connection)
            {
                await TmuxControlClient.EvictAsync(connection.GetEndpointFingerprint()).ConfigureAwait(false);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Stops one session.</summary>
    /// <param name="target">The session to stop.</param>
    /// <param name="cancellationToken">Cancels the tmux command.</param>
    [UnsupportedOSPlatform("windows")]
    public async Task KillSessionAsync(
        string target,
        CancellationToken cancellationToken = default)
    {
        SessionName.Validate(target);
        // tmux treats -t as a prefix match, so an unanchored target could
        // resolve to, and kill, a different session that merely starts with
        // the requested name.
        TmuxCommandResult result = await Dispatch(
                ["kill-session", "-t", $"={target}"],
                cancellationToken)
            .ConfigureAwait(false);
        TmuxCommandFailure.ThrowIfFailed(result, "kill-session");
    }

    /// <summary>Reports whether a session exists.</summary>
    /// <param name="target">The session to look for.</param>
    /// <param name="exact">Whether the name must match in full.</param>
    /// <param name="cancellationToken">Cancels the tmux command.</param>
    /// <returns>True when tmux reports the session.</returns>
    [UnsupportedOSPlatform("windows")]
    public async Task<bool> HasSessionAsync(
        string target,
        bool exact = true,
        CancellationToken cancellationToken = default)
    {
        // The anchored form does not stop target splitting: tmux answers yes to
        // "=alpha:0" whenever session alpha has a window 0, which would make
        // this a window question about a name CreateSessionAsync would refuse.
        SessionName.Validate(target);
        // tmux treats -t as a prefix match, so an exact question needs the
        // anchored form or it would answer about a different session.
        TmuxCommandResult result = await Dispatch(
                ["has-session", "-t", exact ? $"={target}" : target],
                cancellationToken)
            .ConfigureAwait(false);
        return result.ExitCode == 0;
    }

    /// <summary>Creates a session.</summary>
    /// <param name="request">The session to create.</param>
    /// <param name="cancellationToken">Cancels the tmux command.</param>
    /// <returns>The created session.</returns>
    /// <exception cref="TmuxSessionExistsException">The name is already taken.</exception>
    /// <exception cref="ArgumentException">The name is invalid, or generation-bound creation requests replacement.</exception>
    /// <remarks>
    /// Set <see cref="NewSessionRequest.ExpectedGeneration" /> to require one daemon before
    /// creation. Readback always uses the generation reported by creation itself. A daemon
    /// change after creation reports a partial failure rather than returning its replacement.
    /// </remarks>
    [UnsupportedOSPlatform("windows")]
    public async Task<Session> CreateSessionAsync(
        NewSessionRequest? request = null,
        CancellationToken cancellationToken = default) =>
        (await CreateSessionWithReceiptAsync(request, cancellationToken).ConfigureAwait(false)).Session;

    /// <summary>Creates a detached session with the given name.</summary>
    /// <param name="name">The session name.</param>
    /// <param name="cancellationToken">Cancels the tmux command.</param>
    /// <returns>The created session.</returns>
    /// <remarks>
    /// tmux expands the name as a format, so a <c>#</c> in it does not survive
    /// verbatim.
    /// </remarks>
    /// <exception cref="ArgumentException">The name is blank or contains a control character, <c>:</c>, or <c>.</c>.</exception>
    /// <exception cref="TmuxSessionExistsException">The name is already taken.</exception>
    [UnsupportedOSPlatform("windows")]
    public Task<Session> CreateSessionAsync(
        string name,
        CancellationToken cancellationToken = default)
    {
        SessionName.Validate(name);
        return CreateSessionAsync(new NewSessionRequest { Name = name }, cancellationToken);
    }

    /// <summary>Creates a session and returns its initial window and pane identities.</summary>
    /// <param name="request">The session to create.</param>
    /// <param name="cancellationToken">Cancels creation and readback.</param>
    /// <returns>The created session and child identifiers from the same creation reply.</returns>
    /// <exception cref="ArgumentException">The name is invalid, or generation-bound creation requests replacement.</exception>
    /// <exception cref="TmuxSessionExistsException">The name is already taken.</exception>
    /// <exception cref="LibTmuxException">Creation or readback failed; a failure after creation has unknown dispatch outcome.</exception>
    /// <remarks>
    /// The returned session is bound to the creating daemon. Its child identifiers are
    /// creation-time facts, not a snapshot or a promise that the children still belong
    /// to the session. A failed readback publishes no receipt or cleanup ownership.
    /// </remarks>
    [UnsupportedOSPlatform("windows")]
    public async Task<SessionCreationResult> CreateSessionWithReceiptAsync(
        NewSessionRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        NewSessionRequest options = request ?? new NewSessionRequest();
        options.ValidateGenerationBinding();
        var sequence = new TmuxMutationSequence();
        if (options.Name is not null)
        {
            SessionName.Validate(options.Name);

            // tmux -A attaches and needs a terminal; replacement must kill first.
            if (options.ReplaceExisting
                && await HasSessionAsync(options.Name, true, cancellationToken)
                    .ConfigureAwait(false))
            {
                await sequence
                    .MutateAsync(() => KillSessionAsync(options.Name, cancellationToken))
                    .ConfigureAwait(false);
            }
        }

        TmuxCommandResult result = await sequence.MutateAsync(
                () => Dispatch([.. BuildNewSessionArguments(options, TmuxCreationReceipt.Format)], cancellationToken, options.ExpectedGeneration),
                value =>
                {
                    if (value.ExitCode != 0
                        && options.Name is not null
                        && value.StandardErrorLines.Any(static line =>
                            line.Contains("duplicate session", StringComparison.Ordinal)))
                    {
                        throw new TmuxSessionExistsException(
                            string.Join('\n', value.StandardErrorLines),
                            options.Name);
                    }

                    TmuxCommandFailure.ThrowIfFailed(value, "new-session");
                })
            .ConfigureAwait(false);
        TmuxCreationReceipt receipt = sequence.Observe(() =>
        {
            TmuxCreationReceipt parsed = TmuxCreationReceipt.Parse(result);
            if (options.ExpectedGeneration is ServerGeneration expected && parsed.Generation != expected)
            {
                throw new StaleServerGenerationException("The creating daemon generation changed.", expected, parsed.Generation);
            }

            return parsed;
        });

        // Re-list directly so Name is materialized and listing errors remain failures.
        // Replacing the last session may restart the daemon, so rediscover first.
        Server materialized = await sequence
            .ObserveAsync(() => RediscoverCurrentGenerationAsync(cancellationToken, receipt.Generation))
            .ConfigureAwait(false);
        IReadOnlyDictionary<string, string?>? row = await sequence
            .ObserveAsync(() => RelationReader.FindAsync(
                materialized,
                "list-sessions",
                "session_id",
                receipt.SessionId.ToString(),
                inSession: null,
                cancellationToken))
            .ConfigureAwait(false);
        Session session = sequence.Observe(() =>
            row is null
                ? throw new TmuxObjectNotFoundException(
                    $"tmux did not report the created session '{receipt.SessionId}'.",
                    receipt.SessionId.ToString())
                : RelationReader.ToSession(materialized, row));
        return new SessionCreationResult(session, receipt.WindowId, receipt.WindowIndex, receipt.PaneId);
    }

    /// <summary>Starts a server and takes ownership of it.</summary>
    /// <param name="options">Connection options.</param>
    /// <param name="cancellationToken">Cancels the tmux commands.</param>
    /// <returns>A scope that stops the server when disposed.</returns>
    /// <remarks>
    /// The scope holds an endpoint rather than a materialized server, because
    /// a tmux server with no sessions exits at once. <see cref="OwnedServerScope.Value" />
    /// stays that endpoint after a session is created through it; its session,
    /// window, and pane listings and <see cref="CaptureSnapshotAsync(SnapshotDepth, CancellationToken)" />
    /// discover the live server on each call, and the objects they return
    /// carry the discovered handle.
    /// <para>
    /// On the socket tmux picks when a caller names none, the server in
    /// <c>TMUX</c> or else the default socket, a server already listening is
    /// refused rather than adopted: disposing the scope stops the server, and
    /// on a developer's machine that socket holds the one they are using. A
    /// named socket or path stays the caller's to adopt deliberately. The check and the start are two tmux calls, so two
    /// callers that own the default socket at the same moment can both pass
    /// it; give each owned server a socket of its own.
    /// </para>
    /// <para>
    /// A call that fails or is cancelled after starting a server stops it, since
    /// no scope reaches the caller to do so; a server it found running is left.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">A server is already listening on the default socket.</exception>
    /// <exception cref="TmuxCommandException">tmux failed to say whether a server is listening, such as on a socket it may not open.</exception>
    [UnsupportedOSPlatform("windows")]
    public static async Task<OwnedServerScope> CreateOwnedAsync(
        ServerConnectionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Server endpoint = Open(options ?? ServerConnectionOptions.Default);
        bool serving = await endpoint.IsServingAsync(cancellationToken).ConfigureAwait(false);
        if (serving && endpoint.Connection is
            { ResolvedSocket: { SocketPath: null, SocketName: null or TmuxConnectionEndpoint.DefaultSocketName } })
        {
            throw new InvalidOperationException(
                "A tmux server is already listening on the default socket. Refusing to own it: "
                + "disposing the scope would stop a server this call did not start. Name a socket "
                + "of your own, or use ConnectAsync to attach without owning it.");
        }

        var sequence = new TmuxMutationSequence();
        try
        {
            await sequence.MutateAsync(() => endpoint.StartServerAsync(cancellationToken))
                .ConfigureAwait(false);
            await sequence
                .ObserveAsync(() => endpoint.WaitForSettledEndpointAsync(cancellationToken))
                .ConfigureAwait(false);
        }
        catch (Exception failure) when (!serving)
        {
            // No scope reaches the caller to stop a server this call started.
            await StopStartedServerAsync(endpoint, failure).ConfigureAwait(false);
            throw;
        }

        return sequence.Observe(() => new OwnedServerScope(endpoint));
    }

    // Unlike IsAliveAsync, a failure that does not say the server is missing
    // raises: a permission error against a live daemon read as absence would
    // skip the refusal, and a failed start would then stop that daemon.
    [UnsupportedOSPlatform("windows")]
    private async Task<bool> IsServingAsync(CancellationToken cancellationToken)
    {
        TmuxCommandResult result = await Dispatch(["list-sessions"], cancellationToken)
            .ConfigureAwait(false);
        if (result.ExitCode != 0 && TmuxCommandFailure.NamesMissingServer(result))
        {
            return false;
        }

        TmuxCommandFailure.ThrowIfFailed(result, "list-sessions");
        return true;
    }

    [UnsupportedOSPlatform("windows")]
    private static async Task StopStartedServerAsync(Server endpoint, Exception failure)
    {
        using CancellationTokenSource cleanup = new(TimeSpan.FromSeconds(5));
        try
        {
            await endpoint.KillAsync(cleanup.Token).ConfigureAwait(false);
        }
        catch (Exception cleanupFailure) when (
            cleanupFailure is LibTmuxException or OperationCanceledException or StaleServerGenerationException)
        {
            // The caller needs the failure that stopped the start, not this one.
            failure.Data["LibTmux.CleanupFailure"] = cleanupFailure;
        }
    }

    /// <summary>Creates a session and takes ownership of it.</summary>
    /// <param name="request">The session to create.</param>
    /// <param name="cancellationToken">Cancels the tmux commands.</param>
    /// <returns>A scope that stops the session when disposed.</returns>
    [UnsupportedOSPlatform("windows")]
    public async Task<OwnedSessionScope> CreateOwnedSessionAsync(
        NewSessionRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var sequence = new TmuxMutationSequence();
        Session created = await sequence
            .MutateAsync(() => CreateSessionAsync(request, cancellationToken))
            .ConfigureAwait(false);
        return sequence.Observe(() => new OwnedSessionScope(created));
    }

    /// <summary>Starts a program in a session created for it and takes ownership of both.</summary>
    /// <param name="options">The program, its terminal and its output limits.</param>
    /// <param name="cancellationToken">
    /// Cancels the start. tmux is then given up to five seconds to name what it
    /// created, which is removed. A session that it creates and names later
    /// than that stays, with a <c>sleep</c> in place of the program.
    /// </param>
    /// <returns>An owner that removes the program and its pane when disposed.</returns>
    /// <remarks>
    /// <para>
    /// The executable and its arguments are passed to tmux as separate words
    /// and no shell reads them. The program gets a detached session of its
    /// own, so nothing the caller already had on the server is touched. The
    /// session ends when the owner is disposed, unless somebody opened another
    /// pane or window in it: disposing the owner removes the program's pane.
    /// </para>
    /// <para>
    /// The start returns once tmux has accepted the program, not once the
    /// program has done anything. <see cref="OwnedProgram.WaitAsync" /> reports its
    /// exit, including one that came before the wait began.
    /// </para>
    /// <para>
    /// A program needs tmux 3.6. The version of a running server is read from
    /// it first, and an older one is refused before a session is created.
    /// </para>
    /// <para>versionadded: 0.6.0</para>
    /// </remarks>
    /// <exception cref="TmuxVersionTooLowException">tmux is older than 3.6.</exception>
    /// <exception cref="TmuxPaneException">
    /// The pane was confirmed as this start's and then replaced before the
    /// program started.
    /// </exception>
    /// <exception cref="LibTmuxException">tmux could not create the session, confirm the placeholder, or start the program.</exception>
    /// <exception cref="StaleServerGenerationException">Another tmux server took the socket during the start.</exception>
    [UnsupportedOSPlatform("windows")]
    public async Task<OwnedProgram> RunProgramAsync(
        ProgramOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        ServerGeneration? running = await ProgramDaemonAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        // A hook can print the receipt of another pane when tmux refuses this
        // one, so the receipt starts with what only this call knows.
        string mark = OwnedProgram.CreateMark();
        string created = $"@lt_created|{mark}|";

        // What a cancelled start created can be removed only once tmux has
        // named it, so a request that creates something is not dropped at once.
        using CancellationTokenSource answer = new();
        using CancellationTokenRegistration cancelled = cancellationToken.Register(
            () => answer.CancelAfter(OwnedProgram.CleanupTimeout));
        TmuxCommandResult result = await TmuxDialect.WaitAsync(
                () => Dispatch(
                    [
                        .. BuildNewSessionArguments(
                            new NewSessionRequest
                            {
                                Width = options.Width.ToString(CultureInfo.InvariantCulture),
                                Height = options.Height.ToString(CultureInfo.InvariantCulture),
                            },
                            created + TmuxCreationReceipt.Format),
                        "--",
                        .. OwnedProgram.Placeholder(mark),
                    ],
                    CancellationToken.None,
                    running),
                answer.Token)
            .ConfigureAwait(false);

        // The receipt says that tmux made the session. An after-new-session
        // hook of the user's can still fail or print next to it.
        if (TmuxCreationReceipt.Find(result, created) is not { } receipt)
        {
            if (!result.StandardOutputLines.Any(line => line.StartsWith(created, StringComparison.Ordinal)))
            {
                TmuxCommandFailure.ThrowIfFailed(result, "new-session");
            }

            throw new TmuxCommandException(
                "tmux did not say which session it created, so no program was started. " + OwnedProgram.MayBeLeft,
                SanitizeCreationOutput(result, created));
        }

        TmuxCommandDispatcher process = Connection!.CreateProcessDispatcher(receipt.Generation);
        if (!await OwnedProgram.ConfirmPlaceholderAsync(process, receipt.PaneId, mark, answer.Token)
            .ConfigureAwait(false))
        {
            // A refused start's command-error hook can print another pane's
            // receipt with exit status 0, so do not name, keep in stdout, or
            // dispose a pane whose command does not carry this start's mark.
            cancellationToken.ThrowIfCancellationRequested();
            throw new TmuxCommandException(
                "tmux did not confirm that the created pane runs this start's placeholder, "
                + "so no program was started and nothing was removed. " + OwnedProgram.MayBeLeft,
                SanitizeCreationOutput(result, created));
        }

        var program = new OwnedProgram(process, mark, receipt.PaneId, options);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            Server daemon = await RediscoverCurrentGenerationAsync(cancellationToken, receipt.Generation)
                .ConfigureAwait(false);
            await program.StartAsync(daemon, answer.Token).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return program;
        }
        catch (Exception failure)
        {
            // No owner reaches the caller to remove what this call created.
            await DisposeAfterFailureAsync(program, failure).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Runs work against a program and removes the program before returning.</summary>
    /// <typeparam name="TResult">What the work returns.</typeparam>
    /// <param name="options">The program, its terminal and its output limits.</param>
    /// <param name="work">What to do while the program is owned.</param>
    /// <param name="cancellationToken">Cancels the start and is passed to the work.</param>
    /// <returns>What the work returned, once the program's pane is gone.</returns>
    /// <remarks>
    /// <para>
    /// The program's pane is removed whether the work returns, fails or is
    /// cancelled. A failure of the work is the one raised; a failure to
    /// remove the pane afterwards is kept in its
    /// <see cref="Exception.Data" /> under <c>LibTmux.CleanupFailure</c>.
    /// </para>
    /// <para>
    /// When the work returned and its pane then could not be removed, the
    /// exception has what the work returned in its
    /// <see cref="Exception.Data" /> under <c>LibTmux.WorkResult</c>.
    /// </para>
    /// <para>versionadded: 0.6.0</para>
    /// </remarks>
    /// <exception cref="TmuxVersionTooLowException">tmux is older than 3.6; the work is not run.</exception>
    /// <exception cref="LibTmuxException">tmux could not start the program, or could not remove its pane after the work.</exception>
    /// <exception cref="StaleServerGenerationException">Another tmux server has taken the socket.</exception>
    /// <exception cref="OperationCanceledException">The start or the work was cancelled, or tmux did not answer the removal.</exception>
    [UnsupportedOSPlatform("windows")]
    public async Task<TResult> WithProgramAsync<TResult>(
        ProgramOptions options,
        Func<OwnedProgram, CancellationToken, Task<TResult>> work,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);
        OwnedProgram program = await RunProgramAsync(options, cancellationToken).ConfigureAwait(false);
        TResult result;
        try
        {
            result = await work(program, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failure)
        {
            await DisposeAfterFailureAsync(program, failure).ConfigureAwait(false);
            throw;
        }

        try
        {
            await program.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception failure)
        {
            // The work is done, and only this exception reaches the caller.
            failure.Data["LibTmux.WorkResult"] = result;
            throw;
        }

        return result;
    }

    // Read for each program: a handle keeps the version it was checked on, and
    // another daemon can have taken its socket since. The generation binds the
    // start to the daemon that was read. It is null when none runs; the version
    // is then the executable's, which is the server the session would start.
    [UnsupportedOSPlatform("windows")]
    private async Task<ServerGeneration?> ProgramDaemonAsync(CancellationToken cancellationToken)
    {
        TmuxConnection connection = Connection
            ?? throw new InvalidOperationException("The server handle has no connection.");
        (ServerGeneration? Generation, TmuxVersion Version)? found = await connection
            .ReadIdentityAsync(cancellationToken)
            .ConfigureAwait(false);
        OwnedProgram.Require(
            found?.Version ?? await ServerVersionAsync(cancellationToken).ConfigureAwait(false));
        if (found?.Generation is not ServerGeneration expected)
        {
            return null;
        }

        // Discovery also makes the connection expect this daemon's version.
        (ServerGeneration current, _) = await connection.DiscoverAsync(cancellationToken).ConfigureAwait(false);
        return current == expected
            ? current
            : throw new StaleServerGenerationException(
                "The daemon generation changed before the program was started.", expected, current);
    }

    [UnsupportedOSPlatform("windows")]
    private static async Task DisposeAfterFailureAsync(OwnedProgram owner, Exception failure)
    {
        try
        {
            await owner.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception cleanupFailure) when (
            cleanupFailure is LibTmuxException or OperationCanceledException or StaleServerGenerationException)
        {
            // The caller needs the failure that ended the work, not this one.
            failure.Data["LibTmux.CleanupFailure"] = cleanupFailure;
        }
    }

    private static TmuxCommandResult SanitizeCreationOutput(TmuxCommandResult result, string created)
    {
        string[] cleanedOutput = [.. result.StandardOutputLines
            .Where(line => !line.StartsWith(created, StringComparison.Ordinal))];
        return cleanedOutput.Length == result.StandardOutputLines.Count
            ? result
            : new TmuxCommandResult(
                result.Arguments,
                result.ExitCode,
                cleanedOutput.Length == 0
                    ? ReadOnlyMemory<byte>.Empty
                    : Encoding.UTF8.GetBytes(string.Join('\n', cleanedOutput) + '\n'),
                result.StandardError,
                cleanedOutput,
                result.StandardErrorLines);
    }

    /// <summary>Attaches a client to a session on this server.</summary>
    /// <param name="request">Attachment options naming the session.</param>
    /// <param name="cancellationToken">Cancels the tmux command.</param>
    [UnsupportedOSPlatform("windows")]
    public async Task AttachSessionAsync(
        AttachSessionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Target is null)
        {
            // A server-level attach has no session to fall back to, unlike the
            // session-level overload which attaches itself.
            throw new ArgumentException(
                "A server-level attach must name a target session.",
                nameof(request));
        }

        TmuxCommandResult result = await Dispatch(
                [.. Session.BuildAttachArguments(request, request.Target)],
                cancellationToken)
            .ConfigureAwait(false);
        TmuxCommandFailure.ThrowIfFailed(result, "attach-session");
    }

    internal static IEnumerable<string> BuildNewSessionArguments(
        NewSessionRequest options,
        string format = "#{session_id}")
    {
        options.ValidateGenerationBinding();
        if (options.Name is not null)
        {
            SessionName.Validate(options.Name);
        }

        yield return "new-session";
        yield return "-P";
        yield return "-F";
        yield return format;
        if (!options.Attach)
        {
            yield return "-d";
        }

        if (options.DetachOthers)
        {
            yield return "-D";
        }

        if (options.NoSize)
        {
            yield return "-X";
        }

        foreach ((string flag, string? value) in new[]
        {
            ("-s", options.Name),
            ("-c", StartDirectory.Resolve(options.StartDirectory)),
            ("-n", options.WindowName),
            ("-x", options.Width),
            ("-y", options.Height),
            ("-f", options.ClientFlags),
        })
        {
            if (value is not null)
            {
                yield return flag;
                yield return value;
            }
        }

        if (options.Environment is not null)
        {
            foreach ((string key, string value) in options.Environment)
            {
                yield return "-e";
                yield return $"{key}={value}";
            }
        }

        if (options.Command is not null)
        {
            yield return "--";
            yield return options.Command;
        }
    }

    // tmux forks before noticing it holds no sessions, so the socket briefly
    // answers neither; waiting for either settled answer closes that window.
    [UnsupportedOSPlatform("windows")]
    private async Task WaitForSettledEndpointAsync(CancellationToken cancellationToken)
    {
        for (int attempt = 0; attempt < SettleAttempts; attempt++)
        {
            TmuxCommandResult result = await Dispatch(["list-sessions"], cancellationToken)
                .ConfigureAwait(false);
            if (result.ExitCode == 0 || TmuxCommandFailure.NamesMissingServer(result))
            {
                return;
            }

            await Task.Delay(SettleInterval, cancellationToken).ConfigureAwait(false);
        }

        // An endpoint still in flux after the deadline is left for the caller's
        // next command to report, rather than failing here with less context.
    }

    [UnsupportedOSPlatform("windows")]
    private async Task<(ServerGeneration Generation, TmuxVersion? Version)?> ReadStopIdentityAsync(
        CancellationToken cancellationToken)
    {
        TmuxConnection connection = Connection ?? throw new InvalidOperationException("The server handle has no connection.");
        if (await connection.ReadIdentityAsync(cancellationToken).ConfigureAwait(false) is { } identity)
        {
            return identity.Generation is ServerGeneration generation
                ? (generation, identity.Version)
                : null;
        }

        TmuxCommandResult result = await connection.ServerDispatcher
            .ExecuteAsync(["display-message", "-p", ServerGeneration.DisplayFormat], cancellationToken)
            .ConfigureAwait(false);
        if (TmuxCommandFailure.NamesMissingServer(result))
        {
            return null;
        }

        TmuxCommandFailure.ThrowIfFailed(result, "server stop probe");
        return result.StandardOutputLines is [string line]
            ? (ServerGeneration.Parse(line), null)
            : throw new TmuxProtocolException("tmux did not report exactly one server generation.", TmuxDispatchState.Dispatched);
    }

    private static bool NamesAbsentOrDyingServer(TmuxCommandResult result) =>
        TmuxCommandFailure.NamesMissingServer(result) || result.StandardErrorLines.Any(static line =>
            line.Contains("server exited unexpectedly", StringComparison.Ordinal));

    [UnsupportedOSPlatform("windows")]
    internal async Task SendKillAsync(
        CancellationToken cancellationToken,
        (ServerGeneration Generation, TmuxVersion? Version)? identity = null)
    {
        TmuxConnection connection = Connection ?? throw new InvalidOperationException("The server handle has no connection.");
        TmuxCommandResult result = await (identity is { } selected
                ? connection.ExecuteStopAsync(selected.Generation, selected.Version, cancellationToken)
                : connection.ServerDispatcher.ExecuteAsync(["kill-server"], cancellationToken))
            .ConfigureAwait(false);
        if (result.ExitCode != 0 && !NamesAbsentOrDyingServer(result))
        {
            TmuxCommandFailure.ThrowIfFailed(result, "kill-server");
        }
    }

    internal static (int Id, DateTime Started)? IdentifyDaemonProcess(int? processId)
    {
        if (processId is not int id)
        {
            return null;
        }

        try
        {
            using Process process = Process.GetProcessById(id);
            return (id, process.StartTime);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return null;
        }
    }

    // The kill reply can arrive while tmux is still ending panes. Check the
    // process start time in case another process took its ID in the meantime.
    internal static async Task WaitForDaemonExitAsync((int Id, DateTime Started) process, CancellationToken cancellationToken)
    {
        Process? server = null;
        try
        {
            server = Process.GetProcessById(process.Id);
            if (server.StartTime != process.Started)
            {
                server.Dispose();
                return;
            }
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception)
        {
            // The process may exit between getting its ID and reading its start time.
            server?.Dispose();
            return;
        }

        using (server)
        {
            await server.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    [UnsupportedOSPlatform("windows")]
    private Task<TmuxCommandResult> Dispatch(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken,
        ServerGeneration? expectedGeneration = null) =>
        Connection is null
            ? throw new InvalidOperationException("The server handle has no connection.")
            : (expectedGeneration is ServerGeneration expected
                ? Connection.CreateEntityDispatcher(expected)
                : Connection.ServerDispatcher).ExecuteAsync(arguments, cancellationToken);
}

/// <summary>Owns a server and stops it when disposed.</summary>
/// <remarks>
/// Ownership is explicit: a handle obtained any other way never tears its
/// server down, so a caller cannot accidentally kill a server it merely
/// connected to.
/// </remarks>
public sealed class OwnedServerScope : IAsyncDisposable
{
    private static readonly TimeSpan CleanupTimeout = TimeSpan.FromSeconds(5);
    private Task? _stopping;

    // Read once, by the first attempt that reaches the server: a retry after
    // kill-server finds no server to ask, and still has to wait for this one.
    // The start time tells it apart from a process that reuses its ID.
    private (int Id, DateTime Started)? _process;

    internal OwnedServerScope(Server value) => Value = value;

    /// <summary>Gets the owned server.</summary>
    public Server Value { get; }

    /// <summary>Stops the owned server.</summary>
    /// <returns>A task that completes once the server process has exited.</returns>
    /// <remarks>
    /// Calls made while a stop is under way share it, and complete or fail with
    /// it. A call after a failed stop tries again; one after a stop that
    /// succeeded returns at once.
    /// </remarks>
    /// <exception cref="LibTmuxException">The server could not be stopped, or had not exited within five seconds.</exception>
    [UnsupportedOSPlatform("windows")]
    public ValueTask DisposeAsync()
    {
        while (true)
        {
            Task? current = Volatile.Read(ref _stopping);
            if (current is not null && !current.IsFaulted)
            {
                return new ValueTask(current);
            }

            var attempt = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            if (Interlocked.CompareExchange(ref _stopping, attempt.Task, current) == current)
            {
                _ = StopAsync(attempt);
                return new ValueTask(attempt.Task);
            }
        }
    }

    [UnsupportedOSPlatform("windows")]
    private async Task StopAsync(TaskCompletionSource attempt)
    {
        // Teardown does not inherit the caller's token, because a canceled
        // caller still needs its server gone; it bounds itself instead so a
        // wedged socket cannot hang disposal forever.
        using CancellationTokenSource cleanup = new(CleanupTimeout);
        try
        {
            _process ??= Server.IdentifyDaemonProcess(await ReadProcessIdAsync(Value, cleanup.Token).ConfigureAwait(false));
            await Value.SendKillAsync(cleanup.Token).ConfigureAwait(false);
            if (_process is { } process)
            {
                try
                {
                    await Server.WaitForDaemonExitAsync(process, cleanup.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException error) when (cleanup.IsCancellationRequested)
                {
                    throw new LibTmuxException(
                        "The owned tmux server was told to exit but had not within " + CleanupTimeout.TotalSeconds + " seconds.",
                        error);
                }
            }

            if (Value.Connection is { } connection)
            {
                await TmuxControlClient.EvictAsync(connection.GetEndpointFingerprint()).ConfigureAwait(false);
            }

            attempt.SetResult();
        }
        catch (Exception error)
        {
            if (Value.Connection is { } failedConnection)
            {
                await TmuxControlClient.EvictAsync(failedConnection.GetEndpointFingerprint()).ConfigureAwait(false);
            }

            attempt.SetException(error);
        }
    }

    // The scope's handle stays unmaterialized, so ask the server itself; one
    // already gone answers nothing and leaves nothing to wait for.
    [UnsupportedOSPlatform("windows")]
    private static async Task<int?> ReadProcessIdAsync(Server server, CancellationToken cancellationToken)
    {
        TmuxCommandResult result = await server
            .ExecuteCommandAsync(["display-message", "-p", "#{pid}"], cancellationToken)
            .ConfigureAwait(false);
        return result.ExitCode == 0
            && result.StandardOutputLines is [string line, ..]
            && int.TryParse(line, NumberStyles.None, CultureInfo.InvariantCulture, out int processId)
                ? processId
                : null;
    }
}
