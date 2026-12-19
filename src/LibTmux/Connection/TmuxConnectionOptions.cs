using System.Collections.ObjectModel;
using LibTmux.Internal;
using Microsoft.Extensions.Logging;

namespace LibTmux;

internal sealed class PsmuxPreviewOptions : IEquatable<PsmuxPreviewOptions>
{
    internal PsmuxPreviewOptions(string expectedBinarySha256, string dataDirectory)
    {
        ExpectedBinarySha256 = PsmuxCompatibility.ValidateExpectedBinarySha256(
            expectedBinarySha256,
            nameof(expectedBinarySha256));
        DataDirectory = PsmuxCompatibility.NormalizeDataDirectory(
            dataDirectory,
            nameof(dataDirectory));
    }

    internal string ExpectedBinarySha256 { get; }

    internal string DataDirectory { get; }

    public bool Equals(PsmuxPreviewOptions? other) =>
        other is not null
        && string.Equals(
            ExpectedBinarySha256,
            other.ExpectedBinarySha256,
            StringComparison.Ordinal)
        && string.Equals(DataDirectory, other.DataDirectory, StringComparison.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as PsmuxPreviewOptions);

    public override int GetHashCode() => HashCode.Combine(ExpectedBinarySha256, DataDirectory);
}

/// <summary>Configures a tmux server connection without mutating process-wide state.</summary>
/// <remarks>
/// Every option is set through an initializer. A constructor parameter binds
/// at the call site when it compiles, so adding one would break an assembly
/// already built against the old signature - and this is the type most likely
/// to grow one.
/// </remarks>
public sealed record ServerConnectionOptions
{
    private readonly string _tmuxBinaryPath = "tmux";
    private readonly string? _socketName;
    private readonly string? _socketPath;
    private readonly string? _configurationFile;
    private readonly TmuxColorMode _colorMode;
    private readonly TmuxTransportMode _transportMode;
    private readonly IReadOnlyDictionary<string, string?>? _childEnvironment;
    private readonly TimeSpan? _commandTimeout;
    private readonly int? _maxCapturedBytesPerStream;
    private readonly int? _controlModeEventBufferCapacity;
    private readonly int? _controlModeEventBufferMaxBytes;

    /// <summary>Gets how one-shot commands reach tmux.</summary>
    /// <remarks>
    /// Defaults to <see cref="TmuxTransportMode.Automatic" />. Set
    /// <see cref="TmuxTransportMode.Process" /> to avoid attaching a shared
    /// control client on tmux 3.7 or newer without changing
    /// <c>LIBTMUX_CONTROL_TRANSPORT</c>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a defined <see cref="TmuxTransportMode" />.</exception>
    public TmuxTransportMode TransportMode
    {
        get => _transportMode;
        init
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(value),
                    value,
                    $"Unknown tmux transport mode. Use {nameof(TmuxTransportMode.Automatic)} or {nameof(TmuxTransportMode.Process)}.");
            }

            _transportMode = value;
        }
    }

    /// <summary>Gets the clock <see cref="CommandTimeout" /> runs on, or null for the system clock.</summary>
    /// <remarks>
    /// Internal, for tests that must decide when a command's time has run out
    /// rather than leave it to how long a process takes to start.
    /// </remarks>
    internal TimeProvider? Clock { get; init; }

    /// <summary>Gets the tmux executable path.</summary>
    /// <remarks>
    /// One-shot commands travel over one control client the library keeps on
    /// each server, so this executable is started once for that client
    /// (<c>-C attach-session</c>) and again only for the commands that stay on a
    /// process, such as <c>wait-for</c>, <c>new-session</c> and the
    /// <c>kill-*</c> commands. A wrapper or shim that reads each command's
    /// arguments does not see the commands the client carries. A wrapper that
    /// fails or alters the client's launch leaves every command on a process.
    /// </remarks>
    /// <exception cref="ArgumentException">The path is empty or whitespace.</exception>
    public string TmuxBinaryPath
    {
        get => _tmuxBinaryPath;
        init
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            _tmuxBinaryPath = value;
        }
    }

    /// <summary>Gets the explicit socket name.</summary>
    /// <remarks>
    /// With no socket path, name or name factory, the connection reads
    /// <c>LIBTMUX_SOCKET_PATH</c>, then <c>LIBTMUX_SOCKET</c>, from
    /// <see cref="ChildEnvironment" /> and then from the process. When neither
    /// is set it passes neither <c>-L</c> nor <c>-S</c>, and tmux picks the
    /// server itself: the one named by <c>TMUX</c>, otherwise the socket named
    /// <c>default</c> under <c>TMUX_TMPDIR</c>. <c>TMUX</c> is read once, when
    /// the connection opens.
    /// </remarks>
    /// <exception cref="ArgumentException">The name is empty or whitespace.</exception>
    public string? SocketName
    {
        get => _socketName;
        init
        {
            if (value is not null)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(value);
            }

            _socketName = value;
        }
    }

    /// <summary>Gets the explicit socket path.</summary>
    /// <exception cref="ArgumentException">The path is empty or whitespace.</exception>
    public string? SocketPath
    {
        get => _socketPath;
        init
        {
            if (value is not null)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(value);
            }

            _socketPath = value;
        }
    }

    /// <summary>Gets the deferred socket-name factory.</summary>
    public Func<string>? SocketNameFactory { get; init; }

    /// <summary>Gets the tmux configuration file.</summary>
    /// <exception cref="ArgumentException">The path is empty or whitespace.</exception>
    public string? ConfigurationFile
    {
        get => _configurationFile;
        init
        {
            if (value is not null)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(value);
            }

            _configurationFile = value;
        }
    }

    /// <summary>Gets the requested tmux color mode.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The mode is not a defined value.</exception>
    public TmuxColorMode ColorMode
    {
        get => _colorMode;
        init
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(ColorMode));
            }

            _colorMode = value;
        }
    }

    /// <summary>Gets the post-connect initializer.</summary>
    public Func<Server, CancellationToken, ValueTask>? InitializeAsync { get; init; }

    /// <summary>Gets the child-process environment overrides.</summary>
    /// <exception cref="ArgumentException">
    /// A name is empty, contains NUL or <c>=</c>, or a value contains NUL.
    /// </exception>
    public IReadOnlyDictionary<string, string?>? ChildEnvironment
    {
        get => _childEnvironment;
        init => _childEnvironment = CopyChildEnvironment(value);
    }

    /// <summary>Gets the connection logger.</summary>
    public ILogger? Logger { get; init; }

    /// <summary>Gets how long one tmux command may run, or null to wait indefinitely.</summary>
    /// <remarks>
    /// A tmux that stops answering otherwise hangs the caller until its own
    /// cancellation token fires, and forever if it passed none. On expiry the
    /// command throws <see cref="TmuxTransportException" /> whose
    /// <see cref="LibTmuxException.Dispatch" /> is
    /// <see cref="TmuxDispatchState.Unknown" />: tmux may already have acted.
    /// A caller's own cancellation still wins, and reads as cancellation.
    /// Connecting is bounded by it too: reading the version and the server's
    /// generation are tmux commands like any other. A <c>wait-for</c> that waits
    /// for a signal or a lock is not: it waits for another client by design.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The timeout does not run forward.</exception>
    public TimeSpan? CommandTimeout
    {
        get => _commandTimeout;
        init
        {
            if (value is TimeSpan limit && limit <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(CommandTimeout),
                    limit,
                    "A command timeout runs forward.");
            }

            _commandTimeout = value;
        }
    }

    /// <summary>Gets the largest output one command may capture, in bytes.</summary>
    /// <remarks>
    /// Defaults to 64 MiB. A command whose output passes it fails rather than
    /// growing without bound, so a service that runs many captures at once can
    /// bound what one of them costs. Raise it for a capture that legitimately
    /// needs more.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The ceiling does not count upward.</exception>
    public int? MaxCapturedBytesPerStream
    {
        get => _maxCapturedBytesPerStream;
        init
        {
            if (value is int bytes && bytes <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(MaxCapturedBytesPerStream),
                    bytes,
                    "A capture ceiling counts upward.");
            }

            _maxCapturedBytesPerStream = value;
        }
    }

    /// <summary>Gets how many control-mode events are buffered before pane output is dropped.</summary>
    /// <remarks>
    /// Defaults to 512. A consumer slower than its panes loses the oldest output
    /// of the pane with the most waiting, and is told so by
    /// <see cref="TmuxEventsDroppedEvent" />; the pane is then paused for that
    /// client until the consumer catches up. Raising this buys time rather than
    /// memory without bound.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The capacity holds no events.</exception>
    public int? ControlModeEventBufferCapacity
    {
        get => _controlModeEventBufferCapacity;
        init
        {
            if (value is int events && events <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(ControlModeEventBufferCapacity),
                    events,
                    "An event buffer holds at least one event.");
            }

            _controlModeEventBufferCapacity = value;
        }
    }

    /// <summary>Gets the UTF-8 payload byte ceiling for buffered control-mode notifications.</summary>
    /// <remarks>
    /// Defaults to 4 MiB. This counts decoded output, notification names and
    /// arguments, and exit reasons; object overhead is bounded separately by
    /// <see cref="ControlModeEventBufferCapacity" />. Oldest events are discarded
    /// until both limits hold. An event larger than the byte ceiling is dropped.
    /// An oversized exit reason is omitted while the terminal event is retained.
    /// Every discard is reported by <see cref="TmuxEventsDroppedEvent" />.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The byte ceiling is not positive.</exception>
    public int? ControlModeEventBufferMaxBytes
    {
        get => _controlModeEventBufferMaxBytes;
        init
        {
            if (value is int bytes && bytes <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(ControlModeEventBufferMaxBytes), bytes,
                    "An event buffer holds at least one payload byte.");
            }

            _controlModeEventBufferMaxBytes = value;
        }
    }

    /// <summary>Gets what every tmux invocation on this connection passes through, or null.</summary>
    /// <remarks>
    /// <para>
    /// It sees each tmux client the connection starts to run a command:
    /// single commands, chains, and the version probe and server discovery a
    /// connection makes first. A control-mode client is one long-lived process
    /// and does not pass through it.
    /// </para>
    /// <para>
    /// It sees what tmux is asked, which is more than was requested for a
    /// command against a pane, window, session, or one of their tables: two
    /// commands in front check that the server is still the one the handle was
    /// read from. An answer made in tmux's place has to start with that
    /// server's generation line.
    /// </para>
    /// <para>
    /// A command runs its interceptor inside <see cref="CommandTimeout" /> and
    /// the command's span, so a retry shares both. The version probe and the
    /// discovery a connection makes first are bounded by the same timeout but
    /// are not recorded as commands. An exception the interceptor throws
    /// reaches the caller unchanged. Running a command again repeats whatever
    /// it did; <see cref="LibTmuxException.Dispatch" /> on a failure says
    /// whether tmux may already have acted.
    /// </para>
    /// </remarks>
    public TmuxInterceptor? Interceptor { get; init; }

    internal PsmuxPreviewOptions? PsmuxPreview { get; init; }

    private static ReadOnlyDictionary<string, string?>? CopyChildEnvironment(
        IReadOnlyDictionary<string, string?>? childEnvironment)
    {
        if (childEnvironment is null)
        {
            return null;
        }

        Dictionary<string, string?> copy = new(StringComparer.Ordinal);
        foreach ((string key, string? value) in childEnvironment)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(key);
            if (key.Contains('\0') || key.Contains('='))
            {
                throw new ArgumentException(
                    "Child environment variable names cannot contain NUL or '='.",
                    nameof(childEnvironment));
            }

            if (value is not null && value.Contains('\0'))
            {
                throw new ArgumentException(
                    "Child environment variable values cannot contain NUL.",
                    nameof(childEnvironment));
            }

            copy.Add(key, value);
        }

        return new ReadOnlyDictionary<string, string?>(copy);
    }

    /// <summary>Gets conventional connection defaults.</summary>
    public static ServerConnectionOptions Default { get; } = new();

    internal static ServerConnectionOptions ForPsmux(PsmuxConnectionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new ServerConnectionOptions
        {
            TmuxBinaryPath = options.ExecutablePath,
            SocketName = options.NamespaceName,
            Logger = options.Logger,
            PsmuxPreview = new PsmuxPreviewOptions(
                options.ExpectedBinarySha256,
                options.DataDirectory),
        };
    }
}
