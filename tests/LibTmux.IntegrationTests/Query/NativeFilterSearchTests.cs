using System.Runtime.Versioning;
using LibTmux.IntegrationTests.Infrastructure;
using LibTmux.IntegrationTests.Transport;
using LibTmux.Query;

namespace LibTmux.IntegrationTests.Query;

[UnsupportedOSPlatform("windows")]
public sealed class NativeFilterSearchTests
{
    [UnixFact]
    public async Task Session_name_filters_match_the_live_session_and_its_windows_and_panes()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        await raw.ExecuteAsync(["rename-session", "-t", "$0", "devbox"], token);
        await raw.ExecuteAsync(["new-session", "-d", "-s", "prod"], token);

        var filter = new UnsafeTmuxFilter("#{==:#{session_name},devbox}");
        Session match = Assert.Single(await server.SearchSessionsAsync(filter, token));
        Assert.Equal("devbox", match.Snapshot?["session_name"]);
        Assert.Single(await server.SearchWindowsAsync(filter, token));
        Assert.Single(await server.SearchPanesAsync(filter, token));

        QueryDocument document = QueryEdgeParser.ParseNameContains(QueryTarget.Session, "dev");
        Assert.Equal(QueryTarget.Session, document.Target);
        Assert.Equal(QueryDocument.CurrentSchema, document.Schema);
        Assert.Equal(QueryDocument.CurrentVersion, document.Version);
        Func<Session, bool> matches = document.Compile<Session>();
        Session local = Assert.Single(await server.GetSessionsAsync(token), session => matches(session));
        Assert.Equal(match.Id, local.Id);
    }

    [Fact(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    public async Task A_native_filter_can_match_a_local_predicate()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        await raw.ExecuteAsync(["rename-session", "-t", "$0", "devbox"], token);
        await raw.ExecuteAsync(["new-session", "-d", "-s", "prod"], token);

        IReadOnlyList<Session> pushedDown = await server.SearchSessionsAsync(
            new UnsafeTmuxFilter("#{m:dev*,#{session_name}}"),
            token);
        List<Session> local = (await server.GetSessionsAsync(token))
            .Where(session => session.Snapshot?["session_name"]?.StartsWith("dev", StringComparison.Ordinal) == true)
            .ToList();

        // This one supported expression agrees; raw filters make no general
        // equivalence guarantee with the typed query vocabulary.
        Assert.Single(pushedDown);
        Assert.Single(local);
        Assert.Equal(local[0].Id, pushedDown[0].Id);
    }

    [Fact(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    public async Task An_unknown_tmux_filter_token_yields_no_rows_rather_than_an_error()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);

        // tmux evaluates the raw text itself, so a token it does not know is
        // simply false. This is exactly why the type is named unsafe: the
        // closed catalog cannot protect a caller here.
        IReadOnlyList<Session> matched = await server.SearchSessionsAsync(
            new UnsafeTmuxFilter("#{==:#{not_a_real_token},x}"),
            token);

        Assert.Empty(matched);
        Assert.NotEmpty(await server.GetSessionsAsync(token));
    }

    [Fact(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    public async Task Searches_and_listings_preserve_read_failures()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        await raw.ExecuteAsync(["kill-server"], token);

        await Assert.ThrowsAnyAsync<LibTmuxException>(
            () => server.SearchSessionsAsync(new UnsafeTmuxFilter("1"), token));
        await Assert.ThrowsAnyAsync<LibTmuxException>(() => server.GetSessionsAsync(token));
    }

    private static Task<Server> ConnectAsync(
        RawTmuxTestContext raw,
        CancellationToken token) =>
        Server.ConnectAsync(
            new ServerConnectionOptions
            {
                TmuxBinaryPath = raw.TmuxBinaryPath,
                SocketPath = raw.SocketPath,
                ConfigurationFile = "/dev/null",
            },
            token);
}
