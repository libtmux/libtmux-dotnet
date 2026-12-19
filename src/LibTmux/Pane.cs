namespace LibTmux;

/// <summary>Represents an immutable pane handle and snapshot.</summary>
/// <remarks>
/// <para>
/// Thread-safe: every handle is immutable once constructed, and mutating calls
/// return a replacement handle instead of mutating this instance.
/// </para>
/// <para>
/// Reading properties such as <see cref="Id" />, <see cref="Width" />,
/// <see cref="Height" />, or <see cref="CurrentCommand" /> reads the captured
/// snapshot locally; call <see cref="RefreshAsync" /> to re-read from tmux.
/// Equality compares server generation and <see cref="PaneId" />. A pane with
/// <c>remain-on-exit</c> keeps <see cref="Dead" /> set after its program exits;
/// <see cref="ProcessId" /> keeps the exited program's PID on older tmux, while
/// tmux 3.8 reports 0.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// PaneRunResult result = await pane.RunAsync(
///     "echo hello", TimeSpan.FromSeconds(10), ct);
/// PaneWaitResult waited = await pane.SendTextAndWaitAsync(
///     "echo $((6 * 7))", "42", TimeSpan.FromSeconds(10), ct);
/// Pane side = await pane.SplitAsync(
///     new SplitPaneRequest
///     {
///         Direction = PaneDirection.Right,
///         Size = TmuxSize.Percent(40),
///     },
///     ct);
/// </code>
/// </example>
public sealed partial class Pane
{
}
