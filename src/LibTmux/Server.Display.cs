using System.Globalization;
using System.Runtime.Versioning;
using LibTmux.Internal;
using Microsoft.Extensions.Logging;

namespace LibTmux;

public sealed partial class Server
{
    /// <summary>Builds the arguments a message request sends.</summary>
    /// <remarks>
    /// This stays on the server because the literal flag depends on which tmux
    /// is answering: literal expansion arrived in 3.4. A chained message has to
    /// be built the same way a direct one is.
    /// </remarks>
    internal List<string> BuildDisplayMessageArguments(
        DisplayMessageRequest request,
        TmuxVersion? version = null,
        string? rawVersion = null)
    {
        List<string> arguments = ["display-message"];
        ServerUtilities.AddFlag(arguments, request.ReturnText, "-p");
        ServerUtilities.AddFlag(arguments, request.AllFormats, "-a");
        ServerUtilities.AddFlag(arguments, request.Verbose, "-v");
        if (request.NoExpand
            && RequiresCapability(
                version ?? Version,
                rawVersion ?? RawVersion,
                ServerUtilities.DisplayMessageLiteralCapability,
                LogMessageLiteral))
        {
            arguments.Add("-l");
        }

        ServerUtilities.AddFlag(arguments, request.Notify, "-N");
        ServerUtilities.AddValue(arguments, "-c", request.TargetClient);
        ServerUtilities.AddValue(
            arguments,
            "-d",
            request.Delay is TimeSpan delay
                ? ((long)delay.TotalMilliseconds).ToString(CultureInfo.InvariantCulture)
                : null);
        ServerUtilities.AddValue(arguments, "-F", request.Format);
        if (request.Message.Length > 0)
        {
            ServerUtilities.EndOptions(arguments);
            arguments.Add(request.Message);
        }

        return arguments;
    }

    /// <summary>Shows a message on a client.</summary>
    /// <param name="request">What to show, and how.</param>
    /// <param name="cancellationToken">Cancels the tmux command.</param>
    /// <returns>
    /// The rendered lines when <see cref="DisplayMessageRequest.ReturnText" />
    /// is set (empty when nothing was printed), or <see langword="null" /> when
    /// the request did not ask to return text.
    /// </returns>
    /// <remarks>
    /// tmux reports a bad format on its error stream rather than by failing, so
    /// a message it would not render is logged and answered with nothing.
    /// </remarks>
    [UnsupportedOSPlatform("windows")]
    public async Task<IReadOnlyList<string>?> DisplayMessageAsync(
        DisplayMessageRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        (TmuxVersion? resolvedVersion, string? resolvedRawVersion) =
            await ResolveCapabilityVersionAsync(request.NoExpand, cancellationToken)
                .ConfigureAwait(false);
        List<string> arguments = BuildDisplayMessageArguments(request, resolvedVersion, resolvedRawVersion);

        TmuxCommandResult result = await _commandDispatcher
            .ExecuteAsync(arguments, cancellationToken)
            .ConfigureAwait(false);
        if (result.ExitCode == 0)
        {
            return request.ReturnText ? result.StandardOutputLines : null;
        }

        if (Connection?.Options.Logger is ILogger logger)
        {
            LogDisplayMessageRefused(logger, string.Join('\n', result.StandardErrorLines));
        }

        return null;
    }
}
