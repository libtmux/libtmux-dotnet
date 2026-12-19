namespace LibTmux;

/// <summary>A live tmux control client.</summary>
/// <remarks>
/// <para>
/// One-shot commands start a tmux client, run one thing, and exit. A control
/// session keeps one client for as long as it is held, which is what makes
/// tmux willing to report what happens while nobody asked: pane output, windows
/// appearing, sessions changing.
/// </para>
/// <para>
/// Disposing ends the client. Everything a caller reads comes through
/// <see cref="Events" />, which completes after a normal exit and faults after
/// buffered events when the control stream fails.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// await using IControlModeSession control =
///     await server.EnterControlModeAsync(cancellationToken: ct);
/// await control.SendAsync(
///     TmuxCommand.Create("new-window", "-d", "-n", "build"), ct);
/// await foreach (TmuxEvent ev in control.Events.WithCancellation(ct))
/// {
///     if (ev is TmuxNotificationEvent note
///         &amp;&amp; note.TryParse(out TmuxNotification? parsed)
///         &amp;&amp; parsed is TmuxWindowAddedNotification added)
///     {
///         Console.WriteLine(added.WindowId);
///         break;
///     }
/// }
/// </code>
/// </example>
public interface IControlModeSession : IAsyncDisposable
{
    /// <summary>Reads what tmux reports for as long as the client runs.</summary>
    /// <remarks>
    /// The sequence completes after <see cref="TmuxExitEvent" /> on a normal
    /// exit and faults after buffered events when the control stream fails.
    /// Reading takes what it reads, so a later enumeration reads only what has
    /// not already been taken, and one started while another is still reading
    /// throws <see cref="InvalidOperationException" />. A slow reader receives
    /// <see cref="TmuxEventsDroppedEvent" /> instead of silently missing data
    /// when the bounded buffer overflows. Pane output is discarded before any
    /// notification, and a pane whose output was discarded is paused until the
    /// reader catches up, between <see cref="TmuxPanePausedEvent" /> and
    /// <see cref="TmuxPaneContinuedEvent" />.
    /// </remarks>
    public IAsyncEnumerable<TmuxEvent> Events { get; }

    /// <summary>Gets whether the client is still running.</summary>
    public bool IsRunning { get; }

    /// <summary>Runs one command on this client and reads what it answered.</summary>
    /// <param name="command">The typed command to run.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>The lines tmux printed, empty when it printed nothing.</returns>
    /// <remarks>
    /// tmux answers commands in the order it received them, so this is safe to
    /// call concurrently: each caller gets its own answer rather than someone
    /// else's. Cancelling stops the wait, not the command; tmux has already
    /// been told. Foreground <c>run-shell</c>, its tmux command-name prefixes,
    /// and <c>run</c> are rejected before dispatch because their output is not
    /// framed as a command reply. Only direct background shell invocations are
    /// accepted. Use <see cref="Server.RunShellAsync" /> to read shell text where
    /// tmux returns it. A nonzero shell exit raises <see cref="TmuxCommandException" />;
    /// <see cref="TmuxCommandException.Result" /> carries its exit status.
    /// </remarks>
    /// <exception cref="ControlModeCommandException">
    /// Tmux reported the command failed.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// The rendered command is too large for one bounded request.
    /// </exception>
    /// <exception cref="StaleServerGenerationException">
    /// The command targets a different tmux server generation.
    /// </exception>
    /// <exception cref="TmuxVersionTooLowException">
    /// The server's release cannot survive the command, as an unnamed
    /// <c>break-pane</c> on tmux 3.7 cannot. The command is checked as the
    /// one-shot methods check theirs, by its alias, name or unique prefix and
    /// one command at a time in a <c>;</c> list; nothing is sent. A tmux
    /// command nested in <c>if-shell</c>, <c>run-shell -C</c> or a brace block
    /// is not read, so do not nest one that is refused.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// The command is a <c>run-shell</c> or <c>run</c> invocation without an
    /// unambiguous direct background shell option.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The client is no longer running or has too many unanswered commands.
    /// </exception>
    public Task<IReadOnlyList<string>> SendAsync(
        TmuxCommand command,
        CancellationToken cancellationToken = default);
}
