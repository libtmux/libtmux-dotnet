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
    private const string StateFormat =
        "#{pane_id}|#{pane_pid}|" + SameStart + "|#{pane_dead}|#{pane_dead_status}|#{pane_dead_signal}";

    // The options of respawn-pane that take a value.
    private const string RespawnValueFlags = "ce";

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan MaximumWait = TimeSpan.FromDays(49);
    private static readonly TimeSpan CleanupTimeout = TimeSpan.FromSeconds(5);
    private readonly TmuxCommandDispatcher _process;
    private readonly ProgramOptions _options;
    private string? _processId;
    private int _disposed;

    internal OwnedProgram(TmuxCommandDispatcher process, Pane pane, ProgramOptions options)
    {
        _process = process;
        _options = options;
        Pane = pane;
    }

    /// <summary>Gets the pane the program runs in.</summary>
    /// <remarks>
    /// <para>
    /// Send the program input and read its screen through this pane. Killing,
    /// respawning or moving it takes the program away from this owner, which
    /// then reports the pane as gone or as running another process and
    /// leaves it alone.
    /// </para>
    /// <para>
    /// The pane has a pipe open that discards a copy of its output. Before
    /// tmux 3.7 a pipe makes it rarer for the end of a program's output to
    /// be missing, as <see cref="ProgramResult" /> describes; piping the pane
    /// elsewhere replaces this pipe with that one.
    /// </para>
    /// </remarks>
    public Pane Pane { get; }

    /// <summary>Waits for the program to exit and reports how it ended.</summary>
    /// <param name="timeout">How long to wait.</param>
    /// <param name="cancellationToken">Stops the wait; the program keeps running.</param>
    /// <returns>The exit status or signal, and the output the pane still held.</returns>
    /// <remarks>
    /// <para>
    /// The wait only observes: running out of time or being cancelled leaves
    /// the program running and this owner usable. A program that has already
    /// exited is reported at once, however long ago it exited.
    /// </para>
    /// <para>
    /// The exit status and signal are exact. The output can lack the end of
    /// what a program wrote just before it exited, as
    /// <see cref="ProgramResult" /> describes.
    /// </para>
    /// <para>
    /// A program that cannot be executed is reported as an exit, not as a
    /// failed start: exit status 1 with no output when it was given arguments,
    /// and exit status 127 or 126 with a message from <c>/bin/sh</c> when it
    /// was given none. A program has exited once tmux has both lost its
    /// terminal and collected its status, so one that leaves a child holding
    /// the terminal open is still running.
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

        (bool Exited, int? Status, string? Signal) exit;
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
            (IReadOnlyList<string> output, int omittedLines, int omittedBytes) =
                await CaptureBoundedAsync(cancellationToken).ConfigureAwait(false);
            return new ProgramResult(exit.Status, exit.Signal, output)
            {
                OmittedOutputLines = omittedLines,
                OmittedOutputBytes = omittedBytes,
            };
        }
        catch (Exception error) when (error is LibTmuxException or StaleServerGenerationException)
        {
            // The pane or its server is gone, so no later wait can report the
            // exit this one read.
            error.Data["LibTmux.ProgramResult"] = new ProgramResult(exit.Status, exit.Signal, []);
            throw;
        }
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

    /// <summary>Removes a pane made for a program that has not started in it.</summary>
    /// <param name="process">Reaches the daemon that has the pane.</param>
    /// <param name="pane">The pane.</param>
    /// <returns>A task that completes once the pane is gone.</returns>
    [UnsupportedOSPlatform("windows")]
    internal static async Task RemovePlaceholderAsync(TmuxCommandDispatcher process, PaneId pane)
    {
        using CancellationTokenSource removal = new(CleanupTimeout);
        TmuxCommandResult result = await process
            .ExecuteAsync(["kill-pane", "-t", pane.ToString()], removal.Token)
            .ConfigureAwait(false);
        if (!TmuxCommandFailure.NamesMissingServer(result))
        {
            TmuxCommandFailure.ThrowIfFailed(result, "kill-pane");
        }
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

    // Retention is set before the program replaces the placeholder, so a
    // program that exits at once still leaves its status behind. The empty
    // format keeps tmux's own "Pane is dead" line out of the output.
    [UnsupportedOSPlatform("windows")]
    internal async Task StartAsync(CancellationToken cancellationToken)
    {
        await RunAsync(["set-option", "-p", "remain-on-exit", "on"], cancellationToken)
            .ConfigureAwait(false);
        await RunAsync(["set-option", "-p", "remain-on-exit-format", string.Empty], cancellationToken)
            .ConfigureAwait(false);

        // Through tmux 3.6b an exit makes tmux look for output it has not
        // read only when the pane has a pipe open, so one is opened that
        // discards what it is given. That makes a missing end of output
        // rarer there and does not end it; tmux 3.7 looks for every pane,
        // and the pipe is opened there too so every release takes one path.
        await RunAsync(["pipe-pane", "-O", "exec cat >/dev/null"], cancellationToken)
            .ConfigureAwait(false);

        // A session whose owner is gone can be found by this option. Its
        // value is the process that created the session, as that process
        // numbers itself.
        string creator = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
        TmuxCommandFailure.ThrowIfFailed(
            await Pane
                .ExecuteCommandAsync(["set-option", OwnerOption, creator], cancellationToken: cancellationToken)
                .ConfigureAwait(false),
            "set-option");

        // What identifies the program is read in the invocation that starts
        // it. tmux runs these commands with nothing in between, so the
        // process id is the program's even when it exits or closes its
        // terminal at once. The hook is set after the respawn, so it never
        // runs for that one; -q lets the releases without it pass it over.
        Interpret(
            await RunAsync(
                    [
                        BuildRespawnArguments(_options),
                        ["set-option", "-pF", StartOption, StartFormat],
                        ["set-option", "-pq", "pane-created", $"set-option -p -t {Pane.Id} {RespawnedOption} 1"],
                        ["display-message", "-p", StateFormat],
                    ],
                    cancellationToken)
                .ConfigureAwait(false));
    }

    internal static List<string> BuildRespawnArguments(ProgramOptions options)
    {
        List<string> arguments = ["respawn-pane", "-k"];
        if (StartDirectory.Resolve(options.StartDirectory) is string directory)
        {
            arguments.Add("-c");
            arguments.Add(directory);
        }

        foreach ((string name, string value) in options.Environment)
        {
            arguments.Add("-e");
            arguments.Add($"{name}={value}");
        }

        arguments.Add("--");
        if (options.Arguments.Count == 0)
        {
            // tmux executes two or more words itself and hands a lone word to
            // the default shell to parse.
            arguments.AddRange(["/bin/sh", "-c", "exec \"$@\"", "sh"]);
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
        + (processId is null ? "1" : "#{&&:" + SameStart + ",#{?#{pane_pid},#{==:#{pane_pid}," + processId + "},1}}")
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
        await RunAsync(["run-shell", TerminationCommand(Pane.Id, processId)], cancellationToken)
            .ConfigureAwait(false);
    }

    // The comparison and the removal are one request, so nobody can respawn
    // the pane in between. Only the program's pane is named: the session can
    // hold what others put there, and then it is no longer marked as made for
    // a program. A pane that was kept says why.
    [UnsupportedOSPlatform("windows")]
    private async Task RemoveAsync(CancellationToken cancellationToken)
    {
        PaneId pane = Pane.Id;
        TmuxCommandResult result = await _process
            .ExecuteAsync(
                [
                    "if-shell", "-F", "-t", pane.ToString(), IsOwn(pane, _processId),
                    $"set-option -u -t {pane} {OwnerOption} ; kill-pane -t {pane}",
                    $"display-message -p -t {pane} '{StateFormat}'",
                ],
                cancellationToken)
            .ConfigureAwait(false);
        if (TmuxCommandFailure.NamesMissingServer(result))
        {
            return;
        }

        TmuxCommandFailure.ThrowIfFailed(result, "kill-pane");
        if (result.StandardOutputLines.Count == 0)
        {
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
    private async Task<(bool Exited, int? Status, string? Signal)> ReadExitAsync(
        CancellationToken cancellationToken) =>
        Interpret(
            await RunAsync(["display-message", "-p", StateFormat], cancellationToken).ConfigureAwait(false));

    private (bool Exited, int? Status, string? Signal) Interpret(TmuxCommandResult result)
    {
        if (result.StandardOutputLines is not [string line]
            || line.Split('|') is not
                [
                    string pane, string processId, string sameStart,
                    string dead, string status, string signal,
                ])
        {
            throw new TmuxCommandException($"tmux did not report the state of pane {Pane.Id}.", result);
        }

        if (pane != Pane.Id.ToString())
        {
            throw new TmuxObjectNotFoundException(
                $"tmux no longer has pane '{Pane.Id}'.", Pane.Id.ToString());
        }

        if (Volatile.Read(ref _processId) is not string started)
        {
            // The first read, sent with the start.
            Volatile.Write(
                ref _processId,
                processId.Length > 0
                    ? processId
                    : throw new TmuxCommandException(
                        $"tmux did not report the process in pane {Pane.Id}.", result));
        }
        else if (sameStart != "1" || (processId.Length > 0 && processId != started))
        {
            throw new TmuxPaneException(
                $"Pane {Pane.Id} is running a different process than the program this owner started: "
                + "the pane was respawned.",
                Pane.Id);
        }

        if (dead != "1" || (status.Length == 0 && signal.Length == 0))
        {
            return (false, null, null);
        }

        if (signal.Length > 0)
        {
            return (true, null, SignalName(signal));
        }

        return int.TryParse(status, NumberStyles.None, CultureInfo.InvariantCulture, out int code)
            ? (true, code, null)
            : throw new TmuxCommandException(
                $"tmux reported the exit status '{status}' for pane {Pane.Id}.", result);
    }

    // The state is read after the capture: a pane that still runs the program
    // then ran it when it was captured, since a respawn is never undone.
    [UnsupportedOSPlatform("windows")]
    private async Task<(IReadOnlyList<string> Lines, int OmittedLines, int OmittedBytes)> CaptureBoundedAsync(
        CancellationToken cancellationToken)
    {
        IReadOnlyList<string> lines;
        try
        {
            lines = await Pane.CaptureAsync(
                    new CapturePaneRequest
                    {
                        StartLine = new CapturePanePosition(-_options.MaxOutputLines),
                        JoinWrappedLines = true,
                    },
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (TmuxCommandException error)
        {
            Exception explained = await PaneReader.ExplainFailureAsync(Pane, error, cancellationToken)
                .ConfigureAwait(false);
            if (ReferenceEquals(explained, error))
            {
                throw;
            }

            throw explained;
        }

        await ReadExitAsync(cancellationToken).ConfigureAwait(false);
        int count = lines.Count;
        while (count > 0 && lines[count - 1].Length == 0)
        {
            count--;
        }

        return Pane.BoundOutput([.. lines.Take(count)], _options.MaxOutputLines, _options.MaxOutputBytes);
    }

    [UnsupportedOSPlatform("windows")]
    private Task<TmuxCommandResult> RunAsync(List<string> arguments, CancellationToken cancellationToken) =>
        RunAsync([arguments], cancellationToken);

    // Several commands are sent in one tmux invocation.
    [UnsupportedOSPlatform("windows")]
    private async Task<TmuxCommandResult> RunAsync(
        List<string>[] commands,
        CancellationToken cancellationToken)
    {
        TmuxCommandResult result = commands is [List<string> only]
            ? await Pane.ExecuteCommandAsync(only, cancellationToken: cancellationToken).ConfigureAwait(false)
            : await Pane.ExecuteBuiltCommandsAsync(commands, RespawnValueFlags, cancellationToken)
                .ConfigureAwait(false);
        try
        {
            TmuxCommandFailure.ThrowIfFailed(result, commands[0][0]);
        }
        catch (TmuxCommandException error)
        {
            Exception explained = await PaneReader.ExplainFailureAsync(Pane, error, cancellationToken)
                .ConfigureAwait(false);
            if (ReferenceEquals(explained, error))
            {
                throw;
            }

            throw explained;
        }

        return result;
    }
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
    /// <summary>Gets the number of captured lines left out by the output limits.</summary>
    /// <remarks>Lines that had already left the pane's history are not counted.</remarks>
    public int OmittedOutputLines { get; init; }

    /// <summary>Gets the number of UTF-8 bytes of captured output left out by the output limits.</summary>
    public int OmittedOutputBytes { get; init; }

    /// <summary>Gets whether the program exited with status 0.</summary>
    public bool Succeeded => ExitStatus == 0;
}
