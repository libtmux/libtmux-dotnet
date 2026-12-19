using System.Runtime.Versioning;
using LibTmux.Internal;
using Microsoft.Extensions.Logging;

namespace LibTmux;

/// <summary>What <c>show-messages</c> should list.</summary>
public enum ShowMessagesMode
{
    /// <summary>The server's own message log.</summary>
    Messages,

    /// <summary>The jobs the server is running.</summary>
    Jobs,

    /// <summary>What the server knows about attached terminals.</summary>
    Terminals,
}
// Server utilities omit unsupported commands and warn when optional flags must
// be downgraded.
public sealed partial class Server
{
    [LoggerMessage(
        EventId = 21,
        Level = LogLevel.Warning,
        Message = "key listing format omitted, tmux {TmuxVersion} does not carry it")]
    private static partial void LogListKeysFormat(ILogger logger, string? tmuxVersion);

    [LoggerMessage(
        EventId = 22,
        Level = LogLevel.Warning,
        Message = "prompt literal flag omitted, tmux {TmuxVersion} does not carry it")]
    private static partial void LogPromptLiteral(ILogger logger, string? tmuxVersion);

    [LoggerMessage(
        EventId = 23,
        Level = LogLevel.Warning,
        Message = "prompt exit and redraw flags omitted, tmux {TmuxVersion} does not carry them")]
    private static partial void LogPrompt37(ILogger logger, string? tmuxVersion);

    [LoggerMessage(
        EventId = 24,
        Level = LogLevel.Warning,
        Message = "confirmation key and default omitted, tmux {TmuxVersion} does not carry them")]
    private static partial void LogConfirmAcceptance(ILogger logger, string? tmuxVersion);

    [LoggerMessage(
        EventId = 25,
        Level = LogLevel.Warning,
        Message = "menu mouse flag omitted, tmux {TmuxVersion} does not carry it")]
    private static partial void LogMenuMouse(ILogger logger, string? tmuxVersion);

    [LoggerMessage(
        EventId = 26,
        Level = LogLevel.Warning,
        Message = "menu style flags omitted, tmux {TmuxVersion} does not carry them")]
    private static partial void LogMenuStyles(ILogger logger, string? tmuxVersion);

    [LoggerMessage(
        EventId = 27,
        Level = LogLevel.Warning,
        Message = "message literal flag omitted, tmux {TmuxVersion} does not carry it")]
    private static partial void LogMessageLiteral(ILogger logger, string? tmuxVersion);

    [LoggerMessage(
        EventId = 28,
        Level = LogLevel.Warning,
        Message = "shell error output flag omitted, tmux {TmuxVersion} does not carry it")]
    private static partial void LogRunShellStandardError(ILogger logger, string? tmuxVersion);

    [LoggerMessage(
        EventId = 29,
        Level = LogLevel.Warning,
        Message = "shell working directory omitted, tmux {TmuxVersion} does not carry it")]
    private static partial void LogRunShellWorkingDirectory(ILogger logger, string? tmuxVersion);

    [LoggerMessage(
        EventId = 30,
        Level = LogLevel.Warning,
        Message = "shell arguments omitted, tmux {TmuxVersion} passes them through a shell")]
    private static partial void LogRunShellArguments(ILogger logger, string? tmuxVersion);

    [LoggerMessage(
        EventId = 31,
        Level = LogLevel.Warning,
        Message = "tmux refused to render the message: {Reported}")]
    private static partial void LogDisplayMessageRefused(ILogger logger, string reported);

    private bool Supports(string capability) => Supports(Version, capability);

    private static bool Supports(TmuxVersion? version, string capability) =>
        version is TmuxVersion known
        && TmuxCapabilities.IsSupported(known, capability);

    private bool SupportsMenuStyles(TmuxVersion? version = null, string? rawVersion = null) =>
        RequiresCapability(
            version ?? Version,
            rawVersion ?? RawVersion,
            ServerUtilities.DisplayMenuStylesCapability,
            LogMenuStyles);

    private bool RequiresCapability(string capability, Action<ILogger, string?> log) =>
        RequiresCapability(Version, RawVersion, capability, log);

    private bool RequiresCapability(
        TmuxVersion? version,
        string? rawVersion,
        string capability,
        Action<ILogger, string?> log)
    {
        if (Supports(version, capability))
        {
            return true;
        }

        if (Connection?.Options.Logger is ILogger logger)
        {
            log(logger, rawVersion);
        }

        return false;
    }

    [UnsupportedOSPlatform("windows")]
    private async Task<(TmuxVersion? Version, string? RawVersion)> ResolveCapabilityVersionAsync(
        bool needed,
        CancellationToken cancellationToken)
    {
        if (Version is TmuxVersion known)
        {
            return (known, RawVersion);
        }

        if (!needed)
        {
            return (null, RawVersion);
        }

        TmuxVersion resolved = await ServerVersionAsync(cancellationToken).ConfigureAwait(false);
        return (resolved, $"tmux {resolved.Raw}");
    }

    [UnsupportedOSPlatform("windows")]
    private async Task RunUtilityAsync(
        List<string> arguments,
        CancellationToken cancellationToken)
    {
        TmuxCommandResult result = await _commandDispatcher
            .ExecuteAsync(arguments, cancellationToken)
            .ConfigureAwait(false);
        TmuxCommandFailure.ThrowIfFailed(result, arguments[0]);
    }

    [UnsupportedOSPlatform("windows")]
    private async Task<IReadOnlyList<string>> ReadUtilityAsync(
        List<string> arguments,
        CancellationToken cancellationToken)
    {
        TmuxCommandResult result = await _commandDispatcher
            .ExecuteAsync(arguments, cancellationToken)
            .ConfigureAwait(false);
        TmuxCommandFailure.ThrowIfFailed(result, arguments[0]);
        return result.StandardOutputLines;
    }
}
