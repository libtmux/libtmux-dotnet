using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Text.RegularExpressions;

namespace LibTmux.Query;

/// <summary>Translates, compiles, and applies declarative query predicates.</summary>
/// <remarks>
/// The same predicate translates to the portable document and compiles to an
/// in-memory delegate, so its stored form and local interpretation share one
/// meaning.
/// </remarks>
public static class QueryExtensions
{
    /// <summary>Translates an expression into a wire document.</summary>
    /// <typeparam name="T">The filtered element type.</typeparam>
    /// <param name="predicate">The predicate to translate.</param>
    /// <returns>The translated document.</returns>
    /// <exception cref="UnsupportedQueryExpressionException">
    /// The expression contains a node the query vocabulary does not cover.
    /// </exception>
    public static QueryDocument Translate<T>(Expression<Func<T, bool>> predicate) =>
        QueryTranslator.Translate(predicate);

    /// <summary>Plans an explicit query against the supplied daemon version without I/O.</summary>
    /// <typeparam name="T">The native Session, Window, or Pane type.</typeparam>
    /// <param name="document">The portable predicate.</param>
    /// <param name="daemonVersion">The daemon version observed by Server.InspectAsync.</param>
    /// <param name="pushdown">Whether predicates may execute inside tmux.</param>
    /// <returns>An immutable, reusable execution plan.</returns>
    public static QueryPlan<T> Plan<T>(
        this QueryDocument document,
        TmuxVersion daemonVersion,
        QueryPushdown pushdown = QueryPushdown.Auto) =>
        new(document, daemonVersion, pushdown);

    /// <summary>Compiles a session query document without reflection.</summary>
    /// <param name="document">The session query document.</param>
    /// <param name="cancellationToken">Stops evaluation between predicate nodes.</param>
    /// <returns>The compiled predicate.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document" /> is null.</exception>
    /// <exception cref="UnsupportedQueryExpressionException">The document target is not <see cref="QueryTarget.Session" /> or contains an unsupported node.</exception>
    public static Func<Session, bool> CompileSession(
        this QueryDocument document,
        CancellationToken cancellationToken = default) =>
        QueryInterpreter.CompileEntity<Session>(document, cancellationToken);

    /// <summary>Compiles a window query document without reflection.</summary>
    /// <param name="document">The window query document.</param>
    /// <param name="cancellationToken">Stops evaluation between predicate nodes.</param>
    /// <returns>The compiled predicate.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document" /> is null.</exception>
    /// <exception cref="UnsupportedQueryExpressionException">The document target is not <see cref="QueryTarget.Window" /> or contains an unsupported node.</exception>
    public static Func<Window, bool> CompileWindow(
        this QueryDocument document,
        CancellationToken cancellationToken = default) =>
        QueryInterpreter.CompileEntity<Window>(document, cancellationToken);

    /// <summary>Compiles a pane query document without reflection.</summary>
    /// <param name="document">The pane query document.</param>
    /// <param name="cancellationToken">Stops evaluation between predicate nodes.</param>
    /// <returns>The compiled predicate.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document" /> is null.</exception>
    /// <exception cref="UnsupportedQueryExpressionException">The document target is not <see cref="QueryTarget.Pane" /> or contains an unsupported node.</exception>
    public static Func<Pane, bool> CompilePane(
        this QueryDocument document,
        CancellationToken cancellationToken = default) =>
        QueryInterpreter.CompileEntity<Pane>(document, cancellationToken);

    /// <summary>Compiles a client query document without reflection.</summary>
    /// <param name="document">The client query document.</param>
    /// <param name="cancellationToken">Stops evaluation between predicate nodes.</param>
    /// <returns>The compiled predicate.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document" /> is null.</exception>
    /// <exception cref="UnsupportedQueryExpressionException">The document target is not <see cref="QueryTarget.Client" /> or contains an unsupported node.</exception>
    public static Func<Client, bool> CompileClient(
        this QueryDocument document,
        CancellationToken cancellationToken = default) =>
        QueryInterpreter.CompileEntity<Client>(document, cancellationToken);

    /// <summary>Filters a session snapshot without reflection.</summary>
    /// <param name="source">The captured sessions.</param>
    /// <param name="predicate">The predicate to translate and apply.</param>
    /// <returns>The matching sessions.</returns>
    public static IReadOnlyList<Session> Matching(
        this IEnumerable<Session> source,
        Expression<Func<Session, bool>> predicate) =>
        source.Matching(Translate(predicate));

    /// <summary>Filters a session snapshot with a translated document without reflection.</summary>
    /// <param name="source">The captured sessions.</param>
    /// <param name="document">The translated session document.</param>
    /// <returns>The matching sessions.</returns>
    public static IReadOnlyList<Session> Matching(
        this IEnumerable<Session> source,
        QueryDocument document) =>
        source.Matching(document, CancellationToken.None);

    /// <summary>Filters a session snapshot with a cancellable translated document without reflection.</summary>
    /// <param name="source">The captured sessions.</param>
    /// <param name="document">The translated session document.</param>
    /// <param name="cancellationToken">Stops enumeration and predicate evaluation.</param>
    /// <returns>The matching sessions.</returns>
    /// <remarks>
    /// Cancellation is observed between source elements and predicate nodes. A
    /// regex already running may take up to its one-second match timeout to stop.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="source" /> or <paramref name="document" /> is null.</exception>
    /// <exception cref="UnsupportedQueryExpressionException">The document target is not <see cref="QueryTarget.Session" /> or contains an unsupported node.</exception>
    public static IReadOnlyList<Session> Matching(
        this IEnumerable<Session> source,
        QueryDocument document,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        return MatchingCompiled(source, document.CompileSession(cancellationToken), cancellationToken);
    }

    /// <summary>Filters a window snapshot without reflection.</summary>
    /// <param name="source">The captured windows.</param>
    /// <param name="predicate">The predicate to translate and apply.</param>
    /// <returns>The matching windows.</returns>
    public static IReadOnlyList<Window> Matching(
        this IEnumerable<Window> source,
        Expression<Func<Window, bool>> predicate) =>
        source.Matching(Translate(predicate));

    /// <summary>Filters a window snapshot with a translated document without reflection.</summary>
    /// <param name="source">The captured windows.</param>
    /// <param name="document">The translated window document.</param>
    /// <returns>The matching windows.</returns>
    public static IReadOnlyList<Window> Matching(
        this IEnumerable<Window> source,
        QueryDocument document) =>
        source.Matching(document, CancellationToken.None);

    /// <summary>Filters a window snapshot with a cancellable translated document without reflection.</summary>
    /// <param name="source">The captured windows.</param>
    /// <param name="document">The translated window document.</param>
    /// <param name="cancellationToken">Stops enumeration and predicate evaluation.</param>
    /// <returns>The matching windows.</returns>
    /// <remarks>
    /// Cancellation is observed between source elements and predicate nodes. A
    /// regex already running may take up to its one-second match timeout to stop.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="source" /> or <paramref name="document" /> is null.</exception>
    /// <exception cref="UnsupportedQueryExpressionException">The document target is not <see cref="QueryTarget.Window" /> or contains an unsupported node.</exception>
    public static IReadOnlyList<Window> Matching(
        this IEnumerable<Window> source,
        QueryDocument document,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        return MatchingCompiled(source, document.CompileWindow(cancellationToken), cancellationToken);
    }

    /// <summary>Filters a pane snapshot without reflection.</summary>
    /// <param name="source">The captured panes.</param>
    /// <param name="predicate">The predicate to translate and apply.</param>
    /// <returns>The matching panes.</returns>
    public static IReadOnlyList<Pane> Matching(
        this IEnumerable<Pane> source,
        Expression<Func<Pane, bool>> predicate) =>
        source.Matching(Translate(predicate));

    /// <summary>Filters a pane snapshot with a translated document without reflection.</summary>
    /// <param name="source">The captured panes.</param>
    /// <param name="document">The translated pane document.</param>
    /// <returns>The matching panes.</returns>
    public static IReadOnlyList<Pane> Matching(
        this IEnumerable<Pane> source,
        QueryDocument document) =>
        source.Matching(document, CancellationToken.None);

    /// <summary>Filters a pane snapshot with a cancellable translated document without reflection.</summary>
    /// <param name="source">The captured panes.</param>
    /// <param name="document">The translated pane document.</param>
    /// <param name="cancellationToken">Stops enumeration and predicate evaluation.</param>
    /// <returns>The matching panes.</returns>
    /// <remarks>
    /// Cancellation is observed between source elements and predicate nodes. A
    /// regex already running may take up to its one-second match timeout to stop.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="source" /> or <paramref name="document" /> is null.</exception>
    /// <exception cref="UnsupportedQueryExpressionException">The document target is not <see cref="QueryTarget.Pane" /> or contains an unsupported node.</exception>
    public static IReadOnlyList<Pane> Matching(
        this IEnumerable<Pane> source,
        QueryDocument document,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        return MatchingCompiled(source, document.CompilePane(cancellationToken), cancellationToken);
    }

    /// <summary>Filters a client snapshot without reflection.</summary>
    /// <param name="source">The captured clients.</param>
    /// <param name="predicate">The predicate to translate and apply.</param>
    /// <returns>The matching clients.</returns>
    public static IReadOnlyList<Client> Matching(
        this IEnumerable<Client> source,
        Expression<Func<Client, bool>> predicate) =>
        source.Matching(Translate(predicate));

    /// <summary>Filters a client snapshot with a translated document without reflection.</summary>
    /// <param name="source">The captured clients.</param>
    /// <param name="document">The translated client document.</param>
    /// <returns>The matching clients.</returns>
    public static IReadOnlyList<Client> Matching(
        this IEnumerable<Client> source,
        QueryDocument document) =>
        source.Matching(document, CancellationToken.None);

    /// <summary>Filters a client snapshot with a cancellable translated document without reflection.</summary>
    /// <param name="source">The captured clients.</param>
    /// <param name="document">The translated client document.</param>
    /// <param name="cancellationToken">Stops enumeration and predicate evaluation.</param>
    /// <returns>The matching clients.</returns>
    /// <remarks>
    /// Cancellation is observed between source elements and predicate nodes. A
    /// regex already running may take up to its one-second match timeout to stop.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="source" /> or <paramref name="document" /> is null.</exception>
    /// <exception cref="UnsupportedQueryExpressionException">The document target is not <see cref="QueryTarget.Client" /> or contains an unsupported node.</exception>
    public static IReadOnlyList<Client> Matching(
        this IEnumerable<Client> source,
        QueryDocument document,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        return MatchingCompiled(source, document.CompileClient(cancellationToken), cancellationToken);
    }

    /// <summary>Compiles a document into an in-memory predicate.</summary>
    /// <typeparam name="T">The filtered element type.</typeparam>
    /// <param name="document">The translated document.</param>
    /// <returns>The compiled predicate.</returns>
    [RequiresUnreferencedCode(QueryInterpreter.TrimmingMessage)]
    public static Func<T, bool> Compile<T>(this QueryDocument document) =>
        QueryInterpreter.Compile<T>(document);

    /// <summary>Filters a snapshot with a declarative predicate.</summary>
    /// <typeparam name="T">The filtered element type.</typeparam>
    /// <param name="source">The captured elements.</param>
    /// <param name="predicate">The predicate to translate and apply.</param>
    /// <returns>The matching elements.</returns>
    [RequiresUnreferencedCode(QueryInterpreter.TrimmingMessage)]
    public static IReadOnlyList<T> Matching<T>(
        this IEnumerable<T> source,
        Expression<Func<T, bool>> predicate) =>
        source.Matching(Translate(predicate));

    /// <summary>Filters a snapshot with an already translated document.</summary>
    /// <typeparam name="T">The filtered element type.</typeparam>
    /// <param name="source">The captured elements.</param>
    /// <param name="document">The translated document.</param>
    /// <returns>The matching elements.</returns>
    [RequiresUnreferencedCode(QueryInterpreter.TrimmingMessage)]
    public static IReadOnlyList<T> Matching<T>(
        this IEnumerable<T> source,
        QueryDocument document)
    {
        ArgumentNullException.ThrowIfNull(source);
        Func<T, bool> compiled = document.Compile<T>();
        return [.. source.Where(compiled)];
    }

    /// <summary>Filters a snapshot with a cancellable translated document.</summary>
    /// <typeparam name="T">The filtered element type.</typeparam>
    /// <param name="source">The captured elements.</param>
    /// <param name="document">The translated document.</param>
    /// <param name="cancellationToken">Stops enumeration and predicate evaluation.</param>
    /// <returns>The matching elements.</returns>
    /// <remarks>
    /// Cancellation is observed between source elements and predicate nodes. A
    /// regex already running may take up to its one-second match timeout to stop.
    /// </remarks>
    [RequiresUnreferencedCode(QueryInterpreter.TrimmingMessage)]
    public static IReadOnlyList<T> Matching<T>(
        this IEnumerable<T> source,
        QueryDocument document,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        Func<T, bool> compiled = QueryInterpreter.Compile<T>(document, cancellationToken);
        return MatchingCompiled(source, compiled, cancellationToken);
    }

    private static List<T> MatchingCompiled<T>(
        IEnumerable<T> source,
        Func<T, bool> compiled,
        CancellationToken cancellationToken)
    {
        List<T> matched = [];
        using IEnumerator<T> enumerator = source.GetEnumerator();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!enumerator.MoveNext())
            {
                return matched;
            }

            bool accepted;
            try
            {
                accepted = compiled(enumerator.Current);
            }
            catch (RegexMatchTimeoutException) when (cancellationToken.IsCancellationRequested)
            {
                cancellationToken.ThrowIfCancellationRequested();
                throw;
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (accepted)
            {
                matched.Add(enumerator.Current);
            }
        }
    }
}
