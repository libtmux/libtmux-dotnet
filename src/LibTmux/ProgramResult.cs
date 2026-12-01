namespace LibTmux;

/// <summary>Describes the evidence that ended a terminal program.</summary>
public enum ProgramExitKind
{
    /// <summary>The application exited with a status.</summary>
    Exited,

    /// <summary>tmux reaped the foreground process after a signal.</summary>
    Signaled,

    /// <summary>The launcher could not prepare the application.</summary>
    SetupFailed,

    /// <summary>The launcher could not execute the application.</summary>
    ExecFailed,
}

/// <summary>Represents a settled program exit and its final rendered screen.</summary>
public sealed class ProgramResult
{
    internal ProgramResult(
        ProgramExitKind kind,
        int? exitCode,
        string? signal,
        IReadOnlyList<string> screen)
    {
        Kind = kind;
        ExitCode = exitCode;
        Signal = signal;
        Screen = screen;
    }

    /// <summary>Gets how the program ended.</summary>
    public ProgramExitKind Kind { get; }

    /// <summary>Gets the application's exit code for <see cref="ProgramExitKind.Exited" />.</summary>
    public int? ExitCode { get; }

    /// <summary>Gets the signal as tmux reported it for <see cref="ProgramExitKind.Signaled" />.</summary>
    /// <remarks>tmux may report a number or a name.</remarks>
    public string? Signal { get; }

    /// <summary>Gets the final rendered lines, including a bounded history tail.</summary>
    public IReadOnlyList<string> Screen { get; }
}
