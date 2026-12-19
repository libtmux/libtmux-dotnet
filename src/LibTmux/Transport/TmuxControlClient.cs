using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.Versioning;

namespace LibTmux.Internal;

/// <summary>The control client this library holds on one server, and what tmux calls it.</summary>
/// <param name="Name">The client's <c>client_name</c>.</param>
/// <param name="SessionId">The session it is attached to, as <c>$N</c>.</param>
internal sealed record OwnControlClient(string Name, string SessionId);

/// <summary>Holds the one long-lived control client every connection to an endpoint shares.</summary>
/// <remarks>
/// <para>
/// The client is how one-shot commands reach tmux without starting a process
/// each. It is attached to a session, so tmux counts it among that session's
/// clients and lists it; <see cref="Own" /> says which one it is so a listing
/// can leave it out. Every connection to the same endpoint shares it, since a
/// second client on one server would be the first client's visible neighbour.
/// </para>
/// <para>
/// It starts when a command first needs it, and only against a server that has
/// a session to attach to. It ends when its session or the server does, when
/// evicted explicitly by teardown, or when idle past <see cref="DefaultIdleTimeout" />.
/// </para>
/// </remarks>
[UnsupportedOSPlatform("windows")]
internal sealed class TmuxControlClient : IDisposable
{
    internal static readonly TimeSpan DefaultIdleTimeout = TimeSpan.FromMinutes(5);
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromSeconds(30);
    internal const int DefaultMaxRegistryEntries = 256;

    private static readonly ConcurrentDictionary<string, TmuxControlClient> Registry = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, Task> PendingShutdowns = new(StringComparer.Ordinal);
    private static long _lastSweepTimestamp = TimeProvider.System.GetTimestamp();

    private readonly string _endpoint;
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _idleTimeout;
    private readonly SemaphoreSlim _gate = new(1, 1);

    // 0 = idle, > 0 = active users, -1 = evicted and disposed (terminal).
    private int _state;
    private volatile bool _evicted;
    private long _lastActivityTimestamp;
    private ControlModeSession? _session;
    private Task? _followTask;
    private volatile OwnControlClient? _own;
    private volatile bool _blocked;
    private volatile string? _configuredPath;
    private volatile string? _watchedPath;
    private (ulong Device, ulong Inode)? _watchedIdentity;
    private volatile DaemonVerdict? _daemon;

    private sealed record DaemonVerdict((ulong Device, ulong Inode)? Socket, bool Safe);

    /// <summary>Rents a <see cref="TmuxControlClient" /> so eviction cannot dispose its gate mid-use.</summary>
    internal readonly struct Lease : IDisposable
    {
        private readonly TmuxControlClient _client;
        private readonly bool _acquired;

        internal Lease(TmuxControlClient client, bool acquired)
        {
            _client = client;
            _acquired = acquired;
        }

        internal TmuxControlClient Client => _client;

        public void Dispose()
        {
            if (_acquired)
            {
                _client.ReleaseLease();
            }
        }
    }

    private TmuxControlClient(string endpoint, TimeProvider timeProvider, TimeSpan idleTimeout)
    {
        _endpoint = endpoint;
        _timeProvider = timeProvider;
        _idleTimeout = idleTimeout;
        _lastActivityTimestamp = timeProvider.GetTimestamp();
    }

    /// <summary>Gets the current number of entries held in the process-wide registry.</summary>
    internal static int RegistryCount => Registry.Count;

    /// <summary>Gets the current number of in-flight control-client shutdowns being tracked.</summary>
    internal static int PendingShutdownCount => PendingShutdowns.Count;

    /// <summary>Acquires a leased shared client for an endpoint, sweeping stale entries first.</summary>
    internal static Lease Acquire(
        string endpoint,
        string? socketPath = null,
        TimeProvider? timeProvider = null,
        TimeSpan? idleTimeout = null)
    {
        TimeProvider clock = timeProvider ?? TimeProvider.System;
        TimeSpan timeout = idleTimeout ?? DefaultIdleTimeout;
        MaybeSweepIdle();

        while (true)
        {
            TmuxControlClient candidate = Registry.GetOrAdd(
                endpoint,
                key => new TmuxControlClient(key, clock, timeout));
            if (candidate.TryAcquireLease())
            {
                if (socketPath is not null)
                {
                    candidate._configuredPath ??= socketPath;
                }

                return new Lease(candidate, acquired: true);
            }

            _ = Registry.TryRemove(new KeyValuePair<string, TmuxControlClient>(endpoint, candidate));
        }
    }

    private static void MaybeSweepIdle()
    {
        long now = TimeProvider.System.GetTimestamp();
        long previous = Volatile.Read(ref _lastSweepTimestamp);
        if (TimeProvider.System.GetElapsedTime(previous, now) < SweepInterval)
        {
            return;
        }

        if (Interlocked.CompareExchange(ref _lastSweepTimestamp, now, previous) != previous)
        {
            return;
        }

        _ = SweepIdle(DefaultMaxRegistryEntries);
    }

    /// <summary>Gets the client holder for an endpoint, or null when none is registered.</summary>
    /// <param name="endpoint">The endpoint's fingerprint.</param>
    /// <returns>The client holder, or null.</returns>
    internal static TmuxControlClient? Find(string endpoint) =>
        Registry.TryGetValue(endpoint, out TmuxControlClient? client) && !client._evicted ? client : null;

    /// <summary>Removes and disposes the shared client for an endpoint, awaiting any in-flight teardown.</summary>
    /// <param name="endpoint">The endpoint's fingerprint.</param>
    internal static async Task EvictAsync(string endpoint)
    {
        if (Registry.TryRemove(endpoint, out TmuxControlClient? client))
        {
            await client.ShutdownAsync().ConfigureAwait(false);
        }

        if (PendingShutdowns.TryGetValue(endpoint, out Task? pending))
        {
            await pending.ConfigureAwait(false);
        }
    }

    /// <summary>Removes idle entries that have exited or exceeded their idle timeout, and enforces an optional cap.</summary>
    /// <param name="maxEntries">Maximum entries to keep by evicting oldest idle entries first.</param>
    /// <returns>The number of entries evicted.</returns>
    internal static int SweepIdle(int maxEntries = DefaultMaxRegistryEntries)
    {
        int evicted = 0;
        int count = Registry.Count;
        List<(KeyValuePair<string, TmuxControlClient> Pair, TimeSpan Elapsed)>? overflowCandidates = null;

        foreach (KeyValuePair<string, TmuxControlClient> pair in Registry)
        {
            TmuxControlClient client = pair.Value;
            if (Volatile.Read(ref client._state) != 0)
            {
                continue;
            }

            bool dead = client._evicted || client._session is { IsRunning: false };
            TimeSpan elapsed = client._timeProvider.GetElapsedTime(Volatile.Read(ref client._lastActivityTimestamp));
            if (dead || elapsed >= client._idleTimeout)
            {
                if (client.TryEvictIfIdle())
                {
                    evicted++;
                    count--;
                }
            }
            else if (count > maxEntries)
            {
                overflowCandidates ??= [];
                overflowCandidates.Add((pair, elapsed));
            }
        }

        if (overflowCandidates is not null && count > maxEntries)
        {
            // Evict longest-idle entries first across potentially mixed TimeProviders.
            overflowCandidates.Sort(static (left, right) => right.Elapsed.CompareTo(left.Elapsed));
            foreach ((KeyValuePair<string, TmuxControlClient> pair, _) in overflowCandidates)
            {
                if (count <= maxEntries)
                {
                    break;
                }

                if (pair.Value.TryEvictIfIdle())
                {
                    evicted++;
                    count--;
                }
            }
        }

        return evicted;
    }

    /// <summary>Gets the running client's identity, or null when none is attached.</summary>
    internal OwnControlClient? Own => !_evicted && _session is { IsRunning: true } ? _own : null;

    /// <summary>Notes that a session may exist, so a failed attach is worth trying again.</summary>
    internal void MayHaveSession() => _blocked = false;

    /// <summary>Returns the running client, starting one if a session can be attached.</summary>
    /// <param name="start">Starts a client process.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>The client, or null when the server has no session to attach to or this holder was evicted.</returns>
    internal async Task<ControlModeSession?> GetAsync(
        Func<ControlModeSession> start,
        CancellationToken cancellationToken)
    {
        if (!TryAcquireLease())
        {
            return null;
        }

        try
        {
            return await GetCoreAsync(start, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            ReleaseLease();
        }
    }

    private async Task<ControlModeSession?> GetCoreAsync(
        Func<ControlModeSession> start,
        CancellationToken cancellationToken)
    {
        if (_evicted)
        {
            return null;
        }

        if (_session is { IsRunning: true } running)
        {
            if (NamesTheSocketItAttachedTo())
            {
                return running;
            }

            // The path names another daemon now. This command goes to a
            // process, which reaches the daemon the path names and lets the
            // generation guard say so; the next one attaches to that daemon.
            await ReleaseAsync(running).ConfigureAwait(false);
            return null;
        }

        if (_blocked)
        {
            return null;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_evicted)
            {
                return null;
            }

            if (_session is { IsRunning: true } again)
            {
                return again;
            }

            if (_blocked)
            {
                return null;
            }

            if (_session is not null)
            {
                ControlModeSession stale = _session;
                Task? staleFollow = Interlocked.Exchange(ref _followTask, null);
                _session = null;
                _own = null;
                TrackPendingShutdown(_endpoint, DisposeSessionAndFollowAsync(stale, staleFollow));
            }

            ControlModeSession started = start();
            Task? follow = null;
            try
            {
                await started.WaitForReadyAsync(cancellationToken).ConfigureAwait(false);
                // tmux names a client with no terminal after the process it
                // started, and says which session it joined as it attaches.
                // Neither needs a command, so no after-hook can fire.
                string name = started.ClientProcessId is int pid
                    ? "client-" + pid.ToString(CultureInfo.InvariantCulture)
                    : throw new TmuxProtocolException(
                        "The control client has no process to name it by.",
                        TmuxDispatchState.NotDispatched);
                var joined = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                follow = Task.Run(() => FollowAsync(started, joined), CancellationToken.None);
                string sessionId = await joined.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                if (!started.IsRunning || _evicted)
                {
                    if (_evicted)
                    {
                        TrackPendingShutdown(_endpoint, DisposeSessionAndFollowAsync(started, follow));
                        return null;
                    }

                    throw new TmuxProtocolException(
                        "The control client ended as it attached.",
                        TmuxDispatchState.NotDispatched);
                }

                _watchedPath = _configuredPath;
                _watchedIdentity = _watchedPath is null ? null : UnixFileIdentity.TryRead(_watchedPath);
                _own = new OwnControlClient(name, sessionId);
                Volatile.Write(ref _followTask, follow);
                Volatile.Write(ref _session, started);
                if (_evicted)
                {
                    _ = Interlocked.CompareExchange(ref _session, null, started);
                    _ = Interlocked.CompareExchange(ref _followTask, null, follow);
                    _own = null;
                    TrackPendingShutdown(_endpoint, DisposeSessionAndFollowAsync(started, follow));
                    return null;
                }

                TouchActivity();
                return started;
            }
            catch (Exception)
            {
                // A server with no session to attach to answers the attach with
                // an error. That is not a failure of the command: it runs on a
                // process, which says what tmux says.
                TrackPendingShutdown(_endpoint, DisposeSessionAndFollowAsync(started, follow));
                if (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }

                _blocked = true;
                return null;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Says whether the server on the endpoint is at least a version, asking it once per server.</summary>
    /// <param name="read">Reads the server's version without a control client; null when it cannot be read.</param>
    /// <param name="floor">The oldest version the client may attach to.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True when the client may attach; false when the server is older or cannot be read.</returns>
    internal async Task<bool> DaemonIsAtLeastAsync(
        Func<CancellationToken, Task<TmuxVersion?>> read,
        TmuxVersion floor,
        CancellationToken cancellationToken)
    {
        if (_evicted)
        {
            return false;
        }

        if (_session is { IsRunning: true })
        {
            return true;
        }

        string? path = _watchedPath ?? _configuredPath;
        (ulong Device, ulong Inode)? socket = path is null ? null : UnixFileIdentity.TryRead(path);
        if (socket is not null && _daemon is { } known && known.Socket == socket)
        {
            return known.Safe;
        }

        if (await read(cancellationToken).ConfigureAwait(false) is not { } version)
        {
            return false;
        }

        bool safe = version >= floor;
        if (socket is not null)
        {
            _daemon = new DaemonVerdict(socket, safe);
        }

        return safe;
    }

    /// <summary>Waits until the client has either answered a question or ended.</summary>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>A task that completes when the client's state is settled.</returns>
    internal async Task SettleAsync(CancellationToken cancellationToken)
    {
        if (_session is not { IsRunning: true } running)
        {
            return;
        }

        try
        {
            _ = await running
                .SendRawAsync([["if-shell", "-F", "1", string.Empty]], new ControlModeSendProbe(), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // It ended with what it was attached to; that is the answer.
        }
    }

    /// <summary>Marks the holder evicted and disposes its session and gate once idle.</summary>
    public void Dispose()
    {
        _evicted = true;
        ControlModeSession? session = Interlocked.Exchange(ref _session, null);
        Task? follow = Interlocked.Exchange(ref _followTask, null);
        _own = null;
        if (session is not null || follow is not null)
        {
            TrackPendingShutdown(_endpoint, DisposeSessionAndFollowAsync(session, follow));
        }

        _ = Registry.TryRemove(new KeyValuePair<string, TmuxControlClient>(_endpoint, this));
        TryFinalizeDisposal();
    }

    internal async Task ShutdownAsync()
    {
        _evicted = true;
        ControlModeSession? session = Interlocked.Exchange(ref _session, null);
        Task? follow = Interlocked.Exchange(ref _followTask, null);
        _own = null;
        Task disposal = DisposeSessionAndFollowAsync(session, follow);
        TrackPendingShutdown(_endpoint, disposal);
        _ = Registry.TryRemove(new KeyValuePair<string, TmuxControlClient>(_endpoint, this));
        await disposal.ConfigureAwait(false);
        TryFinalizeDisposal();
    }

    private bool TryAcquireLease()
    {
        while (true)
        {
            if (_evicted)
            {
                return false;
            }

            int current = Volatile.Read(ref _state);
            if (current < 0)
            {
                return false;
            }

            if (Interlocked.CompareExchange(ref _state, current + 1, current) == current)
            {
                if (_evicted)
                {
                    ReleaseLease();
                    return false;
                }

                TouchActivity();
                return true;
            }
        }
    }

    private void ReleaseLease()
    {
        TouchActivity();
        if (Interlocked.Decrement(ref _state) == 0 && _evicted)
        {
            TryFinalizeDisposal();
        }
    }

    private bool TryEvictIfIdle(bool fromFollow = false)
    {
        if (Interlocked.CompareExchange(ref _state, -1, 0) != 0)
        {
            return false;
        }

        _evicted = true;
        ControlModeSession? session = Interlocked.Exchange(ref _session, null);
        Task? follow = fromFollow ? null : Interlocked.Exchange(ref _followTask, null);
        _own = null;
        if (session is not null || follow is not null)
        {
            Task disposal = DisposeSessionAndFollowAsync(session, follow);
            TrackPendingShutdown(_endpoint, disposal);
        }

        bool removed = Registry.TryRemove(new KeyValuePair<string, TmuxControlClient>(_endpoint, this));
        _gate.Dispose();
        return removed;
    }

    private static async Task DisposeSessionAndFollowAsync(ControlModeSession? session, Task? follow)
    {
        if (session is not null)
        {
            try
            {
                await session.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
                // The server or client is shutting down either way.
            }
        }

        if (follow is not null)
        {
            try
            {
                await follow.ConfigureAwait(false);
            }
            catch (Exception)
            {
                // FollowAsync already handles teardown errors.
            }
        }
    }

    private static void TrackPendingShutdown(string endpoint, Task disposal)
    {
        if (disposal.IsCompleted)
        {
            return;
        }

        Task tracked = PendingShutdowns.AddOrUpdate(
            endpoint,
            static (_, next) => next,
            static (_, existing, next) => existing.IsCompleted ? next : Task.WhenAll(existing, next),
            disposal);

        _ = tracked.ContinueWith(
            static (completed, state) =>
            {
                string key = (string)state!;
                _ = PendingShutdowns.TryRemove(new KeyValuePair<string, Task>(key, completed));
            },
            endpoint,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private void TryFinalizeDisposal()
    {
        if (Interlocked.CompareExchange(ref _state, -1, 0) == 0)
        {
            ControlModeSession? session = Interlocked.Exchange(ref _session, null);
            Task? follow = Interlocked.Exchange(ref _followTask, null);
            _own = null;
            if (session is not null || follow is not null)
            {
                TrackPendingShutdown(_endpoint, DisposeSessionAndFollowAsync(session, follow));
            }

            _gate.Dispose();
        }
    }

    private void TouchActivity() =>
        Volatile.Write(ref _lastActivityTimestamp, _timeProvider.GetTimestamp());

    // One system call: the path is read again and must name the file it did
    // when the client attached. A client that cannot tell checks nothing.
    private bool NamesTheSocketItAttachedTo() =>
        _watchedIdentity is not { } attached
        || _watchedPath is not { } path
        || UnixFileIdentity.TryRead(path) == attached;

    private async Task ReleaseAsync(ControlModeSession session)
    {
        await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            if (ReferenceEquals(_session, session))
            {
                _session = null;
                _own = null;
            }
        }
        finally
        {
            _gate.Release();
        }

        try
        {
            await session.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
            // It is being abandoned either way.
        }
    }

    // The client moves to another session when its own is destroyed on a server
    // that keeps detached clients; tmux says so as a notification. Reading the
    // events also keeps the client's buffer from filling.
    private async Task FollowAsync(ControlModeSession session, TaskCompletionSource<string> joined)
    {
        try
        {
            await foreach (TmuxEvent tmuxEvent in session.Events.ConfigureAwait(false))
            {
                if (tmuxEvent is TmuxNotificationEvent { Name: "session-changed", Arguments.Count: > 0 } changed)
                {
                    _ = joined.TrySetResult(changed.Arguments[0]);
                    if (ReferenceEquals(_session, session) && _own is { } current)
                    {
                        _own = current with { SessionId = changed.Arguments[0] };
                    }
                }
            }
        }
        catch (Exception)
        {
            // The client is gone either way; the next command starts another.
        }
        finally
        {
            _ = joined.TrySetException(new TmuxProtocolException(
                "The control client ended before it joined a session.",
                TmuxDispatchState.NotDispatched));
            bool wasCurrent = false;
            if (ReferenceEquals(_session, session))
            {
                wasCurrent = Interlocked.CompareExchange(ref _session, null, session) == session;
                if (wasCurrent)
                {
                    _own = null;
                }
            }

            try
            {
                await session.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Nothing is left to report to.
            }

            // Sweep dead entry from the registry when this session ended and no replacement exists.
            if (wasCurrent && _session is null)
            {
                _ = TryEvictIfIdle(fromFollow: true);
            }
        }
    }
}
