using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Security.Cryptography;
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
    /// <summary>The session option that marks a session as created for a program.</summary>
    internal const string OwnerOption = "@lt_owned_program";

    // A respawn gives the pane a new terminal, or none from tmux 3.8a when it
    // empties the pane, and may give it a new command.
    // Both stay readable after the process has ended, so they are recorded at
    // the start to be compared where tmux no longer reports the process id.
    private const string StartOption = "@lt_program_start";
    private const string StartFormat = "#{pane_tty} #{pane_start_command}";

    // Says which start put its program in the pane, for as long as that start
    // does not know the process.
    internal const string MarkOption = "@lt_program_mark";

    // The command tmux is told to run where the pane does not hold what the
    // start put there. There is none of that name, so the request ends there.
    private const string NotPlaced = "lt_pane_without_placeholder";

    internal const string MayBeLeft =
        "A session whose pane runs 'sleep 2147483647' in its place may be left.";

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
    private const string RecordedPrefix = "@lt_recorded|";
    private const string RemovedPrefix = "@lt_removed|";
    private const string WrittenPrefix = "@lt_written|";
    private const string StatePrefix = "@lt_program|";
    private const string StateFormat = StatePrefix
        + "#{pane_id}|#{pane_pid}|" + SameStart + "|#{pane_dead}|#{pane_dead_status}|#{pane_dead_signal}"
        + "|#{history_size}|#{alternate_on}|#{pane_height}|#{pane_pipe}|#{window_activity}" + Whole;

    // From tmux 3.7 a format that takes longer than a tenth of a second loses
    // what is left of it: the test tmux was at reads as false, and the fields
    // after it are missing. This test is true and comes last, so where it is
    // not there another one may have been lost.
    private const string Whole = "|#{&&:1,1}";
    private const int Readings = 5;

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
    private readonly string _mark;
    private readonly PaneId _paneId;
    private readonly ProgramOptions _options;
    private Pane? _pane;
    private string? _processId;
    private int _respawned;
    private readonly Lock _size = new();
    private int _tallest;
    private bool _lowered;
    private readonly TaskCompletionSource _removal = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _disposed;

    internal OwnedProgram(TmuxCommandDispatcher process, string mark, PaneId pane, ProgramOptions options)
    {
        _process = process;
        _mark = mark;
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
    /// <para>
    /// The history of the pane starts with one blank row that the library
    /// wrote, and so does a capture of all of it through this pane. While that
    /// row is the oldest, tmux has dropped none of the program's.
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
    /// <exception cref="TmuxWaitTimeoutException">
    /// The program was still running when the time ran out, or tmux had not
    /// answered five seconds after that.
    /// </exception>
    /// <exception cref="TmuxObjectNotFoundException">tmux no longer has the program's pane.</exception>
    /// <exception cref="TmuxPaneException">The pane was respawned and runs a process this owner did not start.</exception>
    /// <exception cref="TmuxCommandException">tmux could not answer, as when its server has stopped.</exception>
    /// <exception cref="StaleServerGenerationException">Another tmux server has taken the socket.</exception>
    /// <exception cref="ObjectDisposedException">The owner has been disposed.</exception>
    [UnsupportedOSPlatform("windows")]
    public async Task<ProgramResult> WaitAsync(
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        ThrowIfRespawned();
        if (timeout <= TimeSpan.Zero || timeout > MaximumWait)
        {
            throw new ArgumentOutOfRangeException(
                nameof(timeout), timeout, "The wait must be positive and at most 49 days.");
        }

        // tmux can leave a reading without an answer. One that is under way when
        // the time runs out can still bring the exit, so it gets a little longer.
        using var answer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        answer.CancelAfter(timeout + CleanupTimeout);
        PaneState exit;
        long started = Stopwatch.GetTimestamp();
        try
        {
            exit = await TmuxWait.UntilAsync(
                    ReadExitAsync,
                    static reading => reading.Exited,
                    timeout,
                    PollInterval,
                    answer.Token)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException error) when (!cancellationToken.IsCancellationRequested)
        {
            throw Unanswered(error);
        }
        catch (TmuxWaitTimeoutException error)
        {
            throw new TmuxWaitTimeoutException(
                $"The program in pane {_paneId} was still running after {timeout}.",
                timeout,
                error);
        }

        try
        {
            TimeSpan left = timeout - Stopwatch.GetElapsedTime(started);
            if (!exit.Closed && left > TimeSpan.Zero)
            {
                await AwaitCloseAsync(left < PipeTimeout ? left : PipeTimeout, answer.Token).ConfigureAwait(false);
            }

            (IReadOnlyList<string> output, int omittedLines, int omittedBytes, bool incomplete) =
                await CaptureBoundedAsync(answer.Token).ConfigureAwait(false);
            return new ProgramResult(exit.Status, exit.Signal, output)
            {
                OutputTruncated = incomplete || omittedLines > 0 || omittedBytes > 0,
                OmittedOutputLines = omittedLines,
                OmittedOutputBytes = omittedBytes,
            };
        }
        catch (OperationCanceledException error) when (!cancellationToken.IsCancellationRequested)
        {
            throw WithExit(Unanswered(error));
        }
        catch (Exception error) when (error is LibTmuxException or StaleServerGenerationException)
        {
            // The pane or its server is gone, so no later wait can report the
            // exit this one read.
            _ = WithExit(error);
            throw;
        }

        TmuxWaitTimeoutException Unanswered(Exception error) =>
            new($"tmux did not answer a wait of {timeout} for the program in pane {_paneId}.", timeout, error);

        Exception WithExit(Exception error)
        {
            error.Data["LibTmux.ProgramResult"] = new ProgramResult(exit.Status, exit.Signal, [])
            {
                OutputTruncated = true,
            };
            return error;
        }
    }

    // A pipe that is not finished and a child that goes on writing both keep
    // the terminal open. Only the child's output still arrives then. Stop
    // polling before a slow read can push past the caller's deadline.
    [UnsupportedOSPlatform("windows")]
    private async Task AwaitCloseAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        long started = Stopwatch.GetTimestamp();
        string? activity = null;
        TimeSpan lastLook = TimeSpan.Zero;
        await TmuxWait.UntilAsync(
                async probe =>
                {
                    if (lastLook > TimeSpan.Zero && Stopwatch.GetElapsedTime(started) + lastLook >= timeout)
                    {
                        return true;
                    }

                    long lookStarted = Stopwatch.GetTimestamp();
                    PaneState state = await ReadExitAsync(probe).ConfigureAwait(false);
                    lastLook = Stopwatch.GetElapsedTime(lookStarted);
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
    /// wrote: a line the pane wrapped is one line, ANSI escape sequences are
    /// stripped, invalid UTF-8 bytes become U+FFFD in tmux, and blank lines
    /// below the last output are left out. When
    /// <see cref="ProgramOptions.MaxOutputBytes" /> cuts a line, it keeps the
    /// tail on a UTF-8 scalar boundary, which can split a multi-scalar
    /// grapheme cluster.
    /// </remarks>
    /// <exception cref="TmuxObjectNotFoundException">tmux no longer has the program's pane.</exception>
    /// <exception cref="TmuxPaneException">The pane was respawned and runs a process this owner did not start.</exception>
    /// <exception cref="TmuxCommandException">tmux could not answer, as when its server has stopped.</exception>
    /// <exception cref="StaleServerGenerationException">Another tmux server has taken the socket.</exception>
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
    /// <exception cref="StaleServerGenerationException">Another tmux server has taken the socket.</exception>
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
    /// <para>
    /// Only the first call removes anything. A later one waits for it and does
    /// not report how it ended.
    /// </para>
    /// </remarks>
    /// <exception cref="TmuxPaneException">
    /// The pane was respawned and runs a process this owner did not start;
    /// the pane is left in place, and this owner does not remove it later.
    /// </exception>
    /// <exception cref="LibTmuxException">The pane could not be removed.</exception>
    /// <exception cref="StaleServerGenerationException">Another tmux server has taken the socket.</exception>
    /// <exception cref="OperationCanceledException">
    /// tmux did not answer within five seconds, and not within five more when
    /// it was asked again. It can keep the pane until it answers.
    /// </exception>
    [UnsupportedOSPlatform("windows")]
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.CompareExchange(ref _disposed, 1, 0) != 0)
        {
            await _removal.Task.ConfigureAwait(false);
            return;
        }

        try
        {
            await StopAndRemoveAsync().ConfigureAwait(false);
        }
        finally
        {
            _removal.SetResult();
        }
    }

    [UnsupportedOSPlatform("windows")]
    private async Task StopAndRemoveAsync()
    {
        ThrowIfRespawned();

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
        try
        {
            await RemoveAsync(removal.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // tmux answers once the user's hook on the removal is done. The
            // pane can be gone long before that, and then tmux says so at once
            // when it is asked again.
            using CancellationTokenSource again = new(CleanupTimeout);
            await RemoveAsync(again.Token).ConfigureAwait(false);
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

    // A color that no other row of the pane can be expected to have.
    internal static string CreateMark()
    {
        byte[] color = RandomNumberGenerator.GetBytes(3);
        return string.Create(CultureInfo.InvariantCulture, $"38;2;{color[0]};{color[1]};{color[2]}m");
    }

    // tmux drops the oldest rows of a history and says so on no release before
    // 3.8. So the placeholder puts a row there first: a blank cell in the
    // color of the mark, which clearing the screen moves into the history. The
    // history outlives the placeholder, and its first row is the mark for as
    // long as nothing was dropped. The cursor moves last and says that tmux
    // has read all of it. More than one word is executed directly, whatever
    // the server's default shell is.
    internal static IReadOnlyList<string> Placeholder(string mark) => ["/bin/sh", "-c", PlaceholderScript(mark)];

    private static string PlaceholderScript(string mark) =>
        $"printf '\\033[{mark} \\033[0m\\033[2J\\033[H '; exec sleep 2147483647";

    // tmux shows a word that has spaces in double quotes, with a backslash
    // before each backslash. The whole command is compared, since a command of
    // the user's can quote a part of it.
    internal static string HoldsPlaceholder(PaneId pane, string mark) =>
        "#{&&:#{==:#{pane_id}," + pane + "},#{==:#{pane_start_command},/bin/sh -c \""
        + PlaceholderScript(mark).Replace("\\", "\\\\", StringComparison.Ordinal) + "\"}}";

    // Confirms that tmux's receipt names a pane holding this start's random
    // placeholder before anything reads, alters, names or disposes that pane.
    // The false branch runs an empty command so a user's command-error hook
    // cannot fake a match or turn the check into an exit-0 success.
    [UnsupportedOSPlatform("windows")]
    internal static async Task<bool> ConfirmPlaceholderAsync(
        TmuxCommandDispatcher process,
        PaneId pane,
        string mark,
        CancellationToken cancellationToken)
    {
        string confirmed = $"@lt_placed|{mark}";
        for (int attempt = 1; attempt <= Readings; attempt++)
        {
            TmuxCommandResult result = await process
                .ExecuteAsync(
                    [
                        "if-shell", "-F", "-t", pane.ToString(),
                        HoldsPlaceholder(pane, mark),
                        $"display-message -p '{confirmed}'",
                        string.Empty,
                    ],
                    cancellationToken)
                .ConfigureAwait(false);
            if (result.StandardOutputLines.Contains(confirmed, StringComparer.Ordinal))
            {
                return true;
            }

            if (TmuxCommandFailure.NamesMissingServer(result))
            {
                TmuxCommandFailure.ThrowIfFailed(result, "if-shell");
            }

            if (attempt < Readings)
            {
                await Task.Delay(PollInterval, cancellationToken).ConfigureAwait(false);
            }
        }

        return false;
    }

    // One request, whose last command reports the pane: tmux drops the rest of
    // a request when one of its commands fails, so the report says that
    // everything before it worked.
    [UnsupportedOSPlatform("windows")]
    internal async Task StartAsync(Server server, CancellationToken cancellationToken)
    {
        _pane = await RelationReader.ReadPaneAsync(server, _process, _paneId, cancellationToken)
            .ConfigureAwait(false);
        await AwaitPlaceholderAsync(cancellationToken).ConfigureAwait(false);

        // A session whose owner is gone can be found by the owner option. Its
        // value is the process that created the session, as that process
        // numbers itself.
        string creator = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);

        // tmux checks that the pane holds the placeholder before it changes
        // anything, and again before it replaces that: a hook can hold up the
        // commands in between.
        List<string> placed =
            ["if-shell", "-F", HoldsPlaceholder(_paneId, _mark), string.Empty, NotPlaced];
        List<string>[] record =
        [
            ["set-option", "-pF", StartOption, StartFormat],
            ["display-message", "-p", RecordedPrefix + "#{" + StartOption + "}"],
            ["set-option", "-pq", "pane-created", $"set-option -p -t {_paneId} {RespawnedOption} 1"],
            ["display-message", "-p", StateFormat],
        ];
        List<string>[] commands =
        [
            placed,
            ["set-option", "-p", MarkOption, _mark],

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
            // at once: tmux does nothing else between these two commands. A hook
            // can make it wait after the second, so the record it makes next is
            // compared with what was read here. The hook set here comes after
            // the respawn and never runs for that one; -q lets the releases
            // without it pass it over.
            placed,
            BuildRespawnArguments(_options),
            ["display-message", "-p", ProcessPrefix + "#{pane_pid} " + StartFormat],
            .. record,
        ];
        TmuxCommandResult result = await SendAsync(commands, cancellationToken).ConfigureAwait(false);
        for (int attempt = 1; result.StandardErrorLines.Any(static line => line.EndsWith(NotPlaced, StringComparison.Ordinal)); attempt++)
        {
            // Nothing was started. A tmux that had no time for the comparison
            // is asked again.
            if (attempt == Readings)
            {
                throw new TmuxPaneException(
                    $"Pane {_paneId} does not hold what this start put there, so no program was started "
                    + "and nothing was removed. " + MayBeLeft,
                    _paneId);
            }

            await Task.Delay(PollInterval, cancellationToken).ConfigureAwait(false);
            result = await SendAsync(commands, cancellationToken).ConfigureAwait(false);
        }

        string start = string.Empty;
        if (LineAfter(ProcessPrefix, result)?.Split(' ', 2) is [{ Length: > 0 } processId, string read])
        {
            Volatile.Write(ref _processId, processId);
            start = read;
        }

        CompareRecord();
        if (LineAfter(StatePrefix, result) is null)
        {
            TmuxCommandFailure.ThrowIfFailed(result, "program start");
        }

        if (_processId is null)
        {
            throw new TmuxCommandException($"tmux did not report the process in pane {_paneId}.", result);
        }

        // tmux had no time to finish the record.
        for (int reading = 1; reading < Readings && !HasCommand(LineAfter(RecordedPrefix, result)); reading++)
        {
            result = await SendAsync(record, cancellationToken).ConfigureAwait(false);
            CompareRecord();
        }

        if (HasCommand(start) && !HasCommand(LineAfter(RecordedPrefix, result)))
        {
            // Without a complete record we cannot tell whether the pane was
            // respawned during start, so fail closed and leave the pane alone.
            Volatile.Write(ref _respawned, 1);
            throw new TmuxPaneException(
                $"Pane {_paneId} did not report a complete start record, so ownership could not be confirmed "
                + "and the pane was left alone.",
                _paneId);
        }

        await InterpretAsync(result, "program start", cancellationToken).ConfigureAwait(false);

        void CompareRecord()
        {
            if (HasCommand(start)
                && LineAfter(RecordedPrefix, result) is { } recorded
                && HasCommand(recorded)
                && recorded != start)
            {
                Volatile.Write(ref _respawned, 1);
            }
        }
    }

    // A start that tmux cut short lacks the command, which comes last.
    private static bool HasCommand(string? start) => start?.Split(' ', 2) is [_, { Length: > 0 }];

    [UnsupportedOSPlatform("windows")]
    private Task<TmuxCommandResult> SendAsync(IEnumerable<List<string>> commands, CancellationToken cancellationToken) =>
        _process.ExecuteGroupAsync(
            [.. commands.Select(command =>
                TargetedCommandArguments.Target(command, _paneId.ToString(), RespawnValueFlags))],
            cancellationToken);

    // A placeholder that wrote nothing in time has the output reported as one
    // that may lack rows. A pane that is gone answers with no cursor.
    [UnsupportedOSPlatform("windows")]
    private async Task AwaitPlaceholderAsync(CancellationToken cancellationToken)
    {
        string format = WrittenPrefix + "#{cursor_x}";
        await TmuxWait.UntilAsync(
                async probe => LineAfter(
                    WrittenPrefix,
                    await _process
                        .ExecuteAsync(["display-message", "-p", "-t", _paneId.ToString(), format], probe)
                        .ConfigureAwait(false)) != "0",
                CleanupTimeout,
                TimeSpan.FromMilliseconds(5),
                throwOnTimeout: false,
                cancellationToken)
            .ConfigureAwait(false);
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
    // then. So the job signals only a child of the tmux server.
    //
    // Through 3.7c tmux ends with every session when a job prints or fails
    // after both its pane and the client that started it are gone. The job
    // does neither, whatever becomes of the program, and also when tmux had no
    // time for the comparison and left it empty.
    internal static string TerminationCommand(PaneId pane, string processId)
    {
        string uncollected = "#{==:#{pane_dead_status}#{pane_dead_signal},}";
        string own = "#{&&:" + uncollected + "," + IsOwn(pane, processId) + "}";
        string parent = $"$(grep ^PPid: /proc/{processId}/status || ps -o ppid= -p {processId})";
        string kill = $"case {parent} in *[!0-9]#{{pid}}|#{{pid}}) kill -TERM {processId};; esac";
        return $"/bin/sh -c 'exec >/dev/null 2>&1; : #{{?{own},; {kill},}}; exit 0'";
    }

    // Whether the target is this pane and still the program's.
    internal static string IsOwn(PaneId pane, string processId) =>
        "#{&&:#{==:#{pane_id}," + pane + "},"
        + "#{&&:" + SameStart + ",#{?#{pane_pid},#{==:#{pane_pid}," + processId + "},1}}}";

    // The same while the process is not known: the pane holds the placeholder,
    // or the program this start put in its place.
    internal static string IsPlaced(PaneId pane, string mark) =>
        "#{||:" + HoldsPlaceholder(pane, mark) + ",#{&&:#{==:#{pane_id}," + pane + "},"
        + "#{&&:#{==:#{" + MarkOption + "}," + mark + "}," + SameStart + "}}}";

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
        ThrowIfRespawned();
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

    private void ThrowIfRespawned()
    {
        if (Volatile.Read(ref _respawned) != 0)
        {
            throw new TmuxPaneException(
                $"Pane {_paneId} is running a different process than the program this owner started: "
                + "the pane was respawned.",
                _paneId);
        }
    }

    // The comparison and the removal are one request, so nobody can respawn
    // the pane in between. Only the program's pane is named: the session can
    // hold what others put there, and then it is no longer marked as made for
    // a program. tmux reports the pane when it kept it.
    [UnsupportedOSPlatform("windows")]
    private async Task RemoveAsync(CancellationToken cancellationToken)
    {
        ThrowIfRespawned();
        string pane = _paneId.ToString();
        string own = _processId is { } processId ? IsOwn(_paneId, processId) : IsPlaced(_paneId, _mark);
        for (int reading = 1; ; reading++)
        {
            TmuxCommandResult result = await _process
                .ExecuteAsync(
                    [
                        "if-shell", "-F", "-t", pane, own,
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
                await InterpretAsync(result, "kill-pane", cancellationToken).ConfigureAwait(false);
            }
            catch (TmuxObjectNotFoundException)
            {
                return;
            }

            // The pane is still the program's, so tmux ran out of time for the
            // comparison.
            if (reading == Readings)
            {
                throw new TmuxCommandException($"tmux kept pane {pane}.", result);
            }
        }
    }

    [UnsupportedOSPlatform("windows")]
    private async Task<PaneState> ReadExitAsync(CancellationToken cancellationToken) =>
        await InterpretAsync(
                await ReadStateAsync(cancellationToken).ConfigureAwait(false), "display-message", cancellationToken)
            .ConfigureAwait(false);

    [UnsupportedOSPlatform("windows")]
    private Task<TmuxCommandResult> ReadStateAsync(CancellationToken cancellationToken) =>
        _process.ExecuteAsync(["display-message", "-p", "-t", _paneId.ToString(), StateFormat], cancellationToken);

    // What tmux reported, or why it did not. An answer that tmux had no time to
    // finish is asked for again: what it says of the pane can only be newer.
    [UnsupportedOSPlatform("windows")]
    private async Task<PaneState> InterpretAsync(
        TmuxCommandResult result,
        string operation,
        CancellationToken cancellationToken)
    {
        for (int reading = 1; ; reading++)
        {
            string? state = LineAfter(StatePrefix, result);
            if (state is null)
            {
                try
                {
                    TmuxCommandFailure.ThrowIfFailed(result, operation);
                }
                catch (TmuxCommandException error)
                {
                    throw await ExplainFailureAsync(error, cancellationToken).ConfigureAwait(false);
                }
            }

            if (state?.EndsWith("|1", StringComparison.Ordinal) == true || reading == Readings)
            {
                return Interpret(result);
            }

            result = await ReadStateAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    // Checks whether the pane still exists through the non-killing process
    // dispatcher so a wait timeout during a printing hook cannot crash tmux
    // before 3.8, and uses _paneId so a failure before _pane is set keeps its
    // original exception.
    [UnsupportedOSPlatform("windows")]
    private async Task<Exception> ExplainFailureAsync(
        TmuxCommandException error,
        CancellationToken cancellationToken)
    {
        const string existsPrefix = "@lt_exists|";
        try
        {
            TmuxCommandResult check = await _process
                .ExecuteAsync(
                    ["display-message", "-p", "-t", _paneId.ToString(), existsPrefix + "#{pane_id}"],
                    cancellationToken)
                .ConfigureAwait(false);
            if (LineAfter(existsPrefix, check) is string seen && seen != _paneId.ToString())
            {
                return new TmuxObjectNotFoundException(
                    $"tmux no longer has pane '{_paneId}'.",
                    _paneId.ToString(),
                    error);
            }
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            if (PaneReader.SaysServerExited(error))
            {
                return new TmuxObjectNotFoundException(
                    $"tmux no longer has pane '{_paneId}'.",
                    _paneId.ToString(),
                    error);
            }
        }

        return error;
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
                string historySize, string alternate, string height,
                string pipe, string activity, "1",
            ])
        {
            throw new TmuxCommandException($"tmux did not report the state of pane {_paneId}.", result);
        }

        if (pane != _paneId.ToString())
        {
            throw new TmuxObjectNotFoundException(
                $"tmux no longer has pane '{_paneId}'.", _paneId.ToString());
        }

        // tmux can stop showing that the pane was respawned once the new
        // process has ended, so it is remembered.
        if (Volatile.Read(ref _respawned) != 0
            || sameStart != "1"
            || (processId.Length > 0 && processId != Volatile.Read(ref _processId)))
        {
            Volatile.Write(ref _respawned, 1);
            throw new TmuxPaneException(
                $"Pane {_paneId} is running a different process than the program this owner started: "
                + "the pane was respawned.",
                _paneId);
        }

        // A status or a signal is the exit whether or not the pane is dead. tmux
        // knows it before the pane is dead while there is output it has not
        // read, and a child that keeps the terminal open can make that last.
        bool closed = dead == "1";

        // tmux deletes the rows below the cursor when a pane gets lower, and
        // keeps no record of it.
        int rows = Number(height);
        lock (_size)
        {
            _lowered |= rows < _tallest;
            _tallest = Math.Max(_tallest, rows);
        }

        int history = Number(historySize);
        bool hidden = alternate == "1";
        bool piped = pipe == "1";
        if (status.Length == 0 && signal.Length == 0)
        {
            return new PaneState(false, closed, null, null, history, hidden, piped, activity);
        }

        if (signal.Length > 0)
        {
            return new PaneState(true, closed, null, SignalName(signal), history, hidden, piped, activity);
        }

        return new PaneState(true, closed, Number(status), null, history, hidden, piped, activity);

        int Number(string reported) =>
            int.TryParse(reported, NumberStyles.None, CultureInfo.InvariantCulture, out int number)
                ? number
                : throw new TmuxCommandException(
                    $"tmux reported '{reported}' where pane {_paneId} has a number.", result);
    }

    // Read after the output: a row that was dropped does not come back, so a
    // mark that is there now was there then.
    [UnsupportedOSPlatform("windows")]
    private async Task<bool> HistoryIsWholeAsync(CancellationToken cancellationToken)
    {
        TmuxCommandResult result = await _process
            .ExecuteAsync(
                [
                    "capture-pane", "-p", "-e", "-J", "-S", "-", "-E", "-#{history_size}",
                    "-t", _paneId.ToString(),
                ],
                cancellationToken)
            .ConfigureAwait(false);
        return result.StandardOutputLines is [string oldest, ..] && oldest.Contains(_mark, StringComparison.Ordinal);
    }

    // The state is read after the capture, in the same request: a pane that
    // still runs the program then ran it when it was captured.
    [UnsupportedOSPlatform("windows")]
    private async Task<(IReadOnlyList<string> Lines, int OmittedLines, int OmittedBytes, bool Incomplete)>
        CaptureBoundedAsync(CancellationToken cancellationToken)
    {
        ThrowIfRespawned();
        string pane = _paneId.ToString();
        TmuxCommandResult result = await _process
            .ExecuteGroupAsync(
                [
                    ["capture-pane", "-p", "-J", "-S", $"-{_options.MaxOutputLines + 1}", "-t", pane],
                    ["display-message", "-p", "-t", pane, StateFormat],
                ],
                cancellationToken)
            .ConfigureAwait(false);
        PaneState state = await InterpretAsync(result, "capture-pane", cancellationToken).ConfigureAwait(false);
        List<string> lines = [.. result.StandardOutputLines];
        int count = lines.FindLastIndex(static line => line.StartsWith(StatePrefix, StringComparison.Ordinal));
        if (count < 0)
        {
            count = lines.Count;
        }

        while (count > 0 && lines[count - 1].Length == 0)
        {
            count--;
        }

        // The mark is one blank cell. It is in the history the capture reads,
        // ahead of the program's rows, unless that has more of them.
        bool whole = count > 0 && lines[0] == " " && state.History <= _options.MaxOutputLines + 1
            && await HistoryIsWholeAsync(cancellationToken).ConfigureAwait(false);
        (IReadOnlyList<string> output, int omittedLines, int omittedBytes) = Pane.BoundOutput(
            [.. lines.Take(count).Skip(whole ? 1 : 0)], _options.MaxOutputLines, _options.MaxOutputBytes);
        return (output, omittedLines, omittedBytes, !whole || _lowered || state.Hidden || !state.Closed);
    }

    // What tmux reports of the pane at one moment.
    private readonly record struct PaneState(
        bool Exited,
        bool Closed,
        int? Status,
        string? Signal,
        int History,
        bool Hidden,
        bool Piped,
        string Activity);
}

/// <summary>Describes how a program ended and the output it left.</summary>
/// <remarks>
/// <para>
/// The end of what a program wrote can be missing from
/// <see cref="Output" /> when the program exits right after writing. That
/// happens on every tmux release measured, 3.8 included, and more often
/// before 3.7. <see cref="OutputTruncated" /> does not cover that. Output
/// that was on the screen before the program exited is kept, and the exit
/// status and signal are exact.
/// </para>
/// <para>
/// Record equality compares <see cref="Output" /> by reference identity, not
/// element-by-element; compare <see cref="Output" /> with
/// <c>SequenceEqual</c> when checking lines.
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
    /// <summary>Gets whether the output lacks lines of the program, or may lack some.</summary>
    /// <remarks>
    /// <para>
    /// False means that the output limits left no older line out and that
    /// tmux still had every row the program's output moved into the pane's
    /// history. True is certain when an output limit was reached. It is also
    /// true once tmux has dropped rows, because the history reached its
    /// <c>history-limit</c> or was cleared, whoever cleared it. It is always
    /// true when that limit is 0 or the <c>scroll-on-clear</c> option is off,
    /// since nothing then shows whether rows were dropped.
    /// </para>
    /// <para>
    /// It is true as well when the program ended on the alternate screen,
    /// which full-screen programs use: that screen is then in the place of
    /// the last lines before it. It is true when a child the program left
    /// behind still had the terminal open as the output was read, since tmux
    /// can then have output it has not read. And it is true once a wait or a
    /// capture has found the pane lower than before, since tmux then deletes
    /// the rows below the cursor. A pane that got lower and higher again
    /// between two such looks is not noticed; a wait looks 20 times a second.
    /// </para>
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
