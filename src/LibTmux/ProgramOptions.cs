using System.Collections.ObjectModel;

namespace LibTmux;

/// <summary>Describes a program to run in a pane the library creates and owns.</summary>
/// <remarks>
/// <para>
/// Every value is checked when it is set, so options that exist can be sent.
/// The executable and its arguments reach the program as they are written:
/// no shell reads them, so spaces, <c>$</c>, quotes and a trailing <c>;</c>
/// need no escaping. Strings are sent as UTF-8, so an unpaired UTF-16
/// surrogate becomes U+FFFD. They and the environment go to tmux in one
/// command, which can hold about 16 KiB.
/// </para>
/// <para>versionadded: 0.6.0</para>
/// </remarks>
public sealed record ProgramOptions
{
    private readonly string? _startDirectory;
    private readonly IReadOnlyDictionary<string, string> _environment =
        ReadOnlyDictionary<string, string>.Empty;
    private readonly int _width = 80;
    private readonly int _height = 24;
    private readonly int _maxOutputLines = 1000;
    private readonly int _maxOutputBytes = 65_536;

    /// <summary>Initializes options for one program.</summary>
    /// <param name="executable">
    /// The program to execute. A name without a slash is found on the
    /// <c>PATH</c> that <see cref="Environment" /> sets, or else on that of the
    /// process that starts the program.
    /// </param>
    /// <param name="arguments">The arguments after the executable, passed without a shell in between; none when null.</param>
    /// <exception cref="ArgumentException">
    /// The executable is blank, a string contains NUL, or an executable whose
    /// name starts with <c>-</c> or contains <c>=</c> has no arguments.
    /// </exception>
    public ProgramOptions(string executable, IEnumerable<string>? arguments = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executable);
        RejectNul(executable, nameof(executable));
        string[] copy = arguments is null ? [] : [.. arguments];
        foreach (string argument in copy)
        {
            ArgumentNullException.ThrowIfNull(argument, nameof(arguments));
            RejectNul(argument, nameof(arguments));
        }

        // tmux hands a lone word to a shell, so a program without arguments
        // is started through env, which reads a leading dash as an option of
        // its own and a name with an equals sign as a variable.
        if (copy.Length == 0 && executable.StartsWith('-'))
        {
            throw new ArgumentException(
                $"'{executable}' cannot run without arguments because its name starts with '-'. "
                + "Name it by a path such as './" + executable + "'.",
                nameof(executable));
        }

        if (copy.Length == 0 && executable.Contains('='))
        {
            throw new ArgumentException(
                $"'{executable}' cannot run without arguments because its name contains '='. "
                + "Name it through a link without one.",
                nameof(executable));
        }

        Executable = executable;
        Arguments = Array.AsReadOnly(copy);
    }

    /// <summary>Gets the program to execute.</summary>
    public string Executable { get; }

    /// <summary>Gets the arguments after the executable.</summary>
    public IReadOnlyList<string> Arguments { get; }

    /// <summary>Gets the directory the program starts in, or null for the one tmux chooses.</summary>
    /// <remarks>
    /// tmux expands it as a format before it changes directory, so a <c>#</c>
    /// in it does not survive verbatim. tmux starts the program in the home
    /// directory when it cannot enter this one.
    /// </remarks>
    /// <exception cref="ArgumentException">The value is empty or contains NUL.</exception>
    public string? StartDirectory
    {
        get => _startDirectory;
        init
        {
            if (value is not null)
            {
                ArgumentException.ThrowIfNullOrEmpty(value, nameof(StartDirectory));
                RejectNul(value, nameof(StartDirectory));
            }

            _startDirectory = value;
        }
    }

    /// <summary>Gets the environment entries added for the program.</summary>
    /// <remarks>
    /// tmux sets some variables for every pane, such as <c>PATH</c> and
    /// <c>SHELL</c>. An entry given here for one of them replaces tmux's, and
    /// <c>env</c> then starts the program. On the process transport, values
    /// travel in the tmux client's argv (<c>-e NAME=VALUE</c>, or through
    /// <c>/usr/bin/env</c> for tmux-set variables).
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// A name is empty or contains <c>=</c>, a name or value contains NUL, or
    /// a variable that tmux sets for every pane is given to an executable
    /// whose name contains <c>=</c>.
    /// </exception>
    public IReadOnlyDictionary<string, string> Environment
    {
        get => _environment;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Environment));
            var copy = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach ((string name, string entry) in value)
            {
                if (string.IsNullOrEmpty(name) || name.Contains('='))
                {
                    throw new ArgumentException(
                        $"'{name}' is not an environment variable name: it is empty or contains '='.",
                        nameof(Environment));
                }

                ArgumentNullException.ThrowIfNull(entry, nameof(Environment));
                RejectNul(name, nameof(Environment));
                RejectNul(entry, nameof(Environment));
                if (OwnedProgram.IsSetByTmux(name) && Executable.Contains('='))
                {
                    throw new ArgumentException(
                        $"'{Executable}' cannot be given its own {name} because its name contains '='. "
                        + "Name it through a link without one.",
                        nameof(Environment));
                }

                copy.Add(name, entry);
            }

            _environment = new ReadOnlyDictionary<string, string>(copy);
        }
    }

    /// <summary>Gets the terminal width in cells, 80 unless set.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not between 1 and 10000.</exception>
    public int Width
    {
        get => _width;
        init => _width = InRange(value, 1, 10_000, nameof(Width));
    }

    /// <summary>Gets the terminal height in cells, 24 unless set.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not between 1 and 10000.</exception>
    public int Height
    {
        get => _height;
        init => _height = InRange(value, 1, 10_000, nameof(Height));
    }

    /// <summary>Gets the most recent rendered output lines a capture returns, 1000 unless set.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not between 1 and 1000.</exception>
    public int MaxOutputLines
    {
        get => _maxOutputLines;
        init => _maxOutputLines = InRange(value, 1, 1000, nameof(MaxOutputLines));
    }

    /// <summary>Gets the maximum UTF-8 bytes of rendered output a capture returns, 65536 unless set.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not between 1 and 1048576.</exception>
    public int MaxOutputBytes
    {
        get => _maxOutputBytes;
        init => _maxOutputBytes = InRange(value, 1, 1_048_576, nameof(MaxOutputBytes));
    }

    private static int InRange(int value, int minimum, int maximum, string name) =>
        value < minimum || value > maximum
            ? throw new ArgumentOutOfRangeException(
                name, value, $"{name} must be between {minimum} and {maximum}.")
            : value;

    private static void RejectNul(string value, string name)
    {
        if (value.Contains('\0'))
        {
            throw new ArgumentException("A program string cannot contain NUL.", name);
        }
    }
}
