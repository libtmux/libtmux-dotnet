using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace LibTmux.McpSwap.Tests;

public sealed class ServerPreflightTests
{
    [Fact]
    public void InitializeReplyIsAcceptedBeforeTheServerExitsAndItsProcessTreeIsReaped()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using TestPaths paths = new();
        string pidFile = Path.Combine(paths.Root, "child.pid");
        ServerSpec spec = Shell(
            "sleep 30 & child=$!; printf '%s' \"$child\" > \"$PID_FILE\"; "
            + "printf '{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":{\"protocolVersion\":\"2025-06-18\"}}\\n'; wait",
            new Dictionary<string, string>(StringComparer.Ordinal) { ["PID_FILE"] = pidFile });
        Stopwatch elapsed = Stopwatch.StartNew();

        string? failure = new ServerPreflight(TimeSpan.FromSeconds(5)).Probe(spec);

        elapsed.Stop();
        Assert.Null(failure);
        Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(3), $"preflight took {elapsed.Elapsed}");
        int child = int.Parse(File.ReadAllText(pidFile), System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(WaitUntilExited(child, TimeSpan.FromSeconds(2)), $"child process {child} survived preflight");
    }

    [Fact]
    public void SpecEnvironmentReachesTheServer()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        ServerSpec spec = Shell(
            "if [ \"$PREFLIGHT_TOKEN\" = expected ]; then "
            + "printf '{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":{\"protocolVersion\":\"2025-06-18\"}}\\n'; fi",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["PREFLIGHT_TOKEN"] = "expected",
            });

        Assert.Null(new ServerPreflight(TimeSpan.FromSeconds(2)).Probe(spec));
    }

    [Theory]
    [InlineData("{\"id\":1,\"result\":{\"protocolVersion\":\"2025-06-18\"}}")]
    [InlineData("{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":{}}")]
    [InlineData("{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":[]}")]
    public void IncompleteInitializeRepliesAreRejected(string response)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        string? failure = new ServerPreflight(TimeSpan.FromSeconds(2)).Probe(
            Shell($"printf '%s\\n' '{response}'"));

        Assert.Contains("exited before answering initialize", failure, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TimeoutTerminatesAQuietServerAndItsChild()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        ServerSpec spec = new("python3", ["-c", """
            import json, os, signal, socket, sys

            signal.alarm(30)
            if json.loads(sys.stdin.readline())["method"] != "initialize":
                sys.exit("expected initialize")
            server = os.getpid()
            with socket.create_connection(("127.0.0.1", int(sys.argv[1])), timeout=60) as receipt:
                child = os.fork()
                if child == 0:
                    receipt.sendall(f"{server} {os.getpid()}\n".encode())
                    receipt.recv(1)
                else:
                    receipt.close()
                    os.waitpid(child, 0)
            """, port.ToString(CultureInfo.InvariantCulture)]);
        using CancellationTokenSource watchdog =
            CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        watchdog.CancelAfter(TimeSpan.FromSeconds(15));
        CancellationToken token = watchdog.Token;
        TimeSpan timeout = TimeSpan.FromMilliseconds(100);
        PausedClock clock = new();
        Task<string?> probe = Task.Run(() => new ServerPreflight(timeout, clock).Probe(spec), token);

        Task<TcpClient> accept = listener.AcceptTcpClientAsync(token).AsTask();
        if (await Task.WhenAny(accept, probe) == probe)
        {
            Assert.Fail($"Preflight ended before the server reported its PIDs: {await probe}");
        }

        using TcpClient peer = await accept;
        using StreamReader receipt = new(peer.GetStream());
        string? line = await receipt.ReadLineAsync(token);
        Assert.NotNull(line);
        string[] pids = line.Split(' ');
        using Process server = Process.GetProcessById(int.Parse(pids[0], CultureInfo.InvariantCulture));
        Assert.True(clock.Registered.Task.IsCompletedSuccessfully,
            "Preflight sent initialize without registering its deadline.");
        (ITimer timer, TimeSpan dueTime) = await clock.Registered.Task.WaitAsync(token);
        Assert.Equal(timeout, dueTime);
        Assert.True(timer.Change(dueTime, Timeout.InfiniteTimeSpan));

        string? failure = await probe.WaitAsync(token);
        Assert.Contains("did not answer initialize", failure, StringComparison.Ordinal);
        Assert.True(server.WaitForExit(TimeSpan.FromSeconds(2)), $"server process {server.Id} survived preflight");

        // Only the child holds this socket. EOF observes its exit even if the
        // host's init has yet to reap it.
        Assert.True(peer.Client.Poll(TimeSpan.FromSeconds(2), SelectMode.SelectRead),
            $"child process {pids[1]} survived preflight");
        Assert.Null(await receipt.ReadLineAsync(token));
    }

    [Fact]
    public void StderrFromAnEarlyExitExplainsTheFailure()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        string? failure = new ServerPreflight(TimeSpan.FromSeconds(2)).Probe(
            Shell("printf 'broken server\\n' >&2; exit 23"));

        Assert.Contains("broken server", failure, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("stdout")]
    [InlineData("stderr")]
    public void OversizedServerOutputIsBounded(string stream)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        int bytes = stream == "stdout"
            ? ServerPreflight.MaximumStdoutCharacters + 1
            : ServerPreflight.MaximumStderrCharacters + 1;
        string redirect = stream == "stderr" ? " >&2" : string.Empty;
        string? failure = new ServerPreflight(TimeSpan.FromSeconds(10)).Probe(
            Shell($"head -c {bytes} /dev/zero | tr '\\000' x{redirect}"));

        Assert.Contains($"server {stream} exceeds", failure, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("stdout")]
    [InlineData("stderr")]
    public void OversizedOutputFromALongLivedServerDoesNotWaitForExit(string stream)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        Stopwatch elapsed = Stopwatch.StartNew();
        string redirect = stream == "stderr" ? " >&2" : string.Empty;
        string? failure = new ServerPreflight(TimeSpan.FromSeconds(10)).Probe(
            Shell($"head -c {ServerPreflight.MaximumStdoutCharacters + 1} /dev/zero | tr '\\000' x{redirect}; sleep 30"));

        elapsed.Stop();
        Assert.Contains($"server {stream} exceeds", failure, StringComparison.Ordinal);
        Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(3), $"preflight took {elapsed.Elapsed}");
    }

    [Fact]
    public void MissingLauncherIsReportedWithoutThrowing()
    {
        using TestPaths paths = new();
        ServerSpec spec = new(Path.Combine(paths.Root, "missing-server"));

        string? failure = new ServerPreflight(TimeSpan.FromSeconds(1)).Probe(spec);

        Assert.Contains("could not launch", failure, StringComparison.Ordinal);
    }

    private static ServerSpec Shell(
        string command,
        IReadOnlyDictionary<string, string>? environment = null) =>
        new("/bin/sh", ["-c", "IFS= read -r request; " + command], environment);

    private static bool WaitUntilExited(int processId, TimeSpan timeout)
    {
        Stopwatch elapsed = Stopwatch.StartNew();
        while (elapsed.Elapsed < timeout)
        {
            try
            {
                using Process process = Process.GetProcessById(processId);
                if (process.HasExited)
                {
                    return true;
                }
            }
            catch (ArgumentException)
            {
                return true;
            }

            Thread.Sleep(20);
        }

        return false;
    }

    private sealed class PausedClock : TimeProvider
    {
        internal TaskCompletionSource<(ITimer, TimeSpan)> Registered { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            ITimer timer = base.CreateTimer(callback, state, Timeout.InfiniteTimeSpan, period);
            Registered.SetResult((timer, dueTime));
            return timer;
        }
    }
}
