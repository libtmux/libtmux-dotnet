using System.Collections.ObjectModel;
using System.Text;

namespace LibTmux;

/// <summary>Describes a terminal application's executable and initial terminal.</summary>
public sealed class ProgramOptions
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Checks and copies the executable, arguments and terminal settings.</summary>
    /// <exception cref="ArgumentException">A path is relative, a string contains NUL or invalid Unicode, or an environment name is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The terminal size is outside the supported range.</exception>
    public ProgramOptions(
        string executable,
        IEnumerable<string>? arguments = null,
        string? workingDirectory = null,
        IReadOnlyDictionary<string, string>? environment = null,
        int width = 80,
        int height = 24)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executable);
        ValidatePath(executable, nameof(executable));
        if (workingDirectory is not null)
        {
            ValidatePath(workingDirectory, nameof(workingDirectory));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, 240);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(height, 120);

        string[] vector = arguments?.ToArray() ?? [];
        foreach (string argument in vector)
        {
            ValidateString(argument, nameof(arguments));
        }

        Dictionary<string, string> entries = new(StringComparer.Ordinal);
        if (environment is not null)
        {
            foreach ((string name, string value) in environment)
            {
                if (string.IsNullOrEmpty(name) || !IsNameStart(name[0])
                    || name.Any(static character => !IsNameStart(character) && !char.IsAsciiDigit(character)))
                {
                    throw new ArgumentException($"'{name}' is not a portable environment variable name.", nameof(environment));
                }

                ValidateString(value, nameof(environment));
                entries.Add(name, value);
            }
        }

        Executable = executable;
        Arguments = Array.AsReadOnly(vector);
        WorkingDirectory = workingDirectory;
        Environment = new ReadOnlyDictionary<string, string>(entries);
        Width = width;
        Height = height;
    }

    /// <summary>Gets the absolute path to execute.</summary>
    public string Executable { get; }

    /// <summary>Gets the exact arguments after the executable.</summary>
    public IReadOnlyList<string> Arguments { get; }

    /// <summary>Gets the absolute working directory, or null to inherit the tmux default.</summary>
    public string? WorkingDirectory { get; }

    /// <summary>Gets environment assignments the application inherits from its launcher.</summary>
    public IReadOnlyDictionary<string, string> Environment { get; }

    /// <summary>Gets the requested terminal width in cells.</summary>
    public int Width { get; }

    /// <summary>Gets the requested terminal height in cells.</summary>
    public int Height { get; }

    private static void ValidatePath(string path, string parameter)
    {
        ValidateString(path, parameter);
        if (!Path.IsPathFullyQualified(path))
        {
            throw new ArgumentException($"'{path}' is not an absolute path.", parameter);
        }
    }

    internal static void ValidateString(string? value, string parameter)
    {
        ArgumentNullException.ThrowIfNull(value, parameter);
        if (value.Contains('\0'))
        {
            throw new ArgumentException("A program string cannot contain NUL.", parameter);
        }

        try
        {
            _ = StrictUtf8.GetByteCount(value);
        }
        catch (EncoderFallbackException error)
        {
            throw new ArgumentException("A program string needs well-formed UTF-16.", parameter, error);
        }
    }

    private static bool IsNameStart(char character) => char.IsAsciiLetter(character) || character == '_';
}
