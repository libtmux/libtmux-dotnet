using System.Collections.ObjectModel;
using LibTmux.Internal;

namespace LibTmux;

/// <summary>One tmux command and the arguments it carries.</summary>
/// <remarks>
/// The typed methods on <see cref="Server" />, <see cref="Session" />,
/// <see cref="Window" />, and <see cref="Pane" /> each run one command and
/// return what it produced. This is that same command as a value, so several
/// can be handed to tmux together through <see cref="TmuxChain" /> rather than
/// one process at a time.
/// </remarks>
public sealed record TmuxCommand
{
    private string _name = null!;
    private ReadOnlyCollection<string> _arguments = null!;

    /// <summary>Initializes a tmux command.</summary>
    /// <param name="Name">The tmux command name.</param>
    /// <param name="Arguments">Its arguments.</param>
    public TmuxCommand(string Name, IReadOnlyList<string> Arguments)
    {
        this.Name = Name;
        this.Arguments = Arguments;
    }

    /// <summary>Gets the tmux command name.</summary>
    public string Name
    {
        get => _name;
        init
        {
            ArgumentException.ThrowIfNullOrEmpty(value);
            ValidateToken(value, nameof(Name));
            _name = value;
            LayoutWindowId = null;
            ChecksLayout = false;
        }
    }

    /// <summary>Gets the arguments, separated as tmux will receive them.</summary>
    public IReadOnlyList<string> Arguments
    {
        get => _arguments;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            string[] copy = [.. value];
            if (copy.Any(static argument => argument is null))
            {
                throw new ArgumentException("A tmux command argument cannot be null.", nameof(value));
            }

            foreach (string argument in copy)
            {
                ValidateToken(argument, nameof(Arguments));
            }

            _arguments = Array.AsReadOnly(copy);
            LayoutWindowId = null;
            ChecksLayout = false;
        }
    }

    /// <summary>Creates a command from its name and arguments.</summary>
    /// <param name="name">The tmux command name.</param>
    /// <param name="arguments">Its arguments.</param>
    /// <returns>The command.</returns>
    /// <exception cref="ArgumentException">
    /// The name is empty, an argument is null, or a token contains NUL.
    /// </exception>
    public static TmuxCommand Create(string name, params string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return Create(name, arguments.AsSpan());
    }

    /// <summary>Creates a command from its name and arguments.</summary>
    /// <param name="name">The tmux command name.</param>
    /// <param name="arguments">Its arguments.</param>
    /// <returns>The command.</returns>
    /// <exception cref="ArgumentException">
    /// The name is empty, an argument is null, or a token contains NUL.
    /// </exception>
    public static TmuxCommand Create(string name, params ReadOnlySpan<string> arguments)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ValidateToken(name, nameof(name));
        string[] copy = arguments.IsEmpty ? [] : arguments.ToArray();
        foreach (string argument in copy)
        {
            if (argument is null)
            {
                throw new ArgumentException("A tmux command argument cannot be null.", nameof(arguments));
            }

            ValidateToken(argument, nameof(arguments));
        }

        return new TmuxCommand(name, Array.AsReadOnly(copy), validated: true);
    }

    private TmuxCommand(string name, ReadOnlyCollection<string> arguments, bool validated)
    {
        _ = validated;
        _name = name;
        _arguments = arguments;
    }

    /// <summary>Gets the server generation this command's target belongs to.</summary>
    /// <remarks>
    /// A tmux ID such as <c>%2</c> is only meaningful on the server that issued
    /// it; a restarted server reuses those IDs for different objects. A command
    /// built from an entity therefore records which server the entity was read
    /// from, and <see cref="TmuxChain.ExecuteAsync" /> refuses to run it against
    /// a different one. Generation-bound dispatch never starts an absent daemon.
    ///
    /// Null leaves dispatch endpoint-scoped, without a generation requirement.
    /// </remarks>
    public ServerGeneration? RequiredGeneration { get; init; }

    internal WindowEntityKey? RequiredWindowPlacement { get; init; }

    internal string? RequiredWindowPaneMembership { get; init; }

    internal (string Target, WindowId WindowId)? RequiredTargetWindow { get; init; }
    // A raw replacement of Name or Arguments leaves the typed request behind.
    internal WindowId? LayoutWindowId { get; init; }

    // A select-layout whose window is whatever a chain made current: its
    // layout is still checked before tmux, which some versions crash on.
    internal bool ChecksLayout { get; init; }

    internal IEnumerable<IReadOnlyList<string>> ToDispatchCommands()
    {
        if (RequiredWindowPlacement is WindowEntityKey placement)
        {
            yield return TmuxWindowPlacementGuard.CreateArguments(placement, RequiredWindowPaneMembership);
        }

        if (RequiredTargetWindow is { } targetWindow)
        {
            yield return TmuxWindowPlacementGuard.CreateTargetWindowArguments(targetWindow.Target, targetWindow.WindowId);
        }

        yield return ToArguments();
    }

    /// <summary>Returns this command the way tmux receives it.</summary>
    /// <returns>The command name followed by its arguments.</returns>
    /// <remarks>
    /// This is raw argv. Execute the command through a chain or control session
    /// to retain its checks for server generation, window placement, and pane containment.
    /// </remarks>
    public IReadOnlyList<string> ToArguments() => [Name, .. Arguments];

    /// <inheritdoc />
    public bool Equals(TmuxCommand? other) =>
        other is not null
        && string.Equals(Name, other.Name, StringComparison.Ordinal)
        && RequiredGeneration == other.RequiredGeneration
        && RequiredWindowPlacement == other.RequiredWindowPlacement
        && string.Equals(RequiredWindowPaneMembership, other.RequiredWindowPaneMembership, StringComparison.Ordinal)
        && RequiredTargetWindow == other.RequiredTargetWindow
        && LayoutWindowId == other.LayoutWindowId
        && ChecksLayout == other.ChecksLayout
        && Arguments.SequenceEqual(other.Arguments, StringComparer.Ordinal);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Name, StringComparer.Ordinal);
        hash.Add(RequiredGeneration);
        hash.Add(RequiredWindowPlacement);
        hash.Add(RequiredWindowPaneMembership, StringComparer.Ordinal);
        hash.Add(RequiredTargetWindow);
        hash.Add(LayoutWindowId);
        hash.Add(ChecksLayout);
        foreach (string argument in Arguments)
        {
            hash.Add(argument, StringComparer.Ordinal);
        }

        return hash.ToHashCode();
    }

    /// <summary>Deconstructs the command into its name and arguments.</summary>
    /// <param name="Name">The command name.</param>
    /// <param name="Arguments">The command arguments.</param>
    public void Deconstruct(out string Name, out IReadOnlyList<string> Arguments)
    {
        Name = this.Name;
        Arguments = this.Arguments;
    }

    private static void ValidateToken(string value, string parameterName)
    {
        if (value.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("Tmux command tokens cannot contain NUL.", parameterName);
        }
    }
}
