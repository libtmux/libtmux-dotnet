namespace LibTmux;

/// <summary>Represents an immutable window handle and snapshot.</summary>
/// <remarks>
/// <para>
/// Thread-safe: every handle is immutable once constructed, and mutating calls
/// return a replacement handle instead of mutating this instance.
/// </para>
/// <para>
/// Reading properties such as <see cref="Id" />, <see cref="Name" />,
/// <see cref="Index" />, or <see cref="Active" /> reads the captured snapshot
/// locally without calling tmux; call <see cref="RefreshAsync" /> to observe
/// current state. Equality compares server generation and <see cref="WindowId" />,
/// so two placements of one linked window compare equal while each placement
/// keeps its own <see cref="Index" /> and <see cref="Active" /> flag.
/// </para>
/// <para>
/// <see cref="FromEnvironmentAsync" /> resolves through the current pane ID
/// rather than the frozen window state inside <c>TMUX</c>.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// Window renamed = await window.RenameAsync("integration", ct);
/// IReadOnlyList&lt;Pane&gt; panes = await renamed.GetPanesAsync(ct);
/// await renamed.Options.SetAsync("automatic-rename", "off", ct);
/// </code>
/// </example>
public sealed partial class Window
{
}
