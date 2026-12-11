namespace LibTmux;

/// <summary>Describes LibTmux support for a feature on the recorded daemon version.</summary>
public enum TmuxCapabilityState
{
    /// <summary>The recorded version is insufficient to determine LibTmux support.</summary>
    Unknown,

    /// <summary>LibTmux cannot use this feature on the recorded daemon version.</summary>
    Unsupported,

    /// <summary>LibTmux can use this feature on the recorded daemon version.</summary>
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

    /// <summary>Gets the first stable tmux release that LibTmux supports for this feature.</summary>
    public TmuxVersion Since { get; }

    /// <summary>Gets the support determined from the daemon version.</summary>
    public TmuxCapabilityState State { get; }
}
