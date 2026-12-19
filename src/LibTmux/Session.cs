namespace LibTmux;

/// <summary>Represents an immutable session handle and snapshot.</summary>
/// <remarks>
/// <para>
/// Thread-safe: every handle is immutable once constructed, and mutating calls
/// return a replacement handle instead of mutating this instance.
/// </para>
/// <para>
/// Reading properties such as <see cref="Id" />, <see cref="Name" />, or
/// <see cref="Attached" /> reads the captured snapshot locally without calling
/// tmux; call <see cref="RefreshAsync" /> to observe current state. Equality
/// compares server generation and <see cref="SessionId" />. The library's own
/// control client is excluded from <see cref="Attached" />.
/// </para>
/// <para>
/// <see cref="FromEnvironmentAsync" /> resolves through the current pane ID
/// rather than the frozen session ID inside <c>TMUX</c>.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// Session session = await server.CreateSessionAsync("build", ct);
/// Window window = await session.CreateWindowAsync("tests", ct);
/// IReadOnlyList&lt;Window&gt; matches = await session.QueryWindowsAsync(
///     w =&gt; w.Name.StartsWith("test", StringComparison.Ordinal), ct);
/// </code>
/// </example>
public sealed partial class Session
{
}
