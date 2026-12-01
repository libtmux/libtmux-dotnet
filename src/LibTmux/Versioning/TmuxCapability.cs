namespace LibTmux;

/// <summary>Describes what the known tmux version permits for a capability.</summary>
public enum TmuxCapabilityState
{
    /// <summary>The version does not establish whether the capability is available.</summary>
    Unknown,

    /// <summary>The daemon lacks the capability.</summary>
    Unsupported,

    /// <summary>The daemon has the capability.</summary>
    Supported,
}

/// <summary>Describes a tmux feature and its support on a server handle.</summary>
public sealed class TmuxCapability
{
    internal TmuxCapability(TmuxVersion since, TmuxCapabilityState state)
    {
        Since = since;
        State = state;
    }

    /// <summary>Gets the first stable tmux release with this feature.</summary>
    public TmuxVersion Since { get; }

    /// <summary>Gets the support determined from the daemon version.</summary>
    public TmuxCapabilityState State { get; }
}
