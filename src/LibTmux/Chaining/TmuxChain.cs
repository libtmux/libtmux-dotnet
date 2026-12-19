using System.Runtime.Versioning;
using LibTmux.Internal;

namespace LibTmux;

/// <summary>Commands tmux runs together, in one process.</summary>
/// <remarks>
/// <para>
/// A one-shot call sends one command and waits for its answer. A chain hands
/// tmux the whole sequence at once, so the commands run back to back in the
/// order given, and a failure skips the ones after it, without another caller's
/// command landing between them.
/// </para>
/// <para>
/// Building a chain reaches nothing; only <see cref="ExecuteAsync" /> does.
/// Each step returns a new chain, so a partly built one can be shared without
/// another caller's additions appearing in it.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// await server.Chain()
///     .Then("new-window", "-d", "-n", "build")
///     .Then("new-window", "-d", "-n", "test")
///     .ExecuteAsync(ct);
/// </code>
/// </example>
[UnsupportedOSPlatform("windows")]
public sealed class TmuxChain
{
    private readonly TmuxCommandDispatcher _dispatcher;
    private readonly IReadOnlyList<TmuxCommand> _commands;
    private readonly Func<ServerGeneration, IReadOnlyList<IReadOnlyList<string>>,
        CancellationToken, Task<TmuxCommandResult>>? _guarded;

    private readonly Func<IReadOnlyList<TmuxCommand>, ServerGeneration?, CancellationToken, Task>? _validateLayouts;

    internal TmuxChain(
        TmuxCommandDispatcher dispatcher,
        IReadOnlyList<TmuxCommand> commands,
        Func<ServerGeneration, IReadOnlyList<IReadOnlyList<string>>,
            CancellationToken, Task<TmuxCommandResult>>? guarded = null,
        Func<IReadOnlyList<TmuxCommand>, ServerGeneration?, CancellationToken, Task>? validateLayouts = null)
    {
        _dispatcher = dispatcher;
        _commands = commands;
        _guarded = guarded;
        _validateLayouts = validateLayouts;
    }

    /// <summary>Gets the commands this chain will run, in order.</summary>
    public IReadOnlyList<TmuxCommand> Commands => _commands;

    /// <summary>Adds one command and returns the longer chain.</summary>
    /// <param name="command">The command to run after the ones already added.</param>
    /// <returns>A chain ending with <paramref name="command" />.</returns>
    public TmuxChain Then(TmuxCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return new TmuxChain(_dispatcher, [.. _commands, command], _guarded, _validateLayouts);
    }

    /// <summary>Adds every command in order and returns the longer chain.</summary>
    /// <param name="commands">The commands to run, in order, after the ones already added.</param>
    /// <returns>A chain ending with <paramref name="commands" />.</returns>
    /// <remarks>
    /// One request can answer several commands. This takes what
    /// <see cref="TmuxChaining.ToCommands(SetHooksRequest, TmuxHooks)" /> returns
    /// without unrolling it at the call site.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="commands" /> is null.</exception>
    public TmuxChain Then(IEnumerable<TmuxCommand> commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        TmuxCommand[] added = [.. commands];
        if (Array.IndexOf(added, null) >= 0)
        {
            throw new ArgumentException("A chained command cannot be null.", nameof(commands));
        }

        return new TmuxChain(_dispatcher, [.. _commands, .. added], _guarded, _validateLayouts);
    }

    /// <summary>Adds one command by name and returns the longer chain.</summary>
    /// <param name="name">The tmux command name.</param>
    /// <param name="arguments">Its arguments.</param>
    /// <returns>A chain ending with the named command.</returns>
    public TmuxChain Then(string name, params string[] arguments) =>
        Then(TmuxCommand.Create(name, arguments));

    /// <summary>Adds one command by name and returns the longer chain.</summary>
    /// <param name="name">The tmux command name.</param>
    /// <param name="arguments">Its arguments.</param>
    /// <returns>A chain ending with the named command.</returns>
    public TmuxChain Then(string name, params ReadOnlySpan<string> arguments) =>
        Then(TmuxCommand.Create(name, arguments));

    /// <summary>Runs every command in one tmux invocation.</summary>
    /// <param name="cancellationToken">Cancels the tmux command.</param>
    /// <returns>What that one invocation produced.</returns>
    /// <remarks>
    /// tmux runs the commands in order and prints their output as one stream,
    /// so the result belongs to the chain rather than to any single command.
    /// A command that fails stops the ones after it, which is tmux's own
    /// behavior for a grouped run rather than anything imposed here.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The chain has no commands.</exception>
    /// <exception cref="TmuxCommandException">tmux reported the run failed.</exception>
    [UnsupportedOSPlatform("windows")]
    public async Task<TmuxCommandResult> ExecuteAsync(
        CancellationToken cancellationToken = default)
    {
        if (_commands.Count == 0)
        {
            throw new InvalidOperationException("A chain needs at least one command.");
        }

        // Commands must share one server generation, checked once per batch:
        // a per-command check could race with a server change between them.
        ServerGeneration[] required = [.. _commands
            .Select(static command => command.RequiredGeneration)
            .Where(static generation => generation.HasValue)
            .Select(static generation => generation!.Value)
            .Distinct()];

        if (required.Length > 1)
        {
            throw new InvalidOperationException(
                "A chain mixes commands from different server generations, which "
                + "cannot all be valid: at most one of those servers is running.");
        }

        if (_validateLayouts is not null)
        {
            await _validateLayouts(_commands, required.Length == 1 ? required[0] : null, cancellationToken)
                .ConfigureAwait(false);
        }

        IReadOnlyList<IReadOnlyList<string>> arguments =
            [.. _commands.SelectMany(static command => command.ToDispatchCommands())];
        IReadOnlyList<string>? logicalArguments = _commands.Any(static command => command.RequiredWindowPlacement is not null || command.RequiredTargetWindow is not null)
            ? TmuxCommandRequest.Group([.. _commands.Select(static command => command.ToArguments())]).LogicalArguments
            : null;

        TmuxCommandResult result;
        try
        {
            result = required.Length == 1 && _guarded is { } guarded
                ? await _dispatcher.ExecuteGroupAsync(
                        arguments,
                        (commands, token) => guarded(required[0], commands, token),
                        cancellationToken)
                    .ConfigureAwait(false)
                : await _dispatcher.ExecuteGroupAsync(arguments, cancellationToken)
                    .ConfigureAwait(false);
        }
        catch (TmuxTransportException error) when (logicalArguments is not null)
        {
            throw new TmuxTransportException(error.Message, logicalArguments, error.Dispatch, error.InnerException);
        }

        if (logicalArguments is not null)
        {
            result = TmuxCommandResultProjection.Remap(result, logicalArguments, result.StandardOutput);
        }

        TmuxCommandFailure.ThrowIfFailed(result, "chain");
        return result;
    }
}
