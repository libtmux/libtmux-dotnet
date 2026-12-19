using System.Runtime.Versioning;
using System.Threading.Channels;
using LibTmux.Internal;

namespace LibTmux.UnitTests.Transport;

[CollectionDefinition("Control client registry", DisableParallelization = true)]
public sealed class ControlClientRegistryCollectionDefinition;

[Collection("Control client registry")]
[UnsupportedOSPlatform("windows")]
public sealed class TmuxControlClientTests
{
    private sealed class AdvancingClock : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Volatile.Read(ref _ticks);

        internal void Advance(TimeSpan delta) => Interlocked.Add(ref _ticks, delta.Ticks);
    }

    [Fact]
    public async Task Idle_eviction_removes_expired_entries_and_keeps_active_leases()
    {
        var clock = new AdvancingClock();
        string expiredKey = $"idle-expired-{Guid.NewGuid():N}";
        string leasedKey = $"idle-leased-{Guid.NewGuid():N}";
        string freshKey = $"idle-fresh-{Guid.NewGuid():N}";

        try
        {
            using (TmuxControlClient.Acquire(expiredKey, timeProvider: clock, idleTimeout: TimeSpan.FromMinutes(1)))
            {
            }

            using TmuxControlClient.Lease activeLease =
                TmuxControlClient.Acquire(leasedKey, timeProvider: clock, idleTimeout: TimeSpan.FromMinutes(1));
            clock.Advance(TimeSpan.FromSeconds(50));

            using (TmuxControlClient.Acquire(freshKey, timeProvider: clock, idleTimeout: TimeSpan.FromMinutes(1)))
            {
            }

            clock.Advance(TimeSpan.FromSeconds(20));

            _ = TmuxControlClient.SweepIdle(maxEntries: int.MaxValue);

            Assert.Null(TmuxControlClient.Find(expiredKey));
            Assert.NotNull(TmuxControlClient.Find(leasedKey));
            Assert.NotNull(TmuxControlClient.Find(freshKey));
            _ = activeLease;
        }
        finally
        {
            await TmuxControlClient.EvictAsync(expiredKey);
            await TmuxControlClient.EvictAsync(leasedKey);
            await TmuxControlClient.EvictAsync(freshKey);
        }
    }

    [Fact]
    public async Task SweepIdle_evicts_longest_idle_entries_first_across_mixed_clocks()
    {
        var olderClock = new AdvancingClock();
        var newerClock = new AdvancingClock();
        string prefix = $"cap-{Guid.NewGuid():N}-";
        string oldest = prefix + "oldest";
        string middle = prefix + "middle";
        string newest = prefix + "newest";

        try
        {
            _ = TmuxControlClient.SweepIdle(maxEntries: int.MaxValue);

            using (TmuxControlClient.Acquire(oldest, timeProvider: olderClock, idleTimeout: TimeSpan.FromHours(1)))
            {
            }

            using (TmuxControlClient.Acquire(middle, timeProvider: newerClock, idleTimeout: TimeSpan.FromHours(1)))
            {
            }

            using (TmuxControlClient.Acquire(newest, timeProvider: newerClock, idleTimeout: TimeSpan.FromHours(1)))
            {
            }

            olderClock.Advance(TimeSpan.FromMinutes(30));
            newerClock.Advance(TimeSpan.FromMinutes(1));

            int targetMax = Math.Max(0, TmuxControlClient.RegistryCount - 1);
            _ = TmuxControlClient.SweepIdle(maxEntries: targetMax);

            Assert.Null(TmuxControlClient.Find(oldest));
            Assert.NotNull(TmuxControlClient.Find(middle));
            Assert.NotNull(TmuxControlClient.Find(newest));
        }
        finally
        {
            await TmuxControlClient.EvictAsync(oldest);
            await TmuxControlClient.EvictAsync(middle);
            await TmuxControlClient.EvictAsync(newest);
        }
    }

    [Fact]
    public async Task Concurrent_acquire_sweep_and_evict_never_throw_and_allow_reuse()
    {
        string key = $"race-{Guid.NewGuid():N}";
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        Task[] workers =
        [
            .. Enumerable.Range(0, 8).Select(index => Task.Run(async () =>
            {
                for (int iteration = 0; iteration < 50; iteration++)
                {
                    if ((index + iteration) % 5 == 0)
                    {
                        await TmuxControlClient.EvictAsync(key);
                    }
                    else if ((index + iteration) % 7 == 0)
                    {
                        _ = TmuxControlClient.SweepIdle(maxEntries: int.MaxValue);
                    }
                    else
                    {
                        using TmuxControlClient.Lease lease = TmuxControlClient.Acquire(key);
                        Assert.NotNull(lease.Client);
                    }
                }
            }, cts.Token)),
        ];

        await Task.WhenAll(workers);
        await TmuxControlClient.EvictAsync(key);
        Assert.Null(TmuxControlClient.Find(key));

        using TmuxControlClient.Lease fresh = TmuxControlClient.Acquire(key);
        Assert.NotNull(fresh.Client);
        await TmuxControlClient.EvictAsync(key);
    }

    [Fact]
    public async Task EvictAsync_during_GetAsync_disposes_started_session_and_returns_null()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        string key = $"evict-during-attach-{Guid.NewGuid():N}";
        var process = new DelayedAttachProcess();

        using TmuxControlClient.Lease lease = TmuxControlClient.Acquire(key);
        Task<ControlModeSession?> attaching = lease.Client.GetAsync(() => new ControlModeSession(process), token);

        await process.Started.WaitAsync(token);
        await TmuxControlClient.EvictAsync(key);
        process.EmitSessionChanged();

        ControlModeSession? result = await attaching;
        Assert.Null(result);
        Assert.True(process.HasExited);
        Assert.Null(TmuxControlClient.Find(key));
    }

    [Fact]
    public async Task EvictAsync_waits_for_in_flight_follow_disposal()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        CancellationToken token = timeout.Token;
        string key = $"evict-during-follow-{Guid.NewGuid():N}";
        var process = new GatedExitProcess();

        using (TmuxControlClient.Lease lease = TmuxControlClient.Acquire(key))
        {
            ControlModeSession? session = await lease.Client.GetAsync(() => new ControlModeSession(process), token);
            Assert.NotNull(session);
        }

        process.EndStream();
        await process.WaitingForExit.WaitAsync(token);

        Task evicting = TmuxControlClient.EvictAsync(key);
        await Task.Delay(50, token);
        Assert.False(evicting.IsCompleted);

        process.ReleaseExit();
        await evicting.WaitAsync(token);
        Assert.True(process.HasExited);
        Assert.Null(TmuxControlClient.Find(key));
        Assert.Equal(0, TmuxControlClient.PendingShutdownCount);
    }

    [Fact]
    public async Task EvictAsync_waits_for_in_flight_sweep_disposal()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        CancellationToken token = timeout.Token;
        var clock = new AdvancingClock();
        string key = $"evict-during-sweep-{Guid.NewGuid():N}";
        var process = new GatedExitProcess();

        using (TmuxControlClient.Lease lease = TmuxControlClient.Acquire(key, timeProvider: clock, idleTimeout: TimeSpan.FromMinutes(1)))
        {
            ControlModeSession? session = await lease.Client.GetAsync(() => new ControlModeSession(process), token);
            Assert.NotNull(session);
        }

        clock.Advance(TimeSpan.FromMinutes(2));
        _ = TmuxControlClient.SweepIdle(maxEntries: int.MaxValue);
        await process.WaitingForExit.WaitAsync(token);

        Task evicting = TmuxControlClient.EvictAsync(key);
        await Task.Delay(50, token);
        Assert.False(evicting.IsCompleted);

        process.ReleaseExit();
        await evicting.WaitAsync(token);
        Assert.True(process.HasExited);
        Assert.Null(TmuxControlClient.Find(key));
        Assert.Equal(0, TmuxControlClient.PendingShutdownCount);
    }

    [Fact]
    public async Task EvictAsync_waits_for_raced_attach_disposal()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        CancellationToken token = timeout.Token;
        string key = $"evict-raced-attach-{Guid.NewGuid():N}";
        var process = new GatedExitProcess(emitSessionChangedOnInit: false);

        using TmuxControlClient.Lease lease = TmuxControlClient.Acquire(key);
        Task<ControlModeSession?> attaching = lease.Client.GetAsync(() => new ControlModeSession(process), token);

        await process.Started.WaitAsync(token);
        await TmuxControlClient.EvictAsync(key);
        process.EmitSessionChanged();

        ControlModeSession? result = await attaching;
        Assert.Null(result);
        await process.WaitingForExit.WaitAsync(token);

        Task evicting = TmuxControlClient.EvictAsync(key);
        await Task.Delay(50, token);
        Assert.False(evicting.IsCompleted);

        process.ReleaseExit();
        await evicting.WaitAsync(token);
        Assert.True(process.HasExited);
        Assert.Null(TmuxControlClient.Find(key));
        Assert.Equal(0, TmuxControlClient.PendingShutdownCount);
    }

    [Fact]
    public async Task EvictAsync_waits_for_stale_session_replacement_disposal()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        CancellationToken token = timeout.Token;
        string key = $"evict-stale-replace-{Guid.NewGuid():N}";
        var staleProcess = new GatedExitProcess(gateErrorPumpStop: true);
        var replacementProcess = new DelayedAttachProcess();

        using (TmuxControlClient.Lease lease = TmuxControlClient.Acquire(key))
        {
            ControlModeSession? first = await lease.Client.GetAsync(() => new ControlModeSession(staleProcess), token);
            Assert.NotNull(first);

            // Mark the stale process exited without ending its stream so only
            // GetCoreAsync's replacement branch starts disposing it.
            staleProcess.MarkExited();

            replacementProcess.EmitSessionChanged();
            ControlModeSession? second = await lease.Client.GetAsync(() => new ControlModeSession(replacementProcess), token);
            Assert.NotNull(second);
            Assert.NotSame(first, second);
            await staleProcess.WaitingForExit.WaitAsync(token);
        }

        Task evicting = TmuxControlClient.EvictAsync(key);
        await Task.Delay(50, token);
        Assert.False(evicting.IsCompleted);

        staleProcess.ReleaseExit();
        await evicting.WaitAsync(token);
        Assert.True(staleProcess.HasExited);
        Assert.True(replacementProcess.HasExited);
        Assert.Null(TmuxControlClient.Find(key));
        Assert.Equal(0, TmuxControlClient.PendingShutdownCount);
    }

    [Fact]
    public void ServerConnectionOptions_rejects_undefined_transport_mode() =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ServerConnectionOptions { TransportMode = (TmuxTransportMode)99 });

    private sealed class GatedExitProcess : IControlModeProcess
    {
        private readonly Channel<string> _output = Channel.CreateUnbounded<string>();
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _waitingForExit = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _releaseExit = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly bool _gateErrorPumpStop;
        private int _hasExited;

        public GatedExitProcess(bool emitSessionChangedOnInit = true, bool gateErrorPumpStop = false)
        {
            _gateErrorPumpStop = gateErrorPumpStop;
            _output.Writer.TryWrite("%begin 1 1 0");
            _output.Writer.TryWrite("%end 1 1 0");
            if (emitSessionChangedOnInit)
            {
                _output.Writer.TryWrite("%session-changed $1 main");
            }
        }

        internal Task Started => _started.Task;

        internal Task WaitingForExit => _waitingForExit.Task;

        public int? ProcessId => 1;

        public bool HasExited => Volatile.Read(ref _hasExited) != 0;

        internal void EmitSessionChanged() => _output.Writer.TryWrite("%session-changed $1 main");

        internal void EndStream()
        {
            _output.Writer.TryWrite("%exit");
            _ = _output.Writer.TryComplete();
        }

        internal void MarkExited() => _ = Interlocked.Exchange(ref _hasExited, 1);

        internal void ReleaseExit()
        {
            _ = Interlocked.Exchange(ref _hasExited, 1);
            _ = _releaseExit.TrySetResult();
        }

        public Task WriteLineAsync(ReadOnlyMemory<char> command, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public async Task<string?> ReadLineAsync()
        {
            _ = _started.TrySetResult();
            while (await _output.Reader.WaitToReadAsync())
            {
                if (_output.Reader.TryRead(out string? line))
                {
                    return line;
                }
            }

            return null;
        }

        public void CloseInput() => _ = _output.Writer.TryComplete();

        public void Kill() => _ = _output.Writer.TryComplete();

        public Task WaitForExitAsync(CancellationToken cancellationToken = default)
        {
            _ = _waitingForExit.TrySetResult();
            return _releaseExit.Task.WaitAsync(cancellationToken);
        }

        public Task StopErrorPumpAsync(CancellationToken cancellationToken)
        {
            if (!_gateErrorPumpStop)
            {
                return Task.CompletedTask;
            }

            _ = _output.Writer.TryComplete();
            _ = _waitingForExit.TrySetResult();
            return _releaseExit.Task.WaitAsync(cancellationToken);
        }

        public void Dispose() => _ = _output.Writer.TryComplete();
    }

    private sealed class DelayedAttachProcess : IControlModeProcess
    {
        private readonly Channel<string> _output = Channel.CreateUnbounded<string>();
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _hasExited;

        public DelayedAttachProcess()
        {
            _output.Writer.TryWrite("%begin 1 1 0");
            _output.Writer.TryWrite("%end 1 1 0");
        }

        internal Task Started => _started.Task;

        public int? ProcessId => 1;

        public bool HasExited => Volatile.Read(ref _hasExited) != 0;

        internal void EmitSessionChanged() => _output.Writer.TryWrite("%session-changed $1 main");

        public Task WriteLineAsync(ReadOnlyMemory<char> command, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public async Task<string?> ReadLineAsync()
        {
            _ = _started.TrySetResult();
            while (await _output.Reader.WaitToReadAsync())
            {
                if (_output.Reader.TryRead(out string? line))
                {
                    return line;
                }
            }

            return null;
        }

        public void CloseInput() => Stop();

        public void Kill() => Stop();

        public Task WaitForExitAsync(CancellationToken cancellationToken = default) =>
            _exited.Task.WaitAsync(cancellationToken);

        public void Dispose() => Stop();

        private void Stop()
        {
            if (Interlocked.Exchange(ref _hasExited, 1) != 0)
            {
                return;
            }

            _output.Writer.TryWrite("%exit");
            _output.Writer.TryComplete();
            _exited.TrySetResult();
        }
    }
}
