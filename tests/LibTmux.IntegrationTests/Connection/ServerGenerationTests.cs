using System.Diagnostics;
using System.Reflection;
using System.Runtime.Versioning;
using LibTmux.IntegrationTests.Infrastructure;
using LibTmux.IntegrationTests.Parity;
using LibTmux.IntegrationTests.Transport;
using LibTmux.Internal;

namespace LibTmux.IntegrationTests.Connection;

[CollectionDefinition("Process environment", DisableParallelization = true)]
public sealed class ProcessEnvironmentCollectionDefinition
{
}

[Collection("Process environment")]
[UnsupportedOSPlatform("windows")]
public sealed class ServerGenerationTests
{
    [UnixFact]
    public async Task Inspection_reads_live_identity_without_initializing_or_starting_a_daemon()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext context = await RawTmuxTestContext.StartAsync(token);
        int initialized = 0;
        Server endpoint = Server.Open(new ServerConnectionOptions
        {
            TmuxBinaryPath = context.TmuxBinaryPath,
            SocketPath = context.SocketPath,
            ConfigurationFile = "/dev/null",
            InitializeAsync = (_, _) =>
            {
                initialized++;
                throw new InvalidOperationException("Inspection ran an initializer.");
            },
        });
        RawTmuxResult before = await context.ExecuteAsync(["list-sessions", "-F", "#{session_id}"], token);

        Server inspected = Assert.IsType<Server>(await endpoint.InspectAsync(token));
        RawTmuxResult version = await context.ExecuteAsync(["display-message", "-p", "#{version}"], token);
        Assert.Equal(TmuxVersion.Parse(Assert.Single(version.StandardOutputLines)), inspected.DaemonVersion);
        Assert.False(inspected.Sessions.IsCaptured);
        Assert.Same(inspected, await inspected.ConnectAsync(token));
        Assert.Equal(0, initialized);
        Assert.Equal(before.StandardOutputLines,
            (await context.ExecuteAsync(["list-sessions", "-F", "#{session_id}"], token)).StandardOutputLines);

        Assert.Equal(0, (await context.ExecuteAsync(["kill-server"], token)).ExitCode);
        await context.WaitForSettledAsync(token);
        Assert.Null(await endpoint.InspectAsync(token));
        Assert.Null(await inspected.InspectAsync(token));
        Assert.Equal(1, (await context.ExecuteAsync(["list-sessions"], token)).ExitCode);
        Assert.Equal(0, initialized);
    }

    [UnixFact]
    public async Task Named_buffer_availability_agrees_with_the_daemons_command_guard()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext context = await RawTmuxTestContext.StartAsync(token);
        Server connected = await Server.ConnectAsync(new ServerConnectionOptions
        {
            TmuxBinaryPath = context.TmuxBinaryPath,
            SocketPath = context.SocketPath,
            ConfigurationFile = "/dev/null",
        }, token);
        const string id = "buffer-delete-named";
        TmuxCapability capability = connected.Capabilities[id];
        Assert.Equal("3.4", capability.Since.Raw);
        await connected.Buffers.SetAsync("keep", "example", cancellationToken: token);

        if (connected.Version >= TmuxVersion.Parse("3.4"))
        {
            Assert.Equal(TmuxCapabilityState.Supported, capability.State);
            await connected.Buffers.DeleteAsync("example", token);
            Assert.DoesNotContain(await connected.Buffers.GetAllAsync(token), item => item.Name == "example");
        }
        else
        {
            Assert.Equal(TmuxCapabilityState.Unsupported, capability.State);
            TmuxVersionTooLowException refusal = await Assert.ThrowsAsync<TmuxVersionTooLowException>(
                () => connected.Buffers.DeleteAsync("example", token));
            Assert.Equal(id, refusal.CapabilityId);
            Assert.Equal(capability.Since, refusal.RequiredVersion);
            Assert.Equal(connected.Version, refusal.ActualVersion);
            Assert.Equal(TmuxDispatchState.NotDispatched, refusal.Dispatch);
            Assert.Equal("keep", await connected.Buffers.GetAsync("example", token));
        }
    }

    public static TheoryData<TmuxColorMode> SupportedColorModes =>
        [
            TmuxColorMode.Default,
            TmuxColorMode.Colors256,
            TmuxColorMode.TrueColor,
        ];

    [UnixFact]
    public async Task Generation_bound_creation_cannot_create_on_a_replacement_daemon()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext context = await RawTmuxTestContext.StartAsync(token);
        Server endpoint = Server.Open(new ServerConnectionOptions
        {
            TmuxBinaryPath = context.TmuxBinaryPath,
            SocketPath = context.SocketPath,
            ConfigurationFile = "/dev/null",
        });
        Server previous = Assert.IsType<Server>(await endpoint.InspectAsync(token));
        Assert.Equal(0, (await context.ExecuteAsync(["kill-server"], token)).ExitCode);
        await context.WaitForSettledAsync(token);
        Assert.Equal(0, (await context.ExecuteAsync(
            ["new-session", "-d", "-s", context.SessionName], token)).ExitCode);

        StaleServerGenerationException stale = await Assert.ThrowsAsync<StaleServerGenerationException>(
            () => previous.CreateSessionAsync(new NewSessionRequest
            {
                Name = "guarded",
                ExpectedGeneration = previous.Generation,
            }, token));

        Assert.Equal(previous.Generation, stale.Expected);
        Assert.Equal(1, (await context.ExecuteAsync(["has-session", "-t", "=guarded"], token)).ExitCode);
        Assert.Equal(0, (await context.ExecuteAsync(["has-session", "-t", context.SessionName], token)).ExitCode);

        Server current = Assert.IsType<Server>(await endpoint.InspectAsync(token));
        Assert.NotEqual(previous.Generation, current.Generation);
        Assert.Equal(current.Generation, stale.Actual);
        Session created = await current.CreateSessionAsync(new NewSessionRequest
        {
            Name = "guarded",
            ExpectedGeneration = current.Generation,
        }, token);
        Assert.Equal(current.Generation, created.Generation);
        Assert.Equal("guarded", created.Name);
        Assert.Equal(0, (await context.ExecuteAsync(["has-session", "-t", "=guarded"], token)).ExitCode);
    }

    [UnixFact]
    public async Task Creation_receipt_cannot_return_a_reused_identifier_from_a_replacement_daemon()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext context = await RawTmuxTestContext.StartAsync(token);
        Assert.Equal(0, (await context.ExecuteAsync(["kill-server"], token)).ExitCode);
        await context.WaitForSettledAsync(token);
        int initialized = 0;
        ServerGeneration? createdGeneration = null;
        Server endpoint = Server.Open(new ServerConnectionOptions
        {
            TmuxBinaryPath = context.TmuxBinaryPath,
            SocketPath = context.SocketPath,
            ConfigurationFile = "/dev/null",
            InitializeAsync = (_, _) =>
            {
                initialized++;
                return ValueTask.CompletedTask;
            },
            Interceptor = async (invocation, next, cancellationToken) =>
            {
                TmuxCommandResult result = await next(cancellationToken);
                if (invocation.Arguments.Contains("new-session", StringComparer.Ordinal))
                {
                    RawTmuxResult generation = await context.ExecuteAsync(
                        ["display-message", "-p", TmuxConnection.GenerationFormat], cancellationToken);
                    createdGeneration = TmuxConnection.ParseGeneration(Assert.Single(generation.StandardOutputLines));
                    Assert.Equal(0, (await context.ExecuteAsync(["kill-server"], cancellationToken)).ExitCode);
                    await context.WaitForSettledAsync(cancellationToken);
                    Assert.Equal(0, (await context.ExecuteAsync(
                        ["new-session", "-d", "-s", "replacement"], cancellationToken)).ExitCode);
                }

                return result;
            },
        });

        LibTmuxException failure = await Assert.ThrowsAsync<LibTmuxException>(() => endpoint.CreateSessionAsync(
            new NewSessionRequest { Name = "created" }, token));

        StaleServerGenerationException stale = Assert.IsType<StaleServerGenerationException>(failure.InnerException);
        Assert.Equal(createdGeneration, stale.Expected);
        Assert.Equal(TmuxDispatchState.Unknown, failure.Dispatch);
        Assert.Equal(0, initialized);
        RawTmuxResult replacement = await context.ExecuteAsync(
            ["list-sessions", "-F", "#{session_id}\t#{session_name}"], token);
        Assert.Equal(["$0\treplacement"], replacement.StandardOutputLines);
        RawTmuxResult replacementGeneration = await context.ExecuteAsync(
            ["display-message", "-p", TmuxConnection.GenerationFormat], token);
        Assert.Equal(TmuxConnection.ParseGeneration(Assert.Single(replacementGeneration.StandardOutputLines)), stale.Actual);
    }

    [UnixFact]
    public async Task Session_creation_receipt_keeps_initial_children_when_another_window_moves_in()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext context = await RawTmuxTestContext.StartAsync(token);
        string[]? createdChildren = null;
        Server endpoint = Server.Open(new ServerConnectionOptions
        {
            TmuxBinaryPath = context.TmuxBinaryPath,
            SocketPath = context.SocketPath,
            ConfigurationFile = "/dev/null",
            Interceptor = async (invocation, next, cancellationToken) =>
            {
                TmuxCommandResult result = await next(cancellationToken);
                if (invocation.Arguments.Contains("new-session", StringComparer.Ordinal))
                {
                    RawTmuxResult children = await context.ExecuteAsync(
                        ["display-message", "-p", "-t", "created:", "#{window_id}\t#{pane_id}\t#{window_index}"], cancellationToken);
                    createdChildren = Assert.Single(children.StandardOutputLines).Split('\t');
                    Assert.Equal(0, (await context.ExecuteAsync(
                        ["swap-window", "-s", context.SessionName + ":0", "-t", "created:0"], cancellationToken)).ExitCode);
                }

                return result;
            },
        });

        SessionCreationResult created = await endpoint.CreateSessionWithReceiptAsync(
            new NewSessionRequest { Name = "created" }, token);

        Assert.NotNull(createdChildren);
        Assert.Equal(WindowId.Parse(createdChildren[0]), created.InitialWindowId);
        Assert.Equal(PaneId.Parse(createdChildren[1]), created.InitialPaneId);
        Assert.Equal(0, created.InitialWindowIndex);
        Assert.False(created.Session.Windows.IsCaptured);
        Window replacement = Assert.Single(await created.Session.GetWindowsAsync(token));
        Assert.NotEqual(created.InitialWindowId, replacement.Id);
        Assert.NotEqual(created.InitialPaneId, Assert.Single(await replacement.GetPanesAsync(token)).Id);
        RawTmuxResult original = await context.ExecuteAsync(
            ["display-message", "-p", "-t", context.SessionName + ":0", "#{window_id}\t#{pane_id}\t#{window_index}"], token);
        Assert.Equal(string.Join('\t', createdChildren), Assert.Single(original.StandardOutputLines));
    }

    [UnixFact]
    public async Task Window_creation_receipt_keeps_initial_pane_when_another_pane_moves_in()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext context = await RawTmuxTestContext.StartAsync(token);
        PaneId? initialPaneId = null;
        Server endpoint = Server.Open(new ServerConnectionOptions
        {
            TmuxBinaryPath = context.TmuxBinaryPath,
            SocketPath = context.SocketPath,
            ConfigurationFile = "/dev/null",
            Interceptor = async (invocation, next, cancellationToken) =>
            {
                TmuxCommandResult result = await next(cancellationToken);
                if (invocation.Arguments.Contains("new-window", StringComparer.Ordinal))
                {
                    RawTmuxResult pane = await context.ExecuteAsync(
                        ["display-message", "-p", "-t", context.SessionName + ":receipt-window", "#{pane_id}"], cancellationToken);
                    initialPaneId = PaneId.Parse(Assert.Single(pane.StandardOutputLines));
                    Assert.Equal(0, (await context.ExecuteAsync(
                        ["swap-pane", "-s", context.SessionName + ":0.0", "-t", context.SessionName + ":receipt-window.0"], cancellationToken)).ExitCode);
                }

                return result;
            },
        });
        Session session = await endpoint.GetSessionAsync(new SessionId(0), token);

        WindowCreationResult created = await session.CreateWindowWithReceiptAsync(
            new NewWindowRequest { Name = "receipt-window" }, token);

        Assert.Equal(initialPaneId, created.InitialPaneId);
        Assert.Equal(session.Id, created.Window.Session.Id);
        Assert.False(created.Window.Panes.IsCaptured);
        Assert.NotEqual(created.InitialPaneId, Assert.Single(await created.Window.GetPanesAsync(token)).Id);
        RawTmuxResult moved = await context.ExecuteAsync(
            ["display-message", "-p", "-t", context.SessionName + ":0.0", "#{pane_id}"], token);
        Assert.Equal(created.InitialPaneId.ToString(), Assert.Single(moved.StandardOutputLines));
    }

    [UnixFact]
    public async Task Window_creation_receipt_refuses_a_relinked_placement()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext context = await RawTmuxTestContext.StartAsync(token);
        WindowId? initialWindowId = null;
        Server endpoint = Server.Open(new ServerConnectionOptions
        {
            TmuxBinaryPath = context.TmuxBinaryPath,
            SocketPath = context.SocketPath,
            ConfigurationFile = "/dev/null",
            Interceptor = async (invocation, next, cancellationToken) =>
            {
                TmuxCommandResult result = await next(cancellationToken);
                if (invocation.Arguments.Contains("new-window", StringComparer.Ordinal))
                {
                    RawTmuxResult window = await context.ExecuteAsync(
                        ["display-message", "-p", "-t", context.SessionName + ":1", "#{window_id}"], cancellationToken);
                    initialWindowId = WindowId.Parse(Assert.Single(window.StandardOutputLines));
                    Assert.Equal(0, (await context.ExecuteAsync(
                        ["link-window", "-s", context.SessionName + ":1", "-t", context.SessionName + ":9"], cancellationToken)).ExitCode);
                    Assert.Equal(0, (await context.ExecuteAsync(
                        ["unlink-window", "-t", context.SessionName + ":1"], cancellationToken)).ExitCode);
                }

                return result;
            },
        });
        Session session = await endpoint.GetSessionAsync(new SessionId(0), token);

        LibTmuxException failure = await Assert.ThrowsAsync<LibTmuxException>(() => session.CreateWindowWithReceiptAsync(
            new NewWindowRequest { Name = "receipt-window", Index = "1" }, token));

        Assert.IsType<TmuxObjectNotFoundException>(failure.InnerException);
        Assert.Equal(TmuxDispatchState.Unknown, failure.Dispatch);
        RawTmuxResult remaining = await context.ExecuteAsync(
            ["list-windows", "-t", context.SessionName, "-F", "#{window_id}\t#{window_index}"], token);
        Assert.Contains(initialWindowId + "\t9", remaining.StandardOutputLines);
        Assert.Equal(2, remaining.StandardOutputLines.Count);
    }

    [UnixFact]
    public async Task Generation_bound_creation_never_starts_an_absent_daemon_or_loads_configuration()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext context = await RawTmuxTestContext.StartAsync(token);
        string configuration = context.SocketPath + ".conf";
        await File.WriteAllTextAsync(configuration,
            "set -g exit-empty off\nnew-session -d -s configuration-side-effect\n", token);
        try
        {
            Server endpoint = Server.Open(new ServerConnectionOptions
            {
                TmuxBinaryPath = context.TmuxBinaryPath,
                SocketPath = context.SocketPath,
                ConfigurationFile = configuration,
            });
            Server previous = Assert.IsType<Server>(await endpoint.InspectAsync(token));
            Assert.Equal(0, (await context.ExecuteAsync(["kill-server"], token)).ExitCode);
            await context.WaitForSettledAsync(token);

            Exception? failure = await Record.ExceptionAsync(() => previous.CreateSessionAsync(new NewSessionRequest
            {
                Name = "guarded",
                ExpectedGeneration = previous.Generation,
            }, token));
            Assert.True(failure is LibTmuxException or StaleServerGenerationException);

            RawTmuxResult remaining = await context.ExecuteAsync(["list-sessions"], token);
            Assert.Equal(1, remaining.ExitCode);
            Assert.Empty(remaining.StandardOutputLines);

            await Assert.ThrowsAsync<TmuxCommandException>(() => previous.Chain()
                .Then(new NewSessionRequest
                {
                    Name = "guarded-chain",
                    ExpectedGeneration = previous.Generation,
                }.ToCommand())
                .ExecuteAsync(token));
            Assert.Equal(1, (await context.ExecuteAsync(["list-sessions"], token)).ExitCode);

            Session ordinary = await endpoint.CreateSessionAsync(new NewSessionRequest { Name = "ordinary" }, token);
            Assert.Equal("ordinary", ordinary.Name);
            Assert.Equal(0, (await context.ExecuteAsync(["has-session", "-t", "=configuration-side-effect"], token)).ExitCode);
        }
        finally
        {
            File.Delete(configuration);
        }
    }

    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [MemberData(nameof(SupportedColorModes))]
    public async Task Every_supported_color_mode_connects_to_real_tmux(TmuxColorMode colorMode)
    {
        await using RawTmuxTestContext context = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);

        Server server = await Server.ConnectAsync(
            new ServerConnectionOptions
            {
                TmuxBinaryPath = context.TmuxBinaryPath,
                SocketPath = context.SocketPath,
                ConfigurationFile = "/dev/null",
                ColorMode = colorMode,
            },
            TestContext.Current.CancellationToken);
        TmuxCommandResult result = await server.ExecuteCommandAsync(
            ["display-message", "-p", "#{session_id}"],
            TestContext.Current.CancellationToken);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(["$0"], result.StandardOutputLines);
    }

    [UnixFact]
    public async Task Stale_entity_cannot_target_a_reused_id()
    {
        await using RawTmuxTestContext context = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        var options = new ServerConnectionOptions
        {
            TmuxBinaryPath = context.TmuxBinaryPath,
            SocketPath = context.SocketPath,
            ConfigurationFile = "/dev/null",
        };
        Server firstServer = await Server.ConnectAsync(
            options,
            TestContext.Current.CancellationToken);
        Session staleSession = await firstServer.GetSessionAsync(
            new SessionId(0),
            TestContext.Current.CancellationToken);
        Window staleWindow = await firstServer.GetWindowAsync(
            new WindowId(0),
            TestContext.Current.CancellationToken);
        Window stalePlacement = await staleWindow.RefreshAsync(TestContext.Current.CancellationToken);
        ServerGeneration expected = staleSession.Generation;

        RawTmuxResult stopped = await context.ExecuteAsync(
            ["kill-server"],
            TestContext.Current.CancellationToken);
        Assert.Equal(0, stopped.ExitCode);

        // kill-server returns before the daemon has finished exiting, so a
        // new-session issued straight after can land on a server that is on its
        // way out and be refused.
        await context.WaitForSettledAsync(TestContext.Current.CancellationToken);
        RawTmuxResult restarted = await context.ExecuteAsync(
            [
                "new-session",
                "-d",
                "-s",
                context.SessionName,
                "-x",
                "80",
                "-y",
                "24",
            ],
            TestContext.Current.CancellationToken);
        Assert.Equal(0, restarted.ExitCode);

        Server successorServer = await Server.ConnectAsync(
            options,
            TestContext.Current.CancellationToken);
        Session successorSession = await successorServer.GetSessionAsync(
            new SessionId(0),
            TestContext.Current.CancellationToken);
        ServerGeneration actual = successorSession.Generation;
        Assert.NotEqual(expected, actual);
        Assert.Equal(firstServer, successorServer);
        Window successorWindow = await successorServer.GetWindowAsync(
            new WindowId(0),
            TestContext.Current.CancellationToken);
        Assert.Equal(staleWindow.Id, successorWindow.Id);
        Assert.NotEqual(staleWindow, successorWindow);
        await Assert.ThrowsAsync<StaleServerGenerationException>(
            () => staleWindow.RefreshAsync(TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<StaleServerGenerationException>(
            () => stalePlacement.MoveAsync(new MoveWindowRequest
            {
                Destination = "5"
            }, TestContext.Current.CancellationToken));
        Assert.Equal(0, Assert.Single(await successorSession.GetWindowsAsync(TestContext.Current.CancellationToken)).Index);

        // The stale handle can still resolve the identifier, because the
        // replacement reuses it. It must not answer with a handle that names
        // the new server's session while reporting the old server as its owner.
        StaleServerGenerationException lookup =
            await Assert.ThrowsAsync<StaleServerGenerationException>(
                () => firstServer.GetSessionAsync(
                    new SessionId(0),
                    TestContext.Current.CancellationToken));
        Assert.Equal(expected, lookup.Expected);
        Assert.Equal(actual, lookup.Actual);

        foreach (Func<Task> findMissing in new Func<Task>[]
        {
            () => firstServer.FindSessionAsync(new SessionId(int.MaxValue)),
            () => firstServer.FindWindowAsync(new WindowId(int.MaxValue)),
            () => firstServer.FindPaneAsync(new PaneId(int.MaxValue)),
        })
        {
            StaleServerGenerationException missing =
                await Assert.ThrowsAsync<StaleServerGenerationException>(findMissing);
            Assert.Equal(expected, missing.Expected);
            Assert.Equal(actual, missing.Actual);
        }

        StaleServerGenerationException error =
            await Assert.ThrowsAsync<StaleServerGenerationException>(
                () => staleSession.ExecuteCommandAsync(
                    ["kill-session"],
                    cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(expected, error.Expected);
        Assert.Equal(actual, error.Actual);
        RawTmuxResult successorStillExists = await context.ExecuteAsync(
            ["has-session", "-t", successorSession.Id.ToString()],
            TestContext.Current.CancellationToken);
        Assert.Equal(0, successorStillExists.ExitCode);
    }

    [UnixFact]
    public async Task Socket_path_connect_materializes_before_one_initializer_call()
    {
        await using RawTmuxTestContext context = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        int initializerCalls = 0;
        Server? initializedServer = null;
        var options = new ServerConnectionOptions
        {
            TmuxBinaryPath = context.TmuxBinaryPath,
            SocketPath = context.SocketPath,
            ConfigurationFile = "/dev/null",
            ChildEnvironment = new Dictionary<string, string?>
            {
                ["TMUX"] = "/ignored,1,0",
                ["TMUX_TMPDIR"] = Path.Combine(Path.GetTempPath(), $"ignored-{Guid.NewGuid():N}"),
            },
            InitializeAsync = (server, _) =>
            {
                initializerCalls++;
                initializedServer = server;
                Assert.True(server.IsMaterialized);
                Assert.NotNull(server.Generation);
                return ValueTask.CompletedTask;
            }
        };
        Server opened = Server.Open(options);

        Server connected = await opened.ConnectAsync(TestContext.Current.CancellationToken);
        Server connectedAgain = await connected.ConnectAsync(TestContext.Current.CancellationToken);

        Assert.False(opened.IsMaterialized);
        Assert.NotSame(opened, connected);
        Assert.Same(connected, connectedAgain);
        Assert.Same(connected, initializedServer);
        Assert.Equal(1, initializerCalls);
        Assert.Equal(options, connected.ConnectionOptions);
    }

    [UnixFact]
    public async Task Socket_name_connects_to_the_named_endpoint()
    {
        string tmuxBinaryPath = RawTmuxTestContext.ConfiguredBinary;
        string socketName = $"ltcs-{Guid.NewGuid():N}";
        var transport = new TmuxProcessTransport(
            tmuxBinaryPath,
            ["-f", "/dev/null", "-L", socketName],
            launcher: startInfo =>
            {
                RawTmuxTestContext.ConfigureEnvironment(startInfo);
                return Process.Start(startInfo)
                    ?? throw new InvalidOperationException("tmux did not start.");
            });
        TmuxCommandResult started = await transport.ExecuteAsync(
            ["new-session", "-d", "-s", socketName, "-x", "80", "-y", "24"],
            TestContext.Current.CancellationToken);
        Assert.Equal(0, started.ExitCode);

        try
        {
            Server server = await Server.ConnectAsync(
                new ServerConnectionOptions
                {
                    TmuxBinaryPath = tmuxBinaryPath,
                    SocketName = socketName,
                    ConfigurationFile = "/dev/null",
                },
                TestContext.Current.CancellationToken);
            Session session = await server.GetSessionAsync(
                new SessionId(0),
                TestContext.Current.CancellationToken);

            Assert.True(server.IsMaterialized);
            Assert.Equal(new SessionId(0), session.Id);
            Assert.Equal(server.Generation, session.Generation);
        }
        finally
        {
            await transport.ExecuteAsync(
                ["kill-server"],
                TestContext.Current.CancellationToken);
        }
    }

    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Named_endpoint_is_frozen_across_ambient_tmux_tmpdir_changes(
        bool useFactory)
    {
        string tmuxBinaryPath = RawTmuxTestContext.ConfiguredBinary;

        // This test nests a root of its own inside the temporary directory and
        // then names a socket within it, so the nonce lands in the path twice.
        // A Unix socket path is capped at 107 bytes, and a full identifier at
        // both depths spends the whole budget before tmux is even reached.
        string nonce = Guid.NewGuid().ToString("N")[..8];
        string socketName = $"ltcs-{nonce}";
        string firstRoot = Path.Combine(Path.GetTempPath(), $"ltcs-root-a-{nonce}");
        string secondRoot = Path.Combine(Path.GetTempPath(), $"ltcs-root-b-{nonce}");
        string firstSession = $"first-{nonce}";
        string secondSession = $"second-{nonce}";
        Directory.CreateDirectory(firstRoot);
        Directory.CreateDirectory(secondRoot);
        var firstTransport = CreateNamedTransport(tmuxBinaryPath, firstRoot, socketName);
        var secondTransport = CreateNamedTransport(tmuxBinaryPath, secondRoot, socketName);
        string? originalTmuxTmpdir = Environment.GetEnvironmentVariable("TMUX_TMPDIR");

        try
        {
            Assert.Equal(
                0,
                (await firstTransport.ExecuteAsync(
                    ["new-session", "-d", "-s", firstSession],
                    TestContext.Current.CancellationToken)).ExitCode);
            Assert.Equal(
                0,
                (await secondTransport.ExecuteAsync(
                    ["new-session", "-d", "-s", secondSession],
                    TestContext.Current.CancellationToken)).ExitCode);
            Environment.SetEnvironmentVariable("TMUX_TMPDIR", firstRoot);
            var options = new ServerConnectionOptions
            {
                TmuxBinaryPath = tmuxBinaryPath,
                SocketName = useFactory ? null : socketName,
                SocketNameFactory = useFactory ? () => socketName : null,
                ConfigurationFile = "/dev/null",
            };
            Server opened = Server.Open(options);

            Environment.SetEnvironmentVariable("TMUX_TMPDIR", secondRoot);
            Server secondIdentity = Server.Open(options);
            Server connected = await opened.ConnectAsync(TestContext.Current.CancellationToken);
            TmuxCommandResult result = await connected.ExecuteCommandAsync(
                ["display-message", "-p", "#{session_name}"],
                TestContext.Current.CancellationToken);

            Assert.Same(options, connected.ConnectionOptions);
            Assert.NotEqual(opened, secondIdentity);
            Assert.Equal([firstSession], result.StandardOutputLines);
        }
        finally
        {
            Environment.SetEnvironmentVariable("TMUX_TMPDIR", originalTmuxTmpdir);
            await firstTransport.ExecuteAsync(["kill-server"], CancellationToken.None);
            await secondTransport.ExecuteAsync(["kill-server"], CancellationToken.None);
            Directory.Delete(firstRoot, recursive: true);
            Directory.Delete(secondRoot, recursive: true);
        }
    }

    // With no socket chosen the library passes tmux neither -L nor -S, so tmux
    // follows the TMUX it is handed to the pane's server and not to the default one.
    [UnixFact]
    public async Task Implicit_endpoint_follows_the_child_tmux()
    {
        await using RawTmuxTestContext inside = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        string nonce = Guid.NewGuid().ToString("N");
        string socketRoot = Path.Combine(Path.GetTempPath(), $"ltcs-default-{nonce}");
        string defaultSession = $"default-{nonce}";
        Directory.CreateDirectory(socketRoot);
        var defaultTransport = CreateNamedTransport(inside.TmuxBinaryPath, socketRoot, "default");

        try
        {
            Assert.Equal(
                0,
                (await defaultTransport.ExecuteAsync(
                    ["new-session", "-d", "-s", defaultSession],
                    TestContext.Current.CancellationToken)).ExitCode);
            RawTmuxResult insidePid = await inside.ExecuteAsync(
                ["display-message", "-p", "#{pid}"],
                TestContext.Current.CancellationToken);
            Assert.Equal(0, insidePid.ExitCode);
            RawTmuxResult insideSession = await inside.ExecuteAsync(
                ["display-message", "-p", "#{session_name}"],
                TestContext.Current.CancellationToken);
            string explicitTmux = $"{inside.SocketPath},{Assert.Single(insidePid.StandardOutputLines)},0";

            Server server = await Server.ConnectAsync(
                new ServerConnectionOptions
                {
                    TmuxBinaryPath = inside.TmuxBinaryPath,
                    ConfigurationFile = "/dev/null",
                    ChildEnvironment = new Dictionary<string, string?>
                    {
                        ["TMUX"] = explicitTmux,
                        ["TMUX_TMPDIR"] = socketRoot,
                    }
                },
                TestContext.Current.CancellationToken);
            TmuxCommandResult result = await server.ExecuteCommandAsync(
                ["display-message", "-p", "#{session_name}"],
                TestContext.Current.CancellationToken);

            Assert.Equal(insideSession.StandardOutputLines, result.StandardOutputLines);
            Assert.NotEqual([defaultSession], result.StandardOutputLines);
        }
        finally
        {
            await defaultTransport.ExecuteAsync(["kill-server"], CancellationToken.None);
            Directory.Delete(socketRoot, recursive: true);
        }
    }

    [UnixFact]
    public async Task Implicit_endpoint_without_a_child_tmux_reaches_the_default_socket()
    {
        string nonce = Guid.NewGuid().ToString("N");
        string socketRoot = Path.Combine(Path.GetTempPath(), $"ltcs-default-{nonce}");
        string expectedSession = $"expected-{nonce}";
        Directory.CreateDirectory(socketRoot);
        string tmux = RawTmuxTestContext.ConfiguredBinary;
        var expectedTransport = CreateNamedTransport(tmux, socketRoot, "default");

        try
        {
            Assert.Equal(
                0,
                (await expectedTransport.ExecuteAsync(
                    ["new-session", "-d", "-s", expectedSession],
                    TestContext.Current.CancellationToken)).ExitCode);

            Server server = await Server.ConnectAsync(
                new ServerConnectionOptions
                {
                    TmuxBinaryPath = tmux,
                    ConfigurationFile = "/dev/null",
                    ChildEnvironment = new Dictionary<string, string?>
                    {
                        ["TMUX"] = null,
                        ["TMUX_TMPDIR"] = socketRoot,
                        ["LIBTMUX_SOCKET"] = null,
                        ["LIBTMUX_SOCKET_PATH"] = null,
                    }
                },
                TestContext.Current.CancellationToken);
            TmuxCommandResult result = await server.ExecuteCommandAsync(
                ["display-message", "-p", "#{session_name}"],
                TestContext.Current.CancellationToken);

            Assert.Equal([expectedSession], result.StandardOutputLines);
        }
        finally
        {
            await expectedTransport.ExecuteAsync(["kill-server"], CancellationToken.None);
            Directory.Delete(socketRoot, recursive: true);
        }
    }

    // The core read LIBTMUX_SOCKET_NAME before it read LIBTMUX_SOCKET. The
    // variable names a socket under the root, and the old one selects nothing.
    [UnixFact]
    public async Task Environment_socket_name_selects_the_named_socket_and_the_retired_name_does_not()
    {
        string nonce = Guid.NewGuid().ToString("N")[..12];
        string socketRoot = Path.Combine(Path.GetTempPath(), $"ltcs-env-{nonce}");
        string socketName = $"env-{nonce}";
        Directory.CreateDirectory(socketRoot);
        string tmux = RawTmuxTestContext.ConfiguredBinary;
        var namedTransport = CreateNamedTransport(tmux, socketRoot, socketName);

        try
        {
            Assert.Equal(
                0,
                (await namedTransport.ExecuteAsync(
                    ["new-session", "-d", "-s", socketName],
                    TestContext.Current.CancellationToken)).ExitCode);
            ServerConnectionOptions Options(string variable) => new()
            {
                TmuxBinaryPath = tmux,
                ConfigurationFile = "/dev/null",
                ChildEnvironment = new Dictionary<string, string?>
                {
                    ["TMUX"] = null,
                    ["TMUX_TMPDIR"] = socketRoot,
                    ["LIBTMUX_SOCKET"] = null,
                    ["LIBTMUX_SOCKET_PATH"] = null,
                    [variable] = socketName,
                }
            };

            TmuxCommandResult named = await Server.Open(Options("LIBTMUX_SOCKET")).ExecuteCommandAsync(
                ["display-message", "-p", "#{session_name}"],
                TestContext.Current.CancellationToken);
            TmuxCommandResult retired = await Server.Open(Options("LIBTMUX_SOCKET_NAME")).ExecuteCommandAsync(
                ["display-message", "-p", "#{session_name}"],
                TestContext.Current.CancellationToken);

            Assert.Equal([socketName], named.StandardOutputLines);
            Assert.NotEqual(0, retired.ExitCode);
        }
        finally
        {
            await namedTransport.ExecuteAsync(["kill-server"], CancellationToken.None);
            Directory.Delete(socketRoot, recursive: true);
        }
    }

    [UnixFact]
    public async Task Typed_lookups_match_exact_ids_and_report_only_successful_absence_as_not_found()
    {
        await using RawTmuxTestContext context = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        Server server = await Server.ConnectAsync(
            new ServerConnectionOptions
            {
                TmuxBinaryPath = context.TmuxBinaryPath,
                SocketPath = context.SocketPath,
                ConfigurationFile = "/dev/null",
            },
            TestContext.Current.CancellationToken);

        Session session = await server.GetSessionAsync(
            new SessionId(0),
            TestContext.Current.CancellationToken);
        Window window = await server.GetWindowAsync(
            new WindowId(0),
            TestContext.Current.CancellationToken);
        Pane pane = await server.GetPaneAsync(
            new PaneId(0),
            TestContext.Current.CancellationToken);

        Assert.Equal(new SessionId(0), session.Id);
        Assert.Equal(new WindowId(0), window.Id);
        Assert.Equal(new PaneId(0), pane.Id);
        Assert.Equal(session.Generation, window.Generation);
        Assert.Equal(window.Generation, pane.Generation);
        TmuxObjectNotFoundException missing =
            await Assert.ThrowsAsync<TmuxObjectNotFoundException>(
                () => server.GetPaneAsync(
                    new PaneId(int.MaxValue),
                    TestContext.Current.CancellationToken));
        Assert.Equal($"%{int.MaxValue}", missing.Target);
        CancellationToken token = TestContext.Current.CancellationToken;
        Assert.Null(await server.FindSessionAsync(new SessionId(int.MaxValue), token));
        Assert.Null(await server.FindWindowAsync(new WindowId(int.MaxValue), token));
        Assert.Null(await server.FindPaneAsync(new PaneId(int.MaxValue), token));
        Assert.Equal(session.Name, (await server.FindSessionAsync(session.Id, token))?.Name);
        Assert.Equal(window.Width, (await server.FindWindowAsync(window.Id, token))?.Width);
        Assert.Equal(pane.Width, (await server.FindPaneAsync(pane.Id, token))?.Width);
    }

    [UnixFact]
    public async Task Lookup_command_failure_is_not_reclassified_as_not_found()
    {
        await using RawTmuxTestContext context = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        Server server = await Server.ConnectAsync(
            new ServerConnectionOptions
            {
                TmuxBinaryPath = context.TmuxBinaryPath,
                SocketPath = context.SocketPath,
                ConfigurationFile = "/dev/null",
            },
            TestContext.Current.CancellationToken);
        RawTmuxResult stopped = await context.ExecuteAsync(
            ["kill-server"],
            TestContext.Current.CancellationToken);
        Assert.Equal(0, stopped.ExitCode);

        CancellationToken token = TestContext.Current.CancellationToken;
        foreach (Func<Task> lookup in new Func<Task>[]
        {
            () => server.GetSessionAsync(new SessionId(0), token),
            () => server.GetWindowAsync(new WindowId(0), token),
            () => server.GetPaneAsync(new PaneId(0), token),
            () => server.FindSessionAsync(new SessionId(0), token),
            () => server.FindWindowAsync(new WindowId(0), token),
            () => server.FindPaneAsync(new PaneId(0), token),
        })
        {
            await Assert.ThrowsAsync<TmuxCommandException>(lookup);
        }
    }

    [UnixFact]
    public async Task Dead_daemon_target_command_preserves_the_logical_nonzero_result()
    {
        await using RawTmuxTestContext context = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        Server server = await Server.ConnectAsync(
            new ServerConnectionOptions
            {
                TmuxBinaryPath = context.TmuxBinaryPath,
                SocketPath = context.SocketPath,
                ConfigurationFile = "/dev/null",
            },
            TestContext.Current.CancellationToken);
        Session session = await server.GetSessionAsync(
            new SessionId(0),
            TestContext.Current.CancellationToken);
        RawTmuxResult stopped = await context.ExecuteAsync(
            ["kill-server"],
            TestContext.Current.CancellationToken);
        Assert.Equal(0, stopped.ExitCode);

        TmuxCommandResult result = await session.ExecuteCommandAsync(
            ["display-message", "-p", "#{session_id}"],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotEqual(0, result.ExitCode);
        Assert.Equal(
            ["display-message", "-t", "$0", "-p", "#{session_id}"],
            result.Arguments);
        Assert.Empty(result.StandardOutput.ToArray());
        Assert.NotEmpty(result.StandardError.ToArray());
    }

    [UnixFact]
    public async Task Guard_preserves_target_override_and_ordinary_missing_target_results()
    {
        await using RawTmuxTestContext context = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        RawTmuxResult second = await context.ExecuteAsync(
            ["new-session", "-d", "-s", $"{context.SessionName}-second"],
            TestContext.Current.CancellationToken);
        Assert.Equal(0, second.ExitCode);
        Server server = await Server.ConnectAsync(
            new ServerConnectionOptions
            {
                TmuxBinaryPath = context.TmuxBinaryPath,
                SocketPath = context.SocketPath,
                ConfigurationFile = "/dev/null",
            },
            TestContext.Current.CancellationToken);
        Session first = await server.GetSessionAsync(
            new SessionId(0),
            TestContext.Current.CancellationToken);

        TmuxCommandResult overridden = await first.ExecuteCommandAsync(
            ["display-message", "-p", "#{session_id}"],
            targetOverride: "$1",
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["display-message", "-t", "$1", "-p", "#{session_id}"], overridden.Arguments);
        Assert.Equal(["$1"], overridden.StandardOutputLines);
        TmuxCommandResult missing = await first.ExecuteCommandAsync(
            ["kill-session"],
            targetOverride: "$2147483647",
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotEqual(0, missing.ExitCode);
        Assert.Equal(
            ["kill-session", "-t", "$2147483647"],
            missing.Arguments);
    }

    [Fact(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    public async Task Generation_discovery_failure_carries_tmux_stderr()
    {
        // Every command failure folds tmux's stderr into
        // TmuxCommandException.Message, including generation discovery, which
        // GetSessionsAsync and the other listings run first -- so "no server
        // is listening" reaches the caller like any other reason.
        CancellationToken token = TestContext.Current.CancellationToken;
        Server absent = Server.Open(
            new ServerConnectionOptions
            {
                TmuxBinaryPath = RawTmuxTestContext.ConfiguredBinary,
                SocketName = $"ltcs-discovery-{Guid.NewGuid():N}",
                ConfigurationFile = "/dev/null",
            });

        TmuxCommandException failure = await Assert.ThrowsAsync<TmuxCommandException>(
            () => absent.GetSessionsAsync(token));

        Assert.NotEmpty(failure.Result.StandardErrorLines);
        Assert.Contains(
            failure.Result.StandardErrorLines[0],
            failure.Message,
            StringComparison.Ordinal);
    }

    private static TmuxProcessTransport CreateNamedTransport(
        string tmuxBinaryPath,
        string socketRoot,
        string socketName) =>
        new(
            tmuxBinaryPath,
            ["-f", "/dev/null", "-L", socketName],
            launcher: startInfo =>
            {
                RawTmuxTestContext.ConfigureEnvironment(startInfo);
                startInfo.Environment["TMUX_TMPDIR"] = socketRoot;
                return Process.Start(startInfo)
                    ?? throw new InvalidOperationException("tmux did not start.");
            });
}

public sealed class ConnectionIntegrationPlatformContractTests
{
    [Fact]
    public void Unix_connection_tests_have_runtime_skip_metadata()
    {
        foreach (Type testType in new[] { typeof(ServerGenerationTests), typeof(Component02ParityTests) })
        {
            foreach (MethodInfo method in testType.GetMethods())
            {
                FactAttribute? fact = method.GetCustomAttribute<FactAttribute>();
                if (fact is null)
                {
                    continue;
                }

                Assert.Equal("Requires a Unix process environment.", fact.Skip);
                Assert.Equal(typeof(UnixTestEnvironment), fact.SkipType);
                Assert.Equal(nameof(UnixTestEnvironment.IsUnix), fact.SkipUnless);
            }
        }
    }
}
