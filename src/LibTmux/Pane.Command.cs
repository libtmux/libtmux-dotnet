using System.Runtime.Versioning;
using LibTmux.Internal;

namespace LibTmux;

// Provides raw command execution for a tmux pane.
public sealed partial class Pane
{
    private readonly TmuxCommandDispatcher _commandDispatcher;
    private readonly string _defaultTarget;

    internal Pane(TmuxCommandDispatcher commandDispatcher, string defaultTarget)
    {
        _commandDispatcher = commandDispatcher
            ?? throw new ArgumentNullException(nameof(commandDispatcher));
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultTarget);
        _defaultTarget = defaultTarget;
    }

    /// <summary>Executes one raw tmux command against this pane.</summary>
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

    // For commands the library built. They reach tmux in one invocation, so
    // tmux runs them with no other client's command in between; valueFlags
    // names the options that take a value, whose values are not read as
    // options by the raw target check.
    [UnsupportedOSPlatform("windows")]
    internal Task<TmuxCommandResult> ExecuteBuiltCommandsAsync(
        IReadOnlyList<IReadOnlyList<string>> commands,
        string valueFlags,
        CancellationToken cancellationToken) =>
        _commandDispatcher.ExecuteGroupAsync(
            [.. commands.Select(command => TargetedCommandArguments.Target(command, _defaultTarget, valueFlags))],
            cancellationToken);
}
