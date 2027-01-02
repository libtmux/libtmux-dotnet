using System.Runtime.Versioning;

namespace LibTmux.Internal;

/// <summary>What a pane has printed, and what is new since last time.</summary>
/// <param name="State">The grid state the read saw.</param>
/// <param name="Lines">The rows the read is reporting.</param>
/// <param name="CursorRows">The rows from the cursor row down, for the next cursor.</param>
/// <param name="LinesMissed">Whether scrollback dropped rows this read never saw.</param>
/// <param name="AnchorLost">Whether the previous position could not be found again.</param>
[UnsupportedOSPlatform("windows")]
internal sealed record PaneRead(
    PaneGridState State,
    IReadOnlyList<string> Lines,
    IReadOnlyList<string> CursorRows,
    bool LinesMissed,
    bool AnchorLost)
{
    internal IReadOnlyList<int>? RowPositions { get; init; }
    internal int AnchorShift { get; init; }

    /// <summary>Gets which rows of the capture tmux wrapped, or null when none were.</summary>
    internal WrappedRows? Wrapped { get; init; }

    /// <summary>Gets the capture row behind each reported row, or null when they are the same list.</summary>
    internal IReadOnlyList<int>? CapturedIndex { get; init; }

    /// <summary>Reads the reported rows as lines of text, with a line tmux wrapped as one.</summary>
    /// <returns>One entry per reported row, or per wrapped line that a reported row belongs to.</returns>
    internal IReadOnlyList<string> MatchLines()
    {
        if (Wrapped is null)
        {
            return Lines;
        }

        List<string> lines = new(Lines.Count);
        int previous = -1;
        for (int index = 0; index < Lines.Count; index++)
        {
            int row = CapturedIndex is null ? index : CapturedIndex[index];
            if (row < 0
                || row >= Wrapped.Group.Count
                || Wrapped.Group[row] == WrappedRows.Unpaired
                || Wrapped.Text[Wrapped.Group[row]] is not { } joined)
            {
                lines.Add(Lines[index]);
                continue;
            }

            int group = Wrapped.Group[row];
            if (group != previous)
            {
                lines.Add(joined);
                previous = group;
            }
        }

        return lines;
    }
}

/// <summary>Maps the rows of a capture to the lines tmux wrapped them from.</summary>
/// <param name="Group">The wrapped line each capture row belongs to.</param>
/// <param name="Text">
/// The text of each wrapped line made of more than one row; null for a line
/// that is one row.
/// </param>
internal sealed record WrappedRows(IReadOnlyList<int> Group, IReadOnlyList<string?> Text)
{
    /// <summary>The group of a row no joined line was found for.</summary>
    internal const int Unpaired = -1;

    /// <summary>Pairs a plain capture's rows with the same capture asked to join wrapped lines.</summary>
    /// <param name="rows">The rows of <c>capture-pane -p</c>.</param>
    /// <param name="joined">The lines of <c>capture-pane -p -J</c> over the same range.</param>
    /// <returns>The pairing, or null when no line wrapped.</returns>
    /// <remarks>
    /// <para>
    /// The two captures hold the same characters in the same order and differ
    /// only in spaces: a plain row loses its trailing spaces and the rows of
    /// a line are not separated in a joined one. So a line is found by its
    /// characters other than spaces. A line takes rows until it has as many
    /// of them as the joined line does, and the rows are checked against it.
    /// Spaces cannot misplace a row, however many a line starts with, ends
    /// with or has between its rows.
    /// </para>
    /// <para>
    /// A row of nothing but spaces belongs to the line it sits inside. Between
    /// two lines such rows are the empty or blank lines that the joined
    /// capture also lists; any rows over are given to the line after them,
    /// where a wrapped line that starts with a full width of spaces has them.
    /// A line the two captures disagree about, as when the pane moved between
    /// them, is left unpaired and matched row by row. Pairing carries on with
    /// the next line; it never stops for the rest of the capture.
    /// </para>
    /// </remarks>
    internal static WrappedRows? Pair(IReadOnlyList<string> rows, IReadOnlyList<string> joined)
    {
        if (joined.Count >= rows.Count)
        {
            return null;
        }

        int[] group = new int[rows.Count];
        Array.Fill(group, Unpaired);
        string?[] text = new string?[joined.Count];
        int row = 0;
        int line = 0;
        while (line < joined.Count && row < rows.Count)
        {
            if (Characters(joined[line]) == 0)
            {
                // Blank lines in a run take a row each, and the rest of the
                // blank rows go to the line after them.
                int endLine = line;
                while (endLine < joined.Count && Characters(joined[endLine]) == 0)
                {
                    endLine++;
                }

                int endRow = row;
                while (endRow < rows.Count && Characters(rows[endRow]) == 0)
                {
                    endRow++;
                }

                if (endRow - row >= endLine - line)
                {
                    for (; line < endLine; line++, row++)
                    {
                        group[row] = line;
                    }
                }
                else
                {
                    line = endLine;
                    row = endRow;
                }

                continue;
            }

            // Where the line's rows start: the row after the last pair, or,
            // when the pane moved, the next later row that holds the line.
            int start = row;
            int end = -1;
            while (start < rows.Count && (end = EndOfLine(rows, start, joined[line])) < 0)
            {
                start++;
            }

            if (end >= 0 && end - start > 0)
            {
                for (int member = start; member < end; member++)
                {
                    group[member] = line;
                }

                if (end - start > 1)
                {
                    text[line] = joined[line].TrimEnd(' ');
                }

                row = end;
            }
            else
            {
                // No row holds this line. The next line starts after the
                // row this one would have, never at the same one.
                row++;
            }

            line++;
        }

        return text.Any(static line => line is not null) ? new WrappedRows(group, text) : null;
    }

    // The row after the last row of the line when its rows start at start and
    // agree with it, otherwise -1.
    private static int EndOfLine(IReadOnlyList<string> rows, int start, string whole)
    {
        int remaining = Characters(whole);
        int at = 0;
        int row = start;
        while (remaining > 0 && row < rows.Count)
        {
            int held = Characters(rows[row]);
            if (held > remaining || (held > 0 && !TakeCharacters(whole, rows[row], ref at)))
            {
                return -1;
            }

            remaining -= held;
            row++;
        }

        return remaining == 0 ? row : -1;
    }

    private static int Characters(string text) => text.Count(static character => character != ' ');

    // Whether the row's characters other than spaces come next in the line.
    private static bool TakeCharacters(string whole, string row, ref int at)
    {
        foreach (char character in row)
        {
            if (character == ' ')
            {
                continue;
            }

            while (at < whole.Length && whole[at] == ' ')
            {
                at++;
            }

            if (at >= whole.Length || whole[at] != character)
            {
                return false;
            }

            at++;
        }

        return true;
    }
}

/// <summary>Names why a pane could not be read consistently.</summary>
internal enum PaneReadFailure
{
    /// <summary>The pane's program has exited.</summary>
    Dead,

    /// <summary>The pane changed during every read attempt.</summary>
    Unstable,

    /// <summary>tmux reported no state for the pane.</summary>
    Unreported,

    /// <summary>The pane runs a different process than the cursor recorded.</summary>
    Replaced,
}

/// <summary>Reads a pane so that two reads do not overlap or skip.</summary>
/// <remarks>
/// <para>
/// A pane is a grid, not a log. Rows move up as it scrolls, get rewritten in
/// place by a prompt redraw, and are freed once <c>history-limit</c> is
/// reached. Reading "what is new" therefore has to survive all three, and the
/// only way to know a read was consistent is to check that the grid did not
/// move underneath it.
/// </para>
/// <para>
/// The algorithm mirrors the one proven in the Python server: sample the state
/// before and after each capture and retry when they differ; fall back to a
/// hash search when eviction may have rebased the rows; and say so plainly
/// when the anchor is gone rather than silently reporting the whole screen as
/// new.
/// </para>
/// </remarks>
[UnsupportedOSPlatform("windows")]
internal static class PaneReader
{
    private const int StableReadAttempts = 3;
    private const string UnstableKey = "LibTmux.PaneReadUnstable";

    // Well inside a control client's default block limits of 4,096 lines and
    // 4 MiB, and its 64 KiB line limit, even if every cell takes the most
    // bytes tmux keeps in one: UTF8_SIZE, 32, a character with combining marks
    // stacked on it. 64 KiB holds a row of 2,048 such cells.
    private const int ControlCaptureRows = 1_024;
    private const long ControlCaptureBytes = 2 * 1024 * 1024;
    private const int ControlCaptureColumns = 2_000;
    private const int MostBytesPerCell = 32;

    /// <summary>Describes a read failure without naming any caller's tools.</summary>
    internal static Exception Failure(PaneReadFailure failure, Pane pane) => new TmuxPaneException(
        failure switch
        {
            PaneReadFailure.Dead =>
                $"Pane {pane.Id} is dead: the program in it has exited. Respawn the pane to start it again.",
            PaneReadFailure.Unstable =>
                $"Pane {pane.Id} changed during every snapshot attempt. Try again when its output is less busy.",
            PaneReadFailure.Replaced =>
                $"Pane {pane.Id} is running a different process than when the read began.",
            _ => $"tmux did not report the state of pane {pane.Id}. It may have just closed.",
        },
        pane.Id);

    /// <summary>Explains a failed read: a pane tmux no longer has is reported as one, as a run reports it.</summary>
    /// <param name="pane">The pane the read was for.</param>
    /// <param name="error">Why the read failed.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>A <see cref="TmuxObjectNotFoundException" /> when tmux no longer has the pane, or <paramref name="error" />.</returns>
    internal static async Task<Exception> ExplainFailureAsync(
        Pane pane,
        Exception error,
        CancellationToken cancellationToken)
    {
        try
        {
            if (await pane.Server.FindPaneAsync(pane.Id, cancellationToken).ConfigureAwait(false) is null)
            {
                return new TmuxObjectNotFoundException(
                    $"tmux no longer has pane '{pane.Id}'.",
                    pane.Id.ToString(),
                    error);
            }
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // A lookup that fails too says nothing the read's own failure does not,
            // unless the failure is that the server exited: the pane went with it,
            // as when tmux 3.6 or older takes the server down because a control
            // client connected as a notification went out.
            if (SaysServerExited(error))
            {
                return new TmuxObjectNotFoundException(
                    $"tmux no longer has pane '{pane.Id}'.",
                    pane.Id.ToString(),
                    error);
            }
        }

        return error;
    }

    // tmux's client says so when the server hangs up on it without an exit.
    internal static bool SaysServerExited(Exception error)
    {
        for (Exception? current = error; current is not null; current = current.InnerException)
        {
            if (current.Message.Contains("server exited unexpectedly", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reads what is on screen now, with no previous position.</summary>
    /// <param name="pane">The pane to read.</param>
    /// <param name="baselinePid">The pid the caller last saw, or null on a first read.</param>
    /// <param name="fail">Builds the exception for a read that cannot be completed.</param>
    /// <param name="cancellationToken">Cancels the tmux queries.</param>
    /// <param name="rejectDeadAtEntry">Rejects a pane whose program has already exited.</param>
    /// <returns>The read.</returns>
    internal static Task<PaneRead> ReadVisibleAsync(
        Pane pane,
        string? baselinePid,
        Func<PaneReadFailure, Pane, Exception> fail,
        CancellationToken cancellationToken,
        bool rejectDeadAtEntry = true) =>
        ReadVisibleAsync(pane, baselinePid, fail, null, cancellationToken, rejectDeadAtEntry);

    internal static async Task<PaneRead> ReadVisibleAsync(
        Pane pane,
        string? baselinePid,
        Func<PaneReadFailure, Pane, Exception> fail,
        IControlModeSession? control,
        CancellationToken cancellationToken,
        bool rejectDeadAtEntry = true,
        Action<PaneGridState>? observeState = null,
        bool joinWrapped = false)
    {
        for (int attempt = 0; attempt < StableReadAttempts; attempt++)
        {
            PaneGridState before = await RequireStateAsync(pane, fail, control, cancellationToken)
                .ConfigureAwait(false);
            observeState?.Invoke(before);
            if (rejectDeadAtEntry && baselinePid is null && before.Dead)
            {
                throw fail(PaneReadFailure.Dead, pane);
            }

            (IReadOnlyList<string> lines, WrappedRows? wrapped) = await CaptureWrappedAsync(
                    pane, null, before, control, joinWrapped, cancellationToken)
                .ConfigureAwait(false);
            PaneGridState after = await RequireStateAsync(pane, fail, control, cancellationToken)
                .ConfigureAwait(false);
            observeState?.Invoke(after);

            if (before == after)
            {
                if (baselinePid is not null
                    && !after.IsProcess(baselinePid))
                {
                    throw fail(PaneReadFailure.Replaced, pane);
                }

                IReadOnlyList<string> cursorRows = CursorRowsFromCapture(lines, 0, after);
                return new PaneRead(after, lines, cursorRows, false, baselinePid is not null) { Wrapped = wrapped };
            }
        }

        Exception unstable = fail(PaneReadFailure.Unstable, pane);
        unstable.Data[UnstableKey] = true;
        throw unstable;
    }

    /// <summary>Tells whether a read failed only because the pane changed during every attempt.</summary>
    /// <param name="error">The read's failure.</param>
    /// <returns>Whether reading again later may succeed.</returns>
    internal static bool IsUnstable(Exception error) => error.Data[UnstableKey] is true;

    /// <summary>Reads what a pane has printed since a cursor was issued.</summary>
    /// <param name="pane">The pane to read.</param>
    /// <param name="cursor">Where the last read finished.</param>
    /// <param name="fail">Builds the exception for a read that cannot be completed.</param>
    /// <param name="cancellationToken">Cancels the tmux queries.</param>
    /// <returns>The read.</returns>
    internal static Task<PaneRead> ReadSinceAsync(
        Pane pane,
        PaneCursor cursor,
        Func<PaneReadFailure, Pane, Exception> fail,
        CancellationToken cancellationToken) =>
        ReadSinceAsync(pane, cursor, fail, null, cancellationToken);

    /// <summary>Reads what a pane has printed since a cursor, through a control client when one is given.</summary>
    /// <param name="pane">The pane to read.</param>
    /// <param name="cursor">Where the last read finished.</param>
    /// <param name="fail">Builds the exception for a read that cannot be completed.</param>
    /// <param name="control">A control client attached to the pane's session, or null.</param>
    /// <param name="cancellationToken">Cancels the tmux queries.</param>
    /// <param name="expectedAlternateScreen">The caller's known baseline screen mode, or null.</param>
    /// <param name="joinWrapped">Whether to also capture the lines tmux wrapped, joined, for matching.</param>
    /// <returns>The read.</returns>
    internal static async Task<PaneRead> ReadSinceAsync(
        Pane pane,
        PaneCursor cursor,
        Func<PaneReadFailure, Pane, Exception> fail,
        IControlModeSession? control,
        CancellationToken cancellationToken,
        bool? expectedAlternateScreen = null,
        bool joinWrapped = false)
    {
        // A busy read loses its text anchor, but not necessarily its row coordinates.
        // Every sampled state must preserve them; public cursors lack screen mode.
        bool trustedCoordinates = expectedAlternateScreen.HasValue && cursor.PaneWidth > 0;
        int previousHistorySize = cursor.HistorySize;
        bool observedHistoryShrink = false;

        void ObserveState(PaneGridState state)
        {
            observedHistoryShrink |= state.HistorySize < previousHistorySize;
            trustedCoordinates &= state.PaneWidth == cursor.PaneWidth
                && state.AlternateScreen == expectedAlternateScreen
                && state.IsProcess(cursor.PanePid)
                && state.HistorySize >= previousHistorySize
                && !AnchorLost(cursor, state)
                && !TrimRisk(cursor, state);
            previousHistorySize = state.HistorySize;
        }

        for (int attempt = 0; attempt < StableReadAttempts; attempt++)
        {
            PaneGridState before = await RequireStateAsync(pane, fail, control, cancellationToken)
                .ConfigureAwait(false);
            ObserveState(before);
            RaiseIfPaneReplaced(pane, before, cursor, fail);

            if (AnchorLost(cursor, before))
            {
                PaneRead missed = await ReadVisibleAsync(pane, cursor.PanePid, fail, control, cancellationToken, joinWrapped: joinWrapped)
                    .ConfigureAwait(false);
                return missed with { LinesMissed = true, AnchorLost = true };
            }

            bool trimRisk = TrimRisk(cursor, before);
            int previousStart = cursor.AnchorAbsolute - before.HistorySize;
            int captureStart = trimRisk
                ? -before.HistorySize
                : Math.Min(previousStart, before.CursorY);
            (IReadOnlyList<string> capturedRows, WrappedRows? wrapped) = trimRisk
                ? await CaptureWrappedAsync(pane, int.MinValue, before, control, joinWrapped, cancellationToken).ConfigureAwait(false)
                : captureStart >= before.PaneHeight
                    ? ([], null)
                    : await CaptureWrappedAsync(pane, captureStart, before, control, joinWrapped, cancellationToken).ConfigureAwait(false);

            PaneGridState after = await RequireStateAsync(pane, fail, control, cancellationToken)
                .ConfigureAwait(false);
            ObserveState(after);
            RaiseIfPaneReplaced(pane, after, cursor, fail);

            if (before != after)
            {
                continue;
            }

            if (observedHistoryShrink)
            {
                break;
            }

            int previousOffset;
            if (trimRisk)
            {
                // Rows only move down when a narrower pane rewraps those above
                // the anchor, so the anchor is sought no lower than it was
                // while the width holds. After a change of width the search
                // is unbounded, and a single lower row matching a rewritten
                // anchor can still be taken for it.
                int highest = cursor.PaneWidth > 0 && cursor.PaneWidth == before.PaneWidth
                    ? cursor.AnchorAbsolute
                    : int.MaxValue;
                int? match = FindUniqueAnchor(capturedRows, cursor, highest, cancellationToken);
                if (match is null)
                {
                    PaneRead missed = await ReadVisibleAsync(pane, cursor.PanePid, fail, control, cancellationToken, joinWrapped: joinWrapped)
                        .ConfigureAwait(false);
                    return missed with { LinesMissed = true, AnchorLost = true };
                }

                previousOffset = match.Value;
            }
            else
            {
                previousOffset = checked(previousStart - captureStart);
            }

            int cursorOffset = checked(after.CursorY - captureStart);
            List<int> rowPositions = [];
            List<int> capturedIndex = [];
            List<string> reported = ReportRows(
                capturedRows,
                previousOffset,
                cursorOffset,
                cursor,
                captureStart,
                after.HistorySize,
                rowPositions,
                capturedIndex);
            IReadOnlyList<string> cursorRows = RowsFromOffset(capturedRows, cursorOffset);

            return new PaneRead(after, reported, cursorRows, false, false)
            {
                Wrapped = wrapped,
                CapturedIndex = capturedIndex,
                RowPositions = rowPositions,
                AnchorShift = checked(after.HistorySize + captureStart + previousOffset
                    - cursor.AnchorAbsolute),
            };
        }

        PaneRead busy = await ReadVisibleAsync(pane, cursor.PanePid, fail, control, cancellationToken,
                observeState: ObserveState, joinWrapped: joinWrapped)
            .ConfigureAwait(false);
        List<int>? visiblePositions = null;
        if (trustedCoordinates)
        {
            visiblePositions = new List<int>(busy.Lines.Count);
            for (int index = 0; index < busy.Lines.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                visiblePositions.Add(checked(busy.State.HistorySize + index));
            }
        }

        return busy with { LinesMissed = true, AnchorLost = true, RowPositions = visiblePositions };
    }

    /// <summary>Captures rows from a pane.</summary>
    /// <param name="pane">The pane to capture.</param>
    /// <param name="start">
    /// The first row: null for the top of the visible screen, a negative number
    /// for that many rows back into scrollback, or <see cref="int.MinValue" />
    /// for everything tmux still holds.
    /// </param>
    /// <param name="cancellationToken">Cancels the tmux query.</param>
    /// <param name="join">Whether tmux joins the rows it wrapped from one line.</param>
    /// <returns>The rows.</returns>
    internal static async Task<IReadOnlyList<string>> CaptureAsync(
        Pane pane,
        int? start,
        CancellationToken cancellationToken,
        bool join = false)
    {
        CapturePaneRequest? request = start switch
        {
            null => join ? new CapturePaneRequest { JoinWrappedLines = true } : null,
            int.MinValue => new CapturePaneRequest
            {
                StartLine = CapturePanePosition.BeginningOfHistory,
                JoinWrappedLines = join,
            },
            int value => new CapturePaneRequest
            {
                StartLine = new CapturePanePosition(value),
                JoinWrappedLines = join,
            },
        };
        try
        {
            return await pane.CaptureAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (TmuxCommandException failure)
        {
            bool? stillExists = null;
            try
            {
                stillExists = (await pane.Server.GetPanesAsync(cancellationToken)
                    .ConfigureAwait(false)).Any(candidate => candidate.Id == pane.Id);
            }
            catch (LibTmuxException probeFailure)
            {
                failure.Data["LibTmux.PaneExistenceProbeFailure"] = probeFailure;
            }

            if (stillExists == false)
            {
                throw new TmuxObjectNotFoundException(
                    $"tmux no longer has pane '{pane.Id}'.", pane.Id.ToString(), failure);
            }

            throw;
        }
    }

    // A capture through the control client a wait already holds is a round
    // trip, where a tmux process is a process start. It goes there only when
    // its rows fit well inside the client's block limits: a block over them
    // ends the client the wait is listening on.
    // The rows, and which of them tmux wrapped from one line: a second
    // capture joins them, so a match that crosses a wrap is found on the
    // poll and on the control path alike.
    private static async Task<(IReadOnlyList<string> Rows, WrappedRows? Wrapped)> CaptureWrappedAsync(
        Pane pane,
        int? start,
        PaneGridState state,
        IControlModeSession? control,
        bool joinWrapped,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<string> rows = await CaptureAsync(pane, start, state, control, cancellationToken)
            .ConfigureAwait(false);
        if (!joinWrapped)
        {
            return (rows, null);
        }

        IReadOnlyList<string> joined = await CaptureAsync(pane, start, state, control, cancellationToken, join: true)
            .ConfigureAwait(false);
        return (rows, WrappedRows.Pair(rows, joined));
    }

    private static async Task<IReadOnlyList<string>> CaptureAsync(
        Pane pane,
        int? start,
        PaneGridState state,
        IControlModeSession? control,
        CancellationToken cancellationToken,
        bool join = false)
    {
        long rows = start switch
        {
            null => state.PaneHeight,
            int.MinValue => (long)state.HistorySize + state.PaneHeight,
            int value => (long)state.PaneHeight - value,
        };
        if (control is not null
            && state.PaneWidth is > 0 and <= ControlCaptureColumns
            && rows <= ControlCaptureRows
            && rows * (state.PaneWidth + 1) * MostBytesPerCell <= ControlCaptureBytes)
        {
            CapturePaneRequest request = start switch
            {
                null => new CapturePaneRequest { JoinWrappedLines = join },
                int.MinValue => new CapturePaneRequest
                {
                    StartLine = CapturePanePosition.BeginningOfHistory,
                    JoinWrappedLines = join,
                },
                int value => new CapturePaneRequest
                {
                    StartLine = new CapturePanePosition(value),
                    JoinWrappedLines = join,
                },
            };
            if (await TryThroughControlAsync(pane, pane.BuildCaptureArguments(["-p"], request), control, cancellationToken)
                .ConfigureAwait(false) is { } captured)
            {
                return captured;
            }
        }

        return await CaptureAsync(pane, start, cancellationToken, join).ConfigureAwait(false);
    }

    // Any failure through the control client, such as one that has just
    // ended, is retried through a tmux process, so a caller sees the process
    // path's results and errors.
    internal static async Task<IReadOnlyList<string>?> TryThroughControlAsync(
        Pane pane,
        List<string> arguments,
        IControlModeSession? control,
        CancellationToken cancellationToken)
    {
        if (control is null || !control.IsRunning)
        {
            return null;
        }

        // Bound like a command through a process, so a silent tmux cannot hold
        // a read past CommandTimeout; the process rerun then reports it.
        IReadOnlyList<string> lines;
        using var deadline = new TmuxCommandDispatcher.Deadline(pane.CommandTimeout, cancellationToken);
        try
        {
            lines = await control.SendAsync(
                    TmuxCommand.Create(arguments[0], [.. arguments.Skip(1)]) with
                    {
                        RequiredGeneration = pane.Generation,
                    },
                    deadline.Token)
                .ConfigureAwait(false);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        // A tmux process's output drops its trailing empty lines; a control
        // block keeps every row. Match the process, or row offsets shift.
        int count = lines.Count;
        while (count > 0 && lines[count - 1].Length == 0)
        {
            count--;
        }

        return count == lines.Count ? lines : [.. lines.Take(count)];
    }

    private static IReadOnlyList<string> CursorRowsFromCapture(
        IReadOnlyList<string> rows,
        int captureStart,
        PaneGridState state)
    {
        if (state.CursorY >= state.PaneHeight)
        {
            return [];
        }

        long offset = (long)state.CursorY - captureStart;
        return offset is >= 0 and <= int.MaxValue
            ? RowsFromOffset(rows, (int)offset)
            : [];
    }

    private static IReadOnlyList<string> RowsFromOffset(
        IReadOnlyList<string> rows,
        int offset) =>
        offset >= 0 && offset < rows.Count ? [.. rows.Skip(offset)] : [];

    private static List<string> ReportRows(
        IReadOnlyList<string> capturedRows,
        int previousOffset,
        int cursorOffset,
        PaneCursor cursor,
        int captureStart,
        int historySize,
        List<int> rowPositions,
        List<int> capturedIndex)
    {
        IReadOnlyList<string> previousRows = RowsFromOffset(capturedRows, previousOffset);
        List<int> relativePositions = [];
        List<string> reported = DropAlreadySeen(previousRows, cursor, relativePositions);
        // Rows above the previous anchor carry no recorded digest, so a cursor
        // that moved up reports them rather than risk dropping a rewrite.
        if (cursorOffset < previousOffset)
        {
            reported.InsertRange(
                0,
                capturedRows.Skip(cursorOffset).Take(previousOffset - cursorOffset));
            relativePositions.InsertRange(0,
                Enumerable.Range(cursorOffset, previousOffset - cursorOffset)
                    .Select(index => index - previousOffset));
        }

        foreach (int relative in relativePositions)
        {
            rowPositions.Add(checked(historySize + captureStart + previousOffset + relative));
            capturedIndex.Add(checked(previousOffset + relative));
        }

        return reported;
    }

    private static async Task<PaneGridState> RequireStateAsync(
        Pane pane,
        Func<PaneReadFailure, Pane, Exception> fail,
        IControlModeSession? control,
        CancellationToken cancellationToken)
    {
        PaneGridState? state = await TryThroughControlAsync(
                pane,
                ["display-message", "-t", pane.Id.ToString(), "-p", "--", PaneGridState.Format],
                control,
                cancellationToken)
            .ConfigureAwait(false) is { } lines
            ? PaneGridState.Parse(lines)
            : null;
        state ??= await PaneGridState.ReadAsync(pane, cancellationToken).ConfigureAwait(false);
        return state ?? throw fail(PaneReadFailure.Unreported, pane);
    }

    private static void RaiseIfPaneReplaced(
        Pane pane,
        PaneGridState state,
        PaneCursor cursor,
        Func<PaneReadFailure, Pane, Exception> fail)
    {
        if (!state.IsProcess(cursor.PanePid))
        {
            throw fail(PaneReadFailure.Replaced, pane);
        }
    }

    private static bool AnchorLost(PaneCursor cursor, PaneGridState state)
    {
        if (cursor.AnchorAbsolute > state.HistorySize + state.PaneHeight - 1)
        {
            return true;
        }

        // clear-history resets the grid to nothing, which destroys the anchor
        // whatever the pane's height is.
        if (state.HistorySize == 0 && cursor.HistorySize > 0)
        {
            return true;
        }

        // Shrinking history means rows were freed; a taller pane means rows were
        // pulled back out of history into view, which frees nothing.
        return state.HistorySize < cursor.HistorySize && state.PaneHeight <= cursor.PaneHeight;
    }

    private static bool TrimRisk(PaneCursor cursor, PaneGridState state)
    {
        if (state.HistoryLimit <= 0)
        {
            return true;
        }

        // tmux frees the oldest history in batches rather than a line at a time,
        // so the risk starts before the limit is reached exactly.
        int batch = Math.Max(state.HistoryLimit / 10, 1);
        int floor = state.HistoryLimit - batch;
        return cursor.HistorySize >= floor || state.HistorySize >= floor;
    }

    internal static int? FindUniqueAnchor(
        IReadOnlyList<string> rows,
        PaneCursor cursor,
        int highestIndex,
        CancellationToken cancellationToken)
    {
        if (cursor.AnchorHash is null)
        {
            return null;
        }

        int fingerprintLength = checked(cursor.BelowCount + 1);
        if (rows.Count < fingerprintLength)
        {
            return null;
        }

        // Without a change of width, rows only move up: tmux frees history from
        // the top and appends below, so the anchor cannot sit lower than it
        // did. A row further down that hashes the same is a different row, such
        // as a fresh prompt below the one a command was typed into.
        int? match = null;
        for (int index = 0; index + fingerprintLength <= rows.Count && index <= highestIndex; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!string.Equals(
                    PaneCursor.HashLine(rows[index]),
                    cursor.AnchorHash,
                    StringComparison.Ordinal)
                || (cursor.BelowCount > 0
                    && !string.Equals(
                        PaneCursor.HashRows(rows, index + 1, cursor.BelowCount),
                        cursor.BelowHash,
                        StringComparison.Ordinal)))
            {
                continue;
            }

            // Two matches mean the fingerprint does not identify a place. A
            // guess would silently report the wrong rows as new.
            if (match is not null)
            {
                return null;
            }

            match = index;
        }

        return match;
    }

    internal static List<string> DropAlreadySeen(
        IReadOnlyList<string> rows,
        PaneCursor cursor) => DropAlreadySeen(rows, cursor, null);

    private static List<string> DropAlreadySeen(
        IReadOnlyList<string> rows,
        PaneCursor cursor,
        List<int>? relativePositions)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        List<string> kept = [];
        if (cursor.AnchorHash is null
            || !string.Equals(PaneCursor.HashLine(rows[0]), cursor.AnchorHash, StringComparison.Ordinal))
        {
            // The anchor row was rewritten since it was seen, so it is new text.
            kept.Add(rows[0]);
            relativePositions?.Add(0);
        }

        int index = 1;
        if (cursor.SuffixCount > 0
            && rows.Count - index >= cursor.SuffixCount
            && string.Equals(
                PaneCursor.HashRows(rows, index, cursor.SuffixCount),
                cursor.SuffixHash,
                StringComparison.Ordinal))
        {
            return Report(kept, rows, index + cursor.SuffixCount, relativePositions);
        }

        // A pane below the cursor is redrawn a row at a time, so comparing the
        // block as a whole would replay every row beside the one that changed.
        byte[]? digests = cursor.TrackedRowDigests();
        int tracked = digests is null
            ? 0
            : Math.Min(cursor.BelowCount, Math.Max(rows.Count - index, 0));
        for (int row = 0; row < tracked; row++)
        {
            if (!PaneCursor.TrackedRowUnchanged(digests!, row, rows[index + row]))
            {
                kept.Add(rows[index + row]);
                relativePositions?.Add(index + row);
            }
        }

        return Report(kept, rows, index + tracked, relativePositions);
    }

    private static List<string> Report(
        List<string> kept,
        IReadOnlyList<string> rows,
        int from,
        List<int>? relativePositions)
    {
        for (int row = from; row < rows.Count; row++)
        {
            kept.Add(rows[row]);
            relativePositions?.Add(row);
        }

        return kept;
    }
}
