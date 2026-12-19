using System.Diagnostics;
using LibTmux.Internal;

namespace LibTmux.Psmux.Internal;

internal sealed class PsmuxConnectionProfile : MultiplexerConnectionProfile
{
    internal PsmuxConnectionProfile(string expectedBinarySha256, string dataDirectory)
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

    internal override string EndpointKind => "psmux";

    internal override string EndpointPrimary => DataDirectory;

    internal override bool OmitUnicodeFlag => true;

    internal override bool InheritServerVariable => false;

    internal override bool SupportsControlMode => false;

    internal override void ConfigureFrozenEnvironment(IDictionary<string, string?> environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        environment["PSMUX_DATA_DIR"] = DataDirectory;
    }

    internal override void ApplyProcessEnvironment(
        ProcessStartInfo startInfo,
        ServerConnectionOptions options)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        ArgumentNullException.ThrowIfNull(options);
        if (PsmuxProcessEnvironment.ForwardsDataDirectoryThroughWsl(options))
        {
            PsmuxProcessEnvironment.ForwardDataDirectoryThroughWsl(startInfo);
        }
    }

    internal override ValueTask VerifyBeforeStartAsync(
        ServerConnectionOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new ValueTask(
            PsmuxBinaryTrust.VerifyAsync(
                options.TmuxBinaryPath,
                ExpectedBinarySha256,
                cancellationToken));
    }

    internal override MultiplexerDialect CreateDialect(
        Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>> execute,
        Func<TmuxCommandRequest, CancellationToken, Task<TmuxCommandResult>> executeVersion,
        ServerConnectionOptions options,
        string? resolvedSocketName) =>
        new PsmuxDialect(execute, executeVersion, options, resolvedSocketName);

    public override bool Equals(MultiplexerConnectionProfile? other) =>
        other is PsmuxConnectionProfile psmux
        && string.Equals(
            ExpectedBinarySha256,
            psmux.ExpectedBinarySha256,
            StringComparison.Ordinal)
        && string.Equals(DataDirectory, psmux.DataDirectory, StringComparison.Ordinal);

    public override int GetHashCode() => HashCode.Combine(ExpectedBinarySha256, DataDirectory);

    internal static ServerConnectionOptions CreateConnectionOptions(PsmuxConnectionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new ServerConnectionOptions
        {
            TmuxBinaryPath = options.ExecutablePath,
            SocketName = options.NamespaceName,
            Logger = options.Logger,
            DialectProfile = new PsmuxConnectionProfile(
                options.ExpectedBinarySha256,
                options.DataDirectory),
        };
    }
}
