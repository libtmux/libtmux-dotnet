using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using LibTmux.Internal;
using LibTmux.Support;

namespace LibTmux;

/// <summary>Owns one foreground terminal application and its private tmux session.</summary>
/// <remarks>Dispose after reading the screen or waiting for exit to release the session.</remarks>
[UnsupportedOSPlatform("windows")]
public sealed class Program : IAsyncDisposable
{
    // The intermediate shell is reaped before exec, so the guardian never
    // becomes the application's child. It validates its group before using
    // kill 0, which signals the sender's group without using a recycled PID.
    internal const string Launcher = """
        set +exm
        /bin/mkdir "$0/guardian" || exit 125
        trap 'printf "%s\n" setup > "$0/error"' EXIT
        if ! (
          (
            trap '' HUP INT TERM
            while [ -d "$0" ] && kill -0 "$$"; do
              if [ -f "$0/guardian/ready" ] && [ -f "$0/stop" ]; then
                kill -s KILL 0
              fi
              /bin/sleep 0.25 || exit
            done
            if [ -f "$0/guardian/ready" ]; then kill -s KILL 0; fi
          ) &
          guardian=$!
          in_group () { [ "$#" -eq 1 ] && [ "$1" = "$$" ]; }
          in_group $(/bin/ps -p "$guardian" -o pgid=) || exit 125
          printf '%s\n' "$guardian" > "$0/guardian/staged"
          /bin/mv "$0/guardian/staged" "$0/guardian/ready"
        ) </dev/null >/dev/null 2>&1; then
          printf '%s\n' 'The launcher could not verify its process group.'
          exit 125
        fi
        attempts=0
        while [ ! -f "$0/release" ]; do
          [ "$attempts" -lt 400 ] || exit 125
          attempts=$((attempts+1))
          /bin/sleep 0.025 || exit 125
        done
        if ! /bin/mv "$0/release" "$0/claimed"; then exit 125; fi
        if [ -n "$1" ]; then CDPATH= cd "$1" || exit 125; fi
        shift
        if [ "$(/bin/sh -c '
          if command -v shopt >/dev/null 2>&1; then shopt -s execfail; fi
          trap "printf verified" EXIT
          exec "$0/missing"
          exit "$?"
        ' "$0" 2>/dev/null)" != verified ]; then
          printf '%s\n' 'The shell cannot report a failed exec.'
          exit 125
        fi
        if command -v shopt >/dev/null 2>&1; then shopt -s execfail; fi
        while [ "$1" != -- ]; do export "$1" || exit 125; shift; done
        shift
        trap 'printf "%s\n" exec > "$0/error"' EXIT
        exec "$@"
        exit "$?"
        """;

    private const string LostOwnerMarker = "libtmux-program-owner-missing";
    private const string StateFormat =
        "#{session_id}\t#{pane_id}\t#{pane_dead}\t#{pane_dead_time}\t#{pane_dead_status}\t#{pane_dead_signal}\t#{pane_pid}\t";
    private static readonly TimeSpan CleanupBudget = TimeSpan.FromSeconds(5);
    private readonly TmuxConnection _connection;
    private readonly ServerGeneration _generation;
    private readonly string _name;
    private readonly string _directory;
    private readonly int _lastRow;
    private readonly SemaphoreSlim _disposal = new(1);
    private int _processId;
    private int _guardianId;
    private bool _sessionRemoved;
    private bool _disposed;
    private ProgramResult? _result;

    internal Program(
        TmuxConnection connection,
        TmuxCreationReceipt receipt,
        string name,
        string directory,
        int height)
    {
        _connection = connection;
        _generation = receipt.Generation;
        _name = name;
        _directory = directory;
        _lastRow = height - 1;
        SessionId = receipt.SessionId;
        PaneId = receipt.PaneId;
    }

    /// <summary>Gets the identifier of the session reserved for the program.</summary>
    public SessionId SessionId { get; }

    /// <summary>Gets the identifier of the pane holding the terminal.</summary>
    public PaneId PaneId { get; }

    private string PaneTarget => $"{SessionId}:.{PaneId}";

    /// <summary>Types text into the running terminal and optionally presses Enter.</summary>
    /// <remarks>
    /// The default types only the supplied text. Cancellation stops this wait.
    /// A key command tmux received may have taken effect.
    /// </remarks>
    /// <exception cref="ArgumentException">The text contains NUL.</exception>
    /// <exception cref="LibTmuxException">The original application is absent or input could not be sent.</exception>
    /// <exception cref="StaleServerGenerationException">The original daemon was replaced.</exception>
    public async Task SendTextAsync(
        string text,
        bool pressEnter = false,
        CancellationToken cancellationToken = default)
    {
        ProgramOptions.ValidateString(text, nameof(text));
        cancellationToken.ThrowIfCancellationRequested();
        if (text.Length == 0 && !pressEnter)
        {
            return;
        }

        var commands = new List<IReadOnlyList<string>> { RequireOwner(running: true) };
        if (text.Length != 0)
        {
            commands.Add(["send-keys", "-l", "-t", PaneTarget, "--", text]);
        }

        if (pressEnter)
        {
            commands.Add(["send-keys", "-t", PaneTarget, "Enter"]);
        }

        await CommandAsync(commands, "send terminal input", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads the visible terminal and up to 100 rows of scrollback.</summary>
    /// <remarks>Each reader takes its own snapshot. The settled screen stays readable after disposal.</remarks>
    /// <exception cref="LibTmuxException">The pane could not be read.</exception>
    /// <exception cref="StaleServerGenerationException">The original daemon was replaced.</exception>
    public async Task<IReadOnlyList<string>> ReadScreenAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Volatile.Read(ref _result) is { } final)
        {
            return final.Screen;
        }

        try
        {
            return await CaptureAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (LibTmuxException) when (Volatile.Read(ref _result) is not null)
        {
            return Volatile.Read(ref _result)!.Screen;
        }
    }

    /// <summary>Waits for the foreground process to be reaped and the screen to settle.</summary>
    /// <remarks>Cancelling the wait leaves the application and other observers running.</remarks>
    /// <exception cref="OperationCanceledException">The observation was cancelled.</exception>
    /// <exception cref="LibTmuxException">The original process or its exit evidence could not be read.</exception>
    /// <exception cref="StaleServerGenerationException">The original daemon was replaced.</exception>
    public async Task<ProgramResult> WaitAsync(CancellationToken cancellationToken = default)
    {
        TimeSpan delay = TimeSpan.FromMilliseconds(20);
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Volatile.Read(ref _result) is { } final)
            {
                return final;
            }

            try
            {
                PaneState state = await StateAsync(cancellationToken).ConfigureAwait(false);
                if (state.Settled)
                {
                    ProgramResult observed = await ResultAsync(state, cancellationToken).ConfigureAwait(false);
                    return Interlocked.CompareExchange(ref _result, observed, null) ?? observed;
                }
            }
            catch (Exception error) when (error is LibTmuxException or IOException
                && Volatile.Read(ref _result) is not null)
            {
                return Volatile.Read(ref _result)!;
            }

            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            delay = TimeSpan.FromMilliseconds(Math.Min(delay.TotalMilliseconds * 2, 200));
        }
    }

    /// <summary>Sends SIGKILL to the program's process group and waits for its settled result.</summary>
    /// <remarks>Once the stop request is written, cancelling only stops the caller's wait.</remarks>
    /// <exception cref="TimeoutException">The terminal program failed to settle within the cleanup budget.</exception>
    /// <exception cref="LibTmuxException">The original process or its exit evidence could not be read.</exception>
    /// <exception cref="StaleServerGenerationException">The original daemon was replaced.</exception>
    public async Task<ProgramResult> TerminateAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Volatile.Read(ref _result) is { } final)
        {
            return final;
        }

        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        stopping.CancelAfter(CleanupBudget);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(_directory, "stop"), string.Empty, stopping.Token)
                .ConfigureAwait(false);
            return await WaitAsync(stopping.Token).ConfigureAwait(false);
        }
        catch (DirectoryNotFoundException) when (Volatile.Read(ref _result) is not null)
        {
            return Volatile.Read(ref _result)!;
        }
        catch (OperationCanceledException error)
            when (stopping.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("The terminal program did not settle within the cleanup budget.", error);
        }
    }

    /// <summary>Settles the foreground process and removes the owned session.</summary>
    /// <remarks>
    /// Concurrent disposals wait for cleanup. If the pane or daemon went away,
    /// disposal settles the owned guardian and releases the private
    /// files before reporting the lost owner. Failed local cleanup can be
    /// retried on the same handle.
    /// </remarks>
    /// <exception cref="LibTmuxException">The process or private session could not be settled.</exception>
    /// <exception cref="StaleServerGenerationException">The original daemon was replaced.</exception>
    public async ValueTask DisposeAsync()
    {
        await _disposal.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                return;
            }

            using var cleanup = new CancellationTokenSource(CleanupBudget);
            if (!_sessionRemoved)
            {
                try
                {
                    await TerminateAsync(cleanup.Token).ConfigureAwait(false);
                    await WaitForGuardianExitAsync(cleanup.Token).ConfigureAwait(false);
                    await RemoveOwnedSessionAsync(cleanup.Token).ConfigureAwait(false);
                    _sessionRemoved = true;
                }
                catch (Exception lostOwner) when (NamesLostOwner(lostOwner))
                {
                    try
                    {
                        await WaitForGuardianExitAsync(cleanup.Token).ConfigureAwait(false);
                        DeleteDirectory(_directory);
                        _disposed = true;
                    }
                    catch (Exception cleanupFailure)
                    {
                        lostOwner.Data["LibTmux.CleanupFailure"] = cleanupFailure;
                    }

                    throw;
                }
            }

            DeleteDirectory(_directory);
            _disposed = true;
        }
        finally
        {
            _disposal.Release();
        }
    }

    internal async Task ArmAsync(CancellationToken cancellationToken)
    {
        await CommandAsync(
            [
                RequireOwner(),
                ["set-option", "-p", "-t", PaneTarget, "remain-on-exit", "on"],
                ["set-option", "-p", "-t", PaneTarget, "remain-on-exit-format", string.Empty],
                ["set-option", "-w", "-t", PaneTarget, "window-size", "manual"],
            ],
            "arm the terminal program", cancellationToken).ConfigureAwait(false);
        string ready = Path.Combine(_directory, "guardian", "ready");
        while (true)
        {
            PaneState state = await StateAsync(cancellationToken).ConfigureAwait(false);
            if (state.Dead || state.ProcessId <= 0)
            {
                throw new TmuxPaneException("The terminal launcher exited before it was armed.", PaneId);
            }

            if (File.Exists(ready))
            {
                string reported = await File.ReadAllTextAsync(ready, cancellationToken).ConfigureAwait(false);
                if (!int.TryParse(reported, NumberStyles.Integer, CultureInfo.InvariantCulture, out int guardianId)
                    || guardianId <= 0 || guardianId == state.ProcessId)
                {
                    throw new TmuxPaneException("The terminal launcher reported an invalid guardian.", PaneId);
                }

                _processId = state.ProcessId;
                _guardianId = guardianId;
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(20), cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task RemoveOwnedSessionAsync(CancellationToken cancellationToken)
    {
        string id = SessionId.ToString();
        if (await SessionAbsentAsync().ConfigureAwait(false))
        {
            return;
        }

        try
        {
            await CommandAsync(
                [RequireOwner(), ["kill-session", "-t", id]],
                "remove the private program session", cancellationToken).ConfigureAwait(false);
        }
        catch (TmuxTransportException error) when (error.Dispatch == TmuxDispatchState.Unknown)
        {
            try
            {
                if (await SessionAbsentAsync().ConfigureAwait(false))
                {
                    return;
                }
            }
            catch (Exception readback)
            {
                error.Data["LibTmux.CleanupReadbackFailure"] = readback;
            }

            throw;
        }

        async Task<bool> SessionAbsentAsync()
        {
            TmuxCommandResult result = await _connection.ExecuteGuardedGroupAsync(
                _generation, [["has-session", "-t", id]], cancellationToken).ConfigureAwait(false);
            if (IsAbsentSession(result, id))
            {
                return true;
            }

            TmuxCommandFailure.ThrowIfFailed(result, "find the private program session");
            return false;
        }
    }

    private async Task WaitForGuardianExitAsync(CancellationToken cancellationToken)
    {
        string id = _guardianId.ToString(CultureInfo.InvariantCulture);
        string group = _processId.ToString(CultureInfo.InvariantCulture);
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var info = new ProcessStartInfo("/bin/ps")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                ArgumentList = { "-p", id, "-o", "pgid=", "-o", "stat=" },
            };
            using Process probe = Process.Start(info)
                ?? throw new InvalidOperationException("The program guardian could not be inspected.");
            string output = await probe.StandardOutput.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            await probe.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            string[] fields = output.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (probe.ExitCode == 1 && fields.Length == 0)
            {
                return;
            }

            if (probe.ExitCode != 0 || fields is not [string actualGroup, string state])
            {
                throw new LibTmuxException("The program guardian did not report a process state.");
            }

            // This checks liveness only. A recycled ID in another group and
            // an adopted zombie both leave no guardian code running.
            if (actualGroup != group || state[0] is 'Z' or 'X')
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(25), cancellationToken).ConfigureAwait(false);
        }
    }

    internal static async Task RecoverAcquisitionAsync(
        TmuxConnection connection,
        ServerGeneration generation,
        string name,
        string directory)
    {
        using var cleanup = new CancellationTokenSource(CleanupBudget);
        string exact = "=" + name;
        TmuxCommandResult result = await connection.ExecuteGuardedGroupAsync(
            generation, [["has-session", "-t", exact]], cleanup.Token).ConfigureAwait(false);
        if (!IsAbsentSession(result, name))
        {
            TmuxCommandFailure.ThrowIfFailed(result, "find the private program session");
            TmuxCommandResult closed = await connection.ExecuteGuardedGroupAsync(
                generation,
                [
                    ["if-shell", "-F", "-t", exact + ":", IdentityFormat(name), string.Empty, LostOwnerMarker],
                    ["kill-session", "-t", exact],
                ],
                cleanup.Token).ConfigureAwait(false);
            TmuxCommandFailure.ThrowIfFailed(closed, "remove the parked program session");
        }

        DeleteDirectory(directory);
    }

    private IReadOnlyList<string> RequireOwner(bool running = false)
    {
        string condition = IdentityFormat(_name);
        if (_processId != 0)
        {
            string pid = _processId.ToString(CultureInfo.InvariantCulture);
            string sameProcess = $"#{{==:#{{pane_pid}},{pid}}}";
            // tmux 3.8 can drop pane_pid as soon as the PTY closes and
            // before it reaps the process. Closing panes only support reads.
            condition = running
                ? $"#{{&&:{condition},{sameProcess}}}"
                : $"#{{&&:{condition},#{{||:{sameProcess},#{{==:#{{pane_pid}},}}}}}}";
        }

        if (running)
        {
            condition = $"#{{&&:{condition},#{{==:#{{pane_dead}},0}}}}";
        }

        return ["if-shell", "-F", "-t", PaneTarget, condition, string.Empty, LostOwnerMarker];
    }

    private static string IdentityFormat(string name) => $"#{{m:*{name}*,#{{pane_start_command}}}}";

    private async Task<PaneState> StateAsync(CancellationToken cancellationToken)
    {
        TmuxCommandResult result = await CommandAsync(
            [["display-message", "-p", "-t", PaneTarget, StateFormat + IdentityFormat(_name)]],
            "read terminal program state", cancellationToken).ConfigureAwait(false);
        if (result.StandardOutputLines is not [string record]
            || record.Split('\t') is not [var session, var pane, var dead, var deadTime, var status, var signal, var pid, "1"]
            || session != SessionId.ToString() || pane != PaneId.ToString()
            || dead is not ("0" or "1"))
        {
            throw new TmuxPaneException("The terminal program no longer owns its pane.", PaneId);
        }

        int.TryParse(pid, NumberStyles.None, CultureInfo.InvariantCulture, out int processId);
        if (_processId != 0 && processId != _processId && pid.Length != 0)
        {
            throw new TmuxPaneException("The terminal program's pane process has changed.", PaneId);
        }

        return new PaneState(dead == "1", deadTime.Length != 0, status, signal, processId);
    }

    private async Task<ProgramResult> ResultAsync(PaneState state, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> screen = await CaptureAsync(cancellationToken).ConfigureAwait(false);
        string? failure;
        try
        {
            failure = await File.ReadAllTextAsync(Path.Combine(_directory, "error"), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (FileNotFoundException)
        {
            failure = null;
        }

        return failure switch
        {
            "setup\n" => new ProgramResult(ProgramExitKind.SetupFailed, null, null, screen),
            "exec\n" => new ProgramResult(ProgramExitKind.ExecFailed, null, null, screen),
            null when int.TryParse(state.Status, NumberStyles.None, CultureInfo.InvariantCulture, out int status)
                => new ProgramResult(ProgramExitKind.Exited, status, null, screen),
            null when state.Signal.Length != 0
                => new ProgramResult(ProgramExitKind.Signaled, null, state.Signal, screen),
            _ => throw new TmuxProtocolException(
                "The terminal program's exit evidence is missing or invalid.", TmuxDispatchState.Dispatched),
        };
    }

    private async Task<IReadOnlyList<string>> CaptureAsync(CancellationToken cancellationToken)
    {
        TmuxCommandResult result = await CommandAsync(
            [RequireOwner(), ["capture-pane", "-p", "-t", PaneTarget, "-S", "-100", "-E",
                _lastRow.ToString(CultureInfo.InvariantCulture)]],
            "capture the terminal program's screen", cancellationToken).ConfigureAwait(false);
        int nonblank = result.StandardOutputLines.Count;
        while (nonblank > 0 && result.StandardOutputLines[nonblank - 1].Length == 0)
        {
            nonblank--;
        }

        return Array.AsReadOnly(result.StandardOutputLines.Take(nonblank).ToArray());
    }

    private async Task<TmuxCommandResult> CommandAsync(
        IReadOnlyList<IReadOnlyList<string>> commands,
        string operation,
        CancellationToken cancellationToken)
    {
        TmuxCommandResult result = await _connection.ExecuteGuardedGroupAsync(_generation, commands, cancellationToken)
            .ConfigureAwait(false);
        TmuxCommandFailure.ThrowIfFailed(result, operation);
        return result;
    }

    private static bool NamesLostOwner(Exception error) =>
        error is TmuxPaneException or StaleServerGenerationException
        || (error is TmuxCommandException command
            && (Versions.NamesAbsentEndpoint(command.Result)
                || (command.Result.StandardErrorLines is [var line]
                    && line == $"unknown command: {LostOwnerMarker}")));

    private static bool IsAbsentSession(TmuxCommandResult result, string target) =>
        result.ExitCode != 0
        && (Versions.NamesAbsentEndpoint(result)
            || (result.StandardErrorLines is [var line] && line == $"can't find session: {target}"));

    private static void DeleteDirectory(string directory)
    {
        File.Delete(Path.Combine(directory, "release"));
        File.Delete(Path.Combine(directory, "claimed"));
        File.Delete(Path.Combine(directory, "error"));
        File.Delete(Path.Combine(directory, "stop"));
        string guardian = Path.Combine(directory, "guardian");
        if (Directory.Exists(guardian))
        {
            File.Delete(Path.Combine(guardian, "ready"));
            File.Delete(Path.Combine(guardian, "staged"));
            Directory.Delete(guardian);
        }

        Directory.Delete(directory);
    }

    private readonly record struct PaneState(bool Dead, bool Settled, string Status, string Signal, int ProcessId);
}
