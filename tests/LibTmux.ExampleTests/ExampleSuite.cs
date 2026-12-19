using System.Runtime.Versioning;
using LibTmux.Engineering;
using LibTmux.Examples;
using LibTmux.Examples.Snippets;

namespace LibTmux.ExampleTests;

/// <summary>Examples set process-wide variables, so they run one at a time.</summary>
[CollectionDefinition("Examples", DisableParallelization = true)]
public sealed class OneExampleAtATime;

/// <summary>Runs every ordinary tmux example against live tmux, one test each.</summary>
[Collection("Examples")]
[UnsupportedOSPlatform("windows")]
public sealed class ExampleSuite
{
    public static TheoryData<string> Examples =>
    [
        .. ExampleCase.Discover().Select(example => $"{example.Topic}.{example.Id}"),
    ];

    [Theory]
    [MemberData(nameof(Examples))]
    public async Task Example_runs_against_live_tmux(string name)
    {
        ExampleCase example = Find(name);
        TmuxVersion running = await TmuxVersion.DetectAsync(
            WorkspaceSocketRoot.TestTmux(),
            TestContext.Current.CancellationToken);
        Assert.SkipWhen(example.WhyNotOn(running) is not null, $"This example {example.WhyNotOn(running)}.");
        await example.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Quick_start_and_borrowed_session_leave_existing_sessions_running()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using ExampleNamespace shared = await ExampleNamespace.EnterAsync("SharedServer", token);
        await using OwnedServerScope named = await Server.CreateOwnedAsync(
            new ServerConnectionOptions { SocketName = "quickstart", TmuxBinaryPath = WorkspaceSocketRoot.TestTmux() },
            token);
        Session existing = await named.Value.CreateSessionAsync(new NewSessionRequest { Name = "keep" }, token);

        string[] before = Entries();
        await OneShot.ConnectAndBuild();
        Assert.Equal(existing.Id, Assert.Single(await named.Value.GetSessionsAsync(token)).Id);

        Assert.Equal(before, Entries());

        await OneShot.BorrowForOneSession();
        Assert.Equal(shared.Session.Id, Assert.Single(await shared.Server.GetSessionsAsync(token)).Id);

        static string[] Entries() => [.. Directory.EnumerateFileSystemEntries(
            ExampleNamespace.SocketRoot, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];
    }

    // A suite that discovered nothing would otherwise pass every test it has.
    [Fact]
    public void At_least_one_example_is_published() => Assert.NotEmpty(ExampleCase.Discover());

    private static ExampleCase Find(string name) =>
        ExampleCase.Discover().Single(
            example => string.Equals($"{example.Topic}.{example.Id}", name, StringComparison.Ordinal));
}
