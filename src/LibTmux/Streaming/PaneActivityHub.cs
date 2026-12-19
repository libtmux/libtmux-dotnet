using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;

namespace LibTmux.Internal;

/// <summary>Tells a waiter the moment a pane prints something.</summary>
/// <remarks>
/// <para>
/// tmux will report pane output as it happens to a client in control mode, so
/// a wait can sleep until there is something to look at instead of asking
/// every few milliseconds whether anything changed. On a wait that ends up
/// timing out, that is the difference between hundreds of tmux processes and
/// none.
/// </para>
/// <para>
/// What arrives on that stream is the pane's raw terminal bytes — escape
/// sequences, redraws and all — which is why it is used as a signal and never
/// as content. The text a caller gets always comes from a capture, which is
/// what tmux has already rendered.
/// </para>
/// <para>
/// A control client sees only the session it attached to, so watches are per
/// session and reference counted. Control mode is required unless an individual
/// lease explicitly enables polling fallback; a lost stream wakes every waiter.
/// </para>
/// </remarks>
[UnsupportedOSPlatform("windows")]
internal sealed partial class PaneActivityHub : IAsyncDisposable
{
    /// <summary>How long a poll-based wait sleeps between reads.</summary>
    internal static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(60);

    private readonly ConcurrentDictionary<SessionWatchKey, SessionWatch> _watches = [];
    private readonly ConcurrentDictionary<string, byte> _ownedControlClientNames = new(StringComparer.Ordinal);
    private readonly ILogger? _logger;
    private readonly Func<Pane, CancellationToken, Task<IControlModeSession>>? _startPaneSession;
    private readonly TimeProvider _timeProvider;
    private readonly CancellationTokenSource _lifetime = new();
    private bool _disposed;

    internal CancellationToken LifetimeToken => _lifetime.Token;

    /// <summary>Gets the clock a text wait measures its deadline on: the system's unless a test holds it.</summary>
    internal TimeProvider DeadlineClock { get; }

    /// <summary>Initializes the hub.</summary>
    /// <param name="logger">Records why a control client could not start.</param>
    public PaneActivityHub(ILogger? logger = null)
    {
        _logger = logger;
        _timeProvider = TimeProvider.System;
        DeadlineClock = TimeProvider.System;
    }

    private const string PaneDeadSubscription = "libtmux-pane-dead";

    /// <summary>Gets the hub the library's own pane waits share.</summary>
    /// <remarks>Each watch is released when its wait ends, so nothing stays attached.</remarks>
    internal static PaneActivityHub Shared { get; } = new();

    internal PaneActivityHub(
        Func<Pane, CancellationToken, Task<IControlModeSession>> startPaneSession,
        ILogger? logger = null,
        TimeProvider? timeProvider = null,
        TimeProvider? deadlineClock = null)
    {
        ArgumentNullException.ThrowIfNull(startPaneSession);
        _startPaneSession = startPaneSession;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
        DeadlineClock = deadlineClock ?? TimeProvider.System;
    }

    /// <summary>Gets whether any session is currently watched through control mode.</summary>
    public bool IsStreaming => _watches.Values.Any(watch => watch.IsStreaming);

    /// <summary>Reports whether this process opened the named control client.</summary>
    /// <param name="clientName">A client name, such as tmux reports for <c>#{client_name}</c>.</param>
    /// <returns><see langword="true" /> when this hub started that client.</returns>
    /// <remarks>
    /// tmux counts an observation client the same way it counts a human one, so
    /// a client listing that wants to answer "is anyone actually watching"
    /// excludes every name this method reports as owned.
    /// </remarks>
    public bool OwnsControlClient(string clientName)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientName);
        return _ownedControlClientNames.ContainsKey(clientName);
    }

    internal void RegisterOwnedControlClient(string clientName) =>
        _ownedControlClientNames.TryAdd(clientName, 0);

    internal void UnregisterOwnedControlClient(string clientName) =>
        _ownedControlClientNames.TryRemove(clientName, out _);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Volatile.Write(ref _disposed, true);
        _lifetime.Cancel();
        foreach (KeyValuePair<SessionWatchKey, SessionWatch> entry in _watches)
        {
            await entry.Value.DisposeAsync().ConfigureAwait(false);
        }

        _watches.Clear();
    }

    /// <summary>Watches a pane's session for as long as the result is held.</summary>
    /// <param name="pane">The pane whose session to watch.</param>
    /// <param name="allowPollingFallback">Permits timed reads if the control stream is unavailable.</param>
    /// <param name="cancellationToken">Cancels starting the control client.</param>
    /// <returns>A lease that stops watching when disposed.</returns>
    /// <remarks>
    /// Take one of these around a wait. An unavailable stream fails unless
    /// this lease explicitly permits observable polling fallback.
    /// </remarks>
    public async Task<IAsyncDisposable> WatchAsync(
        Pane pane,
        bool allowPollingFallback = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pane);
        if (ControlIsUnsupported(pane.Server))
        {
            return new NullLease(null);
        }

        SessionWatchKey key = SessionWatchKey.From(pane);
        return await WatchAsync(
                key,
                token => StartPaneSessionAsync(pane, key.SessionId, token),
                allowPollingFallback,
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Keeps a session's control client attached for the waits on its panes.</summary>
    /// <param name="session">The session whose panes will be waited on.</param>
    /// <param name="cancellationToken">Cancels attaching the client.</param>
    /// <returns>A lease like a wait's; disposing it lets the client go once no wait needs it.</returns>
    internal async Task<IAsyncDisposable> WatchAsync(Session session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (ControlIsUnsupported(session.Server))
        {
            return new NullLease(null);
        }

        SessionWatchKey key = SessionWatchKey.From(session);
        return await WatchAsync(
                key,
                token => StartSessionAsync(
                    start => session.Server.EnterControlModeAsync(key.SessionId, start),
                    token),
                false,
                cancellationToken)
            .ConfigureAwait(false);
    }

    // Below the first release that is safe to attach a control client to,
    // the library does not attach one, so a wait polls without being asked to.
    private static bool ControlIsUnsupported(Server server) =>
        server.Version is { } version && version < TmuxControlTransport.FirstSafeVersion;

    private Task<IControlModeSession> StartPaneSessionAsync(
        Pane pane,
        string sessionId,
        CancellationToken cancellationToken) =>
        StartSessionAsync(
            token => _startPaneSession is null
                ? pane.Server.EnterControlModeAsync(sessionId, token)
                : _startPaneSession(pane, token),
            cancellationToken);

    private static async Task<IControlModeSession> StartSessionAsync(
        Func<CancellationToken, Task<IControlModeSession>> start,
        CancellationToken cancellationToken)
    {
        try
        {
            return await start(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is not StaleServerGenerationException
            and (Win32Exception
                or IOException
                or InvalidDataException
                or InvalidOperationException
                or NotSupportedException))
        {
            throw new TmuxTransportException(
                "The tmux control client could not attach.",
                [],
                TmuxDispatchState.NotDispatched,
                error);
        }
    }

    /// <summary>Watches a session with a supplied control-client factory.</summary>
    internal async Task<IAsyncDisposable> WatchAsync(
        string sessionId,
        Func<CancellationToken, Task<IControlModeSession>> startSession,
        bool allowPollingFallback = false,
        CancellationToken cancellationToken = default) =>
        await WatchAsync(
                SessionWatchKey.ForTest("default", sessionId),
                startSession,
                allowPollingFallback,
                cancellationToken)
            .ConfigureAwait(false);

    internal async Task<IAsyncDisposable> WatchAsync(
        string endpointId,
        string sessionId,
        Func<CancellationToken, Task<IControlModeSession>> startSession,
        bool allowPollingFallback = false,
        CancellationToken cancellationToken = default) =>
        await WatchAsync(
                SessionWatchKey.ForTest(endpointId, sessionId),
                startSession,
                allowPollingFallback,
                cancellationToken)
            .ConfigureAwait(false);

    private async Task<IAsyncDisposable> WatchAsync(
        SessionWatchKey key,
        Func<CancellationToken, Task<IControlModeSession>> startSession,
        bool allowPollingFallback,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(key.SessionId);
        ArgumentNullException.ThrowIfNull(startSession);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, LifetimeToken);
        CancellationToken token = linked.Token;
        while (!Volatile.Read(ref _disposed))
        {
            SessionWatch watch = _watches.GetOrAdd(
                key,
                static (created, hub) => new SessionWatch(created, hub),
                this);

            LeaseAcquisition acquired = await watch
                .AcquireAsync(startSession, allowPollingFallback, token)
                .ConfigureAwait(false);
            if (acquired.Lease is not null)
            {
                if (Volatile.Read(ref _disposed))
                {
                    await acquired.Lease.DisposeAsync().ConfigureAwait(false);
                    throw new OperationCanceledException(token);
                }

                return acquired.Lease;
            }

            RemoveWatch(key, watch);
            if (!acquired.Retry)
            {
                if (allowPollingFallback)
                {
                    return new NullLease(acquired.Failure);
                }

                throw acquired.Failure ?? ControlUnavailable();
            }
        }

        throw new OperationCanceledException(token);
    }

    private void RemoveWatch(SessionWatchKey key, SessionWatch watch) =>
        ((ICollection<KeyValuePair<SessionWatchKey, SessionWatch>>)_watches)
            .Remove(new KeyValuePair<SessionWatchKey, SessionWatch>(key, watch));

    private static TmuxTransportException ControlUnavailable(Exception? cause = null) => new(
        "Pane observation requires a live control client. "
        + "Enable polling fallback explicitly to permit timed reads.",
        [], TmuxDispatchState.NotDispatched, cause);

    internal static long EventsDropped(IAsyncDisposable lease) =>
        ((IObservationLease)lease).EventsDropped;

    internal static bool FallbackAtAcquisition(IAsyncDisposable lease) =>
        ((IObservationLease)lease).FallbackAtAcquisition;

    internal static bool RequireObservation(IAsyncDisposable lease, object? signal)
    {
        IObservationLease observation = (IObservationLease)lease;
        if (observation.Failure is { } failure)
        {
            if (!observation.AllowPollingFallback)
            {
                throw failure;
            }

            return true;
        }

        if (signal is Task)
        {
            return false;
        }

        if (!observation.AllowPollingFallback)
        {
            throw ControlUnavailable();
        }

        return true;
    }

    internal static bool RequireObservation(object? signal)
    {
        if (signal is Task)
        {
            return false;
        }

        throw ControlUnavailable();
    }

    internal long? ArrangementVersion(Pane pane) =>
        _watches.TryGetValue(SessionWatchKey.From(pane), out SessionWatch? watch)
            ? watch.ArrangementVersion
            : null;

    private interface IObservationLease : IAsyncDisposable
    {
        public long EventsDropped { get; }

        public bool AllowPollingFallback { get; }

        public bool FallbackAtAcquisition { get; }

        public Exception? Failure { get; }
    }

    /// <summary>Waits until a pane prints something, or the time runs out.</summary>
    /// <param name="paneId">The pane to wait on.</param>
    /// <param name="signalBefore">
    /// The signal captured before the caller last read the pane. Passing the
    /// one taken before the read is what stops output that arrived during it
    /// from being missed.
    /// </param>
    /// <param name="timeout">How long to wait at most.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <param name="lease">The watch that controls whether polling fallback is permitted.</param>
    /// <param name="timerProvider">The clock used for the timeout.</param>
    /// <returns><see langword="true" /> when the pane printed something.</returns>
    public async Task<bool> WaitForActivityAsync(
        string paneId,
        object? signalBefore,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        IAsyncDisposable? lease = null,
        TimeProvider? timerProvider = null)
    {
        ArgumentNullException.ThrowIfNull(paneId);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed), this);
        if (timeout <= TimeSpan.Zero)
        {
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, LifetimeToken);
        CancellationToken token = linked.Token;
        if (signalBefore is not Task wake)
        {
            _ = lease is null ? RequireObservation(signalBefore) : RequireObservation(lease, signalBefore);
            TimeSpan step = timeout < PollInterval ? timeout : PollInterval;
            await Task.Delay(step, token).ConfigureAwait(false);
            return false;
        }

        try
        {
            await wake.WaitAsync(timeout, timerProvider ?? _timeProvider, token)
                .ConfigureAwait(false);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    /// <summary>Takes the token that a later wait on this pane will wake from.</summary>
    /// <param name="paneId">The pane about to be read.</param>
    /// <returns>The token, or null when nothing is streaming this pane.</returns>
    /// <remarks>
    /// Take this <em>before</em> reading the pane. Output that arrives between
    /// the read and the wait would otherwise leave the waiter asleep with the
    /// answer already on screen.
    /// </remarks>
    public object? CaptureSignal(string paneId)
    {
        ArgumentNullException.ThrowIfNull(paneId);
        SessionWatch[] streaming = [.. _watches.Values
            .Where(watch => watch.IsStreaming)
            .Take(2)];
        return streaming.Length == 1 ? streaming[0].CaptureSignal(paneId) : null;
    }

    /// <summary>Takes the exact endpoint/session token for a pane about to be read.</summary>
    /// <param name="pane">The pane about to be read.</param>
    /// <returns>The token, or null when that pane's session is not streaming.</returns>
    public object? CaptureSignal(Pane pane)
    {
        ArgumentNullException.ThrowIfNull(pane);
        return CaptureSignal(SessionWatchKey.From(pane), pane.Id.ToString());
    }

    /// <summary>Gets the control client streaming a pane's session, while one is.</summary>
    /// <param name="pane">The pane about to be read.</param>
    /// <returns>The client, or null when that session is not streaming.</returns>
    /// <remarks>
    /// A wait reads its pane through this client rather than starting a tmux
    /// process for each read: a round trip on an attached client costs about
    /// a tenth of a process start.
    /// </remarks>
    internal IControlModeSession? ControlFor(Pane pane)
    {
        ArgumentNullException.ThrowIfNull(pane);
        return _watches.TryGetValue(SessionWatchKey.From(pane), out SessionWatch? watch)
            ? watch.StreamingSession
            : null;
    }

    internal Task? CaptureSignal(string endpointId, string sessionId, string paneId) =>
        CaptureSignal(SessionWatchKey.ForTest(endpointId, sessionId), paneId);

    private Task? CaptureSignal(SessionWatchKey key, string paneId) =>
        _watches.TryGetValue(key, out SessionWatch? watch)
            ? watch.CaptureSignal(paneId)
            : null;

    /// <summary>One pane's "something happened" bell.</summary>
    /// <remarks>
    /// The completion source is replaced rather than reset, so a waiter that
    /// took the previous one still completes: a bell nobody was listening for
    /// yet must not be lost.
    /// </remarks>
    private sealed class PaneSignal
    {
        private TaskCompletionSource _source =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal Task Current => Volatile.Read(ref _source).Task;

        internal void Fire() =>
            Interlocked.Exchange(
                    ref _source,
                    new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously))
                .TrySetResult();
    }

    /// <summary>One session's control client, and how many waits need it.</summary>
    private sealed class SessionWatch(SessionWatchKey key, PaneActivityHub hub) : IAsyncDisposable
    {
        private readonly SemaphoreSlim _gate = new(1, 1);
        private readonly Dictionary<PaneId, PaneSignal> _signals = [];
#if NET9_0_OR_GREATER
        private readonly Lock _signalGate = new();
#else
        private readonly object _signalGate = new();
#endif
        private WatchRun? _run;
        private bool _retired;
        private int _leases;
        private long _eventsDropped;
        private long _arrangementVersion;
        private Exception? _terminalFailure;

        internal long ArrangementVersion => Interlocked.Read(ref _arrangementVersion);

        internal bool IsStreaming => StreamingSession is not null;

        internal IControlModeSession? StreamingSession
        {
            get
            {
                WatchRun? run = Volatile.Read(ref _run);
                return run is not null
                    && Volatile.Read(ref run.Ended) == 0
                    && run.Session.IsRunning
                        ? run.Session
                        : null;
            }
        }

        internal async Task<LeaseAcquisition> AcquireAsync(
            Func<CancellationToken, Task<IControlModeSession>> startSession,
            bool allowPollingFallback,
            CancellationToken cancellationToken)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            IControlModeSession? starting = null;
            string? ownedClientName = null;
            try
            {
                if (_retired)
                {
                    return LeaseAcquisition.RetryRequired;
                }

                if (_run is WatchRun current)
                {
                    if (Volatile.Read(ref current.Ended) == 0 && current.Session.IsRunning)
                    {
                        _leases = checked(_leases + 1);
                        return new LeaseAcquisition(new Release(this, allowPollingFallback), Retry: false, Failure: null);
                    }

                    Volatile.Write(ref current.Ended, 1);
                    RecordFailure(ControlUnavailable());
                    _run = null;
                    StopSignaling();
                    await ObserveCleanupAsync(current).ConfigureAwait(false);
                    if (_leases > 0)
                    {
                        _retired = true;
                        return LeaseAcquisition.RetryRequired;
                    }

                    Volatile.Write(ref _terminalFailure, null);
                }

                Task<IControlModeSession> startup = startSession(cancellationToken);
                try
                {
                    starting = await startup.WaitAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    _ = DisposeLateStartAsync(startup);
                    throw;
                }

                // A listening client must ignore size or it can shrink the session's windows.
                // The flag is available throughout the supported tmux range.
                await starting.SendAsync(
                    TmuxCommand.Create("refresh-client", "-f", "ignore-size"),
                    cancellationToken)
                    .WaitAsync(cancellationToken)
                    .ConfigureAwait(false);

                // A program exiting writes nothing, so output alone would let
                // a wait on a dead pane sleep to its deadline. tmux re-checks
                // subscriptions once a second and reports each change.
                await starting.SendAsync(
                    TmuxCommand.Create("refresh-client", "-B", $"{PaneDeadSubscription}:%*:#{{pane_dead}}"),
                    cancellationToken)
                    .WaitAsync(cancellationToken)
                    .ConfigureAwait(false);

                // Recorded so a client listing can tell this observer apart
                // from one a human actually attached - tmux counts both the
                // same way, and a wait or a capture must never read as a
                // session someone is watching.
                // tmux names a client with no terminal after its process, so
                // the name is known without asking: a query would run the
                // user's after-hooks on every watch.
                ownedClientName = starting is ControlModeSession { ClientProcessId: int clientPid }
                    ? "client-" + clientPid.ToString(CultureInfo.InvariantCulture)
                    : null;
                if (ownedClientName is not null)
                {
                    hub.RegisterOwnedControlClient(ownedClientName);
                }

                WatchRun run = new(starting) { ClientName = ownedClientName };
                _run = run;
                run.Pump = PumpAsync(run);
                starting = null;
                _leases = checked(_leases + 1);
                return new LeaseAcquisition(new Release(this, allowPollingFallback), Retry: false, Failure: null);
            }
            catch (Exception startupFailure)
            {
                if (starting is not null)
                {
                    // Reaching here with a name already recorded means the run
                    // never made it into a WatchRun, so DisposeRunAsync never
                    // runs to remove it - the one path that would otherwise
                    // leak an owned name forever.
                    if (ownedClientName is not null)
                    {
                        hub.UnregisterOwnedControlClient(ownedClientName);
                    }

                    try
                    {
                        await starting.DisposeAsync().ConfigureAwait(false);
                    }
                    catch (Exception cleanupFailure)
                    {
                        startupFailure.Data["LibTmux.ControlModeCleanupFailure"] = cleanupFailure;
                    }
                }

                if (startupFailure is not LibTmuxException error)
                {
                    _retired = true;
                    hub.RemoveWatch(key, this);
                    throw;
                }

                RecordFailure(error);
                if (hub._logger is not null)
                {
                    LogControlClientUnavailable(hub._logger, error, key.SessionId);
                }

                _retired = true;
                return new LeaseAcquisition(null, Retry: false, Failure: error);
            }
            finally
            {
                _gate.Release();
            }
        }

        private static async Task DisposeLateStartAsync(Task<IControlModeSession> startup)
        {
            try
            {
                IControlModeSession session = await startup.ConfigureAwait(false);
                await session.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
                // A late factory result is observed and disposed after cancellation.
            }
        }

        private void RecordFailure(Exception error) =>
            Interlocked.CompareExchange(ref _terminalFailure, error, null);

        public async ValueTask DisposeAsync()
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            WatchRun? run;
            try
            {
                _retired = true;
                run = _run;
                _run = null;
            }
            finally
            {
                _gate.Release();
            }

            if (run is not null)
            {
                await RetireAsync(run).ConfigureAwait(false);
            }
        }

        private async Task PumpAsync(WatchRun run)
        {
            try
            {
                await foreach (TmuxEvent observed in run.Session.Events.ConfigureAwait(false))
                {
                    switch (observed)
                    {
                        case TmuxOutputEvent output:
                            OnPaneOutput(output.PaneId);
                            break;

                        // A paused pane's output never arrives, so its pause,
                        // resume, or any loss is the only sign it printed.
                        case TmuxPanePausedEvent paused:
                            OnPaneOutput(paused.PaneId);
                            break;
                        case TmuxPaneContinuedEvent continued:
                            OnPaneOutput(continued.PaneId);
                            break;
                        case TmuxEventsDroppedEvent dropped:
                            OnEventsDropped(dropped.Count);
                            break;
                        case TmuxNotificationEvent { Name: "subscription-changed" } changed
                            when changed.Arguments is [PaneDeadSubscription, ..]:
                            foreach (string argument in changed.Arguments)
                            {
                                if (argument.StartsWith('%') && PaneId.TryParse(argument, out PaneId pane))
                                {
                                    OnPaneOutput(pane);
                                }
                            }

                            break;
                        case TmuxNotificationEvent { Name: "layout-change" or "window-close" or "unlinked-window-close" }:
                            // A closed pane leaves no subscription value behind to change.
                            OnArrangementChanged();
                            break;
                        case TmuxExitEvent exit:
                            RecordFailure(ControlUnavailable(new IOException(
                                $"Control client for session {key.SessionId} ended: {exit.Reason}")));
                            if (hub._logger is not null)
                            {
                                LogControlClientEnded(hub._logger, key.SessionId, exit.Reason);
                            }

                            break;
                        default:
                            break;
                    }
                }
            }
            catch (OperationCanceledException) when (hub.LifetimeToken.IsCancellationRequested)
            {
                // Hub disposal wakes all leases through its lifetime token.
            }
            catch (Exception error)
            {
                RecordFailure(ControlUnavailable(error));
            }
            finally
            {
                RecordFailure(ControlUnavailable());
                await MarkEndedAsync(run).ConfigureAwait(false);
                await ObserveCleanupAsync(run).ConfigureAwait(false);
            }
        }

        private async Task MarkEndedAsync(WatchRun run)
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                Volatile.Write(ref run.Ended, 1);
                StopSignaling();
            }
            finally
            {
                _gate.Release();
            }
        }

        // A client that ended on its own, such as on a line over its limits,
        // fails its disposal. That must not fail the wait releasing it, nor
        // stop the hub disposing its other clients, so the failure is logged.
        private async Task RetireAsync(WatchRun run)
        {
            StopSignaling();
            await ObserveCleanupAsync(run).ConfigureAwait(false);
            try
            {
                await run.Pump.ConfigureAwait(false);
            }
            catch (Exception error)
            {
                if (hub._logger is not null)
                {
                    LogControlClientCleanupFailed(hub._logger, error, key.SessionId);
                }
            }
        }

        private async Task ObserveCleanupAsync(WatchRun run)
        {
            try
            {
                await DisposeRunAsync(run).ConfigureAwait(false);
            }
            catch (Exception error)
            {
                if (hub._logger is not null
                    && Interlocked.Exchange(ref run.CleanupReported, 1) == 0)
                {
                    LogControlClientCleanupFailed(hub._logger, error, key.SessionId);
                }
            }
        }

        private async Task DisposeRunAsync(WatchRun run)
        {
            if (Interlocked.CompareExchange(ref run.DisposalStarted, 1, 0) != 0)
            {
                await run.Disposal.Task.ConfigureAwait(false);
                return;
            }

            try
            {
                await run.Session.DisposeAsync().ConfigureAwait(false);
                run.Disposal.TrySetResult();
            }
            catch (Exception error)
            {
                run.Disposal.TrySetException(error);
                _ = run.Disposal.Task.Exception;
                throw;
            }
            finally
            {
                if (run.ClientName is not null)
                {
                    hub.UnregisterOwnedControlClient(run.ClientName);
                }
            }
        }

        private async ValueTask ReleaseOneAsync()
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            WatchRun? run = null;
            try
            {
                if (_retired)
                {
                    return;
                }

                _leases--;
                if (_leases > 0)
                {
                    return;
                }

                _retired = true;
                run = _run;
                _run = null;
            }
            finally
            {
                _gate.Release();
            }

            hub.RemoveWatch(key, this);
            if (run is not null)
            {
                await RetireAsync(run).ConfigureAwait(false);
            }
        }

        internal Task? CaptureSignal(string paneId)
        {
            // An invalid ID cannot name a pane reported by the stream.
            if (!PaneId.TryParse(paneId, out PaneId pane))
            {
                return null;
            }

            lock (_signalGate)
            {
                if (!IsStreaming)
                {
                    return null;
                }

                if (!_signals.TryGetValue(pane, out PaneSignal? signal))
                {
                    signal = new PaneSignal();
                    _signals.Add(pane, signal);
                }

                return signal.Current;
            }
        }

        private void OnPaneOutput(PaneId paneId)
        {
            lock (_signalGate)
            {
                if (_signals.TryGetValue(paneId, out PaneSignal? signal))
                {
                    signal.Fire();
                }
            }
        }

        private void OnArrangementChanged()
        {
            Interlocked.Increment(ref _arrangementVersion);
            lock (_signalGate)
            {
                foreach (PaneSignal signal in _signals.Values)
                {
                    signal.Fire();
                }
            }
        }

        private void OnEventsDropped(long count)
        {
            Interlocked.Increment(ref _arrangementVersion);
            lock (_signalGate)
            {
                Interlocked.Add(ref _eventsDropped, count);
                foreach (PaneSignal signal in _signals.Values)
                {
                    signal.Fire();
                }
            }
        }

        private void StopSignaling()
        {
            lock (_signalGate)
            {
                foreach (PaneSignal signal in _signals.Values)
                {
                    signal.Fire();
                }

                _signals.Clear();
            }
        }

        private sealed class Release(SessionWatch watch, bool allowPollingFallback) : IObservationLease
        {
            private readonly long _initialDropped = Interlocked.Read(ref watch._eventsDropped);
            private int _done;

            public long EventsDropped => Interlocked.Read(ref watch._eventsDropped) - _initialDropped;

            public bool AllowPollingFallback => allowPollingFallback;

            public bool FallbackAtAcquisition => false;

            public Exception? Failure => Volatile.Read(ref watch._terminalFailure);

            public ValueTask DisposeAsync() =>
                Interlocked.Exchange(ref _done, 1) == 0
                    ? watch.ReleaseOneAsync()
                    : ValueTask.CompletedTask;
        }

        private sealed class WatchRun(IControlModeSession session)
        {
            internal IControlModeSession Session { get; } = session;

            internal Task Pump { get; set; } = Task.CompletedTask;

            internal TaskCompletionSource Disposal { get; } = new(
                TaskCreationOptions.RunContinuationsAsynchronously);

            /// <summary>The name tmux gave this client, so it can be un-owned on disposal.</summary>
            internal string? ClientName { get; init; }

            internal int Ended;
            internal int DisposalStarted;
            internal int CleanupReported;
        }
    }

    private sealed class NullLease(Exception? failure) : IObservationLease
    {
        public long EventsDropped => 0;

        public bool AllowPollingFallback => true;

        public bool FallbackAtAcquisition => true;

        public Exception? Failure => failure;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private readonly record struct LeaseAcquisition(IAsyncDisposable? Lease, bool Retry, Exception? Failure)
    {
        internal static LeaseAcquisition RetryRequired { get; } = new(null, Retry: true, Failure: null);
    }

    private readonly record struct SessionWatchKey(
        Server? Server,
        ServerGeneration? Generation,
        string? TestEndpoint,
        string SessionId)
    {
        internal static SessionWatchKey From(Pane pane) =>
            new(pane.Server, pane.Generation, TestEndpoint: null, pane.Session.Id.ToString());

        internal static SessionWatchKey From(Session session) =>
            new(session.Server, session.Generation, TestEndpoint: null, session.Id.ToString());

        internal static SessionWatchKey ForTest(string endpointId, string sessionId) =>
            new(Server: null, Generation: null, endpointId, sessionId);
    }

    [LoggerMessage(
        EventId = 42,
        Level = LogLevel.Debug,
        Message = "Control client for session {Session} ended: {Reason}")]
    private static partial void LogControlClientEnded(ILogger logger, string? session, string? reason);

    [LoggerMessage(
        EventId = 43,
        Level = LogLevel.Debug,
        Message = "Control client for session {Session} could not start.")]
    private static partial void LogControlClientUnavailable(ILogger logger, Exception error, string? session);

    [LoggerMessage(
        EventId = 44,
        Level = LogLevel.Debug,
        Message = "Control client for session {Session} could not be cleaned up.")]
    private static partial void LogControlClientCleanupFailed(ILogger logger, Exception error, string? session);
}
