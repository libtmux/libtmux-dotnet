using System.Globalization;
using System.Text;

namespace LibTmux.Internal;

/// <summary>Executes tmux commands only while a materialized server generation is live.</summary>
internal sealed partial class TmuxGenerationGuard(
    Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>> execute,
    Func<string> markerFactory)
{
    internal Task<TmuxCommandResult> ExecuteAsync(
        ServerGeneration expected,
        IReadOnlyList<IReadOnlyList<string>> commands,
        CancellationToken cancellationToken) =>
        ExecuteAsync(expected, commands, fence: null, cancellationToken);

    internal async Task<TmuxCommandResult> ExecuteAsync(
        ServerGeneration expected,
        IReadOnlyList<IReadOnlyList<string>> commands,
        IReadOnlyList<string>? fence,
        CancellationToken cancellationToken,
        bool reportGeneration = true,
        bool mayStopServer = false)
    {
        IReadOnlyList<string> logicalArguments = [.. commands.SelectMany(static command => command)];
        string marker = markerFactory();
        ArgumentException.ThrowIfNullOrWhiteSpace(marker);
        TmuxCommandRequest request = CreateRequest(expected, commands, marker, fence, reportGeneration, mayStopServer);
        TmuxCommandResult grouped = await ExecuteRequestAsync(request, logicalArguments, cancellationToken)
            .ConfigureAwait(false);
        if (reportGeneration)
        {
            return InterpretResult(expected, logicalArguments, marker, grouped);
        }

        if (grouped.ExitCode == 1 && IsExactMarkerFailure(grouped.StandardError.Span, marker))
        {
            throw new StaleServerGenerationException("The tmux server generation changed before the command ran.", expected);
        }

        return TmuxCommandResultProjection.Remap(grouped, logicalArguments, grouped.StandardOutput);
    }

    internal async Task<TmuxCommandResult> ExecuteStopAsync(
        ServerGeneration expected,
        TmuxVersion version,
        CancellationToken cancellationToken)
    {
        const string stop = "kill-server";
        IReadOnlyList<string> arguments = [stop];
        string marker = markerFactory();
        ArgumentException.ThrowIfNullOrWhiteSpace(marker);
        string match = $"#{{&&:{GenerationCondition(expected)},{Support.Versions.VersionCondition(version)}}}";
        // Keep the kill inside the matching branch and report a mismatch without firing command-error.
        TmuxCommandRequest request = TmuxCommandRequest.Group(
            preventServerStart: true,
            mayStopServer: true,
            ["if-shell", "-F", match, stop, $"run-shell -C {marker}"]);
        TmuxCommandResult result = await ExecuteRequestAsync(request, arguments, cancellationToken)
            .ConfigureAwait(false);
        if (result.ExitCode == 1 && IsExactMarkerFailure(result.StandardError.Span, marker))
        {
            throw new StaleServerGenerationException("The selected tmux daemon no longer matches the stop probe.", expected);
        }

        return TmuxCommandResultProjection.Remap(result, arguments, result.StandardOutput);
    }

    private async Task<TmuxCommandResult> ExecuteRequestAsync(
        TmuxCommandRequest request,
        IReadOnlyList<string> logicalArguments,
        CancellationToken cancellationToken)
    {
        try
        {
            return await execute(request, cancellationToken).ConfigureAwait(false);
        }
        catch (TmuxTransportException error)
        {
            throw new TmuxTransportException(
                error.Message,
                logicalArguments,
                error.Dispatch,
                error.InnerException);
        }
    }

    private static TmuxCommandResult InterpretResult(
        ServerGeneration expected,
        IReadOnlyList<string> logicalArguments,
        string marker,
        TmuxCommandResult grouped)
    {
        if (!TryStripGenerationPrefix(
                grouped.StandardOutput.Span,
                out ServerGeneration actual,
                out byte[] remainingOutput))
        {
            bool exactMarkerFailure = grouped.ExitCode == 1
                && IsExactMarkerFailure(grouped.StandardError.Span, marker);
            if (grouped.ExitCode != 0 && !exactMarkerFailure)
            {
                return TmuxCommandResultProjection.Remap(
                    grouped,
                    logicalArguments,
                    grouped.StandardOutput);
            }

            throw new TmuxCommandException(
                "tmux did not return a valid leading generation line.",
                grouped);
        }

        if (grouped.ExitCode == 1 && IsExactMarkerFailure(grouped.StandardError.Span, marker))
        {
            throw new StaleServerGenerationException(
                $"The tmux server generation changed from {GenerationText(expected)} to "
                + $"{actual.ProcessId.ToString(CultureInfo.InvariantCulture)}:"
                + $"{actual.StartTime.ToString(CultureInfo.InvariantCulture)}.",
                expected,
                actual);
        }

        return TmuxCommandResultProjection.Remap(grouped, logicalArguments, remainingOutput);
    }

    // The planner budgets the same encoded request used by dispatch. The
    // native connection owns its fixed-length marker; custom markers are an
    // internal test seam.
    internal const int MarkerLength = 46;

    // tmux scans the entire list for server-starting commands before the
    // guard runs. Bound requests must disable client-side server startup.
    //
    // A fence on the daemon's version, when there is one, follows the
    // generation test, so a replaced daemon is reported as such first.
    internal static TmuxCommandRequest CreateRequest(
        ServerGeneration expected,
        IReadOnlyList<IReadOnlyList<string>> commands,
        string marker,
        IReadOnlyList<string>? fence = null,
        bool reportGeneration = true,
        bool mayStopServer = false)
    {
        IReadOnlyList<IReadOnlyList<string>> generation = reportGeneration
            ? [["display-message", "-p", TmuxConnection.GenerationFormat]] : [];
        return TmuxCommandRequest.Group(preventServerStart: true, mayStopServer, [
            .. generation,
            Conditional(expected, marker),
            .. fence is null ? Array.Empty<IReadOnlyList<string>>() : [fence],
            .. commands]);
    }

    private static string GenerationText(ServerGeneration expected) =>
        $"{expected.ProcessId.ToString(CultureInfo.InvariantCulture)}:"
        + expected.StartTime.ToString(CultureInfo.InvariantCulture);

    private static string GenerationCondition(ServerGeneration expected) =>
        $"#{{==:{TmuxConnection.GenerationFormat},{GenerationText(expected)}}}";

    internal static IReadOnlyList<string> Conditional(ServerGeneration expected, string mismatchCommand)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mismatchCommand);
        return ["if-shell", "-F", GenerationCondition(expected), string.Empty, mismatchCommand];
    }

    private static bool TryStripGenerationPrefix(
        ReadOnlySpan<byte> standardOutput,
        out ServerGeneration generation,
        out byte[] remainingOutput)
    {
        int lineEnd = standardOutput.IndexOf((byte)'\n');
        if (lineEnd < 0)
        {
            generation = default;
            remainingOutput = [];
            return false;
        }

        ReadOnlySpan<byte> generationBytes = standardOutput[..lineEnd];
        if (!generationBytes.IsEmpty && generationBytes[^1] == '\r')
        {
            generationBytes = generationBytes[..^1];
        }

        try
        {
            generation = TmuxConnection.ParseGeneration(Encoding.UTF8.GetString(generationBytes));
        }
        catch (LibTmuxException)
        {
            generation = default;
            remainingOutput = [];
            return false;
        }

        remainingOutput = standardOutput[(lineEnd + 1)..].ToArray();
        return true;
    }

    private static bool IsExactMarkerFailure(ReadOnlySpan<byte> standardError, string marker)
    {
        byte[] expected = Encoding.UTF8.GetBytes($"unknown command: {marker}\n");
        return standardError.SequenceEqual(expected);
    }
}

internal static class TmuxCommandResultProjection
{
    internal static TmuxCommandResult Remap(
        TmuxCommandResult result,
        IReadOnlyList<string> logicalArguments,
        ReadOnlyMemory<byte> standardOutput) =>
        new(
            logicalArguments,
            result.ExitCode,
            standardOutput,
            result.StandardError,
            Utf8BackslashDecoder.ProjectOutputLines(standardOutput.Span),
            Utf8BackslashDecoder.ProjectErrorLines(result.StandardError.Span));
}
