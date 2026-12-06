using System.Globalization;
using System.Runtime.Versioning;
using LibTmux.Internal;
using LibTmux.Support;

namespace LibTmux;

public sealed partial class Server
{
    internal const string ProgramCapabilityId = "owned-terminal-program";
    private static readonly TimeSpan ProgramAcquisitionBudget = TimeSpan.FromSeconds(10);

    /// <summary>Starts an application in a private tmux session and returns its owner.</summary>
    /// <remarks>
    /// <para>
    /// This requires a local daemon already running tmux 3.7 or newer. The
    /// launcher waits until its pane is ready before it executes literal
    /// arguments. The server and its other sessions remain borrowed.
    /// </para>
    /// <para>
    /// Cancellation during acquisition cleans up the private session before
    /// returning. Dispose the returned owner to terminate and remove its
    /// session. An observation of its exit can be cancelled independently.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The executable, arguments and environment exceed tmux's command size.</exception>
    /// <exception cref="TmuxVersionTooLowException">The daemon cannot reliably retain final output.</exception>
    /// <exception cref="LibTmuxException">The daemon is absent, replaced, or failed to create the session.</exception>
    /// <exception cref="OperationCanceledException">Acquisition was cancelled.</exception>
    [UnsupportedOSPlatform("windows")]
    public async Task<Program> RunProgramAsync(
        ProgramOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        TmuxConnection connection = Connection
            ?? throw new InvalidOperationException("The server handle has no connection.");
        (ServerGeneration? Generation, TmuxVersion Version)? identity = await connection
            .ReadIdentityAsync(cancellationToken).ConfigureAwait(false);
        if (identity is not { Generation: ServerGeneration generation, Version: TmuxVersion version })
        {
            throw new TmuxProtocolException(
                "Start a local tmux daemon before running an owned terminal program.", TmuxDispatchState.NotDispatched);
        }

        if (Generation is ServerGeneration expected && expected != generation)
        {
            throw new StaleServerGenerationException("The program's daemon generation changed.", expected, generation);
        }

        TmuxVersion required = Support.Capabilities.SinceOf(ProgramCapabilityId);
        if (version < required)
        {
            throw new TmuxVersionTooLowException(
                $"Owned terminal programs require tmux {required}, detected {version}.",
                required, version, TmuxDispatchState.NotDispatched, ProgramCapabilityId, "new-session");
        }

        cancellationToken.ThrowIfCancellationRequested();
        string name = "libtmux-program-" + Guid.NewGuid().ToString("N");
        DirectoryInfo directory = Directory.CreateTempSubdirectory(name + "-");
        var session = new NewSessionRequest
        {
            Name = name,
            WindowName = "program",
            Width = options.Width.ToString(CultureInfo.InvariantCulture),
            Height = options.Height.ToString(CultureInfo.InvariantCulture),
        };
        string[] arguments =
        [
            .. BuildNewSessionArguments(session, TmuxCreationReceipt.Format),
            "-e", "BASH_ENV=", "-e", "ENV=",
            "--", "/bin/sh", "-c", Program.Launcher, directory.FullName,
            options.WorkingDirectory ?? string.Empty,
            .. options.Environment.Select(static entry => $"{entry.Key}={entry.Value}"),
            "--", options.Executable, .. options.Arguments,
        ];

        Program? owner = null;
        bool creating = false;
        bool releasing = false;
        using var acquisition = new CancellationTokenSource(ProgramAcquisitionBudget);
        try
        {
            TmuxCommandRequest planned = TmuxGenerationGuard.CreateRequest(
                generation, [arguments], new string('x', TmuxGenerationGuard.MarkerLength));
            if (!planned.FitsNativeArgumentBudget(Versions.FenceBudget))
            {
                throw new ArgumentException("The program arguments and environment exceed tmux's command size.", nameof(options));
            }

            // The parked launcher cannot execute the application until this
            // method claims the pane and the caller passes the cancellation check.
            cancellationToken.ThrowIfCancellationRequested();
            creating = true;
            TmuxCommandResult creation = await connection.CreateEntityDispatcher(generation)
                .ExecuteAsync(arguments, acquisition.Token).ConfigureAwait(false);
            TmuxCommandFailure.ThrowIfFailed(creation, "create a private program session");
            TmuxCreationReceipt receipt = TmuxCreationReceipt.Parse(creation);
            if (receipt.Generation != generation)
            {
                throw new StaleServerGenerationException(
                    "The program was created on a different daemon generation.", generation, receipt.Generation);
            }

            owner = new Program(connection, receipt, name, directory.FullName, options.Height);
            await owner.ArmAsync(acquisition.Token).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            releasing = true;
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "release"), string.Empty, acquisition.Token)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return owner;
        }
        catch (Exception error)
        {
            try
            {
                if (releasing && owner is not null)
                {
                    await owner.DisposeAsync().ConfigureAwait(false);
                }
                else if (creating)
                {
                    await Program.RecoverAcquisitionAsync(connection, generation, name, directory.FullName)
                        .ConfigureAwait(false);
                }
                else
                {
                    directory.Delete();
                }
            }
            catch (Exception cleanup)
            {
                error.Data["LibTmux.CleanupFailure"] = cleanup;
                error.Data["LibTmux.ProgramSession"] = name;
                if (owner is not null)
                {
                    error.Data["LibTmux.Program"] = owner;
                }
            }

            throw;
        }
    }

    /// <summary>Runs a callback with an owned program and awaits its cleanup.</summary>
    /// <remarks>
    /// The deadline and caller cancellation end the scope even while the
    /// callback is waiting. The callback receives that same token. If the
    /// callback and cleanup both fail, the primary exception carries the
    /// cleanup error and retryable owner in its <see cref="Exception.Data" />
    /// under <c>LibTmux.CleanupFailure</c> and <c>LibTmux.Program</c>.
    /// </remarks>
    /// <exception cref="TimeoutException">The owning deadline expired.</exception>
    /// <exception cref="OperationCanceledException">The owning token was cancelled.</exception>
    /// <exception cref="LibTmuxException">Acquisition or cleanup failed.</exception>
    [UnsupportedOSPlatform("windows")]
    public async Task<TResult> WithProgramAsync<TResult>(
        ProgramOptions options,
        Func<Program, CancellationToken, Task<TResult>> work,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);
        using var scope = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (timeout is TimeSpan limit)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(limit, TimeSpan.Zero, nameof(timeout));
            scope.CancelAfter(limit);
        }

        Program program;
        try
        {
            program = await RunProgramAsync(options, scope.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException error) when (TimedOut())
        {
            throw new TimeoutException("Acquiring the terminal program timed out.", error);
        }

        TResult result;
        try
        {
            scope.Token.ThrowIfCancellationRequested();
            result = await work(program, scope.Token).WaitAsync(scope.Token).ConfigureAwait(false);
            scope.Token.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException error) when (TimedOut())
        {
            var failure = new TimeoutException("The owned terminal program's scope timed out.", error);
            await ReleaseProgramAsync(program, failure).ConfigureAwait(false);
            throw failure;
        }
        catch (Exception error)
        {
            await ReleaseProgramAsync(program, error).ConfigureAwait(false);
            throw;
        }

        await ReleaseProgramAsync(program, primary: null).ConfigureAwait(false);
        if (TimedOut())
        {
            throw new TimeoutException("The owned terminal program's scope timed out during cleanup.");
        }

        scope.Token.ThrowIfCancellationRequested();
        return result;

        bool TimedOut() => !cancellationToken.IsCancellationRequested && scope.IsCancellationRequested;
    }

    [UnsupportedOSPlatform("windows")]
    private static async Task ReleaseProgramAsync(Program program, Exception? primary)
    {
        try
        {
            await program.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception cleanup)
        {
            Exception reported = primary ?? cleanup;
            reported.Data["LibTmux.Program"] = program;
            if (primary is null)
            {
                throw;
            }

            primary.Data["LibTmux.CleanupFailure"] = cleanup;
        }
    }
}
