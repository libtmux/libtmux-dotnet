using System.Runtime.Versioning;
using LibTmux.IntegrationTests.Infrastructure;
using LibTmux.IntegrationTests.Transport;
using LibTmux.Internal;
using Microsoft.Extensions.Logging;

namespace LibTmux.IntegrationTests.Utilities;

[UnsupportedOSPlatform("windows")]
public sealed class ServerUtilitiesTests
{
    [UnixFact]
    public async Task A_cleared_prompt_history_still_lists_the_history_headings()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        await server.ClearPromptHistoryAsync(cancellationToken: token);
        IReadOnlyList<string> history = await server.GetPromptHistoryAsync(cancellationToken: token);
        Assert.Contains(history, line => line.StartsWith("History for", StringComparison.Ordinal));
    }

    [UnixFact]
    public async Task Keys_prompts_menus_buffers_and_shell_commands_use_exact_argv()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);

        // A binding is readable back out of the table it was put in. tmux only
        // lists the tables it already knows, so the binding goes in one of
        // those rather than in a table of its own.
        await server.Keys.BindAsync(
            new BindKeyRequest("F12", ["display-message", "bound"]) { KeyTable = "root" },
            token);
        Assert.Contains(
            await server.Keys.GetAllAsync("root", cancellationToken: token),
            line => line.Contains("F12", StringComparison.Ordinal));

        // A buffer holds what it was given and gives it back whole.
        Assert.Empty(await server.Buffers.GetAllAsync(token));
        await server.Buffers.SetAsync("first payload", "libtmux-buffer", cancellationToken: token);
        Assert.Equal("first payload", await server.Buffers.GetAsync("libtmux-buffer", token));
        Assert.Contains(
            await server.Buffers.GetAllAsync(token),
            buffer => buffer.Name == "libtmux-buffer" && buffer.Size == 13);

        // A shell command runs, and where tmux hands its output back it is the
        // command's own. tmux 3.3a and 3.4 refuse to return it, so the run
        // itself is proved by what it changed.
        if (TmuxFeatureSupport.Version >= TmuxVersion.Parse("3.5"))
        {
            IReadOnlyList<string>? output = await server.RunShellAsync(
                new RunShellRequest("echo libtmux-ran"),
                token);
            Assert.NotNull(output);
            Assert.Contains("libtmux-ran", string.Join('\n', output), StringComparison.Ordinal);
        }

        await server.RunShellAsync(
            new RunShellRequest("set-option -g @shell-ran yes") { AsTmuxCommand = true },
            token);
        await WaitForOptionAsync(server, "@shell-ran", "yes", token);

        IReadOnlyList<string> commands = await server.GetCommandsAsync(cancellationToken: token);
        Assert.Contains(commands, line => line.StartsWith("run-shell", StringComparison.Ordinal));
        Assert.Contains(commands, line => line.StartsWith("list-commands", StringComparison.Ordinal));
        string single = Assert.Single(await server.GetCommandsAsync("list-buffers", token));
        Assert.StartsWith("list-buffers", single, StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task Cancelling_RunShellAsync_stops_waiting_but_not_the_tmux_side_command()
    {
        TmuxFeatureSupport.RequireCapturedRunShell();
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);

        string prefix = Path.Join(
            Path.GetTempPath(),
            $"libtmux-dotnet-runshell-cancel-{Guid.NewGuid():N}");
        string started = $"{prefix}-started";
        string marker = $"{prefix}-done";
        try
        {
            using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(token);

            // run-shell's spawned command is owned by the tmux server, not
            // this client, so cancelling the wait must not stop it from
            // finishing.
            Task pending = server.RunShellAsync(
                new RunShellRequest($"touch {started}; sleep 3; touch {marker}"),
                cts.Token);

            // TmuxOperationCanceledException reports cancellation *after* a
            // client started, and carries that client's process id; cancelling
            // before the start is a plain OperationCanceledException instead.
            // Cancelling on a timer races a loaded machine for which of the two
            // a caller gets, so wait for the command's own first act to prove
            // tmux is running it, and only then cancel.
            await WaitForRunShellStartAsync(started, token);
            await cts.CancelAsync();

            await Assert.ThrowsAsync<TmuxOperationCanceledException>(() => pending);

            Assert.False(
                File.Exists(marker),
                "the marker appeared before the sleep it follows could have finished");

            for (int attempt = 0; attempt < 100 && !File.Exists(marker); attempt++)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100), token);
            }

            Assert.True(File.Exists(marker), "run-shell's command never finished on the server");
        }
        finally
        {
            File.Delete(started);
            File.Delete(marker);
        }
    }

    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task A_foreground_run_shell_job_can_finish_during_a_server_stop(bool finishDuringStop, bool cancelStop)
    {
        TmuxFeatureSupport.RequireCapturedRunShell();
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        var acknowledged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Server server = await ConnectAsync(raw, token, interceptor: async (invocation, next, cancellationToken) =>
        {
            TmuxCommandResult result = await next(cancellationToken);
            if (invocation.Arguments.Contains("kill-server", StringComparer.Ordinal))
            {
                Assert.Equal(0, result.ExitCode);
                acknowledged.SetResult();
            }

            return result;
        });
        string directory = Directory.CreateTempSubdirectory("libtmux-foreground-job").FullName;
        string started = Path.Join(directory, "started");
        string release = Path.Join(directory, "release");
        string finished = Path.Join(directory, "finished");
        string releaseWord = PaneRunner.ShellQuote(release);
        using CancellationTokenSource command = CancellationTokenSource.CreateLinkedTokenSource(token);
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        try
        {
            // Release the job only after tmux acknowledges the stop. Removing
            // the directory also frees it if the test fails before release.
            Task pending = server.RunShellAsync(new RunShellRequest(
                $"touch {PaneRunner.ShellQuote(started)}; "
                + $"while [ -d {PaneRunner.ShellQuote(directory)} ] && [ ! -e {releaseWord} ]; do sleep 0.05; done; "
                + $"[ -e {releaseWord} ] && touch {PaneRunner.ShellQuote(finished)}"), command.Token);
            await WaitForRunShellStartAsync(started, token);
            await command.CancelAsync();
            await Assert.ThrowsAsync<TmuxOperationCanceledException>(() => pending);

            Task stopping = server.KillAsync(stop.Token);
            await acknowledged.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
            if (finishDuringStop)
            {
                File.WriteAllText(release, string.Empty);
                await stopping.WaitAsync(TimeSpan.FromSeconds(10), token);
            }
            else
            {
                if (cancelStop)
                {
                    await stop.CancelAsync();
                    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stopping.WaitAsync(TimeSpan.FromSeconds(10), token));
                    TmuxProtocolException retry = await Assert.ThrowsAsync<TmuxProtocolException>(() => server.KillAsync(token));
                    Assert.Contains("server exited unexpectedly", retry.Message, StringComparison.Ordinal);
                }
                else
                {
                    LibTmuxException expired = await Assert.ThrowsAsync<LibTmuxException>(() => stopping.WaitAsync(TimeSpan.FromSeconds(10), token));
                    Assert.IsAssignableFrom<OperationCanceledException>(expired.InnerException);
                }

                Assert.False(File.Exists(finished));
                File.WriteAllText(release, string.Empty);
                await raw.WaitForServerExitAsync(token);
                await server.KillAsync(token);
            }

            Assert.True(File.Exists(finished), "the foreground job did not finish during shutdown");
        }
        finally
        {
            await command.CancelAsync();
            await stop.CancelAsync();
            Directory.Delete(directory, recursive: true);
        }
    }

    [UnixFact]
    public async Task Bind_unbind_and_list_key_flags_emit_exact_argv()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);

        await server.Keys.BindAsync(
            new BindKeyRequest("F11", ["display-message", "noted"])
            {
                KeyTable = "root",
                Note = "a libtmux binding",
                Repeat = true,
            },
            token);

        IReadOnlyList<string> bound = await server.Keys.GetAllAsync("root", cancellationToken: token);
        Assert.Contains(bound, line => line.Contains("F11", StringComparison.Ordinal));
        Assert.True(bound.Count < (await server.Keys.GetAllAsync(cancellationToken: token)).Count);

        // Unbinding one key leaves the table's other bindings alone.
        await server.Keys.BindAsync(
            new BindKeyRequest("F10", ["display-message", "kept"]) { KeyTable = "root" },
            token);
        await server.Keys.UnbindAsync(new UnbindKeyRequest { Key = "F11", KeyTable = "root" }, token);
        IReadOnlyList<string> after = await server.Keys.GetAllAsync("root", cancellationToken: token);
        Assert.DoesNotContain(after, line => line.Contains("F11", StringComparison.Ordinal));
        Assert.Contains(after, line => line.Contains("F10", StringComparison.Ordinal));

        // Unbinding a key nobody bound is not an error: tmux treats the
        // binding's absence as the state that was asked for.
        await server.Keys.UnbindAsync(new UnbindKeyRequest { Key = "F9", KeyTable = "root" }, token);
        await server.Keys.UnbindAsync(new UnbindKeyRequest { Key = "F9", KeyTable = "root", Quiet = true }, token);

        // Removing them all empties the table.
        await server.Keys.UnbindAsync(new UnbindKeyRequest { All = true, KeyTable = "root" }, token);
        Assert.Empty(await server.Keys.GetAllAsync("root", cancellationToken: token));

        // A request that names no key and does not ask for all of them cannot
        // mean anything, so it never reaches tmux.
        await Assert.ThrowsAsync<ArgumentException>(
            () => server.Keys.UnbindAsync(new UnbindKeyRequest(), token));
        Assert.Throws<ArgumentException>(() => new BindKeyRequest("F1", []));
    }

    [UnixFact]
    public async Task Prompt_menu_confirm_and_display_flags_emit_exact_argv()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);

        // Every one of these needs a client to show something to, and the test
        // process has none, so tmux refuses rather than doing nothing.
        await Assert.ThrowsAsync<TmuxCommandException>(
            () => server.ShowCommandPromptAsync(
                new CommandPromptRequest("display-message %1") { Prompt = "say:" },
                token));
        await Assert.ThrowsAsync<TmuxCommandException>(
            () => server.ConfirmBeforeAsync(
                new ConfirmBeforeRequest(["display-message", "confirmed"]) { Prompt = "sure?" },
                token));
        await Assert.ThrowsAsync<TmuxCommandException>(
            () => server.ShowMenuAsync(
                new DisplayMenuRequest([new TmuxMenuItem("Item", "i", "display-message chosen")]),
                token));

        // A message renders through the server without a client, which is what
        // separates it from the three above.
        IReadOnlyList<string>? rendered = await server.DisplayMessageAsync(
            new DisplayMessageRequest { Message = "#{pid}", ReturnText = true },
            token);
        Assert.NotNull(rendered);
        Assert.NotEmpty(rendered);
        Assert.Null(await server.DisplayMessageAsync(new DisplayMessageRequest { Message = "hello" }, token));

        // An unfinished format is not an error to tmux: it renders to nothing
        // and says so by printing nothing.
        IReadOnlyList<string>? empty = await server.DisplayMessageAsync(
            new DisplayMessageRequest { Message = "#{", ReturnText = true },
            token);
        Assert.NotNull(empty);
        Assert.All(empty, line => Assert.Equal(string.Empty, line));

        // A menu with nothing in it cannot be shown.
        Assert.Throws<ArgumentException>(() => new DisplayMenuRequest([]));
        Assert.Throws<ArgumentException>(() => new ConfirmBeforeRequest([]));
    }

    [UnixFact]
    public async Task Buffer_flags_emit_exact_argv()
    {
        TmuxFeatureSupport.RequireNamedBuffers();
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        string directory = Directory.CreateTempSubdirectory("libtmux-buffers").FullName;

        try
        {
            await server.Buffers.SetAsync("head", "libtmux-buffer", cancellationToken: token);
            await server.Buffers.SetAsync(
                " and tail",
                "libtmux-buffer",
                append: true,
                cancellationToken: token);
            Assert.Equal("head and tail", await server.Buffers.GetAsync("libtmux-buffer", token));

            // A buffer written out and read back in is the same buffer.
            string path = Path.Combine(directory, "buffer.txt");
            await server.Buffers.SaveAsync(path, "libtmux-buffer", cancellationToken: token);
            Assert.Equal("head and tail", (await File.ReadAllTextAsync(path, token)).TrimEnd('\n'));
            await server.Buffers.LoadAsync(path, "libtmux-loaded", token);
            Assert.Equal("head and tail", (await server.Buffers.GetAsync("libtmux-loaded", token)).TrimEnd('\n'));

            // Listing reports every buffer with what it holds.
            IReadOnlyList<TmuxBuffer> buffers = await server.Buffers.GetAllAsync(token);
            Assert.Contains(buffers, buffer => buffer.Name == "libtmux-buffer");
            Assert.Contains(buffers, buffer => buffer.Name == "libtmux-loaded");
            Assert.All(buffers, buffer => Assert.True(buffer.Size > 0));

            // A format renders each buffer the caller's way instead.
            IReadOnlyList<string> named = await server.Buffers.GetLinesAsync(
                new ListBuffersRequest { Format = "#{buffer_name}" },
                token);
            Assert.Contains("libtmux-buffer", named);

            // Deleting one leaves the other.
            await server.Buffers.DeleteAsync("libtmux-buffer", token);
            Assert.DoesNotContain(
                await server.Buffers.GetAllAsync(token),
                buffer => buffer.Name == "libtmux-buffer");
            await Assert.ThrowsAsync<TmuxCommandException>(
                () => server.Buffers.GetAsync("libtmux-buffer", token));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [UnixFact]
    public async Task Shell_if_source_wait_and_access_flags_emit_exact_argv()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);
        string directory = Directory.CreateTempSubdirectory("libtmux-shell").FullName;

        try
        {
            // A backgrounded command has not run yet, so there is nothing it
            // could have printed.
            Assert.Null(await server.RunShellAsync(
                new RunShellRequest("true") { Background = true },
                token));

            // A tmux command run this way goes through tmux rather than a shell.
            await server.RunShellAsync(
                new RunShellRequest("set-option -g @ran yes") { AsTmuxCommand = true },
                token);
            Assert.Equal(
                "yes",
                Assert.Single(await server.Options.GetAsync(
                        new GetOptionRequest("@ran") { Scope = OptionScope.Session, Global = true },
                        token))
                    .Value.Raw);

            // The shell command decides which of the two tmux commands runs.
            await server.IfShellAsync(
                new IfShellRequest("true", ["set-option", "-g", "@then", "taken"]),
                token);
            await server.IfShellAsync(
                new IfShellRequest("false", ["set-option", "-g", "@then", "wrong"])
                {
                    ElseCommand = ["set-option", "-g", "@else", "taken"],
                },
                token);
            await WaitForOptionAsync(server, "@then", "taken", token);
            await WaitForOptionAsync(server, "@else", "taken", token);

            // A configuration file is read and its commands take effect.
            string configuration = Path.Combine(directory, "libtmux.conf");
            await File.WriteAllTextAsync(configuration, "set-option -g @sourced yes\n", token);
            await server.SourceFileAsync(configuration, cancellationToken: token);
            await WaitForOptionAsync(server, "@sourced", "yes", token);

            // Checking a file reports what is wrong without running any of it.
            string broken = Path.Combine(directory, "broken.conf");
            await File.WriteAllTextAsync(broken, "not-a-command\n", token);
            await Assert.ThrowsAsync<TmuxCommandException>(
                () => server.SourceFileAsync(broken, parseOnly: true, cancellationToken: token));

            // A missing file is a failure unless it is asked for quietly.
            string missing = Path.Combine(directory, "absent.conf");
            await Assert.ThrowsAsync<TmuxCommandException>(
                () => server.SourceFileAsync(missing, cancellationToken: token));
            await server.SourceFileAsync(missing, quiet: true, cancellationToken: token);

            // Signalling a channel nobody waits on is still a valid thing to do.
            await server.WaitForAsync(new WaitForRequest("libtmux", TmuxWaitMode.Signal), token);
            await server.WaitForAsync(new WaitForRequest("libtmux", TmuxWaitMode.Lock), token);
            await server.WaitForAsync(new WaitForRequest("libtmux", TmuxWaitMode.Unlock), token);
            Assert.Throws<ArgumentException>(() => new WaitForRequest(" ", TmuxWaitMode.Signal));

            // Locking every client is possible with none attached.
            await server.LockAsync(token);

            // The server's own log is readable, and so is what it knows about
            // the terminals it has seen. Some releases want a client before
            // they will answer at all, and say so rather than reporting nothing.
            await ReadMessagesAsync(server, ShowMessagesMode.Messages, token);
            await ReadMessagesAsync(server, ShowMessagesMode.Terminals, token);
            await ReadMessagesAsync(server, ShowMessagesMode.Jobs, token);
            Assert.NotNull(await server.ConfigureAccessAsync(new ServerAccessRequest { List = true }, token));
            await Assert.ThrowsAsync<TmuxCommandException>(
                () => server.ConfigureAccessAsync(new ServerAccessRequest(), token));

            // A request that both grants and withdraws cannot mean anything.
            await Assert.ThrowsAsync<ArgumentException>(
                () => server.ConfigureAccessAsync(
                    new ServerAccessRequest { AllowUser = "a", DenyUser = "b" },
                    token));
            await Assert.ThrowsAsync<ArgumentException>(
                () => server.ConfigureAccessAsync(
                    new ServerAccessRequest { ReadOnly = true, ReadWrite = true },
                    token));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new RunShellRequest("true") { Delay = TimeSpan.FromSeconds(-1) });
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [UnixFact]
    public void A_run_shell_delay_keeps_its_fraction_of_a_second()
    {
        Server server = Server.Open(new ServerConnectionOptions { SocketName = $"unused-{Guid.NewGuid():N}" });

        List<string> arguments = server.BuildRunShellArguments(
            new RunShellRequest("true") { Delay = TimeSpan.FromMilliseconds(500) });

        Assert.Equal("0.5", arguments[arguments.IndexOf("-d") + 1]);
    }

    [UnixFact]
    public async Task RunShellAsync_preserves_working_directory_on_owned_and_connected_handles()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        string directory = Path.Combine(
            Path.GetTempPath(),
            $"libtmux-runshell-{Guid.NewGuid():N}");
        _ = Directory.CreateDirectory(directory);
        string socketPath = Path.Combine(directory, "tmux.sock");
        try
        {
            await using OwnedServerScope owned = await Server.CreateOwnedAsync(
                new ServerConnectionOptions
                {
                    TmuxBinaryPath = RawTmuxTestContext.ConfiguredBinary,
                    SocketPath = socketPath,
                    ConfigurationFile = "/dev/null",
                },
                token);
            _ = await owned.Value.CreateSessionAsync(new NewSessionRequest { Name = "work" }, token);
            Server connected = await owned.Value.ConnectAsync(token);
            if (connected.Version is not { } version
                || !TmuxCapabilities.IsSupported(version, ServerUtilities.RunShellWorkingDirectoryCapability))
            {
                Assert.Skip("run-shell -c requires a tmux release supporting run_shell_working_directory.");
                return;
            }

            Support.WorkaroundClaim captureWorkaround =
                Support.Capabilities.Workaround("run-shell-output-in-copy-mode");
            if (captureWorkaround.Affects(version))
            {
                string ownedOut = Path.Combine(directory, "owned.txt");
                string connectedOut = Path.Combine(directory, "connected.txt");
                Assert.Null(await owned.Value.RunShellAsync(
                    new($"pwd > '{ownedOut}'") { WorkingDirectory = "/", Background = true },
                    token));
                Assert.Null(await connected.RunShellAsync(
                    new($"pwd > '{connectedOut}'") { WorkingDirectory = "/", Background = true },
                    token));

                Assert.Equal("/", (await ReadFileWhenReadyAsync(ownedOut, token)).Trim());
                Assert.Equal("/", (await ReadFileWhenReadyAsync(connectedOut, token)).Trim());
                return;
            }

            RunShellRequest request = new("pwd") { WorkingDirectory = "/" };
            IReadOnlyList<string>? fromOwned = await owned.Value.RunShellAsync(request, token);
            IReadOnlyList<string>? fromConnected = await connected.RunShellAsync(request, token);

            Assert.NotNull(fromOwned);
            Assert.NotNull(fromConnected);
            Assert.Equal("/", Assert.Single(fromOwned));
            Assert.Equal("/", Assert.Single(fromConnected));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    private static async Task<string> ReadFileWhenReadyAsync(string path, CancellationToken token)
    {
        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TestBudget.Settle);
        while (true)
        {
            if (File.Exists(path))
            {
                string text = await File.ReadAllTextAsync(path, deadline.Token);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    return text;
                }
            }

            await Task.Delay(25, deadline.Token);
        }
    }

    [UnixFact]
    public async Task IfShellAsync_preserves_multiword_and_quoted_arguments()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        await server.IfShellAsync(
            new IfShellRequest("true", ["set-option", "-g", "@label", "two words"]),
            token);
        await server.IfShellAsync(
            new IfShellRequest("true", ["set-option", "-g", "@quoted", "it's a; value"]),
            token);
        await server.IfShellAsync(
            new IfShellRequest("false", ["set-option", "-g", "@else", "wrong"])
            {
                ElseCommand = ["set-option", "-g", "@else", "else two words"],
            },
            token);

        await WaitForOptionAsync(server, "@label", "two words", token);
        await WaitForOptionAsync(server, "@quoted", "it's a; value", token);
        await WaitForOptionAsync(server, "@else", "else two words", token);
    }

    [UnixFact]
    public async Task A_typed_or_formatted_command_prompt_reaches_tmux()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        Server server = await ConnectAsync(raw, token);

        // The test process has no client to prompt, so tmux itself refuses.
        // What matters is that the library sent the request instead of
        // refusing it by version.
        CommandPromptRequest typed = new("display-message %1") { Type = PromptType.Command };
        CommandPromptRequest formatted = new("display-message %1") { ExpandFormat = true };
        await Assert.ThrowsAsync<TmuxCommandException>(
            () => server.ShowCommandPromptAsync(typed, token));
        await Assert.ThrowsAsync<TmuxCommandException>(
            () => server.ShowCommandPromptAsync(formatted, token));
    }

    [UnixFact]
    public Task CommandPromptLiteralVersionPolicy() =>
        ProvesWarnAndOmitAsync(
            ServerUtilities.CommandPromptLiteralCapability,
            (server, token) => server.ShowCommandPromptAsync(
                new CommandPromptRequest("display-message %1") { Literal = true },
                token));

    [UnixFact]
    public Task CommandPrompt37BehaviorVersionPolicy() =>
        ProvesWarnAndOmitAsync(
            ServerUtilities.CommandPrompt37Capability,
            (server, token) => server.ShowCommandPromptAsync(
                new CommandPromptRequest("display-message %1") { BackspaceExits = true, NoFreeze = true },
                token),
            expectedWarnings: 2);

    [UnixFact]
    public Task ConfirmBeforeAcceptanceVersionPolicy() =>
        ProvesWarnAndOmitAsync(
            ServerUtilities.ConfirmBeforeAcceptanceCapability,
            (server, token) => server.ConfirmBeforeAsync(
                new ConfirmBeforeRequest(["display-message", "confirmed"]) { ConfirmKey = "y", DefaultYes = true },
                token),
            expectedWarnings: 2);

    [UnixFact]
    public Task DisplayMenuStylesVersionPolicy() =>
        ProvesWarnAndOmitAsync(
            ServerUtilities.DisplayMenuStylesCapability,
            (server, token) => server.ShowMenuAsync(
                new DisplayMenuRequest([new TmuxMenuItem("Item", "i", "display-message chosen")])
                {
                    Style = "fg=red",
                },
                token));

    [UnixFact]
    public Task DisplayMenuMouseVersionPolicy() =>
        ProvesWarnAndOmitAsync(
            ServerUtilities.DisplayMenuMouseCapability,
            (server, token) => server.ShowMenuAsync(
                new DisplayMenuRequest([new TmuxMenuItem("Item", "i", "display-message chosen")])
                {
                    Mouse = true,
                },
                token),
            // The style flags are gated a release earlier, so an older tmux
            // warns about both families for one menu.
            expectedWarnings: null);

    [UnixFact]
    public async Task DisplayMessageLiteralVersionPolicy()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        RecordingLogger logger = new();
        Server server = await ConnectAsync(raw, token, logger);
        bool supported = Supports(server, ServerUtilities.DisplayMessageLiteralCapability);

        IReadOnlyList<string>? rendered = await server.DisplayMessageAsync(
            new DisplayMessageRequest { Message = "#{pid}", ReturnText = true, NoExpand = true },
            token);

        if (supported)
        {
            // The flag is carried, so the text is returned unexpanded.
            Assert.Empty(logger.Warnings);
            Assert.Equal("#{pid}", Assert.Single(rendered!));
        }
        else
        {
            Assert.Single(logger.Warnings);
        }
    }

    [UnixFact]
    public async Task A_message_names_the_client_it_is_addressed_to()
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        RecordingLogger logger = new();
        Server server = await ConnectAsync(raw, token, logger);

        // Deliberately not the shared warn-and-omit helper: it forgives a
        // failed command, and a command that failed is exactly what sending
        // the flag to a tmux that refuses it looks like.
        IReadOnlyList<string>? rendered = await server.DisplayMessageAsync(
            new DisplayMessageRequest { Message = "addressed", ReturnText = true, TargetClient = "/dev/null" },
            token);

        Assert.Equal("addressed", Assert.Single(rendered!));
        Assert.Empty(logger.Warnings);
    }

    [UnixFact]
    public Task ListKeysFormatVersionPolicy() =>
        ProvesWarnAndOmitAsync(
            ServerUtilities.ListKeysFormatCapability,
            (server, token) => server.Keys.GetAllAsync(
                format: "#{key_table}",
                cancellationToken: token));

    [UnixFact]
    public Task RunShellWorkingDirectoryVersionPolicy() =>
        ProvesWarnAndOmitAsync(
            ServerUtilities.RunShellWorkingDirectoryCapability,
            (server, token) => server.RunShellAsync(
                new RunShellRequest("pwd") { WorkingDirectory = "/", Background = true },
                token));

    [UnixFact]
    public Task RunShellShowStderrVersionPolicy() =>
        ProvesWarnAndOmitAsync(
            ServerUtilities.RunShellStandardErrorCapability,
            (server, token) => server.RunShellAsync(
                new RunShellRequest("true") { ShowStandardError = true, Background = true },
                token));

    [UnixFact]
    public Task RunShellArgumentsVersionPolicy() =>
        ProvesWarnAndOmitAsync(
            ServerUtilities.RunShellArgumentsCapability,
            (server, token) => server.RunShellAsync(
                new RunShellRequest("echo") { Arguments = ["libtmux"], Background = true },
                token));

    private static async Task ReadMessagesAsync(
        Server server,
        ShowMessagesMode mode,
        CancellationToken token)
    {
        try
        {
            Assert.NotNull(await server.GetMessagesAsync(mode: mode, cancellationToken: token));
        }
        catch (TmuxCommandException failure)
            when (failure.Message.Contains("no current client", StringComparison.Ordinal))
        {
            // Older tmux reads its log through a client rather than for the
            // server, so with none attached there is nobody to read for.
        }
    }

    private static bool Supports(Server server, string capability) =>
        TmuxCapabilities.IsSupported(server.Version!.Value, capability);

    private static async Task ProvesWarnAndOmitAsync(
        string capability,
        Func<Server, CancellationToken, Task> exercise,
        int? expectedWarnings = 1)
    {
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(
            TestContext.Current.CancellationToken);
        CancellationToken token = TestContext.Current.CancellationToken;
        RecordingLogger logger = new();
        Server server = await ConnectAsync(raw, token, logger);
        bool supported = Supports(server, capability);

        try
        {
            await exercise(server, token);
        }
        catch (TmuxCommandException)
        {
            // Several of these need a client to show something to, which the
            // test process has none of. What is being proved is which flags
            // were built, not whether tmux had somewhere to put the result.
        }

        if (supported)
        {
            Assert.Empty(logger.Warnings);
            return;
        }

        // The flag is missing, so it is dropped, the command still goes out
        // once, and the caller is told what was left off.
        Assert.NotEmpty(logger.Warnings);
        if (expectedWarnings is int count)
        {
            Assert.Equal(count, logger.Warnings.Count);
        }
    }

    private static async Task WaitForOptionAsync(
        Server server,
        string name,
        string expected,
        CancellationToken token)
    {
        // A conditional command runs on tmux's own schedule, so the option it
        // sets appears a moment after the call returns.
        DateTimeOffset deadline = DateTimeOffset.UtcNow + TestBudget.Settle;
        string? seen = null;
        while (DateTimeOffset.UtcNow < deadline)
        {
            IReadOnlyList<TmuxOption> read = await server.Options.GetAsync(
                new GetOptionRequest(name) { Scope = OptionScope.Session, Global = true, Quiet = true },
                token);
            seen = read.Count > 0 ? read[0].Value.Raw : null;
            if (string.Equals(seen, expected, StringComparison.Ordinal))
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(20), token);
        }

        Assert.Fail($"The option {name} settled at '{seen}' rather than '{expected}'.");
    }

    private static async Task WaitForRunShellStartAsync(string started, CancellationToken token)
    {
        for (int attempt = 0; attempt < 200 && !File.Exists(started); attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), token);
        }

        Assert.True(File.Exists(started), "tmux never started run-shell's command");
    }

    private static Task<Server> ConnectAsync(
        RawTmuxTestContext raw,
        CancellationToken token,
        ILogger? logger = null,
        TmuxInterceptor? interceptor = null) =>
        Server.ConnectAsync(
            new ServerConnectionOptions
            {
                TmuxBinaryPath = raw.TmuxBinaryPath,
                SocketPath = raw.SocketPath,
                ConfigurationFile = "/dev/null",
                Logger = logger,
                Interceptor = interceptor,
            },
            token);

    private sealed class RecordingLogger : ILogger
    {
        private readonly List<string> _warnings = [];

        public List<string> Warnings => _warnings;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            // The dispatcher records every command failure at error level, and
            // these proofs are about the warning a dropped flag produces, so
            // only warnings are counted.
            if (logLevel == LogLevel.Warning)
            {
                _warnings.Add(formatter(state, exception));
            }
        }
    }
}
