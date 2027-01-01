using System.Globalization;

namespace LibTmux.Internal;

internal readonly record struct TmuxCreationReceipt(
    ServerGeneration Generation,
    SessionId SessionId,
    WindowId WindowId,
    PaneId PaneId,
    int WindowIndex)
{
    internal const string Format = TmuxConnection.GenerationFormat + "\t#{session_id}\t#{window_id}\t#{pane_id}\t#{window_index}";

    internal static TmuxCreationReceipt Parse(TmuxCommandResult result)
    {
        if (result.StandardOutputLines.Count != 1)
        {
            throw new TmuxCommandException("tmux did not report exactly one creation receipt.", result);
        }

        return Read(result.StandardOutputLines[0])
            ?? throw new TmuxCommandException("tmux reported a malformed creation receipt.", result);
    }

    /// <summary>Finds the receipt among lines a user's hook may have printed next to it.</summary>
    /// <param name="result">The answer to the command that creates something.</param>
    /// <param name="prefix">What that one command puts before its receipt.</param>
    /// <returns>The receipt, or null when there is none or nothing says which one is the command's.</returns>
    /// <remarks>
    /// A hook can print the format the command was given, prefix included, for
    /// another pane. A busy tmux can cut the command's own line short.
    /// </remarks>
    internal static TmuxCreationReceipt? Find(TmuxCommandResult result, string prefix)
    {
        TmuxCreationReceipt?[] receipts =
        [.. result.StandardOutputLines
            .Where(line => line.StartsWith(prefix, StringComparison.Ordinal))
            .Select(line => Read(line[prefix.Length..]))
            .Distinct()];
        return receipts is [{ } only] ? only : null;
    }

    private static TmuxCreationReceipt? Read(string line)
    {
        string[] fields = line.Split('\t');
        return fields.Length == 5
            && SessionId.TryParse(fields[1], out SessionId sessionId)
            && WindowId.TryParse(fields[2], out WindowId windowId)
            && PaneId.TryParse(fields[3], out PaneId paneId)
            && int.TryParse(fields[4], NumberStyles.None, CultureInfo.InvariantCulture, out int windowIndex)
                ? new TmuxCreationReceipt(TmuxConnection.ParseGeneration(fields[0]), sessionId, windowId, paneId, windowIndex)
                : null;
    }
}
