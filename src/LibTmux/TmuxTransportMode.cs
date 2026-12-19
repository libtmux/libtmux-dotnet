namespace LibTmux;

/// <summary>Defines how one-shot commands reach a tmux server.</summary>
public enum TmuxTransportMode
{
    /// <summary>
    /// Uses a shared background control client on tmux 3.7 or newer unless
    /// <c>LIBTMUX_CONTROL_TRANSPORT=0</c> disables it, and runs one process per
    /// command otherwise.
    /// </summary>
    Automatic = 0,

    /// <summary>
    /// Runs every one-shot command in its own tmux process without attaching a
    /// shared control client.
    /// </summary>
    /// <remarks>
    /// Choosing process mode avoids the side effects of attaching an extra
    /// control client: <c>exit-unattached</c> and <c>destroy-unattached</c>
    /// keep working, default targets follow tmux's most recently used session,
    /// new panes inherit the caller's <c>PATH</c> and working directory,
    /// <c>client_*</c> formats do not name a library client, window sizes are
    /// not pinned on attach, and blocking commands cannot stall a shared queue.
    /// </remarks>
    Process = 1,
}
