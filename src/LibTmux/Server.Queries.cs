using System.Linq.Expressions;
using System.Runtime.Versioning;

using LibTmux.Internal;
using LibTmux.Query;

namespace LibTmux;

// Reads listings that tmux narrows with -f before each row is rechecked.
public sealed partial class Server
{
    private const string ListClientsFilterCapability = "list_clients_filter";

    /// <summary>Queries live sessions using a portable predicate narrowed by tmux when possible.</summary>
    /// <param name="predicate">The session predicate to translate and evaluate.</param>
    /// <param name="cancellationToken">Cancels the tmux command and evaluation.</param>
    /// <returns>The matching sessions in tmux's listing order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="predicate" /> is null.</exception>
    /// <exception cref="UnsupportedQueryExpressionException">The predicate uses an unsupported expression.</exception>
    [UnsupportedOSPlatform("windows")]
    public Task<IReadOnlyList<Session>> QuerySessionsAsync(
        Expression<Func<Session, bool>> predicate,
        CancellationToken cancellationToken = default) =>
        QuerySessionsAsync(QueryExtensions.Translate(predicate), cancellationToken);

    /// <summary>Queries live sessions using a portable query document narrowed by tmux when possible.</summary>
    /// <param name="filter">The portable session predicate.</param>
    /// <param name="cancellationToken">Cancels the tmux command and evaluation.</param>
    /// <returns>The matching sessions in tmux's listing order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="filter" /> is null.</exception>
    /// <exception cref="ArgumentException">The filter target is not <see cref="QueryTarget.Session" />.</exception>
    [UnsupportedOSPlatform("windows")]
    public Task<IReadOnlyList<Session>> QuerySessionsAsync(
        QueryDocument filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return QueryAsync<Session>(new ListingRequest(QueryTarget.Session, Filter: filter), cancellationToken);
    }

    /// <summary>Queries live windows across all sessions using a portable predicate narrowed by tmux when possible.</summary>
    /// <param name="predicate">The window predicate to translate and evaluate.</param>
    /// <param name="cancellationToken">Cancels the tmux command and evaluation.</param>
    /// <returns>The matching windows in tmux's listing order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="predicate" /> is null.</exception>
    /// <exception cref="UnsupportedQueryExpressionException">The predicate uses an unsupported expression.</exception>
    [UnsupportedOSPlatform("windows")]
    public Task<IReadOnlyList<Window>> QueryWindowsAsync(
        Expression<Func<Window, bool>> predicate,
        CancellationToken cancellationToken = default) =>
        QueryWindowsAsync(QueryExtensions.Translate(predicate), cancellationToken);

    /// <summary>Queries live windows across all sessions using a portable query document narrowed by tmux when possible.</summary>
    /// <param name="filter">The portable window predicate.</param>
    /// <param name="cancellationToken">Cancels the tmux command and evaluation.</param>
    /// <returns>The matching windows in tmux's listing order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="filter" /> is null.</exception>
    /// <exception cref="ArgumentException">The filter target is not <see cref="QueryTarget.Window" />.</exception>
    [UnsupportedOSPlatform("windows")]
    public Task<IReadOnlyList<Window>> QueryWindowsAsync(
        QueryDocument filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return QueryAsync<Window>(new ListingRequest(QueryTarget.Window, Filter: filter), cancellationToken);
    }

    /// <summary>Queries live panes across all sessions using a portable predicate narrowed by tmux when possible.</summary>
    /// <param name="predicate">The pane predicate to translate and evaluate.</param>
    /// <param name="cancellationToken">Cancels the tmux command and evaluation.</param>
    /// <returns>The matching panes in tmux's listing order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="predicate" /> is null.</exception>
    /// <exception cref="UnsupportedQueryExpressionException">The predicate uses an unsupported expression.</exception>
    [UnsupportedOSPlatform("windows")]
    public Task<IReadOnlyList<Pane>> QueryPanesAsync(
        Expression<Func<Pane, bool>> predicate,
        CancellationToken cancellationToken = default) =>
        QueryPanesAsync(QueryExtensions.Translate(predicate), cancellationToken);

    /// <summary>Queries live panes across all sessions using a portable query document narrowed by tmux when possible.</summary>
    /// <param name="filter">The portable pane predicate.</param>
    /// <param name="cancellationToken">Cancels the tmux command and evaluation.</param>
    /// <returns>The matching panes in tmux's listing order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="filter" /> is null.</exception>
    /// <exception cref="ArgumentException">The filter target is not <see cref="QueryTarget.Pane" />.</exception>
    [UnsupportedOSPlatform("windows")]
    public Task<IReadOnlyList<Pane>> QueryPanesAsync(
        QueryDocument filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return QueryAsync<Pane>(new ListingRequest(QueryTarget.Pane, Filter: filter), cancellationToken);
    }

    /// <summary>Queries live attached clients using a portable predicate narrowed by tmux 3.4+ when possible.</summary>
    /// <param name="predicate">The client predicate to translate and evaluate.</param>
    /// <param name="cancellationToken">Cancels the tmux command and evaluation.</param>
    /// <returns>The matching clients in tmux's listing order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="predicate" /> is null.</exception>
    /// <exception cref="UnsupportedQueryExpressionException">The predicate uses an unsupported expression.</exception>
    [UnsupportedOSPlatform("windows")]
    public Task<IReadOnlyList<Client>> QueryClientsAsync(
        Expression<Func<Client, bool>> predicate,
        CancellationToken cancellationToken = default) =>
        QueryClientsAsync(QueryExtensions.Translate(predicate), cancellationToken);

    /// <summary>Queries live attached clients using a portable query document narrowed by tmux 3.4+ when possible.</summary>
    /// <param name="filter">The portable client predicate.</param>
    /// <param name="cancellationToken">Cancels the tmux command and evaluation.</param>
    /// <returns>The matching clients in tmux's listing order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="filter" /> is null.</exception>
    /// <exception cref="ArgumentException">The filter target is not <see cref="QueryTarget.Client" />.</exception>
    [UnsupportedOSPlatform("windows")]
    public Task<IReadOnlyList<Client>> QueryClientsAsync(
        QueryDocument filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return QueryAsync<Client>(new ListingRequest(QueryTarget.Client, Filter: filter), cancellationToken);
    }

    /// <summary>Lists the objects a request describes.</summary>
    /// <remarks>
    /// Downward relations acquire complete session subtrees. Linked-session
    /// predicates acquire all sessions before selecting matching placements.
    /// </remarks>
    [UnsupportedOSPlatform("windows")]
    internal async Task<IReadOnlyList<T>> QueryAsync<T>(
        ListingRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.Validate();
        Func<T, bool> keep = request.Filter is null
            ? static _ => true
            : QueryInterpreter.CompileEntity<T>(request.Filter, cancellationToken);
        string? typed = request.Filter is null ? null : TmuxFilterRenderer.Superset(request.Filter);
        string? screen = request.Screen?.Render();
        string? raw = request.Unsafe?.Value;
        if (raw is not null && (typed is not null || screen is not null))
        {
            TmuxFilterRenderer.RequireSingleExpression(raw);
        }

        Server owner = await ListingOwnerAsync(cancellationToken).ConfigureAwait(false);
        string? narrowed = And(screen, And(raw, typed));
        if (request.Target == QueryTarget.Client)
        {
            IReadOnlyList<Client> clients = await owner
                .ReadClientsAsync(owner.ClientFilterArguments(narrowed, request.Unsafe), cancellationToken)
                .ConfigureAwait(false);
            return [.. clients.Cast<T>().Where(keep)];
        }

        SnapshotDepth required = request.Filter?.RequiredSnapshotDepth ?? SnapshotDepth.Server;
        bool graph = request.Filter is { } document && UsesRelation(document.Predicate);
        if (!graph && required <= ListedDepth(request.Target))
        {
            string? effectiveNarrowed = request.WindowIndex is not null && request.Window is { } windowId
                ? And(narrowed, $"#{{==:#{{window_id}},{windowId}}}")
                : narrowed;
            IReadOnlyList<T> listed = await owner.ListAsync<T>(request, effectiveNarrowed, cancellationToken)
                .ConfigureAwait(false);
            return [.. listed.Where(keep)];
        }

        // A linked-session relation can leave the requested session subtree.
        // Capture that graph in full, then restrict result membership locally.
        bool linked = request.Filter is { } linkedDocument
            && UsesRelation(linkedDocument.Predicate, "window_linked_sessions");
        string? scope = !linked && request.Session is { } session ? $"#{{==:#{{session_id}},{session}}}" : null;
        string? lifted = linked || request.Target == QueryTarget.Pane ? null : Lift(typed, request.Target);
        if (lifted is not null)
        {
            // tmux runs a relation filter's window and pane loops for every row
            // it filters. Run them once per session, then capture only the
            // sessions kept, by an identifier test each row answers at once.
            IReadOnlyList<Session> matched = await owner
                .ListAsync<Session>(new ListingRequest(QueryTarget.Session), And(scope, lifted), cancellationToken)
                .ConfigureAwait(false);
            if (matched.Count == 0)
            {
                return [];
            }

            scope = TmuxFilterRenderer.ScopeTo(
                "session_id",
                [.. matched.Select(found => found.Id.ToString())],
                And(scope, lifted));
        }

        // Scoped by identifiers that never change, so the capture's separate
        // list commands can disagree only if a session ends between them.
        Server captured = await owner
            .CaptureSnapshotAsync(required, TimeProvider.System, scope, cancellationToken)
            .ConfigureAwait(false);
        // A window-id pane target selects one placement, not every linked
        // placement. Keep the original listing's keys and its native filters.
        string? membershipFilter = And(screen, raw);
        HashSet<string>? kept = membershipFilter is null && request.Window is null
            ? null
            : [.. (await owner.ListAsync<T>(request, membershipFilter, cancellationToken).ConfigureAwait(false)).Select(Key)];
        IEnumerable<T> candidates = request.Target switch
        {
            QueryTarget.Session => captured.Sessions.Cast<T>(),
            QueryTarget.Window => captured.Windows
                .Where(window => request.Session is null || window.Edge.SessionId == request.Session)
                .Cast<T>(),
            QueryTarget.Pane => captured.Panes
                .Where(pane => (request.Session is null || pane.Window.Edge.SessionId == request.Session)
                    && (request.Window is null || pane.Window.Id == request.Window)
                    && (request.WindowIndex is null || pane.Window.Edge.WindowIndex == request.WindowIndex))
                .Cast<T>(),
            _ => throw new InvalidOperationException($"A {request.Target} listing has no relations to capture."),
        };
        return [.. candidates.Where(candidate => kept is null || kept.Contains(Key(candidate))).Where(keep)];
    }

    [UnsupportedOSPlatform("windows")]
    private async Task<IReadOnlyList<T>> ListAsync<T>(
        ListingRequest request,
        string? filter,
        CancellationToken cancellationToken)
    {
        (string command, string[] arguments) = ListCommand(request);
        IReadOnlyList<IReadOnlyDictionary<string, string?>> rows = await RelationReader
            .ListAsync(this, command, filter is null ? arguments : [.. arguments, "-f", filter], cancellationToken)
            .ConfigureAwait(false);
        return [.. rows.Select(row => Materialize<T>(this, request.Target, row))];
    }

    [UnsupportedOSPlatform("windows")]
    private static string Key<T>(T item) => item switch
    {
        Session session => session.Id.ToString(),
        Window window => $"{window.Edge.SessionId}:{window.Edge.WindowIndex}:{window.Id}",
        Pane pane => $"{pane.Window.EntityKey}:{pane.Id}",
        _ => throw new InvalidOperationException($"A {typeof(T).Name} has no listing key."),
    };

    private static (string Command, string[] Arguments) ListCommand(ListingRequest request) =>
        (request.Target, request.Session, request.Window, request.WindowIndex) switch
        {
            (QueryTarget.Session, _, _, _) => ("list-sessions", []),
            (QueryTarget.Window, { } session, _, _) => ("list-windows", ["-t", session.ToString()]),
            (QueryTarget.Window, _, _, _) => ("list-windows", ["-a"]),
            (_, { } session, { }, { } index) => ("list-panes", ["-t", TmuxTarget.In(session, index).Value]),
            (_, { } session, { } window, null) => ("list-panes", ["-t", TmuxTarget.In(session, window).Value]),
            (_, _, { } window, _) => ("list-panes", ["-t", window.ToString()]),
            (_, { } session, _, _) => ("list-panes", ["-s", "-t", session.ToString()]),
            _ => ("list-panes", ["-a"]),
        };

    // list-clients gained -f in tmux 3.4. Older tmux leaves a typed filter to
    // the recheck; a raw filter has no local meaning, so nothing is sent.
    private string[] ClientFilterArguments(string? filter, UnsafeTmuxFilter? unsafeFilter)
    {
        if (filter is null)
        {
            return [];
        }

        if (Supports(ListClientsFilterCapability))
        {
            return ["-f", filter];
        }

        return unsafeFilter is null
            ? []
            : throw new TmuxVersionTooLowException(
                "Filtering clients in tmux requires tmux 3.4.",
                TmuxVersion.Parse("3.4"),
                Version ?? default,
                TmuxDispatchState.NotDispatched,
                command: "list-clients");
    }

    [UnsupportedOSPlatform("windows")]
    private static T Materialize<T>(Server owner, QueryTarget target, IReadOnlyDictionary<string, string?> row) =>
        target switch
        {
            QueryTarget.Session => (T)(object)RelationReader.ToSession(owner, row),
            QueryTarget.Window => (T)(object)RelationReader.ToWindow(owner, row),
            _ => (T)(object)RelationReader.ToPane(owner, row),
        };

    private static SnapshotDepth ListedDepth(QueryTarget target) => target switch
    {
        QueryTarget.Window => SnapshotDepth.Windows,
        QueryTarget.Pane => SnapshotDepth.Panes,
        _ => SnapshotDepth.Sessions,
    };

    private static bool UsesRelation(QueryNode node, string? wireName = null) => node switch
    {
        FieldNode field => QueryFieldCatalog.IsRelation(field.WireName)
            && (wireName is null || field.WireName == wireName),
        AndNode and => and.Operands.Any(operand => UsesRelation(operand, wireName)),
        OrNode or => or.Operands.Any(operand => UsesRelation(operand, wireName)),
        NotNode not => UsesRelation(not.Operand, wireName),
        ComparisonNode comparison => UsesRelation(comparison.Left, wireName) || UsesRelation(comparison.Right, wireName),
        StringNode text => UsesRelation(text.Left, wireName) || UsesRelation(text.Right, wireName),
        RegexNode regex => UsesRelation(regex.Input, wireName),
        QuantifierNode quantifier => UsesRelation(quantifier.Relation, wireName) || UsesRelation(quantifier.Predicate, wireName),
        RelatedNode related => UsesRelation(related.Relation, wireName) || UsesRelation(related.Predicate, wireName),
        _ => false,
    };

    // A session keeps its subtree when one of its windows matches.
    private static string? Lift(string? filter, QueryTarget target) =>
        filter is not null && target == QueryTarget.Window ? $"#{{W:#{{?{filter},1,}}}}" : filter;

    private static string? And(string? left, string? right) =>
        left is null ? right : right is null ? left : $"#{{&&:{left},{right}}}";
}
