namespace LibTmux;

/// <summary>Represents an immutable server handle and snapshot.</summary>
/// <remarks>
/// <para>
/// Thread-safe: every handle is immutable once constructed, and mutating calls
/// return a replacement handle instead of mutating this instance.
/// </para>
/// <para>
/// A handle targets one socket defined by <see cref="ServerConnectionOptions" />.
/// Two handles for the same endpoint compare equal and hash alike. Disposing an
/// <see cref="OwnedServerScope" /> stops the server; dropping a <see cref="Server" />
/// handle does not. Connected handles bind to the discovered
/// <see cref="ServerGeneration" /> so stale handles throw
/// <see cref="StaleServerGenerationException" /> after a daemon restart.
/// <see cref="ConnectAsync(CancellationToken)" /> never starts a server.
/// </para>
/// <para>
/// Key entry points: <see cref="CreateOwnedAsync" />, <see cref="ConnectAsync(CancellationToken)" />,
/// <see cref="FromEnvironment" />, <see cref="FindSessionAsync(string, CancellationToken)" />,
/// <see cref="QuerySessionsAsync(System.Linq.Expressions.Expression{Func{Session, bool}}, CancellationToken)" />,
/// <see cref="Chain" />, and <see cref="EnterControlModeAsync(string, CancellationToken)" />.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// await using OwnedServerScope owned = await Server.CreateOwnedAsync(
///     new ServerConnectionOptions { SocketName = "demo" }, ct);
/// Session session = await owned.Value.CreateSessionAsync("build", ct);
/// Session? found = await owned.Value.FindSessionAsync("build", ct);
/// </code>
/// </example>
public sealed partial class Server
{
}
