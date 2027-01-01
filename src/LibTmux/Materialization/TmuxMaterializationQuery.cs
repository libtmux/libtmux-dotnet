using System.Globalization;
using System.Runtime.Versioning;

namespace LibTmux.Internal;

/// <summary>
/// Runs one tmux read and materializes its framed rows.
/// </summary>
/// <remarks>
/// A listing enumerates children; a single-target read asks tmux to resolve
/// one identifier. Both render the same projection, so a row means the same
/// thing whichever produced it.
/// </remarks>
internal sealed class MaterializationQuery
{
    private const int Readings = 5;
    private readonly MaterializationContext _context;

    internal MaterializationQuery(MaterializationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    /// <summary>Fetches every row one tmux list command reports.</summary>
    /// <param name="listCommand">A tmux <c>list-*</c> subcommand.</param>
    /// <param name="extraArguments">Arguments appended before <c>-F</c>.</param>
    /// <param name="cancellationToken">Cancels the tmux command.</param>
    /// <returns>One decoded field dictionary per row.</returns>
    [UnsupportedOSPlatform("windows")]
    internal async Task<IReadOnlyList<IReadOnlyDictionary<string, string?>>> FetchAsync(
        string listCommand,
        IEnumerable<string>? extraArguments = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(listCommand);
        FormatProjection projection = CreateProjection(listCommand);
        string[] arguments =
        [
            listCommand,
            .. extraArguments ?? [],
            "-F",
            projection.Template,
        ];

        return await ExecuteAsync(listCommand, arguments, cancellationToken)
            .ConfigureAwait(false);
    }

    [UnsupportedOSPlatform("windows")]
    internal Task<MaterializedQueryRows> FetchMarkedAsync(
        string listCommand,
        IEnumerable<string>? extraArguments,
        string predicateFormat,
        CancellationToken cancellationToken)
    {
        FormatProjection projection = FormatProjection.Create(
            listCommand,
            _context.TmuxVersion,
            LeaveOutOwnClient(predicateFormat, _context.Server.Connection?.OwnClient));
        string[] arguments = [listCommand, .. extraArguments ?? [], "-F", projection.Template];
        return ExecuteAsync(projection, arguments, cancellationToken);
    }

    /// <summary>Fetches the row for exactly one tmux entity.</summary>
    /// <param name="listCommand">The <c>list-*</c> subcommand naming the projection.</param>
    /// <param name="idWireName">The format token identifying the entity.</param>
    /// <param name="identifier">The entity's tmux identifier.</param>
    /// <param name="inSession">The entity scoped to one session, tried first.</param>
    /// <param name="cancellationToken">Cancels the tmux commands.</param>
    /// <returns>The row, or null when tmux no longer has the entity.</returns>
    /// <remarks>
    /// This costs one command whatever the server holds, where a listing costs
    /// one row per entity on it. Reading the scoped target first keeps a
    /// refreshed handle in the session its predecessor was read in; the bare
    /// identifier still answers when the entity has left that session.
    /// <para>
    /// The server's own fields resolve whether or not the target does, so a
    /// stale generation is rejected before absence is reported.
    /// </para>
    /// </remarks>
    [UnsupportedOSPlatform("windows")]
    internal async Task<IReadOnlyDictionary<string, string?>?> FetchOneAsync(
        string listCommand,
        string idWireName,
        string identifier,
        TmuxTarget? inSession = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(listCommand);
        ArgumentException.ThrowIfNullOrWhiteSpace(idWireName);
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        if (inSession is TmuxTarget scoped)
        {
            IReadOnlyDictionary<string, string?>? row = await ReadAsync(
                    listCommand,
                    idWireName,
                    identifier,
                    scoped,
                    cancellationToken)
                .ConfigureAwait(false);
            if (row is not null)
            {
                return row;
            }
        }

        return await ReadAsync(
                listCommand,
                idWireName,
                identifier,
                new TmuxTarget(identifier),
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Fetches the row of one target and ignores what a user's hook adds to the answer.</summary>
    /// <param name="dispatcher">Sends the command.</param>
    /// <param name="listCommand">The <c>list-*</c> subcommand naming the projection.</param>
    /// <param name="target">The tmux identifier to read.</param>
    /// <param name="cancellationToken">Cancels the tmux command.</param>
    /// <returns>The row, whose fields are empty when tmux no longer has the target.</returns>
    /// <remarks>
    /// tmux prints what an <c>after-display-message</c> hook prints with the
    /// command's own output and exits with the hook's failure. The row is
    /// found by the separators it is framed in, and a complete row is the
    /// answer whatever the exit code is.
    /// </remarks>
    [UnsupportedOSPlatform("windows")]
    internal async Task<IReadOnlyDictionary<string, string?>> FetchAmongHooksAsync(
        TmuxCommandDispatcher dispatcher,
        string listCommand,
        string target,
        CancellationToken cancellationToken)
    {
        FormatProjection projection = CreateProjection(listCommand);
        for (int reading = 1; ; reading++)
        {
            TmuxCommandResult result = await dispatcher
                .ExecuteAsync(
                    ["display-message", "-p", "-t", target, FormatProjection.RowSeparator + projection.Template],
                    cancellationToken)
                .ConfigureAwait(false);
            ReadOnlyMemory<byte> row = SeparatedRowFramer.FindRow(result.StandardOutput, projection);
            if (!row.IsEmpty)
            {
                return Materializer.MaterializeFormatFields(_context, row.Span, projection, out _)[0];
            }

            // A busy tmux can cut a row short, and is asked again.
            TmuxCommandFailure.ThrowIfFailed(result, "display-message");
            if (reading == Readings)
            {
                throw new TmuxProtocolException("tmux did not report a complete row.", TmuxDispatchState.Dispatched);
            }
        }
    }

    [UnsupportedOSPlatform("windows")]
    internal Task<IReadOnlyDictionary<string, string?>?> FetchSessionByExactNameAsync(
        string exactName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exactName);
        // display-message expects a pane target, so an exact session name
        // needs the trailing ':' terminator or tmux looks for a window name.
        return ReadAsync(
            "list-sessions",
            "session_name",
            exactName,
            new TmuxTarget($"={exactName}:"),
            cancellationToken);
    }

    [UnsupportedOSPlatform("windows")]
    private async Task<IReadOnlyDictionary<string, string?>?> ReadAsync(
        string listCommand,
        string idWireName,
        string identifier,
        TmuxTarget target,
        CancellationToken cancellationToken)
    {
        FormatProjection projection = CreateProjection(listCommand);
        string[] arguments = ["display-message", "-p", "-t", target.Value, projection.Template];

        IReadOnlyList<IReadOnlyDictionary<string, string?>> rows =
            await ExecuteAsync(listCommand, arguments, cancellationToken).ConfigureAwait(false);
        if (rows.Count != 1)
        {
            throw new TmuxTransportException(
                $"tmux answered a single-target read with {rows.Count} rows.",
                arguments);
        }

        // display-message declares its target CMD_FIND_CANFAIL and exits zero on
        // one it cannot resolve: an unresolvable target leaves every entity
        // field empty, and one that resolves only in part answers with its
        // session's current window or pane. The identifier separates both.
        return rows[0].TryGetValue(idWireName, out string? id)
            && string.Equals(id, identifier, StringComparison.Ordinal)
                ? rows[0]
                : null;
    }

    // The control client the library keeps on the server is attached, so tmux
    // lists it and counts it in its session's attached total. A caller asking
    // who is attached means someone else, so the listing leaves it out and the
    // count does not include it.
    private static string LeaveOutOwnClient(string predicateFormat, OwnControlClient? own) =>
        predicateFormat.Replace(
            LibTmux.Query.QuerySourcePlanner.OwnAttachedPlaceholder,
            own is null ? "0" : $"#{{?#{{==:#{{session_id}},{own.SessionId}}},1,0}}",
            StringComparison.Ordinal);

    private static MaterializedQueryRows LeaveOutOwnClient(
        OwnControlClient? own,
        string listCommand,
        IReadOnlyList<IReadOnlyDictionary<string, string?>> fields,
        IReadOnlyList<bool>? matches)
    {
        if (own is null)
        {
            return new MaterializedQueryRows(fields, matches);
        }

        List<IReadOnlyDictionary<string, string?>> kept = [];
        List<bool>? keptMatches = matches is null ? null : [];
        for (int index = 0; index < fields.Count; index++)
        {
            IReadOnlyDictionary<string, string?> row = fields[index];
            if (listCommand == "list-clients"
                && row.TryGetValue("client_name", out string? name)
                && string.Equals(name, own.Name, StringComparison.Ordinal))
            {
                continue;
            }

            kept.Add(WithoutOwnAttachment(row, own));
            keptMatches?.Add(matches![index]);
        }

        return new MaterializedQueryRows(kept, keptMatches);
    }

    private static IReadOnlyDictionary<string, string?> WithoutOwnAttachment(
        IReadOnlyDictionary<string, string?> row,
        OwnControlClient own)
    {
        if (!row.TryGetValue("session_id", out string? sessionId)
            || !string.Equals(sessionId, own.SessionId, StringComparison.Ordinal)
            || !row.TryGetValue("session_attached", out string? attached)
            || !int.TryParse(attached, NumberStyles.None, CultureInfo.InvariantCulture, out int count)
            || count == 0)
        {
            return row;
        }

        var adjusted = new Dictionary<string, string?>(row, StringComparer.Ordinal)
        {
            ["session_attached"] = (count - 1).ToString(CultureInfo.InvariantCulture),
        };
        return adjusted;
    }

    private FormatProjection CreateProjection(string listCommand) =>
        FormatProjection.Create(listCommand, _context.TmuxVersion);

    [UnsupportedOSPlatform("windows")]
    private async Task<IReadOnlyList<IReadOnlyDictionary<string, string?>>> ExecuteAsync(
        string listCommand,
        string[] arguments,
        CancellationToken cancellationToken) =>
        (await ExecuteAsync(CreateProjection(listCommand), arguments, cancellationToken).ConfigureAwait(false)).Fields;

    [UnsupportedOSPlatform("windows")]
    private async Task<MaterializedQueryRows> ExecuteAsync(
        FormatProjection projection,
        string[] arguments,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Reading Generation first rejects an unmaterialized server before a
        // command is ever dispatched.
        ServerGeneration generation = _context.Generation;
        TmuxConnection connection = _context.Server.Connection
            ?? throw new InvalidOperationException(
                "The server has no connection; connect before querying.");
        TmuxCommandResult result = await connection
            .CreateEntityDispatcher(generation)
            .ExecuteAsync(arguments, cancellationToken)
            .ConfigureAwait(false);
        TmuxCommandFailure.ThrowIfFailed(result, arguments[0]);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<IReadOnlyDictionary<string, string?>> fields = Materializer.MaterializeFormatFields(
                _context, result.StandardOutput.Span, projection, out IReadOnlyList<bool>? matches);
            cancellationToken.ThrowIfCancellationRequested();
            return LeaveOutOwnClient(connection.OwnClient, projection.ListCommand, fields, matches);
        }
        catch (InvalidDataException error)
        {
            throw new TmuxTransportException(
                $"tmux returned an undecodable {projection.ListCommand} projection.",
                arguments,
                error);
        }
    }
}

internal sealed record MaterializedQueryRows(
    IReadOnlyList<IReadOnlyDictionary<string, string?>> Fields,
    IReadOnlyList<bool>? Matches);
