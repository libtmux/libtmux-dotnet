using System.Runtime.Versioning;
using LibTmux.Internal;

namespace LibTmux;

// Provides raw command execution for a tmux session.
public sealed partial class Session
{
    private readonly TmuxCommandDispatcher _commandDispatcher;
    private readonly string _defaultTarget;

    internal Session(TmuxCommandDispatcher commandDispatcher, string defaultTarget)
    {
        _commandDispatcher = commandDispatcher
            ?? throw new ArgumentNullException(nameof(commandDispatcher));
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultTarget);
        _defaultTarget = defaultTarget;
    }

    /// <summary>Executes one raw tmux command against this session.</summary>
    [UnsupportedOSPlatform("windows")]
    public Task<TmuxCommandResult> ExecuteCommandAsync(
        IReadOnlyList<string> arguments,
        string? targetOverride = null,
        CancellationToken cancellationToken = default)
    {
        return TargetedCommandArguments.ExecuteAsync(
            _commandDispatcher,
            arguments,
            targetOverride ?? _defaultTarget,
            cancellationToken);
    }
}

internal static class TargetedCommandArguments
{
    [UnsupportedOSPlatform("windows")]
    internal static Task<TmuxCommandResult> ExecuteAsync(
        TmuxCommandDispatcher dispatcher,
        IReadOnlyList<string> arguments,
        string target,
        CancellationToken cancellationToken) =>
        dispatcher.ExecuteAsync(Target(arguments, target, valueFlags: string.Empty), cancellationToken);

    /// <summary>Puts the target after the command name, once no word names a target of its own.</summary>
    /// <param name="arguments">The command and its words.</param>
    /// <param name="target">The target the handle supplies.</param>
    /// <param name="valueFlags">
    /// The options of this command that take a value, for a command the
    /// library built: the word after one is that value and is not read as
    /// options. Empty for words a caller wrote, where the command is not known.
    /// </param>
    /// <returns>The words to send.</returns>
    internal static string[] Target(IReadOnlyList<string> arguments, string target, string valueFlags)
    {
        TmuxCommandDispatcher.ValidateArguments(arguments);
        RejectRawTargetOptions(arguments, valueFlags);
        ArgumentException.ThrowIfNullOrWhiteSpace(target);

        var targeted = new string[arguments.Count + 2];
        targeted[0] = arguments[0];
        targeted[1] = "-t";
        targeted[2] = target;
        for (int index = 1; index < arguments.Count; index++)
        {
            targeted[index + 2] = arguments[index];
        }

        return targeted;
    }

    private static void RejectRawTargetOptions(IReadOnlyList<string> arguments, string valueFlags)
    {
        for (int index = 1; index < arguments.Count; index++)
        {
            string argument = arguments[index];
            if (argument == "--")
            {
                return;
            }

            if (ContainsTargetOption(argument, valueFlags, out bool valueFollows))
            {
                throw new ArgumentException(
                    "Raw target options are not allowed; use targetOverride instead.",
                    nameof(arguments));
            }

            if (valueFollows)
            {
                index++;
            }
        }
    }

    private static bool ContainsTargetOption(string argument, string valueFlags, out bool valueFollows)
    {
        valueFollows = false;
        if (argument.Length < 2 || argument[0] != '-')
        {
            return false;
        }

        for (int index = 1; index < argument.Length; index++)
        {
            char option = argument[index];
            if (!char.IsAsciiLetterOrDigit(option))
            {
                return false;
            }

            if (option == 't')
            {
                return true;
            }

            if (valueFlags.Contains(option, StringComparison.Ordinal))
            {
                // The rest of this word is the value, or the next word is.
                valueFollows = index == argument.Length - 1;
                return false;
            }
        }

        return false;
    }
}
