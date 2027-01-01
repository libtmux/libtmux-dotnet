using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using LibTmux.Internal;
using LibTmux.Support;

namespace LibTmux;

/// <summary>Owns a program and the pane it runs in.</summary>
/// <remarks>
/// <para>
/// <see cref="Server.RunProgramAsync" /> returns one, on tmux 3.6 or newer.
/// The program runs in a session of its own. Disposing the owner removes the
/// program's pane and nothing else on the server; the session ends with it
/// unless somebody opened another pane or window there.
/// </para>
/// <para>
/// tmux keeps the pane after the program exits, which is what lets
/// <see cref="WaitAsync" /> report an exit that happened before anyone asked.
/// </para>
/// <para>versionadded: 0.6.0</para>
/// </remarks>
public sealed class OwnedProgram : IAsyncDisposable
{
    // A lone word goes to a shell, so the placeholder is two: tmux executes
    // it directly whatever the server's default shell is.
    internal static readonly IReadOnlyList<string> Placeholder = ["sleep", "2147483647"];

    /// <summary>The session option that marks a session as created for a program.</summary>
    internal const string OwnerOption = "@lt_owned_program";

    // A respawn gives the pane a new terminal, or none from tmux 3.8a when it
    // empties the pane, and may give it a new command.
    // Both stay readable after the process has ended, so they are recorded at
    // the start to be compared where tmux no longer reports the process id.
    private const string StartOption = "@lt_program_start";
    private const string StartFormat = "#{pane_tty} #{pane_start_command}";

    // Set on the pane by tmux 3.8 when somebody respawns it. That comes from
    // a hook, which another hook can hold up, so it only adds to the record.
    private const string RespawnedOption = "@lt_respawned";
    private const string SameStart =
        "#{&&:#{==:#{" + StartOption + "}," + StartFormat + "},#{==:#{" + RespawnedOption + "},}}";

    // display-message answers for some other pane when its target is gone, so
    // the pane names itself, and a respawn keeps the pane id, so the process
    // id says whether the pane still runs what this owner started. From tmux
    // 3.8 a pane whose terminal is closed reports no process id, and the
    // recorded start stands in for it. tmux fills in the status once it has
    // collected the program, which can come after the pane reads as dead.
    //
    // tmux runs a user's hook after many commands, and what the hook prints,
    // its exit code and its errors arrive with the command's own. A line that
    // starts with one of these says what tmux did, whatever else came with it.
    // It is the last such line, since the program can print one too. Every
    // request goes through a tmux process: a hook's output ends the control
    // client the library keeps, and through 3.7c tmux can crash when such a
    // client leaves while the hook still runs.
    private const string ProcessPrefix = "@lt_process|";
    private const string RemovedPrefix = "@lt_removed|";
    private const string StatePrefix = "@lt_program|";
    private const string StateFormat = StatePrefix
        + "#{pane_id}|#{pane_pid}|" + SameStart + "|#{pane_dead}|#{pane_dead_status}|#{pane_dead_signal}"
        + "|#{?alternate_on,,#{history_size}}|#{history_limit}|#{pane_pipe}|#{window_activity}";

    // tmux sets these for every pane, over what -e gives them.
    private static readonly string[] SetByTmux = ["PATH", "PWD", "SHELL", "TMUX_PANE"];

    // The options of respawn-pane that take a value.
    private const string RespawnValueFlags = "ce";

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan MaximumWait = TimeSpan.FromDays(49);

    // How long the terminal may stay open after the exit is known, and how
    // long while a pipe on the pane is taking the output.
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan PipeTimeout = TimeSpan.FromSeconds(30);
    internal static readonly TimeSpan CleanupTimeout = TimeSpan.FromSeconds(5);
    private readonly TmuxCommandDispatcher _process;
    private readonly PaneId _paneId;
    private readonly ProgramOptions _options;
    private Pane? _pane;
    private string? _processId;
    private int _disposed;

    internal OwnedProgram(TmuxCommandDispatcher process, PaneId pane, ProgramOptions options)
    {
        _process = process;
        _paneId = pane;
        _options = options;
    }

    /// <summary>Gets the pane the program runs in.</summary>
    /// <remarks>
    /// <para>
    /// Send the program input and read its screen through this pane. Killing
    /// or respawning it takes the program away from this owner, which then
    /// reports the pane as gone or as running another process and leaves it
    /// alone. A pane that was moved stays this owner's.
    /// </para>
    /// <para>
    /// The pane has a pipe open that discards a copy of its output. Before
    /// tmux 3.7 a pipe makes it rarer for the end of a program's output to
    /// be missing, as <see cref="ProgramResult" /> describes; piping the pane
    /// elsewhere replaces this pipe with that one.
    /// </para>
    /// </remarks>
    public Pane Pane => _pane ?? throw new InvalidOperationException("The program has not been started.");

    /// <summary>Waits for the program to exit and reports how it ended.</summary>
    /// <param name="timeout">How long to wait.</param>
    /// <param name="cancellationToken">Stops the wait; the program keeps running.</param>
    /// <returns>The exit status or signal, and the output the pane still held.</returns>
    /// <remarks>
    /// <para>
    /// The wait only observes: running out of time or being cancelled leaves
    /// the program running and this owner usable. A program that has already
    /// exited is reported however long ago it exited.
    /// </para>
    /// <para>
    /// The exit status and signal are exact. The output can lack the end of
    /// what a program wrote just before it exited, as
    /// <see cref="ProgramResult" /> describes.
    /// </para>
    /// <para>
    /// A program that cannot be executed is reported as an exit, not as a
    /// failed start: exit status 1 with no output when it was given arguments,
    /// and exit status 127 or 126 with a message from <c>env</c> when it was
    /// given none or an environment with a variable that tmux sets too, such
    /// as <c>PATH</c>.
    /// </para>
    /// <para>
    /// A program has exited once tmux has collected its status. Its terminal
    /// then has up to half a second of the remaining time to close, so that
    /// tmux can read the last output. A child the program leaves behind can
    /// keep the terminal open. It holds the exit up no longer than that, or a
    /// second more when it goes on writing, and
    /// <see cref="ProgramResult.OutputTruncated" /> is then true.
    /// </para>
    /// <para>
    /// tmux also keeps the terminal open until a pipe on the pane, such as
    /// another client's log, has taken all of the output. The wait gives it up
    /// to 30 seconds of the remaining time.
    /// </para>
    /// <para>
    /// When the exit was read and the output then could not be, the exception
    /// has a <see cref="ProgramResult" /> with the exit and no output in its
    /// <see cref="Exception.Data" /> under <c>LibTmux.ProgramResult</c>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The timeout is not positive, or is longer than 49 days.</exception>
    /// <exception cref="TmuxWaitTimeoutException">The program was still running when the time ran out.</exception>
    /// <exception cref="TmuxObjectNotFoundException">tmux no longer has the program's pane.</exception>
    /// <exception cref="TmuxPaneException">The pane was respawned and runs a process this owner did not start.</exception>
    /// <exception cref="TmuxCommandException">tmux could not answer, as when its server has stopped.</exception>
    /// <exception cref="ObjectDisposedException">The owner has been disposed.</exception>
    [UnsupportedOSPlatform("windows")]
    public async Task<ProgramResult> WaitAsync(
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (timeout <= TimeSpan.Zero || timeout > MaximumWait)
        {
            throw new ArgumentOutOfRangeException(
                nameof(timeout), timeout, "The wait must be positive and at most 49 days.");
        }

        PaneState exit;
        long started = Stopwatch.GetTimestamp();
        try
        {
            exit = await TmuxWait.UntilAsync(
                    ReadExitAsync,
                    static reading => reading.Exited,
                    timeout,
                    PollInterval,
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (TmuxWaitTimeoutException error)
        {
            throw new TmuxWaitTimeoutException(
                $"The program in pane {Pane.Id} was still running after {timeout}.",
                timeout,
                error);
        }

        try
        {
            TimeSpan left = timeout - Stopwatch.GetElapsedTime(started);
            if (!exit.Closed && left > TimeSpan.Zero)
            {
                await AwaitCloseAsync(left < PipeTimeout ? left : PipeTimeout, cancellationToken).ConfigureAwait(false);
            }

            (IReadOnlyList<string> output, int omittedLines, int omittedBytes, bool incomplete) =
                await CaptureBoundedAsync(cancellationToken).ConfigureAwait(false);
            return new ProgramResult(exit.Status, exit.Signal, output)
            {
                OutputTruncated = incomplete || omittedLines > 0 || omittedBytes > 0,
                OmittedOutputLines = omittedLines,
                OmittedOutputBytes = omittedBytes,
            };
        }
        catch (Exception error) when (error is LibTmuxException or StaleServerGenerationException)
        {
            // The pane or its server is gone, so no later wait can report the
            // exit this one read.
            error.Data["LibTmux.ProgramResult"] = new ProgramResult(exit.Status, exit.Signal, [])
            {
                OutputTruncated = true,
            };
            throw;
        }
    }

    // A pipe that is not finished and a child that goes on writing both keep
    // the terminal open. Only the child's output still arrives then.
    [UnsupportedOSPlatform("windows")]
    private async Task AwaitCloseAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        long started = Stopwatch.GetTimestamp();
        string? activity = null;
        await TmuxWait.UntilAsync(
                async probe =>
                {
                    PaneState state = await ReadExitAsync(probe).ConfigureAwait(false);
                    if (state.Closed || Stopwatch.GetElapsedTime(started) < CloseTimeout)
                    {
                        return state.Closed;
                    }

                    activity ??= state.Activity;
                    return !state.Piped || state.Activity != activity;
                },
                timeout,
                PollInterval,
                throwOnTimeout: false,
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Reads the most recent output the pane holds.</summary>
    /// <param name="cancellationToken">Cancels the tmux command.</param>
    /// <returns>
    /// Rendered lines, newest last, within
    /// <see cref="ProgramOptions.MaxOutputLines" /> and
    /// <see cref="ProgramOptions.MaxOutputBytes" />.
    /// </returns>
    /// <remarks>
    /// The lines are what the terminal shows, not the bytes the program
    /// wrote: a line the pane wrapped is one line, and blank lines below the
    /// last output are left out.
    /// </remarks>
    /// <exception cref="TmuxObjectNotFoundException">tmux no longer has the program's pane.</exception>
    /// <exception cref="TmuxPaneException">The pane was respawned and runs a process this owner did not start.</exception>
    /// <exception cref="TmuxCommandException">tmux could not answer, as when its server has stopped.</exception>
    /// <exception cref="ObjectDisposedException">The owner has been disposed.</exception>
    [UnsupportedOSPlatform("windows")]
    public async Task<IReadOnlyList<string>> CaptureAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        return (await CaptureBoundedAsync(cancellationToken).ConfigureAwait(false)).Lines;
    }

    /// <summary>Asks the program to stop by sending it <c>SIGTERM</c>.</summary>
    /// <param name="cancellationToken">Cancels the tmux command.</param>
    /// <returns>A task that completes once the signal has been sent.</returns>
    /// <remarks>
    /// <para>
    /// The signal goes to the process tmux started and to no other, and
    /// nothing is sent to a program that has already exited. A program that
    /// closed its terminal and kept running is signalled too. Wait afterwards
    /// for the exit: a program that handles the signal reports the status it
    /// chose, and one that ignores it keeps running.
    /// </para>
    /// <para>
    /// tmux sends the signal only while the pane still runs the process this
    /// owner started. From tmux 3.8 a pane whose terminal is closed does not
    /// report its process, so there tmux compares the terminal and the
    /// command the pane was started with, and the signal is sent only to a
    /// process that is still a child of the tmux server.
    /// </para>
    /// </remarks>
    /// <exception cref="TmuxObjectNotFoundException">tmux no longer has the program's pane.</exception>
    /// <exception cref="TmuxPaneException">The pane was respawned and runs a process this owner did not start.</exception>
    /// <exception cref="TmuxCommandException">tmux could not answer, as when its server has stopped.</exception>
    /// <exception cref="ObjectDisposedException">The owner has been disposed.</exception>
    [UnsupportedOSPlatform("windows")]
    public async Task TerminateAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        await RequestStopAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Removes the program and its pane.</summary>
    /// <returns>A task that completes once the pane is gone.</returns>
    /// <remarks>
    /// <para>
    /// A program that is still running is first sent <c>SIGTERM</c>, as
    /// <see cref="TerminateAsync" /> sends it. Removing the pane then
    /// closes the program's terminal, which hangs up what still has it open.
    /// Neither signal is forced: a program that ignores both outlives this
    /// owner, and so does a process it started that ignores the hangup or
    /// has left the terminal.
    /// </para>
    /// <para>
    /// The session created for the program ends with its last pane, and a
    /// server with no other session then exits unless its <c>exit-empty</c>
    /// option is off. A window or pane somebody else opened in the session
    /// or moved there stays, and so does a pane that was respawned. The
    /// program's pane is removed wherever it was moved to.
    /// </para>
    /// </remarks>
    /// <exception cref="TmuxPaneException">
    /// The pane was respawned and runs a process this owner did not start;
    /// the pane is left in place, and this owner does not remove it later.
    /// </exception>
    /// <exception cref="LibTmuxException">The pane could not be removed.</exception>
    [UnsupportedOSPlatform("windows")]
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.CompareExchange(ref _disposed, 1, 0) != 0)
        {
            return;
        }

        // A start that failed may not have learned of a process to ask.
        if (_processId is not null)
        {
            using CancellationTokenSource cleanup = new(CleanupTimeout);
            try
            {
                await RequestStopAsync(cleanup.Token).ConfigureAwait(false);
            }
            catch (Exception error) when (
                error is (LibTmuxException or OperationCanceledException) and not TmuxPaneException)
            {
                // The program could not be asked: its pane or the server is
                // gone, or tmux did not answer in time. Removing the pane comes
                // next and reports a server that cannot be reached. A pane that
                // runs something else is not caught, so it stays.
            }
        }

        using CancellationTokenSource removal = new(CleanupTimeout);
        await RemoveAsync(removal.Token).ConfigureAwait(false);
    }

    /// <summary>Throws unless the release runs owned programs.</summary>
    /// <param name="version">The version the program's session would meet.</param>
    /// <exception cref="TmuxVersionTooLowException">tmux is older than the registry's release.</exception>
    internal static void Require(TmuxVersion version)
    {
        TmuxVersion required = Capabilities.SinceOf("program-owned");
        if (version < required)
        {
            throw new TmuxVersionTooLowException(
                $"Running an owned program needs tmux {required}: earlier releases can report a "
                + $"program that has exited as still running; detected {version}.",
                required,
                version,
                TmuxDispatchState.NotDispatched,
                "program-owned");
        }
    }

    // One request, whose last command reports the pane: tmux drops the rest of
    // a request when one of its commands fails, so the report says that
    // everything before it worked.
    [UnsupportedOSPlatform("windows")]
    internal async Task StartAsync(Server server, CancellationToken cancellationToken)
    {
        _pane = await RelationReader.ReadPaneAsync(server, _process, _paneId, cancellationToken)
            .ConfigureAwait(false);

        // A session whose owner is gone can be found by the owner option. Its
        // value is the process that created the session, as that process
        // numbers itself.
        string creator = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
        List<string>[] commands =
        [
            // Retention is set before the program replaces the placeholder, so
            // a program that exits at once still leaves its status behind. The
            // empty format keeps tmux's own "Pane is dead" line out of the
            // output.
            ["set-option", "-p", "remain-on-exit", "on"],
            ["set-option", "-p", "remain-on-exit-format", string.Empty],

            // Through tmux 3.6b an exit makes tmux look for output it has not
            // read only when the pane has a pipe open, so one is opened that
            // discards what it is given. That makes a missing end of output
            // rarer there and does not end it; tmux 3.7 looks for every pane,
            // and the pipe is opened there too so every release takes one path.
            ["pipe-pane", "-O", "exec cat >/dev/null"],
            ["set-option", OwnerOption, creator],

            // What identifies the program is read right after it starts, so
            // it is the program's even when that exits or closes its terminal
            // at once: tmux does nothing else between these commands, while a
            // hook on set-option can make it wait after one. The hook set here
            // comes after the respawn and never runs for that one; -q lets the
            // releases without it pass it over.
            BuildRespawnArguments(_options),
            ["display-message", "-p", ProcessPrefix + "#{pane_pid}"],
            ["set-option", "-pF", StartOption, StartFormat],
            ["set-option", "-pq", "pane-created", $"set-option -p -t {_paneId} {RespawnedOption} 1"],
            ["display-message", "-p", StateFormat],
        ];
        TmuxCommandResult result = await _process
            .ExecuteGroupAsync(
                [.. commands.Select(command =>
                    TargetedCommandArguments.Target(command, _paneId.ToString(), RespawnValueFlags))],
                cancellationToken)
            .ConfigureAwait(false);
        if (LineAfter(ProcessPrefix, result) is { Length: > 0 } processId)
        {
            Volatile.Write(ref _processId, processId);
        }

        if (LineAfter(StatePrefix, result) is null)
        {
            TmuxCommandFailure.ThrowIfFailed(result, "program start");
        }

        if (_processId is null)
        {
            throw new TmuxCommandException($"tmux did not report the process in pane {_paneId}.", result);
        }

        Interpret(result);
    }

    internal static bool IsSetByTmux(string name) => SetByTmux.Contains(name, StringComparer.Ordinal);

    internal static List<string> BuildRespawnArguments(ProgramOptions options)
    {
        List<string> arguments = ["respawn-pane", "-k"];
        if (StartDirectory.Resolve(options.StartDirectory) is string directory)
        {
            arguments.Add("-c");
            arguments.Add(directory);
        }

        List<string> overridden = [];
        foreach ((string name, string value) in options.Environment)
        {
            if (IsSetByTmux(name))
            {
                overridden.Add($"{name}={value}");
                continue;
            }

            arguments.Add("-e");
            arguments.Add($"{name}={value}");
        }

        arguments.Add("--");
        if (options.Arguments.Count == 0 || overridden.Count > 0)
        {
            // tmux executes two or more words itself and hands a lone word to
            // the default shell to parse. env executes the program as it is,
            // where a shell could write to the program's terminal first. It
            // also sets a variable after tmux has set its own.
            arguments.Add("/usr/bin/env");
            arguments.AddRange(overridden);
        }

        arguments.Add(options.Executable);
        arguments.AddRange(options.Arguments);
        return arguments;
    }

    // The kill runs inside tmux, which names the process only while the pane
    // is this one, still runs what this owner started and has no exit. A
    // program that closed its terminal and kept running leaves the pane dead
    // with no status, and is still signalled. With its target gone, run-shell
    // reads the active pane of an attached client instead, which the
    // comparisons keep from being signalled.
    //
    // A pane without an exit is not proof that the program runs. tmux 3.8
    // also forgets the exit when somebody respawns the pane and no process
    // comes of it, and the process id may have passed to another process by
    // then. So the job signals only a child of the tmux server. It succeeds
    // either way: a program that ends first is not an error.
    internal static string TerminationCommand(PaneId pane, string processId)
    {
        string uncollected = "#{==:#{pane_dead_status}#{pane_dead_signal},}";
        string own = "#{&&:" + uncollected + "," + IsOwn(pane, processId) + "}";
        string parent = $"$(grep ^PPid: /proc/{processId}/status || ps -o ppid= -p {processId})";
        string kill = $"case {parent} in *[!0-9]#{{pid}}|#{{pid}}) kill -TERM {processId};; esac";
        return $"/bin/sh -c '{{ #{{?{own},{kill},:}}; }} 2>/dev/null || :'";
    }

    // Whether the target is this pane and still the program's. A start that
    // failed may not have learned the process.
    private static string IsOwn(PaneId pane, string? processId) =>
        "#{&&:#{==:#{pane_id}," + pane + "},"
        + (processId is null
            ? "#{==:#{" + RespawnedOption + "},}"
            : "#{&&:" + SameStart + ",#{?#{pane_pid},#{==:#{pane_pid}," + processId + "},1}}")
        + "}";

    // POSIX fixes the numbers of these signals, so a number tmux prints where
    // the platform has no table of signal names still names one of them.
    internal static string SignalName(string reported) =>
        int.TryParse(reported, NumberStyles.None, CultureInfo.InvariantCulture, out int number)
            ? number switch
            {
                1 => "HUP",
                2 => "INT",
                3 => "QUIT",
                6 => "ABRT",
                9 => "KILL",
                14 => "ALRM",
                15 => "TERM",
                _ => reported,
            }
            : reported.ToUpperInvariant();

    // Sends the signal unless the program has ended. The read before it is
    // what reports a pane that is gone or runs something else. run-shell
    // waits for the kill: in the background it would race the removal of the
    // pane, and a server that exits with its last session ends its jobs.
    [UnsupportedOSPlatform("windows")]
    private async Task RequestStopAsync(CancellationToken cancellationToken)
    {
        if ((await ReadExitAsync(cancellationToken).ConfigureAwait(false)).Exited)
        {
            return;
        }

        string processId = _processId
            ?? throw new InvalidOperationException("The program has not been started.");
        string pane = _paneId.ToString();
        TmuxCommandResult result = await _process
            .ExecuteGroupAsync(
                [
                    ["run-shell", "-t", pane, TerminationCommand(_paneId, processId)],
                    ["display-message", "-p", "-t", pane, StateFormat],
                ],
                cancellationToken)
            .ConfigureAwait(false);
        await InterpretAsync(result, "run-shell", cancellationToken).ConfigureAwait(false);
    }

    // The comparison and the removal are one request, so nobody can respawn
    // the pane in between. Only the program's pane is named: the session can
    // hold what others put there, and then it is no longer marked as made for
    // a program. tmux reports the pane when it kept it.
    [UnsupportedOSPlatform("windows")]
    private async Task RemoveAsync(CancellationToken cancellationToken)
    {
        string pane = _paneId.ToString();
        TmuxCommandResult result = await _process
            .ExecuteAsync(
                [
                    "if-shell", "-F", "-t", pane, IsOwn(_paneId, _processId),
                    $"set-option -u -t {pane} {OwnerOption} ; kill-pane -t {pane} ; display-message -p '{RemovedPrefix}'",
                    $"display-message -p -t {pane} '{StateFormat}'",
                ],
                cancellationToken)
            .ConfigureAwait(false);
        if (LineAfter(RemovedPrefix, result) is not null || TmuxCommandFailure.NamesMissingServer(result))
        {
            return;
        }

        if (LineAfter(StatePrefix, result) is null)
        {
            // A server that had no other session ends without an answer.
            TmuxCommandFailure.ThrowIfFailed(result, "kill-pane");
            return;
        }

        try
        {
            Interpret(result);
        }
        catch (TmuxObjectNotFoundException)
        {
            return;
        }

        throw new TmuxCommandException($"tmux kept pane {pane}.", result);
    }

    [UnsupportedOSPlatform("windows")]
    private async Task<PaneState> ReadExitAsync(CancellationToken cancellationToken)
    {
        TmuxCommandResult result = await _process
            .ExecuteAsync(["display-message", "-p", "-t", _paneId.ToString(), StateFormat], cancellationToken)
            .ConfigureAwait(false);
        return await InterpretAsync(result, "display-message", cancellationToken).ConfigureAwait(false);
    }

    // What tmux reported, or why it did not.
    [UnsupportedOSPlatform("windows")]
    private async Task<PaneState> InterpretAsync(
        TmuxCommandResult result,
        string operation,
        CancellationToken cancellationToken)
    {
        if (LineAfter(StatePrefix, result) is null)
        {
            try
            {
                TmuxCommandFailure.ThrowIfFailed(result, operation);
            }
            catch (TmuxCommandException error)
            {
                throw await PaneReader.ExplainFailureAsync(Pane, error, cancellationToken).ConfigureAwait(false);
            }
        }

        return Interpret(result);
    }

    private static string? LineAfter(string prefix, TmuxCommandResult result) =>
        result.StandardOutputLines
            .LastOrDefault(line => line.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..];

    private PaneState Interpret(TmuxCommandResult result)
    {
        if (LineAfter(StatePrefix, result)?.Split('|') is not
            [
                string pane, string processId, string sameStart,
                string dead, string status, string signal,
                string historySize, string historyLimit,
                string pipe, string activity,
            ])
        {
            throw new TmuxCommandException($"tmux did not report the state of pane {_paneId}.", result);
        }

        if (pane != _paneId.ToString())
        {
            throw new TmuxObjectNotFoundException(
                $"tmux no longer has pane '{_paneId}'.", _paneId.ToString());
        }

        if (sameStart != "1" || (processId.Length > 0 && processId != Volatile.Read(ref _processId)))
        {
            throw new TmuxPaneException(
                $"Pane {_paneId} is running a different process than the program this owner started: "
                + "the pane was respawned.",
                _paneId);
        }

        // A status or a signal is the exit whether or not the pane is dead. tmux
        // knows it before the pane is dead while there is output it has not
        // read, and a child that keeps the terminal open can make that last.
        bool closed = dead == "1";
        bool historyCut = HistoryIsCut(historySize, historyLimit, _options.MaxOutputLines);
        if (status.Length == 0 && signal.Length == 0)
        {
            return new PaneState(false, closed, null, null, historyCut, pipe == "1", activity);
        }

        if (signal.Length > 0)
        {
            return new PaneState(true, closed, null, SignalName(signal), historyCut, pipe == "1", activity);
        }

        return int.TryParse(status, NumberStyles.None, CultureInfo.InvariantCulture, out int code)
            ? new PaneState(true, closed, code, null, historyCut, pipe == "1", activity)
            : throw new TmuxCommandException(
                $"tmux reported the exit status '{status}' for pane {_paneId}.", result);
    }

    // A capture reads as many rows of history as it may return lines. tmux
    // drops the oldest tenth of a full history and does not count it, so a
    // history that is within a tenth of its limit may have lost rows. A limit
    // of 0 keeps none, and nothing then says how many there were. There is no
    // size while the alternate screen hides the rows of the normal one.
    internal static bool HistoryIsCut(string size, string limit, int captured) =>
        !int.TryParse(size, NumberStyles.None, CultureInfo.InvariantCulture, out int rows)
        || !int.TryParse(limit, NumberStyles.None, CultureInfo.InvariantCulture, out int most)
        || rows > captured
        || rows > most - Math.Max(most / 10, 1);

    // The state is read after the capture, in the same request: a pane that
    // still runs the program then ran it when it was captured.
    [UnsupportedOSPlatform("windows")]
    private async Task<(IReadOnlyList<string> Lines, int OmittedLines, int OmittedBytes, bool Incomplete)>
        CaptureBoundedAsync(CancellationToken cancellationToken)
    {
        string pane = _paneId.ToString();
        TmuxCommandResult result = await _process
            .ExecuteGroupAsync(
                [
                    ["capture-pane", "-p", "-J", "-S", $"-{_options.MaxOutputLines}", "-t", pane],
                    ["display-message", "-p", "-t", pane, StateFormat],
                ],
                cancellationToken)
            .ConfigureAwait(false);
        PaneState state = await InterpretAsync(result, "capture-pane", cancellationToken).ConfigureAwait(false);
        List<string> lines = [.. result.StandardOutputLines];
        int count = lines.FindLastIndex(static line => line.StartsWith(StatePrefix, StringComparison.Ordinal));
        while (count > 0 && lines[count - 1].Length == 0)
        {
            count--;
        }

        (IReadOnlyList<string> output, int omittedLines, int omittedBytes) = Pane.BoundOutput(
            [.. lines.Take(count)], _options.MaxOutputLines, _options.MaxOutputBytes);
        return (output, omittedLines, omittedBytes, state.HistoryCut || !state.Closed);
    }

    // What tmux reports of the pane at one moment.
    private readonly record struct PaneState(
        bool Exited,
        bool Closed,
        int? Status,
        string? Signal,
        bool HistoryCut,
        bool Piped,
        string Activity);
}

/// <summary>Describes how a program ended and the output it left.</summary>
/// <remarks>
/// <para>
/// The end of what a program wrote can be missing from
/// <see cref="Output" /> when the program exits right after writing. That
/// happens on every tmux release measured, 3.8 included, and more often
/// before 3.7. Output that was on the screen before the program exited is
/// kept, and the exit status and signal are exact.
/// </para>
/// <para>versionadded: 0.6.0</para>
/// </remarks>
/// <param name="ExitStatus">The exit status, or null when a signal ended the program.</param>
/// <param name="Signal">
/// The signal that ended the program, or null when it exited: a name without
/// the <c>SIG</c> prefix, such as <c>TERM</c>, for the signals whose numbers
/// POSIX fixes and wherever tmux reports names, and otherwise the number tmux
/// reports.
/// </param>
/// <param name="Output">Bounded rendered lines the pane held when the program ended, newest last.</param>
public sealed record ProgramResult(int? ExitStatus, string? Signal, IReadOnlyList<string> Output)
{
    /// <summary>Gets whether older output than <see cref="Output" /> was left out, or may have been.</summary>
    /// <remarks>
    /// False means that neither tmux nor the output limits dropped an older
    /// line. True is certain when an output limit was reached. It is also
    /// true once the program filled nine tenths of the pane's history, tmux's
    /// <c>history-limit</c>, and always when that limit is 0: tmux drops the
    /// oldest lines of a full history and does not say so. It is true when
    /// the program ended on the alternate screen, which full-screen programs
    /// use: that screen is then in the place of the last lines before it. And
    /// it is true when a child the program left behind still had the terminal
    /// open as the output was read, since tmux can then have output it has not
    /// read.
    /// </remarks>
    public bool OutputTruncated { get; init; }

    /// <summary>Gets a lower bound for the number of older lines left out.</summary>
    /// <remarks>
    /// Only lines that were read and then left out by the output limits are
    /// counted. 0 does not mean that <see cref="Output" /> is complete:
    /// <see cref="OutputTruncated" /> says whether it may not be.
    /// </remarks>
    public int OmittedOutputLines { get; init; }

    /// <summary>Gets a lower bound for the UTF-8 bytes of older output left out.</summary>
    /// <remarks>It counts the same lines as <see cref="OmittedOutputLines" />.</remarks>
    public int OmittedOutputBytes { get; init; }

    /// <summary>Gets whether the program exited with status 0.</summary>
    public bool Succeeded => ExitStatus == 0;
}
