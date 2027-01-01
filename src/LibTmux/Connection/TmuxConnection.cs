using System.Diagnostics;
using System.Runtime.Versioning;

namespace LibTmux.Internal;

internal sealed class TmuxConnection
{
    // Aliases so every existing internal call site keeps its own spelling;
    // ServerGeneration is the one public definition of both.
    internal const string GenerationFormat = ServerGeneration.DisplayFormat;
    private readonly MultiplexerDialect _dialect;
    private readonly TmuxEndpointIdentity _endpointIdentity;
    private readonly string _endpointFingerprint;
    private readonly string? _resolvedSocketName;
    private readonly string? _resolvedSocketPath;

    internal TmuxConnection(ServerConnectionOptions options)
        : this(TmuxConnectionEndpoint.Resolve(options), execute: null, markerFactory: null)
    {
    }

    /// <summary>Creates a connection that sends every request to a stand-in transport.</summary>
    /// <param name="options">The connection options.</param>
    /// <param name="execute">The transport standing in for tmux.</param>
    /// <param name="markerFactory">Names the marker a generation guard fails with.</param>
    /// <param name="daemonVersionCheck">
    /// Whether the stand-in also answers the daemon's version and sees the
    /// fence every command list carries, as a real daemon does. Without it
    /// the executable's reported version is the only version check.
    /// </param>
    internal TmuxConnection(
        ServerConnectionOptions options,
        Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>> execute,
        Func<string>? markerFactory = null,
        bool daemonVersionCheck = false)
        : this(TmuxConnectionEndpoint.Resolve(options), execute, markerFactory, daemonVersionCheck)
    {
    }

    private TmuxConnection(
        ResolvedTmuxConnection resolved,
        Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>? execute,
        Func<string>? markerFactory,
        bool daemonVersionCheck = false)
    {
        Options = resolved.Options;
        _resolvedSocketName = resolved.SocketName;
        _resolvedSocketPath = resolved.SocketPath;
        PrefixArguments = resolved.PrefixArguments;
        _endpointIdentity = resolved.EndpointIdentity;
        _endpointFingerprint = _endpointIdentity.Fingerprint();

        (
            Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>> send,
            Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>> sendVersion,
            Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>? sendProbe) =
            execute is null
                ? CreateProcessTransports(resolved)
                : (execute, execute, daemonVersionCheck ? execute : null);

        // Counted below the interceptor, as tmux receives each command. The
        // version probe answers from the client and changes nothing.
        Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>> transport = send;
        send = (request, cancellationToken) => TmuxDispatchLedger.TrackAsync(
            transport(request, cancellationToken),
            TmuxCommandFailure.NamesMissingServer);
        if (Options.Interceptor is TmuxInterceptor interceptor)
        {
            // Wrapped below both dialects and the generation guard, so it sees
            // every client the connection starts, as tmux receives it.
            send = Intercept(send, interceptor);
            sendVersion = Intercept(sendVersion, interceptor);
            sendProbe = sendProbe is null ? null : Intercept(sendProbe, interceptor);
        }

        _dialect = Options.DialectProfile is MultiplexerConnectionProfile profile
            ? profile.CreateDialect(send, sendVersion, Options, _resolvedSocketName)
            : new TmuxDialect(
                send,
                sendVersion,
                markerFactory ?? (static () => $"libtmux_stale_{Guid.NewGuid():N}"),
                processBacked: execute is null,
                Options.TmuxBinaryPath,
                sendProbe);
        bool expectedControlMode = Options.DialectProfile?.SupportsControlMode ?? true;
        if (_dialect.SupportsControlMode != expectedControlMode)
        {
            throw new InvalidOperationException(
                "The multiplexer dialect and connection profile disagree on control-mode support.");
        }

        // Built whether or not a logger is set: the socket and the timeout it
        // carries are read by tracing and dispatch, not only by logging.
        CommandContext = new TmuxCommandContext(
            Options.Logger,
            Options.SocketName ?? Options.SocketPath,
            Options.CommandTimeout,
            Options.Clock);
        ServerDispatcher = new TmuxCommandDispatcher(
            ExecuteSingleAsync,
            CommandContext,
            ExecuteGroupAsync);
    }

    // A view of a connection that bounds its commands differently: the same
    // transport, endpoint and verified dialect, so nothing starts or probes again.
    private TmuxConnection(TmuxConnection source, ServerConnectionOptions options)
    {
        Options = options;
        _dialect = source._dialect;
        _endpointIdentity = source._endpointIdentity;
        _endpointFingerprint = source._endpointFingerprint;
        _resolvedSocketName = source._resolvedSocketName;
        _resolvedSocketPath = source._resolvedSocketPath;
        PrefixArguments = source.PrefixArguments;
        CommandContext = new TmuxCommandContext(
            options.Logger,
            options.SocketName ?? options.SocketPath,
            options.CommandTimeout,
            options.Clock);
        ServerDispatcher = new TmuxCommandDispatcher(
            ExecuteSingleAsync,
            CommandContext,
            ExecuteGroupAsync);
    }

    internal ServerConnectionOptions Options { get; }

    internal IReadOnlyList<string> PrefixArguments { get; }

    internal TmuxCommandDispatcher ServerDispatcher { get; }

    internal TmuxCommandContext CommandContext { get; }

    internal bool SupportsControlMode => _dialect.SupportsControlMode;

    internal string? ControlModeUnsupportedMessage => _dialect.ControlModeUnsupportedMessage;

    internal bool UsesCanonicalTargets => _dialect.UsesCanonicalTargets;

    /// <summary>Gets the control client this library holds on the endpoint, or null when none is attached.</summary>
    /// <remarks>Listings that count or show clients leave this one out.</remarks>
    [UnsupportedOSPlatform("windows")]
    internal OwnControlClient? OwnClient =>
        TmuxControlClient.Find(_endpointFingerprint)?.Own;

    internal string VerifiedRawVersion => _dialect.VerifiedRawVersion;

    internal bool HasSameEndpoint(TmuxConnection other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return _endpointIdentity == other._endpointIdentity;
    }

    internal int GetEndpointHashCode() => _endpointIdentity.GetHashCode();

    internal string GetEndpointFingerprint() => _endpointFingerprint;

    /// <summary>The socket this connection resolved to, not what was asked for.</summary>
    /// <remarks>
    /// A name factory or <c>LIBTMUX_SOCKET</c> leaves the options empty, so
    /// anything that records or asserts an endpoint has to read it from here.
    /// Both are null when no socket was chosen and tmux is left to pick one.
    /// </remarks>
    internal (string? SocketName, string? SocketPath) ResolvedSocket =>
        (_resolvedSocketName, _resolvedSocketPath);

    /// <summary>Reads the version and generation of the server behind this connection.</summary>
    /// <remarks>
    /// Discovery is two tmux commands rather than one, and it runs before a
    /// dispatcher exists, so the timeout is applied here: a tmux that stops
    /// answering must not hang a caller who set one.
    /// </remarks>
    internal async Task<(ServerGeneration Generation, string RawVersion)> DiscoverAsync(
        CancellationToken cancellationToken)
    {
        using var deadline = new TmuxCommandDispatcher.Deadline(
            Options.CommandTimeout,
            cancellationToken,
            Options.Clock);
        try
        {
            return await _dialect.DiscoverAsync(deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException error)
            when (deadline.Expired && !cancellationToken.IsCancellationRequested)
        {
            throw new TmuxTransportException(
                $"tmux did not answer within {Options.CommandTimeout}.",
                ["display-message", "-p", GenerationFormat],
                TmuxDispatchState.Unknown,
                error);
        }
    }

    internal async Task<(ServerGeneration? Generation, TmuxVersion Version)?> ReadIdentityAsync(
        CancellationToken cancellationToken)
    {
        using var deadline = new TmuxCommandDispatcher.Deadline(
            Options.CommandTimeout,
            cancellationToken,
            Options.Clock);
        try
        {
            return await _dialect.ReadIdentityAsync(deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException error)
            when (deadline.Expired && !cancellationToken.IsCancellationRequested)
        {
            throw new TmuxTransportException(
                $"tmux did not answer within {Options.CommandTimeout}.",
                ["run-shell", "-C"],
                TmuxDispatchState.NotDispatched,
                error);
        }
    }

    internal Task<string> ReadClientVersionAsync(CancellationToken cancellationToken) =>
        _dialect.EnsureVerifiedAsync(cancellationToken);

    /// <summary>Returns this connection with every command bounded by another timeout.</summary>
    /// <param name="timeout">The bound for each command.</param>
    /// <returns>A connection sharing this one's transport and endpoint.</returns>
    internal TmuxConnection WithCommandTimeout(TimeSpan timeout) =>
        new(this, Options with { CommandTimeout = timeout });

    internal TmuxCommandDispatcher CreateEntityDispatcher(ServerGeneration generation)
    {
        ValidateLiveGeneration(generation);
        return new TmuxCommandDispatcher(
            (arguments, cancellationToken) => ExecuteGuardedGroupAsync(
                generation,
                [arguments],
                cancellationToken),
            CommandContext,
            (commands, cancellationToken) => ExecuteGuardedGroupAsync(
                generation,
                commands,
                cancellationToken));
    }

    /// <summary>Creates a dispatcher whose commands may end the session the shared control client is in.</summary>
    /// <remarks>They run in a tmux process of their own, and the control client is given time to notice.</remarks>
    [UnsupportedOSPlatform("windows")]
    internal TmuxCommandDispatcher CreateProcessDispatcher(ServerGeneration generation)
    {
        ValidateLiveGeneration(generation);
        Task<TmuxCommandResult> ExecuteAsync(
            IReadOnlyList<IReadOnlyList<string>> commands,
            CancellationToken token) =>
            _dialect is TmuxDialect tmux
                ? tmux.ExecuteGuardedOnProcessAsync(generation, commands, token)
                : _dialect.ExecuteGuardedAsync(generation, commands, token);
        return new TmuxCommandDispatcher(
            (arguments, token) => ExecuteAsync([arguments], token),
            CommandContext,
            ExecuteAsync);
    }

    [UnsupportedOSPlatform("windows")]
    internal Task<TmuxCommandResult> ExecuteStopAsync(
        ServerGeneration generation,
        TmuxVersion? observedVersion,
        CancellationToken cancellationToken)
    {
        ValidateLiveGeneration(generation);
        return new TmuxCommandDispatcher(
            (arguments, token) => _dialect is TmuxDialect tmux
                ? tmux.ExecuteGuardedStopAsync(generation, observedVersion, token)
                : _dialect.ExecuteGuardedAsync(generation, [arguments], token),
            CommandContext).ExecuteAsync(["kill-server"], cancellationToken);
    }

    [UnsupportedOSPlatform("windows")]
    internal TmuxCommandDispatcher CreateAttachmentDispatcher(ServerGeneration generation)
    {
        ValidateLiveGeneration(generation);
        TimeSpan budget = Options.CommandTimeout is TimeSpan limit
            && limit < TmuxGenerationGuard.AttachmentAcknowledgementBudget
            ? limit : TmuxGenerationGuard.AttachmentAcknowledgementBudget;
        return new TmuxCommandDispatcher(
            (arguments, token) => _dialect is TmuxDialect tmux
                ? tmux.ExecuteAttachmentAsync(generation, arguments, budget, token)
                : _dialect.ExecuteGuardedAsync(generation, [arguments], token),
            CommandContext);
    }

    /// <summary>Runs several commands under one generation guard.</summary>
    internal Task<TmuxCommandResult> ExecuteGuardedGroupAsync(
        ServerGeneration expected,
        IReadOnlyList<IReadOnlyList<string>> commands,
        CancellationToken cancellationToken)
    {
        ValidateLiveGeneration(expected);
        ArgumentNullException.ThrowIfNull(commands);
        if (commands.Count == 0)
        {
            throw new InvalidOperationException("A guarded run needs at least one command.");
        }

        foreach (IReadOnlyList<string> command in commands)
        {
            TmuxCommandDispatcher.ValidateArguments(command);
        }

        return _dialect.ExecuteGuardedAsync(expected, commands, cancellationToken);
    }

    internal static ServerGeneration ParseGeneration(string text) => ServerGeneration.Parse(text);

    internal static void ApplyChildEnvironment(
        ProcessStartInfo startInfo,
        IReadOnlyDictionary<string, string?>? childEnvironment)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        RemoveEnvironmentVariable(startInfo, "TMUX");
        RemoveEnvironmentVariable(startInfo, "TMUX_PANE");
        string[] inheritedPsmuxVariables =
        [
            .. startInfo.Environment.Keys.Where(
                static key => key.StartsWith("PSMUX_", StringComparison.OrdinalIgnoreCase)),
        ];
        foreach (string variable in inheritedPsmuxVariables)
        {
            startInfo.Environment.Remove(variable);
        }

        if (childEnvironment is null)
        {
            return;
        }

        foreach ((string key, string? value) in childEnvironment)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(key);
            if (value is null)
            {
                startInfo.Environment.Remove(key);
            }
            else
            {
                startInfo.Environment[key] = value;
            }
        }
    }

    private static void RemoveEnvironmentVariable(ProcessStartInfo startInfo, string name)
    {
        string[] matches =
        [
            .. startInfo.Environment.Keys.Where(
                key => string.Equals(key, name, StringComparison.OrdinalIgnoreCase)),
        ];
        foreach (string key in matches)
        {
            startInfo.Environment.Remove(key);
        }
    }

    private static void ValidateLiveGeneration(ServerGeneration generation)
    {
        if (generation.ProcessId <= 0 || generation.StartTime <= 0)
        {
            throw new ArgumentException("A live handle requires a positive server generation.", nameof(generation));
        }
    }

    /// <summary>Builds the two transports a process-backed connection needs.</summary>
    /// <remarks>
    /// The version transport carries no endpoint arguments: <c>-V</c> answers
    /// from the client, and a socket naming nothing running would fail it.
    /// </remarks>
    private (
        Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>> Send,
        Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>> SendVersion,
        Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>>? SendProbe)
        CreateProcessTransports(ResolvedTmuxConnection resolved)
    {
        Process Launch(ProcessStartInfo startInfo)
        {
            ApplyChildEnvironment(startInfo, resolved.ChildEnvironment);
            Options.DialectProfile?.ApplyProcessEnvironment(startInfo, Options);
            return Process.Start(startInfo)
                ?? throw new InvalidOperationException("The tmux client process did not start.");
        }

        ValueTask VerifyBeforeStartAsync(
            ProcessStartInfo _,
            CancellationToken cancellationToken) =>
            Options.DialectProfile is MultiplexerConnectionProfile profile
                ? profile.VerifyBeforeStartAsync(Options, cancellationToken)
                : ValueTask.CompletedTask;

        TmuxTransportLimits? limits = Options.MaxCapturedBytesPerStream is int ceiling
            ? new TmuxTransportLimits(MaxCapturedBytesPerStream: ceiling)
            : null;
        var transport = new TmuxProcessTransport(
            Options.TmuxBinaryPath,
            PrefixArguments,
            limits,
            launcher: Launch,
            beforeStart: VerifyBeforeStartAsync);
        var versionTransport = new TmuxProcessTransport(
            Options.TmuxBinaryPath,
            limits: limits,
            launcher: Launch,
            beforeStart: VerifyBeforeStartAsync);
        if (!OperatingSystem.IsWindows()
            && (Options.DialectProfile?.SupportsControlMode ?? true)
            && Options.TransportMode != TmuxTransportMode.Process
            && TmuxControlTransport.EnabledFor(Options.ChildEnvironment))
        {
            return (
                CreateControlTransport(resolved, transport.ExecuteAsync),
                versionTransport.ExecuteAsync,
                transport.ExecuteAsync);
        }

        return (transport.ExecuteAsync, versionTransport.ExecuteAsync, transport.ExecuteAsync);
    }

    private TmuxVersion? RunningVersion()
    {
        string raw;
        try
        {
            raw = _dialect.VerifiedRawVersion;
        }
        catch (InvalidOperationException)
        {
            return null;
        }

        return TmuxVersion.TryParse(raw.StartsWith("tmux ", StringComparison.Ordinal) ? raw[5..] : raw, out TmuxVersion parsed)
            ? parsed
            : null;
    }

    // Every connection to an endpoint shares one control client; the transport
    // falls back to this connection's own processes.
    [UnsupportedOSPlatform("windows")]
    private Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>> CreateControlTransport(
        ResolvedTmuxConnection resolved,
        Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>> process)
    {
        int defaultCap = new TmuxTransportLimits().MaxCapturedBytesPerStream;
        int cap = Options.MaxCapturedBytesPerStream ?? defaultCap;
        int sharedCap = Math.Max(cap, defaultCap);
        string? socketPath = resolved.SocketPath
            ?? resolved.ServerPath
            ?? UnixFileIdentity.NamedSocketPath(
                resolved.SocketName ?? TmuxConnectionEndpoint.DefaultSocketName);
        return new TmuxControlTransport(
            process,
            () => TmuxControlClient.Acquire(
                _endpointFingerprint,
                socketPath,
                Options.Clock),
            () => ControlModeSession.Start(
                Options.TmuxBinaryPath,
                PrefixArguments,
                target: null,
                generation: null,
                startInfo => ApplyChildEnvironment(startInfo, resolved.ChildEnvironment),
                // new-layouts keeps a read here agreeing with a plain client's on 3.8+;
                // earlier tmux ignores the flag.
                attachFlags: "ignore-size,no-output,new-layouts",
                preventServerStart: true,
                limits: new ControlModeLimits(
                    maxLineBytes: sharedCap,
                    maxBlockLines: sharedCap,
                    maxBlockBytes: sharedCap,
                    maxReplyLines: sharedCap,
                    maxReplyBytes: sharedCap,
                    failOnlyOversizedCommand: true)),
            RunningVersion,
            async token =>
            {
                string marker = Support.Versions.NewMarker() + "-";
                Support.Versions.ProbeOutcome answer = Support.Versions.ReadProbe(
                    await process(Support.Versions.ProbeRequest(marker), token).ConfigureAwait(false),
                    marker);
                return answer.Kind is Support.Versions.ProbeKind.Version ? answer.Version : null;
            },
            maxOutputBytes: cap).ExecuteAsync;
    }

    /// <summary>Routes each request through an interceptor before tmux.</summary>
    internal static Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>> Intercept(
        Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>> send,
        TmuxInterceptor interceptor) =>
        async (request, cancellationToken) =>
        {
            Task<TmuxCommandResult>? pending = interceptor(
                new TmuxInvocation(request.LogicalArguments),
                token => send(request, token),
                cancellationToken);
            return await (pending
                    ?? throw new InvalidOperationException("The interceptor returned no task."))
                .ConfigureAwait(false)
                ?? throw new InvalidOperationException("The interceptor returned no result.");
        };

    private Task<TmuxCommandResult> ExecuteSingleAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken) =>
        _dialect.ExecuteSingleAsync(arguments, cancellationToken);

    private Task<TmuxCommandResult> ExecuteGroupAsync(
        IReadOnlyList<IReadOnlyList<string>> commands,
        CancellationToken cancellationToken) =>
        _dialect.ExecuteGroupAsync(commands, cancellationToken);
}

internal enum TmuxImplementation
{
    Unknown,
    Tmux,
    Psmux,
}
