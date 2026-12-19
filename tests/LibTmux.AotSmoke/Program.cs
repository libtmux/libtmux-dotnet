using System.Runtime.Versioning;
using LibTmux.Engineering;
using LibTmux.Query;
using LibTmux.Query.Json;
using LibTmux.Testing;

namespace LibTmux.AotSmoke;

/// <summary>Drives the library from an ahead-of-time published binary.</summary>
/// <remarks>
/// Trim/AOT warnings only surface once something is published that way and
/// run; this exercises entity queries and live operations without suppressions.
/// </remarks>
[UnsupportedOSPlatform("windows")]
internal static class Program
{
    private static async Task<int> Main()
    {
        if (OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine("tmux does not run on Windows.");
            return 1;
        }

        // Connecting reads a running server's generation, so the server is
        // started rather than assumed. The scope kills it on the way out.
        TmuxTestFactory factory = new();
        TmuxTestOptions options = new(new ServerConnectionOptions
            {
                TmuxBinaryPath = WorkspaceSocketRoot.TestTmux(),
                SocketName = $"libtmux-aot-{Guid.NewGuid():N}"[..24],
                ConfigurationFile = "/dev/null",
            });

        await using TemporaryHierarchyScope scope = await factory.CreateHierarchyAsync(options);
        {
            QueryDocument query =
                QueryEdgeParser.ParseNameContains(QueryTarget.Session, "aot");
            bool queryRoundTrips =
                QueryJson.Deserialize(QueryJson.Serialize(query)) == query;
            Server server = scope.Server;
            Session session = scope.Session;
            Window window = scope.Window;
            Pane pane = scope.Pane;

            Server captured = await server.CaptureSnapshotAsync(SnapshotDepth.Panes);
            string expectedName = session.Name;
            Func<Session, bool> compiledSession = QueryEdgeParser
                .ParseNameContains(QueryTarget.Session, expectedName)
                .CompileSession();
            bool queryMatches = compiledSession(captured.Sessions.Single());
            WindowId expectedWindowId = window.Id;
            PaneId expectedPaneId = pane.Id;
            IReadOnlyList<Session> exprMatched = captured.Sessions.Matching(s => s.Name == expectedName);
            IReadOnlyList<Window> docMatched = captured.Windows.Matching(
                QueryExtensions.Translate<Window>(w => w.Id == expectedWindowId));
            IReadOnlyList<Pane> cancelMatched = captured.Panes.Matching(
                QueryExtensions.Translate<Pane>(p => p.Id == expectedPaneId),
                CancellationToken.None);
            bool entityMatching = queryMatches
                && exprMatched.Count == 1
                && docMatched.Count == 1
                && cancelMatched.Count == 1;

            IReadOnlyList<Session> liveSessions = await server.QuerySessionsAsync(s => s.Name == expectedName);
            IReadOnlyList<Window> liveWindows = await session.QueryWindowsAsync(w => w.Id == expectedWindowId);
            IReadOnlyList<Pane> livePanes = await window.QueryPanesAsync(p => p.Id == expectedPaneId);
            IReadOnlyList<Client> liveClients = await server.QueryClientsAsync(c => c.IsControlClient);
            bool liveQueries = liveSessions.Count == 1
                && liveWindows.Count == 1
                && livePanes.Count == 1
                && liveClients.Count == 0;

            Task<PaneWaitResult> textWait = pane.WaitForTextAsync(
                PaneWaitRequest.FromTextPatterns(["aot-observer-ready"], simpleMatch: true)
                    with { Timeout = TimeSpan.FromSeconds(3), AllowPollingFallback = true });
            await pane.SendKeysAsync(new SendKeysRequest
            {
                Text = "printf 'aot-%s\\n' observer-ready",
                Literal = true,
            });
            PaneWaitResult textObserved = await textWait;
            bool observerWorks = (textObserved.Outcome is PaneWaitOutcome.Matched
                or PaneWaitOutcome.PresentAtEntry)
                && textObserved.Tail.Any(line => line.Contains(
                    "aot-observer-ready", StringComparison.Ordinal));

            await window.Options.SetAsync(new SetOptionRequest("automatic-rename", "off"));
            TmuxOption option = (await window.Options.GetAsync(
                new GetOptionRequest("automatic-rename")))[0];

            await server.Buffers.SetAsync("aot", "libtmux-aot");
            string buffer = await server.Buffers.GetAsync("libtmux-aot");

            Server inspected = await server.InspectAsync()
                ?? throw new InvalidOperationException("The owned daemon disappeared.");
            PaneId wanted = pane.Id;
            QueryDocument source = QueryExtensions.Translate<Pane>(candidate => candidate.Id == wanted);
            QueryResult<Pane> exact = await source.Plan<Pane>(inspected.DaemonVersion!.Value, QueryPushdown.Require)
                .ExecuteAsync(inspected);
            string sessionName = session.Name;
            QueryDocument graph = QueryExtensions.Translate<Window>(candidate => candidate.Panes.Any()
                && candidate.LinkedSessions.Any(parent => parent.Name == sessionName));
            QueryPlan<Window> graphPlan = graph.Plan<Window>(inspected.DaemonVersion.Value);
            QueryResult<Window> related = await graphPlan.ExecuteAsync(inspected);
            bool sourceQueries = exact.Count == 1 && exact[0].Id == wanted
                && related.Count == 1 && related[0].Panes.Count == 1
                && related[0].LinkedSessions.Single().Name == sessionName
                && graphPlan.PushedPredicate is null && graphPlan.ResidualPredicate is not null;
            Console.WriteLine($"query-source {sourceQueries}");
            Console.WriteLine($"query-entity {entityMatching}");
            Console.WriteLine($"query-live {liveQueries}");
            Console.WriteLine($"pane-observer {observerWorks}");

            Console.WriteLine($"session {session.Name}");
            Console.WriteLine($"pane    {pane.Width}x{pane.Height}");
            Console.WriteLine($"option  {option.Value.Raw}");
            Console.WriteLine($"buffer  {buffer}");
            Console.WriteLine($"query-json {queryRoundTrips}");
            return option.Value.Boolean == false
                && buffer == "aot"
                && queryRoundTrips
                && entityMatching
                && liveQueries
                && sourceQueries
                && observerWorks
                ? 0
                : 1;
        }
    }
}
