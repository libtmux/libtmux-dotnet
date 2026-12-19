using System.Runtime.Versioning;
using LibTmux.Internal;

namespace LibTmux;

public sealed partial class Server
{
    /// <summary>Builds the arguments a prompt request sends.</summary>
    internal List<string> BuildCommandPromptArguments(
        CommandPromptRequest request,
        TmuxVersion? version = null,
        string? rawVersion = null)
    {
        TmuxVersion? effectiveVersion = version ?? Version;
        string? effectiveRawVersion = rawVersion ?? RawVersion;
        List<string> arguments = ["command-prompt"];
        ServerUtilities.AddFlag(arguments, request.OneKey, "-1");
        ServerUtilities.AddFlag(arguments, request.Numeric, "-N");
        ServerUtilities.AddFlag(arguments, request.OnInputChange, "-i");
        ServerUtilities.AddFlag(arguments, request.KeyOnly, "-k");
        ServerUtilities.AddFlag(arguments, request.ExpandFormat, "-F");
        if (request.Literal
            && RequiresCapability(
                effectiveVersion,
                effectiveRawVersion,
                ServerUtilities.CommandPromptLiteralCapability,
                LogPromptLiteral))
        {
            arguments.Add("-l");
        }

        if (request.BackspaceExits
            && RequiresCapability(
                effectiveVersion,
                effectiveRawVersion,
                ServerUtilities.CommandPrompt37Capability,
                LogPrompt37))
        {
            arguments.Add("-e");
        }

        if (request.NoFreeze
            && RequiresCapability(
                effectiveVersion,
                effectiveRawVersion,
                ServerUtilities.CommandPrompt37Capability,
                LogPrompt37))
        {
            arguments.Add("-C");
        }

        ServerUtilities.AddValue(arguments, "-I", request.Inputs);
        ServerUtilities.AddValue(arguments, "-p", request.Prompt);
        ServerUtilities.AddValue(arguments, "-t", request.TargetClient);
        ServerUtilities.AddValue(
            arguments,
            "-T",
            request.Type is PromptType type ? ServerUtilities.GetPromptTypeName(type) : null);
        ServerUtilities.EndOptions(arguments);
        arguments.Add(request.Template);

        return arguments;
    }

    /// <summary>Asks a client for input and runs a command with the answer.</summary>
    /// <param name="request">What to ask, and how.</param>
    /// <param name="cancellationToken">Cancels the tmux command.</param>
    [UnsupportedOSPlatform("windows")]
    public async Task ShowCommandPromptAsync(
        CommandPromptRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        bool needed = request.Literal || request.BackspaceExits || request.NoFreeze;
        (TmuxVersion? resolvedVersion, string? resolvedRawVersion) =
            await ResolveCapabilityVersionAsync(needed, cancellationToken).ConfigureAwait(false);
        List<string> arguments = BuildCommandPromptArguments(request, resolvedVersion, resolvedRawVersion);
        await RunUtilityAsync(arguments, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Forgets what has been typed at command prompts.</summary>
    /// <param name="type">Which history to clear, or null for all of them.</param>
    /// <param name="cancellationToken">Cancels the tmux command.</param>
    [UnsupportedOSPlatform("windows")]
    public Task ClearPromptHistoryAsync(
        PromptType? type = null,
        CancellationToken cancellationToken = default)
    {
        List<string> arguments = ["clear-prompt-history"];
        ServerUtilities.AddValue(
            arguments,
            "-T",
            type is PromptType value ? ServerUtilities.GetPromptTypeName(value) : null);
        return RunUtilityAsync(arguments, cancellationToken);
    }

    /// <summary>Reads what has been typed at command prompts.</summary>
    /// <param name="type">Which history to read, or null for all of them.</param>
    /// <param name="cancellationToken">Cancels the tmux command.</param>
    /// <returns>One line per remembered entry.</returns>
    [UnsupportedOSPlatform("windows")]
    public async Task<IReadOnlyList<string>> GetPromptHistoryAsync(
        PromptType? type = null,
        CancellationToken cancellationToken = default)
    {
        List<string> arguments = ["show-prompt-history"];
        ServerUtilities.AddValue(
            arguments,
            "-T",
            type is PromptType value ? ServerUtilities.GetPromptTypeName(value) : null);
        return await ReadUtilityAsync(arguments, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Builds the arguments a confirmation request sends.</summary>
    /// <remarks>
    /// Naming the accepting key, and defaulting to yes, arrived in tmux 3.4,
    /// so this stays on the server that knows which one is answering.
    /// </remarks>
    internal List<string> BuildConfirmBeforeArguments(
        ConfirmBeforeRequest request,
        TmuxVersion? version = null,
        string? rawVersion = null)
    {
        TmuxVersion? effectiveVersion = version ?? Version;
        string? effectiveRawVersion = rawVersion ?? RawVersion;
        List<string> arguments = ["confirm-before"];
        if (request.DefaultYes
            && RequiresCapability(
                effectiveVersion,
                effectiveRawVersion,
                ServerUtilities.ConfirmBeforeAcceptanceCapability,
                LogConfirmAcceptance))
        {
            arguments.Add("-y");
        }

        if (request.ConfirmKey is not null
            && RequiresCapability(
                effectiveVersion,
                effectiveRawVersion,
                ServerUtilities.ConfirmBeforeAcceptanceCapability,
                LogConfirmAcceptance))
        {
            ServerUtilities.AddValue(arguments, "-c", request.ConfirmKey);
        }

        ServerUtilities.AddValue(arguments, "-p", request.Prompt);
        ServerUtilities.AddValue(arguments, "-t", request.TargetClient);
        ServerUtilities.EndOptions(arguments);
        arguments.AddRange(request.Command);

        return arguments;
    }

    /// <summary>Asks a client to confirm before running a command.</summary>
    /// <param name="request">What to run, and how to ask.</param>
    /// <param name="cancellationToken">Cancels the tmux command.</param>
    /// <remarks>Naming the key, and defaulting to yes, arrived in tmux 3.4.</remarks>
    [UnsupportedOSPlatform("windows")]
    public async Task ConfirmBeforeAsync(
        ConfirmBeforeRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        bool needed = request.DefaultYes || request.ConfirmKey is not null;
        (TmuxVersion? resolvedVersion, string? resolvedRawVersion) =
            await ResolveCapabilityVersionAsync(needed, cancellationToken).ConfigureAwait(false);
        List<string> arguments = BuildConfirmBeforeArguments(request, resolvedVersion, resolvedRawVersion);
        await RunUtilityAsync(arguments, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Builds the arguments a menu request sends.</summary>
    /// <remarks>
    /// The style flags arrived in tmux 3.4 and the mouse flag in 3.5, so this
    /// stays on the server that knows which one is answering.
    /// </remarks>
    internal List<string> BuildDisplayMenuArguments(
        DisplayMenuRequest request,
        TmuxVersion? version = null,
        string? rawVersion = null)
    {
        TmuxVersion? effectiveVersion = version ?? Version;
        string? effectiveRawVersion = rawVersion ?? RawVersion;
        List<string> arguments = ["display-menu"];
        ServerUtilities.AddFlag(arguments, request.StayOpen, "-O");
        if (request.Mouse
            && RequiresCapability(
                effectiveVersion,
                effectiveRawVersion,
                ServerUtilities.DisplayMenuMouseCapability,
                LogMenuMouse))
        {
            arguments.Add("-M");
        }

        bool hasStyles = request.BorderLines is not null
            || request.StartingChoice is not null
            || request.SelectedStyle is not null
            || request.Style is not null
            || request.BorderStyle is not null;
        if (hasStyles && SupportsMenuStyles(effectiveVersion, effectiveRawVersion))
        {
            ServerUtilities.AddValue(arguments, "-b", request.BorderLines);
            ServerUtilities.AddValue(arguments, "-C", request.StartingChoice);
            ServerUtilities.AddValue(arguments, "-H", request.SelectedStyle);
            ServerUtilities.AddValue(arguments, "-s", request.Style);
            ServerUtilities.AddValue(arguments, "-S", request.BorderStyle);
        }

        ServerUtilities.AddValue(arguments, "-c", request.TargetClient);
        ServerUtilities.AddValue(arguments, "-t", request.TargetPane);
        ServerUtilities.AddValue(arguments, "-T", request.Title);
        ServerUtilities.AddValue(arguments, "-x", request.X);
        ServerUtilities.AddValue(arguments, "-y", request.Y);
        if (request.Items.Count > 0)
        {
            ServerUtilities.EndOptions(arguments);
        }

        foreach (TmuxMenuItem item in request.Items)
        {
            arguments.Add(item.Name);
            arguments.Add(item.Key);
            arguments.Add(item.Command);
        }

        return arguments;
    }

    /// <summary>Shows a menu on a client.</summary>
    /// <param name="request">What the menu offers, and how it looks.</param>
    /// <param name="cancellationToken">Cancels the tmux command.</param>
    /// <remarks>
    /// The style flags arrived in tmux 3.4 and the mouse flag in 3.5. Older
    /// servers are shown the same menu without them.
    /// </remarks>
    [UnsupportedOSPlatform("windows")]
    public async Task ShowMenuAsync(
        DisplayMenuRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        bool needed = request.Mouse
            || request.BorderLines is not null
            || request.StartingChoice is not null
            || request.SelectedStyle is not null
            || request.Style is not null
            || request.BorderStyle is not null;
        (TmuxVersion? resolvedVersion, string? resolvedRawVersion) =
            await ResolveCapabilityVersionAsync(needed, cancellationToken).ConfigureAwait(false);
        List<string> arguments = BuildDisplayMenuArguments(request, resolvedVersion, resolvedRawVersion);
        await RunUtilityAsync(arguments, cancellationToken).ConfigureAwait(false);
    }
}
