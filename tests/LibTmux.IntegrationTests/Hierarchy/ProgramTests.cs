using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using LibTmux.IntegrationTests.Infrastructure;
using LibTmux.IntegrationTests.Transport;
using LibTmux.Internal;

namespace LibTmux.IntegrationTests.Hierarchy;

[UnsupportedOSPlatform("windows")]
public sealed class ProgramTests
{
    [UnixFact]
    public async Task A_program_that_exits_with_a_status_reports_that_status()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        await using OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", "exit 7"]), token);
        ProgramResult result = await program.WaitAsync(TestBudget.Settle, token);

        Assert.Equal((7, null, false), (result.ExitStatus, result.Signal, result.Succeeded));
    }

    [UnixFact]
    public async Task A_program_ended_by_a_signal_reports_the_signal()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        await using OwnedProgram killed = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", "kill -KILL $$"]), token);
        ProgramResult result = await killed.WaitAsync(TestBudget.Settle, token);

        Assert.Equal((null, "KILL"), (result.ExitStatus, result.Signal));
    }

    [UnixFact]
    public async Task Terminating_a_running_program_ends_it_with_the_termination_signal()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        await using OwnedProgram program = await server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), token);

        TmuxWaitTimeoutException running = await Assert.ThrowsAsync<TmuxWaitTimeoutException>(
            () => program.WaitAsync(TimeSpan.FromMilliseconds(200), token));
        await program.TerminateAsync(token);
        ProgramResult result = await program.WaitAsync(TestBudget.Settle, token);

        Assert.Contains(program.Pane.Id.ToString(), running.Message, StringComparison.Ordinal);
        Assert.Equal((null, "TERM"), (result.ExitStatus, result.Signal));

        // Nothing is left to signal, and the request still succeeds.
        await program.TerminateAsync(token);
        Assert.Equal("0", await FormatAsync(raw, program, "#{pane_in_mode}", token));
    }

    [UnixFact]
    public async Task A_program_that_exits_before_the_first_read_is_still_observed()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        await using OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", "exit 3"]), token);
        await TmuxWait.UntilAsync(
            async probe => await FormatAsync(raw, program, "#{pane_dead}#{pane_dead_status}", probe) == "13",
            TestBudget.Settle,
            TimeSpan.FromMilliseconds(20),
            cancellationToken: token);
        ProgramResult result = await program.WaitAsync(TestBudget.Settle, token);

        Assert.Equal(3, result.ExitStatus);
        Assert.Empty(result.Output);
    }

    // Through tmux 3.6b an exit makes tmux look for output it has not read
    // only when the pane has a pipe open.
    [UnixFact]
    public async Task A_running_program_has_a_pipe_open_on_its_pane()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        await using OwnedProgram program = await server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), token);

        Assert.Equal("1", await FormatAsync(raw, program, "#{pane_pipe}", token));
    }

    [UnixFact]
    public async Task Disposing_a_program_removes_its_pane_and_leaves_an_existing_session()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        RawTmuxResult before = await raw.ExecuteAsync(["list-panes", "-a", "-F", "#{pane_id}"], token);

        OwnedProgram program = await server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), token);
        string pane = program.Pane.Id.ToString();
        RawTmuxResult during = await raw.ExecuteAsync(["list-panes", "-a", "-F", "#{pane_id}"], token);
        await program.DisposeAsync();
        await program.DisposeAsync();

        RawTmuxResult panes = await raw.ExecuteAsync(["list-panes", "-a", "-F", "#{pane_id}"], token);
        RawTmuxResult sessions = await raw.ExecuteAsync(["list-sessions", "-F", "#{session_name}"], token);
        Assert.Contains(pane, during.StandardOutputLines);
        Assert.DoesNotContain(pane, before.StandardOutputLines);
        Assert.Equal(before.StandardOutputLines, panes.StandardOutputLines);
        Assert.Equal([raw.SessionName], sessions.StandardOutputLines);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => program.WaitAsync(TestBudget.Settle, token));
    }

    // The session is the library's; what others put in it is not.
    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Removing_a_program_leaves_the_windows_and_panes_of_others(bool cancelled)
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token);
        string own = string.Empty;
        List<string> others = [];

        Task<int> run = server.WithProgramAsync(
            new ProgramOptions("sleep", ["600"]),
            async (program, work) =>
            {
                own = program.Pane.Id.ToString();
                string session = await FormatAsync(raw, program, "#{session_id}", token);
                others.Add(await CreatedAsync(raw, "new-window", session + ":", token));
                others.Add(await CreatedAsync(raw, "split-window", own, token));
                others.Add(await CreatedAsync(raw, "new-window", raw.SessionName + ":", token));
                string displaced = await CreatedAsync(raw, "split-window", own, token);
                Assert.Equal(
                    0, (await raw.ExecuteAsync(["swap-pane", "-d", "-s", others[^1], "-t", displaced], token)).ExitCode);
                others.Add(displaced);
                if (cancelled)
                {
                    await cancel.CancelAsync();
                    await program.WaitAsync(TestBudget.Settle, work);
                }

                return 0;
            },
            cancel.Token);
        Exception? failure = await Record.ExceptionAsync(() => run);

        IReadOnlyList<string> left = await PanesAsync(raw, token);
        RawTmuxResult marked = await raw.ExecuteAsync(
            ["list-sessions", "-f", "#{@lt_owned_program}", "-F", "#{session_id}"], token);
        Assert.Equal(cancelled, failure is OperationCanceledException);
        Assert.DoesNotContain(own, left);
        Assert.All(others, pane => Assert.Contains(pane, left));
        Assert.Empty(marked.StandardOutputLines);
    }

    // The alias makes tmux refuse the start after the session exists.
    [UnixFact]
    public async Task A_failed_start_leaves_the_windows_and_panes_of_others()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        Assert.Equal(
            0,
            (await raw.ExecuteAsync(
                ["set-hook", "-g", "after-new-session", "new-window -d 'sleep 601' ; split-window -d 'sleep 602'"], token))
                .ExitCode);
        Assert.Equal(
            0,
            (await raw.ExecuteAsync(["set-option", "-s", "command-alias[100]", "pipe-pane=pipe-pane -Z"], token))
                .ExitCode);

        await Assert.ThrowsAnyAsync<LibTmuxException>(
            () => server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), token));

        RawTmuxResult commands = await raw.ExecuteAsync(
            ["list-panes", "-a", "-f", "#{!=:#{session_name}," + raw.SessionName + "}", "-F", "#{pane_start_command}"],
            token);
        Assert.Equal(["\"sleep 601\"", "\"sleep 602\""], commands.StandardOutputLines.Order());
    }

    [UnixFact]
    public async Task Disposing_a_program_removes_its_pane_from_the_window_it_was_moved_to()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        OwnedProgram program = await server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), token);
        string own = program.Pane.Id.ToString();
        string other = await CreatedAsync(raw, "new-window", raw.SessionName + ":", token);
        Assert.Equal(0, (await raw.ExecuteAsync(["swap-pane", "-d", "-s", other, "-t", own], token)).ExitCode);

        await program.DisposeAsync();

        IReadOnlyList<string> left = await PanesAsync(raw, token);
        Assert.DoesNotContain(own, left);
        Assert.Contains(other, left);
    }

    // The start goes through a tmux process also where the library keeps a
    // control client, so the arguments cross a real argv on every release.
    [UnixFact]
    public Task Arguments_reach_the_program_unchanged() =>
        AssertLiteralArgumentsAsync(processTransport: true);

    [UnixFact]
    public async Task Arguments_reach_the_program_unchanged_beside_a_control_client()
    {
        TmuxFeatureSupport.RequireControl();
        await AssertLiteralArgumentsAsync(processTransport: false);
    }

    [UnixFact]
    public async Task A_program_without_arguments_is_executed_rather_than_parsed_by_a_shell()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lt-program-");
        try
        {
            // A shell would split this name at the space and expand the rest.
            string script = Path.Combine(directory.FullName, "one word $HOME;");
            await File.WriteAllTextAsync(script, "#!/bin/sh\necho ran \"$#\"\nread reply\n", token);
            File.SetUnixFileMode(
                script,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

            await using OwnedProgram program = await server.RunProgramAsync(new ProgramOptions(script), token);
            ProgramResult result = await ReleaseAsync(program, "ran 0", token);

            Assert.Equal((0, null), (result.ExitStatus, result.Signal));
            Assert.Equal(["ran 0"], result.Output);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [UnixFact]
    public async Task A_program_starts_in_its_directory_with_its_environment_and_terminal_size()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lt-program-");
        try
        {
            var options = new ProgramOptions(
                "/bin/sh",
                ["-c", "printf '%s\\n' \"$LT_SPACED\" \"$LT_ENDS\" \"$(pwd -P)\" \"$(stty size)\"; read reply"])
            {
                StartDirectory = directory.FullName,
                Environment = new Dictionary<string, string>
                {
                    ["LT_SPACED"] = "two words $HOME",
                    ["LT_ENDS"] = "ends;",
                },
                Width = 100,
                Height = 30,
            };

            await using OwnedProgram program = await server.RunProgramAsync(options, token);
            ProgramResult result = await ReleaseAsync(program, "30 100", token);

            Assert.Equal(
                ["two words $HOME", "ends;", PhysicalPath.Resolve(directory.FullName), "30 100"],
                result.Output);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // tmux gives every pane its own PATH and SHELL, over those set with -e.
    [UnixFact]
    public async Task A_program_is_found_on_the_path_its_environment_sets()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lt-program-");
        try
        {
            string tool = Path.Combine(directory.FullName, "lt-tool");
            await File.WriteAllTextAsync(
                tool, "#!/bin/sh\n[ \"$PATH $SHELL\" = \"$1 /opt/lt-shell\" ] && exit 7\n", token);
            File.SetUnixFileMode(tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

            ProgramResult result = await server.WithProgramAsync(
                new ProgramOptions("lt-tool", [directory.FullName])
                {
                    Environment = new Dictionary<string, string>
                    {
                        ["PATH"] = directory.FullName,
                        ["SHELL"] = "/opt/lt-shell",
                    },
                },
                static (program, work) => program.WaitAsync(TestBudget.Settle, work),
                token);

            Assert.Equal((7, null), (result.ExitStatus, result.Signal));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [UnixFact]
    public async Task Output_is_bounded_to_the_newest_lines_and_bytes()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        const string count = "i=1; while [ $i -le 60 ]; do echo line-$i; i=$((i+1)); done; read reply";

        await using OwnedProgram lines = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", count]) { MaxOutputLines = 3 }, token);
        ProgramResult newest = await ReleaseAsync(lines, "line-60", token);
        await using OwnedProgram bytes = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", count]) { MaxOutputBytes = 12 }, token);
        ProgramResult smallest = await ReleaseAsync(bytes, "line-60", token);

        Assert.Equal(["line-58", "line-59", "line-60"], newest.Output);
        Assert.True(newest.OutputTruncated);
        Assert.True(newest.OmittedOutputLines > 0);
        Assert.Equal(newest.Output, await lines.CaptureAsync(token));
        Assert.Equal(["e-59", "line-60"], smallest.Output);
        Assert.True(smallest.OutputTruncated);
        Assert.True(smallest.OmittedOutputBytes > 0);
    }

    // Nothing but the program's rows is in the output, whatever the width.
    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData(1)]
    [InlineData(80)]
    public async Task Output_is_what_the_program_wrote(int width)
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        await using OwnedProgram silent = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", "exit 0"]) { Width = width }, token);
        ProgramResult nothing = await silent.WaitAsync(TestBudget.Settle, token);
        await using OwnedProgram blank = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", "echo ' '; echo; echo b; read reply"]) { Width = width }, token);
        ProgramResult rows = await ReleaseAsync(blank, "b", token);

        Assert.Empty(nothing.Output);
        Assert.False(nothing.OutputTruncated);
        Assert.Equal([" ", "", "b"], rows.Output);
        Assert.False(rows.OutputTruncated);
    }

    // The program is not started before the pane has what shows that nothing
    // was dropped, however long that takes. The tmux started here runs a slow
    // placeholder, and looks for that one where the library looks for its own.
    [UnixFact]
    public async Task Output_is_whole_when_the_pane_was_slow_to_get_ready()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lt-");
        try
        {
            Server server = await ConnectThroughAsync(
                raw,
                directory,
                """
                case " $* " in
                *'exec sleep 2147483647'*)
                    left=$#
                    while [ "$left" -gt 0 ]; do
                        word=$1; shift
                        case $word in
                        *printf*) word=$(printf '%s' "$word" | sed 's/printf/sleep 4; printf/') ;;
                        esac
                        set -- "$@" "$word"; left=$((left - 1))
                    done ;;
                esac
                """,
                token);

            await using OwnedProgram program = await server.RunProgramAsync(
                new ProgramOptions("/bin/sh", ["-c", "echo all; read reply"]), token);
            ProgramResult result = await ReleaseAsync(program, "all", token);

            Assert.Equal(["all"], result.Output);
            Assert.False(result.OutputTruncated);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // The library finds dropped rows by a row with one blank, which these
    // programs print too. The long line of the second takes up 32 rows, so a
    // capture of few lines starts far below the first row.
    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData(130, 3, 1000)]
    [InlineData(50, 320, 10)]
    public async Task Blank_rows_of_the_program_do_not_hide_that_others_are_gone(int blank, int length, int maxLines)
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        Assert.Equal(0, (await raw.ExecuteAsync(["set-option", "-g", "history-limit", "100"], token)).ExitCode);
        string last = new('x', length);

        await using OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions(
                "/bin/sh",
                ["-c", $"i=1; while [ $i -le {blank} ]; do echo ' '; i=$((i+1)); done; echo {last}; read reply"])
            {
                Width = 10,
                MaxOutputLines = maxLines,
            },
            token);
        ProgramResult result = await ReleaseAsync(program, last, token);

        Assert.Equal(" ", result.Output[0]);
        Assert.Equal(last, result.Output[^1]);
        Assert.Equal((true, 0), (result.OutputTruncated, result.OmittedOutputLines));
    }

    // tmux says on no release before 3.8 that it dropped rows from a full history.
    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData(60, 2000, false)]
    [InlineData(980, 1000, false)]
    [InlineData(1500, 2000, true)]
    [InlineData(3000, 2000, true)]
    [InlineData(300, 100, true)]
    [InlineData(300, 0, true)]
    public async Task Output_that_lost_its_oldest_lines_says_so(int printed, int historyLimit, bool truncated)
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        string limit = historyLimit.ToString(CultureInfo.InvariantCulture);
        Assert.Equal(0, (await raw.ExecuteAsync(["set-option", "-g", "history-limit", limit], token)).ExitCode);

        await using OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions(
                "/bin/sh",
                ["-c", $"i=1; while [ $i -le {printed} ]; do echo line-$i; i=$((i+1)); done; read reply"]),
            token);
        ProgramResult result = await ReleaseAsync(program, $"line-{printed}", token);

        Assert.Equal(truncated, result.OutputTruncated);
        Assert.Equal(truncated, result.Output[0] != "line-1");
        Assert.Equal($"line-{printed}", result.Output[^1]);
    }

    // Another client changes the pane after the program wrote its rows. The
    // history of 100 rows holds 60 of them and has lost some of 130. A pane
    // that gets higher takes rows back from it.
    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData(60, false, "resize-window -x 120 -y 60 -t {0}")]
    [InlineData(60, false, "resize-window -x 40 -t {0}")]
    [InlineData(130, true, "resize-window -x 120 -y 60 -t {0}")]
    [InlineData(60, true, "clear-history -t {0}")]
    [InlineData(60, true, "clear-history -t {0} ; resize-window -x 120 -y 60 -t {0}")]
    public async Task Output_says_that_lines_are_gone_after_its_pane_was_changed(
        int printed,
        bool truncated,
        string change)
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        Assert.Equal(0, (await raw.ExecuteAsync(["set-option", "-g", "history-limit", "100"], token)).ExitCode);

        await using OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions(
                "/bin/sh",
                ["-c", $"i=1; while [ $i -le {printed} ]; do echo line-$i; i=$((i+1)); done; read reply"]),
            token);
        await TmuxWait.UntilAsync(
            async probe => (await program.CaptureAsync(probe)).Contains($"line-{printed}"),
            TestBudget.Settle,
            TimeSpan.FromMilliseconds(20),
            cancellationToken: token);
        await ChangeAsync(raw, program, change, token);
        ProgramResult result = await ReleaseAsync(program, $"line-{printed}", token);

        Assert.Equal(truncated, result.OutputTruncated);
        Assert.Equal(truncated, result.Output[0] != "line-1");
        Assert.Equal(0, result.OmittedOutputLines);
    }

    // The program leaves its cursor on the first row, as one that repaints
    // its screen does. tmux deletes the rows under it when the pane gets lower.
    [UnixFact]
    public async Task Output_below_the_cursor_that_a_lower_pane_cut_off_says_so()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        await using OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions(
                "/bin/sh", ["-c", "i=1; while [ $i -le 20 ]; do echo line-$i; i=$((i+1)); done; printf '\\033[H'; read reply"]),
            token);
        await TmuxWait.UntilAsync(
            async probe => await FormatAsync(raw, program, "#{cursor_y}", probe) == "0"
                && (await program.CaptureAsync(probe)).Contains("line-20"),
            TestBudget.Settle,
            TimeSpan.FromMilliseconds(20),
            cancellationToken: token);
        await ChangeAsync(raw, program, "resize-window -y 5 -t {0}", token);
        ProgramResult result = await ReleaseAsync(program, "line-2", token);

        Assert.DoesNotContain("line-20", result.Output);
        Assert.True(result.OutputTruncated);
    }

    // The row that shows what was dropped is moved into the history by
    // clearing the screen, which this option stops.
    [UnixFact]
    public async Task Output_may_be_incomplete_where_clearing_the_screen_does_not_scroll()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        Assert.Equal(0, (await raw.ExecuteAsync(["set-option", "-g", "scroll-on-clear", "off"], token)).ExitCode);

        await using OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", "echo all; read reply"]), token);
        ProgramResult result = await ReleaseAsync(program, "all", token);

        Assert.Equal(["all"], result.Output);
        Assert.True(result.OutputTruncated);
    }

    // The child ignores the hangup and keeps the terminal open. It ends by
    // itself if a failing test leaves it behind.
    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData("exec sleep 30")]
    [InlineData("i=0; while [ $i -lt 600 ]; do echo more; sleep 0.05; i=$((i+1)); done")]
    public async Task A_child_left_behind_does_not_hold_up_the_exit(string child)
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        await using OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", $"(trap '' HUP; {child}) & echo pid $!; read reply; exit 7"]), token);
        string shown = (await TmuxWait.UntilAsync(
            program.CaptureAsync,
            static lines => lines.Any(static line => line.StartsWith("pid ", StringComparison.Ordinal)),
            TestBudget.Settle,
            TimeSpan.FromMilliseconds(20),
            cancellationToken: token)).First(static line => line.StartsWith("pid ", StringComparison.Ordinal));
        using Process left = Process.GetProcessById(int.Parse(shown[4..], CultureInfo.InvariantCulture));
        try
        {
            await program.Pane.SendEnterAsync(token);
            ProgramResult result = await program.WaitAsync(TestBudget.Settle, token);

            Assert.Equal((7, null), (result.ExitStatus, result.Signal));
            Assert.False(left.HasExited);
        }
        finally
        {
            left.Kill();
        }
    }

    // The child writes without a pause, so the terminal always has output that
    // tmux has not read, and the pane is not dead while its status is known.
    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_child_that_writes_without_a_pause_does_not_hold_up_the_exit(bool piped)
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        await using OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", "read go; timeout -s KILL 20 yes bg & read go; exit 7"]), token);
        if (!piped)
        {
            await ChangeAsync(raw, program, "pipe-pane -t {0}", token);
        }

        await program.Pane.SendEnterAsync(token);
        await TmuxWait.UntilAsync(
            async probe => (await program.CaptureAsync(probe)).Contains("bg"),
            TestBudget.Settle,
            TimeSpan.FromMilliseconds(20),
            cancellationToken: token);
        await ChangeAsync(raw, program, "send-keys -t {0} Enter", token);

        // The child has the terminal for longer than this.
        ProgramResult result = await program.WaitAsync(TimeSpan.FromSeconds(10), token);

        Assert.Equal((7, null), (result.ExitStatus, result.Signal));
        Assert.True(result.OutputTruncated);
        Assert.Contains("bg", result.Output);
    }

    // tmux is stopped while the program writes and exits, so it learns of the
    // exit with more output unread than it reads at once. From tmux 3.7 a pane
    // without a pipe can then stay open for as long as the child has its
    // terminal, with the status already known.
    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_child_left_behind_does_not_hold_up_the_exit_once_the_pipe_is_closed(bool byOwner)
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        string go = Path.Combine(Path.GetTempPath(), "lt-" + Guid.NewGuid().ToString("N"));
        const string script = "until [ -e \"$1\" ]; do sleep 0.02; done; (trap '' HUP; exec sleep 20) & "
            + "i=1; while [ $i -le 900 ]; do echo line-$i; i=$((i+1)); done; exit 7";

        await using OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", script, "sh", go]), token);
        if (byOwner)
        {
            await program.Pane.PipeAsync(new PipePaneRequest(), token);
        }
        else
        {
            Assert.Equal(0, (await raw.ExecuteAsync(["pipe-pane", "-t", program.Pane.Id.ToString()], token)).ExitCode);
        }

        string[] ids = (await FormatAsync(raw, program, "#{pid}|#{pane_pid}|#{pane_pipe}", token)).Split('|');
        Assert.Equal("0", ids[2]);
        await RunAsync("/bin/kill", ["-STOP", ids[0]], token);
        try
        {
            await File.WriteAllTextAsync(go, string.Empty, token);
            await TmuxWait.UntilAsync(
                async probe => (await RunAsync("ps", ["-o", "stat=", "-p", ids[1]], probe)).StartsWith('Z'),
                TestBudget.Settle,
                TimeSpan.FromMilliseconds(20),
                cancellationToken: token);
        }
        finally
        {
            await RunAsync("/bin/kill", ["-CONT", ids[0]], CancellationToken.None);
            File.Delete(go);
        }

        // The child has the terminal for longer than this.
        ProgramResult result = await program.WaitAsync(TimeSpan.FromSeconds(10), token);

        // tmux can also have read all of it before it learned of the exit.
        bool open = await FormatAsync(raw, program, "#{pane_dead}", token) == "0";
        Assert.Equal((7, null), (result.ExitStatus, result.Signal));
        Assert.Equal(open, result.OutputTruncated);
    }

    // tmux keeps the pane open until a pipe has taken all of the output. The
    // one another client opens here takes none until the wait has read the exit
    // and three seconds more have gone by.
    [UnixFact]
    public async Task A_pipe_gets_all_of_the_output_before_the_exit_is_reported()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lt-");
        try
        {
            string go = Path.Combine(directory.FullName, "go");
            string log = Path.Combine(directory.FullName, "log");
            OwnedProgram program = await server.RunProgramAsync(
                new ProgramOptions(
                    "/bin/sh",
                    ["-c", "read reply; i=1; while [ $i -le 800 ]; do printf '%0999d\\n' $i; i=$((i+1)); done; exit 7"])
                {
                    Width = 1000,
                    MaxOutputBytes = 1_048_576,
                },
                token);
            string pane = program.Pane.Id.ToString();
            string held = $"timeout 90 /bin/sh -c 'until [ -e {go} ]; do sleep 0.01; done; sleep 3; exec cat >{log}'";
            Assert.Equal(0, (await raw.ExecuteAsync(["pipe-pane", "-O", "-t", pane, held], token)).ExitCode);
            await program.Pane.SendEnterAsync(token);
            await WaitForStatusAsync(raw, pane, "7", token);
            Assert.Equal("0", await FormatAsync(raw, pane, "#{pane_dead}", token));
            string hook = $"run-shell -b 'touch {go}'";
            Assert.Equal(
                0, (await raw.ExecuteAsync(["set-hook", "-g", "after-display-message", hook], token)).ExitCode);

            ProgramResult result = await program.WaitAsync(TestBudget.Settle, token);
            await program.DisposeAsync();

            Assert.Equal(7, result.ExitStatus);
            Assert.False(result.OutputTruncated);
            await TmuxWait.UntilAsync(
                async probe => (await File.ReadAllTextAsync(log, probe)).TrimEnd()
                    .EndsWith(result.Output[^1], StringComparison.Ordinal),
                TestBudget.Settle,
                TimeSpan.FromMilliseconds(20),
                cancellationToken: token);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // The program prints a line, switches as a full-screen program does, and
    // ends without switching back.
    [UnixFact]
    public async Task Output_hidden_by_the_alternate_screen_says_so()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        await using OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", "echo first; printf '\\033[?1049h'; echo second; read reply"]), token);
        ProgramResult result = await ReleaseAsync(program, "second", token);

        Assert.DoesNotContain("first", result.Output);
        Assert.True(result.OutputTruncated);
    }

    // With its target gone, display-message answers with empty fields and
    // succeeds, whether or not another client is attached.
    [UnixFact]
    public async Task A_program_whose_pane_was_removed_is_reported_as_missing()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        await using ControlModeClientScope attached = await ControlModeClientScope.StartAsync(raw, token);
        Server server = await ConnectAsync(raw, token);
        await using OwnedProgram program = await server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), token);

        Assert.Equal(0, (await raw.ExecuteAsync(["kill-pane", "-t", program.Pane.Id.ToString()], token)).ExitCode);

        await Assert.ThrowsAsync<TmuxObjectNotFoundException>(() => program.WaitAsync(TestBudget.Settle, token));
        await Assert.ThrowsAsync<TmuxObjectNotFoundException>(() => program.TerminateAsync(token));
        await Assert.ThrowsAsync<TmuxObjectNotFoundException>(() => program.CaptureAsync(token));
    }

    // With its target gone, run-shell reads the active pane of an attached
    // client. A program ended by TERM keeps that signal whatever is sent
    // after it, so how the bystander ends shows whether the request reached
    // it.
    [UnixFact]
    public async Task Ending_a_program_whose_pane_is_gone_signals_no_other_pane()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        string bystander = raw.SessionName + ":";
        Assert.Equal(
            0, (await raw.ExecuteAsync(["set-option", "-p", "-t", bystander, "remain-on-exit", "on"], token)).ExitCode);
        Assert.Equal(
            0, (await raw.ExecuteAsync(["respawn-pane", "-k", "-t", bystander, "--", "sleep", "600"], token)).ExitCode);
        await using ControlModeClientScope attached = await ControlModeClientScope.StartAsync(raw, token);
        await using OwnedProgram program = await server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), token);
        string gone = program.Pane.Id.ToString();
        string processId = await FormatAsync(raw, gone, "#{pane_pid}", token);
        Assert.Equal(0, (await raw.ExecuteAsync(["kill-pane", "-t", gone], token)).ExitCode);

        RawTmuxResult request = await raw.ExecuteAsync(
            ["run-shell", "-t", gone, OwnedProgram.TerminationCommand(program.Pane.Id, processId)], token);
        await raw.ExecuteAsync(["run-shell", "-t", bystander, "kill -KILL #{pane_pid} || :"], token);
        string signal = string.Empty;
        await TmuxWait.UntilAsync(
            async probe =>
            {
                signal = await FormatAsync(raw, bystander, "#{pane_dead_signal}", probe);
                return signal.Length > 0;
            },
            TestBudget.Settle,
            TimeSpan.FromMilliseconds(20),
            cancellationToken: token);

        Assert.Equal(0, request.ExitCode);
        Assert.Equal("9", signal);
    }

    [UnixFact]
    public async Task Scoped_work_gets_its_result_and_leaves_no_session_behind()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        ProgramResult result = await server.WithProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", "exit 5"]),
            (program, work) => program.WaitAsync(TestBudget.Settle, work),
            token);
        InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => server.WithProgramAsync<int>(
                new ProgramOptions("sleep", ["600"]),
                (_, _) => throw new InvalidOperationException("the work failed"),
                token));

        RawTmuxResult sessions = await raw.ExecuteAsync(["list-sessions", "-F", "#{session_name}"], token);
        Assert.Equal(5, result.ExitStatus);
        Assert.Equal("the work failed", failure.Message);
        Assert.Equal([raw.SessionName], sessions.StandardOutputLines);
    }

    // The work gives the pane away, so the program cannot be removed.
    [UnixFact]
    public async Task Scoped_work_keeps_its_result_when_its_program_cannot_be_removed()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        TmuxPaneException failure = await Assert.ThrowsAsync<TmuxPaneException>(
            () => server.WithProgramAsync(
                new ProgramOptions("sleep", ["600"]),
                async (program, _) =>
                {
                    await ChangeAsync(raw, program, "respawn-pane -k -t {0} -- sleep 601", token);
                    return 42;
                },
                token));

        Assert.Equal(42, failure.Data["LibTmux.WorkResult"]);
    }

    [UnixFact]
    public async Task A_second_disposal_waits_until_the_first_has_removed_the_pane()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        OwnedProgram program = await server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), token);

        Task first = program.DisposeAsync().AsTask();
        await program.DisposeAsync();
        IReadOnlyList<string> panes = await PanesAsync(raw, token);
        await first;

        Assert.DoesNotContain(program.Pane.Id.ToString(), panes);
    }

    // tmux runs a user's hook next to the command it follows, and the hook's
    // output and failure arrive with the command's own. It also waits for the
    // hook, and a short program has ended by then.
    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData("sleep 0.1; exit 1")]
    [InlineData("sleep 0.1; echo printed")]
    public async Task A_hook_that_fails_or_prints_does_not_change_the_result(string hook)
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        foreach (string command in new[] { "new-session", "set-option", "pipe-pane", "display-message", "kill-pane" })
        {
            Assert.Equal(
                0,
                (await raw.ExecuteAsync(["set-hook", "-g", "after-" + command, $"run-shell '{hook}'"], token))
                    .ExitCode);
        }

        ProgramResult result = await server.WithProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", "echo out; sleep 1; exit 7"]),
            static (program, work) => program.WaitAsync(TestBudget.Settle, work),
            token);
        ProgramResult atOnce = await server.WithProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", "exit 5"]),
            static (program, work) => program.WaitAsync(TestBudget.Settle, work),
            token);
        OwnedProgram running = await server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), token);
        await running.TerminateAsync(token);
        ProgramResult ended = await running.WaitAsync(TestBudget.Settle, token);
        await running.DisposeAsync();

        RawTmuxResult sessions = await raw.ExecuteAsync(["list-sessions", "-F", "#{session_name}"], token);
        Assert.Equal((7, null), (result.ExitStatus, result.Signal));
        Assert.Equal(["out"], result.Output);
        Assert.Equal((5, null), (atOnce.ExitStatus, atOnce.Signal));
        Assert.Equal((null, "TERM"), (ended.ExitStatus, ended.Signal));
        Assert.Equal([raw.SessionName], sessions.StandardOutputLines);
    }

    // The line looks like the answer the owner reads the pane's state from.
    [UnixFact]
    public async Task A_program_that_prints_what_tmux_answers_is_reported_as_it_ended()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        const string line = "@lt_program|%1|1|1|1|0||0|0|24|0|0|1";

        await using OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", "echo \"$1\"; read reply; exit 7", "sh", line]), token);
        ProgramResult result = await ReleaseAsync(program, line, token);

        Assert.Equal(7, result.ExitStatus);
        Assert.Equal([line], result.Output);
    }

    // The hook makes another pane the active one before the program starts.
    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData("split-window -h 'sleep 60'")]
    [InlineData("split-window -d -h 'sleep 60'")]
    public async Task A_hook_that_splits_the_new_window_does_not_take_the_programs_place(string hook)
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        Assert.Equal(0, (await raw.ExecuteAsync(["set-hook", "-g", "after-new-session", hook], token)).ExitCode);

        OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", "echo out; read reply; exit 7"]), token);
        ProgramResult result = await ReleaseAsync(program, "out", token);
        await program.DisposeAsync();

        RawTmuxResult left = await raw.ExecuteAsync(
            ["list-panes", "-a", "-f", "#{!=:#{session_name}," + raw.SessionName + "}", "-F", "#{pane_start_command}"],
            token);
        Assert.Equal(7, result.ExitStatus);
        Assert.Equal(["out"], result.Output);
        Assert.Equal(["\"sleep 60\""], left.StandardOutputLines);
    }

    // The hook holds the request back after tmux has created the session, so
    // the cancellation comes while the session exists and is not yet named.
    [UnixFact]
    public async Task A_cancelled_start_removes_what_tmux_had_created_for_it()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token);
        string created = Path.Combine(Path.GetTempPath(), "lt-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(
            0,
            (await raw.ExecuteAsync(
                ["set-hook", "-g", "after-new-session", $"run-shell 'touch {created}; sleep 1'"], token)).ExitCode);

        Task<OwnedProgram> start = server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), cancel.Token);
        await TmuxWait.UntilAsync(
            _ => Task.FromResult(File.Exists(created)),
            TestBudget.Settle,
            TimeSpan.FromMilliseconds(5),
            cancellationToken: token);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => start);

        File.Delete(created);
        RawTmuxResult sessions = await raw.ExecuteAsync(["list-sessions", "-F", "#{session_name}"], token);
        Assert.Equal([raw.SessionName], sessions.StandardOutputLines);
    }

    // The tmux started here does not answer one kind of request for a while.
    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData("display-message", null)]
    [InlineData("capture-pane", 7)]
    public async Task A_wait_ends_when_tmux_does_not_answer(string held, int? known)
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lt-");
        try
        {
            string hold = Path.Combine(directory.FullName, "hold");
            Server server = await ConnectThroughAsync(
                raw,
                directory,
                $$"""
                case " $* " in
                *{{held}}*) while [ -e '{{hold}}' ]; do sleep 0.1; done ;;
                esac
                """,
                token);
            await using OwnedProgram program = await server.RunProgramAsync(
                new ProgramOptions("/bin/sh", ["-c", "echo all; exit 7"]), token);
            await File.WriteAllTextAsync(hold, string.Empty, token);

            TmuxWaitTimeoutException late = await Assert.ThrowsAsync<TmuxWaitTimeoutException>(() =>
                program.WaitAsync(TimeSpan.FromSeconds(1), token).WaitAsync(TestBudget.Settle, token));
            File.Delete(hold);

            Assert.Equal(known, (late.Data["LibTmux.ProgramResult"] as ProgramResult)?.ExitStatus);
            Assert.Equal(7, (await program.WaitAsync(TestBudget.Settle, token)).ExitStatus);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // tmux keeps the process that set a hook off until the hook is done, and
    // through 3.7c a hook that prints after that process was ended stops the
    // server. The second part of the hook runs only while both are there. Each
    // hook outlasts the limit of the call it holds up.
    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData("after-kill-pane", 7)]
    [InlineData("after-new-session", 7)]
    [InlineData("after-display-message", 2)]
    public async Task A_hook_that_prints_after_a_call_gave_up_does_not_stop_the_server(string hook, int seconds)
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lt-");
        try
        {
            string begun = Path.Combine(directory.FullName, "begun");
            string done = Path.Combine(directory.FullName, "done");
            string[] set =
                ["set-hook", "-g", hook, $"run-shell 'touch {begun}; sleep {seconds}; echo saved' ; run-shell 'touch {done}'"];
            ProgramOptions options = new("/bin/sh", ["-c", "echo all; read reply; exit 7"]);
            if (hook == "after-new-session")
            {
                Assert.Equal(0, (await raw.ExecuteAsync(set, token)).ExitCode);
                Task<OwnedProgram> start = server.RunProgramAsync(options, cancel.Token);
                await SeenAsync(begun);
                await cancel.CancelAsync();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => start);
            }
            else
            {
                OwnedProgram program = await server.RunProgramAsync(options, token);
                if (hook == "after-kill-pane")
                {
                    ProgramResult result = await ReleaseAsync(program, "all", token);
                    Assert.Equal(7, result.ExitStatus);
                    Assert.Equal(0, (await raw.ExecuteAsync(set, token)).ExitCode);
                    await program.DisposeAsync();
                    Assert.DoesNotContain(program.Pane.Id.ToString(), await PanesAsync(raw, token));
                    Assert.False(File.Exists(done));
                }
                else
                {
                    Assert.Equal(0, (await raw.ExecuteAsync(set, token)).ExitCode);
                    Task<IReadOnlyList<string>> capture = program.CaptureAsync(cancel.Token);
                    await SeenAsync(begun);
                    await cancel.CancelAsync();
                    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => capture);
                }
            }

            await SeenAsync(done);
            RawTmuxResult sessions = await raw.ExecuteAsync(["list-sessions", "-F", "#{session_name}"], token);
            Assert.Contains(raw.SessionName, sessions.StandardOutputLines);
        }
        finally
        {
            directory.Delete(recursive: true);
        }

        Task SeenAsync(string file) => TmuxWait.UntilAsync(
            _ => Task.FromResult(File.Exists(file)),
            TestBudget.Settle,
            TimeSpan.FromMilliseconds(5),
            cancellationToken: token);
    }

    // One process per command: tmux refuses a command longer than one of its
    // messages there, which fails the start after the session exists.
    [UnixFact]
    public async Task A_start_tmux_refuses_removes_the_session_made_for_it()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token, processTransport: true);

        await Assert.ThrowsAnyAsync<LibTmuxException>(() => server.RunProgramAsync(
            new ProgramOptions("printf", [new string('x', 20_000)]), token));

        RawTmuxResult sessions = await raw.ExecuteAsync(["list-sessions", "-F", "#{session_name}"], token);
        Assert.Equal([raw.SessionName], sessions.StandardOutputLines);
    }

    // A respawn keeps the pane id, so only the process says whose pane it is.
    [UnixFact]
    public async Task A_pane_somebody_respawned_is_reported_and_its_process_is_left_alone()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        OwnedProgram program = await server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), token);
        string pane = program.Pane.Id.ToString();
        string own = await FormatAsync(raw, pane, "#{pane_pid}", token);

        // Another client starts a program of its own in the pane.
        Assert.Equal(
            0, (await raw.ExecuteAsync(["respawn-pane", "-k", "-t", pane, "--", "sleep", "601"], token)).ExitCode);
        string other = await FormatAsync(raw, pane, "#{pane_pid}", token);
        Assert.NotEqual(own, other);

        TmuxPaneException waited = await Assert.ThrowsAsync<TmuxPaneException>(
            () => program.WaitAsync(TimeSpan.FromSeconds(15), token));
        await Assert.ThrowsAsync<TmuxPaneException>(() => program.CaptureAsync(token));
        await Assert.ThrowsAsync<TmuxPaneException>(() => program.TerminateAsync(token));
        await Assert.ThrowsAsync<TmuxPaneException>(async () => await program.DisposeAsync());
        await program.DisposeAsync();

        // The request this owner would send names its own process and is
        // refused by tmux for any other.
        Assert.Equal(
            0,
            (await raw.ExecuteAsync(["run-shell", "-t", pane, OwnedProgram.TerminationCommand(program.Pane.Id, own)], token))
                .ExitCode);
        await Task.Delay(TimeSpan.FromMilliseconds(300), token);

        Assert.Equal(program.Pane.Id, waited.PaneId);
        Assert.Equal(
            $"{other}|0||",
            await FormatAsync(raw, pane, "#{pane_pid}|#{pane_dead}|#{pane_dead_status}|#{pane_dead_signal}", token));
    }

    // tmux refuses the session, and the user's hook prints another pane in the
    // form the library asked for its own.
    [UnixFact]
    public async Task A_refused_start_leaves_a_pane_that_a_hook_printed_alone()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lt-");
        try
        {
            string other = (await PanesAsync(raw, token))[0];
            string processId = await FormatAsync(raw, other, "#{pane_pid}", token);
            Server server = await ConnectThroughAsync(
                raw,
                directory,
                """
                case " $* " in
                *new-session*)
                    left=$#
                    while [ "$left" -gt 0 ]; do
                        word=$(printf '%s' "$1" | sed 's/^80$/100000/'); shift
                        set -- "$@" "$word"; left=$((left - 1))
                    done ;;
                esac
                """,
                token);
            string print = $"display-message -p -t {other} '{TmuxCreationReceipt.Format}'";
            Assert.Equal(0, (await raw.ExecuteAsync(["set-hook", "-g", "command-error", print], token)).ExitCode);

            TmuxCommandException refused = await Assert.ThrowsAsync<TmuxCommandException>(
                () => server.RunProgramAsync(new ProgramOptions("sleep", ["600"]) { Width = 80 }, token));

            Assert.Contains("too large", refused.Message, StringComparison.Ordinal);
            Assert.Equal(processId, await FormatAsync(raw, other, "#{pane_pid}", token));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // A user's hook prints the format of the new session, mark included, for a
    // pane of the user's. tmux had no time for the library's own line in the
    // first two cases, so it is cut or empty.
    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData("cut")]
    [InlineData("empty")]
    [InlineData("whole")]
    public async Task A_start_with_a_second_pane_in_its_answer_touches_neither(string own)
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lt-");
        try
        {
            string other = (await PanesAsync(raw, token))[0];
            string before = await FormatAsync(raw, other, UntouchedFormat, token);
            Server server = await ConnectThroughAsync(
                raw, directory, PrintSecondPane(raw, other, own, "exit"), token);

            LibTmuxException refused = await Assert.ThrowsAnyAsync<LibTmuxException>(
                () => server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), token));

            Assert.Contains("no program was started", refused.Message, StringComparison.Ordinal);
            Assert.Contains("sleep 2147483647", refused.Message, StringComparison.Ordinal);
            Assert.Equal(before, await FormatAsync(raw, other, UntouchedFormat, token));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [UnixFact]
    public async Task A_start_cancelled_before_its_program_leaves_a_pane_a_hook_printed_alone()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lt-");
        try
        {
            string other = (await PanesAsync(raw, token))[0];
            string before = await FormatAsync(raw, other, UntouchedFormat, token);
            string created = Path.Combine(directory.FullName, "created");
            Server server = await ConnectThroughAsync(
                raw, directory, PrintSecondPane(raw, other, "empty", $"touch '{created}'; sleep 0.5; exit"), token);
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token);

            Task<OwnedProgram> start = server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), cancel.Token);
            await TmuxWait.UntilAsync(
                _ => Task.FromResult(File.Exists(created)),
                TestBudget.Settle,
                TimeSpan.FromMilliseconds(10),
                cancellationToken: token);
            await cancel.CancelAsync();
            OperationCanceledException cancelled =
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => start);

            Assert.False(cancelled.Data.Contains("LibTmux.CleanupFailure"));
            Assert.DoesNotContain(other, cancelled.Message, StringComparison.Ordinal);
            Assert.Equal(before, await FormatAsync(raw, other, UntouchedFormat, token));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // tmux compares the whole command, so a pane that only quotes the
    // placeholder does not pass for it.
    [UnixFact]
    public async Task Only_a_pane_that_runs_the_placeholder_holds_it()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        string mark = OwnedProgram.CreateMark();
        IReadOnlyList<string> placeholder = OwnedProgram.Placeholder(mark);

        Assert.Equal("1", await HoldsAsync(placeholder, mark));
        Assert.Equal("0", await HoldsAsync(placeholder, mark + "m"));
        Assert.Equal("0", await HoldsAsync([.. placeholder, "more"], mark));
        Assert.Equal("0", await HoldsAsync(["/bin/sh", "-c", $": \"{placeholder[^1]}\"; exec sleep 600"], mark));

        async Task<string> HoldsAsync(IReadOnlyList<string> command, string expected)
        {
            RawTmuxResult made = await raw.ExecuteAsync(
                ["new-window", "-d", "-P", "-F", "#{pane_id}", "--", .. command], token);
            string pane = Assert.Single(made.StandardOutputLines);
            Assert.True(PaneId.TryParse(pane, out PaneId id));
            return await ExpandAsync(raw, pane, OwnedProgram.HoldsPlaceholder(id, expected), token);
        }
    }

    // The tmux started here cuts the read of the new pane and the record of its
    // start short, once each, as tmux does when it runs out of time.
    [UnixFact]
    public async Task A_start_tmux_had_no_time_to_report_is_read_again()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lt-");
        try
        {
            string row = Path.Combine(directory.FullName, "row");
            string record = Path.Combine(directory.FullName, "record");
            await File.WriteAllTextAsync(row, string.Empty, token);
            await File.WriteAllTextAsync(record, string.Empty, token);
            Server server = await ConnectThroughAsync(
                raw,
                directory,
                $$"""
                case " $* " in
                *@lt_recorded\|*) if rm '{{record}}' 2>/dev/null; then
                    left=$#
                    while [ "$left" -gt 0 ]; do
                        word=$(printf '%s.' "$1" | sed 's/^#{pane_tty} #{pane_start_command}\.$/#{pane_tty} ./'); shift
                        set -- "$@" "${word%.}"; left=$((left - 1))
                    done
                fi ;;
                *@lt_*) ;;
                *display-message*'#{pane_id}'*) if rm '{{row}}' 2>/dev/null; then
                    '{{raw.TmuxBinaryPath}}' "$@" | head -c 40
                    exit
                fi ;;
                esac
                """,
                token);

            OwnedProgram program = await server.RunProgramAsync(
                new ProgramOptions("/bin/sh", ["-c", "read reply; exit 7"]), token);
            Assert.False(File.Exists(row));
            Assert.False(File.Exists(record));
            await program.Pane.SendEnterAsync(token);
            ProgramResult result = await program.WaitAsync(TestBudget.Settle, token);
            await program.DisposeAsync();

            Assert.Equal(7, result.ExitStatus);
            Assert.DoesNotContain(program.Pane.Id.ToString(), await PanesAsync(raw, token));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // The user's hook respawns the pane as soon as the program has started, and
    // holds up the rest of the start until the new process has ended.
    [UnixFact]
    public async Task A_pane_respawned_during_its_start_is_not_taken_for_the_program()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        const string once = "if-shell -F '#{&&:#{m:*mine*,#{pane_start_command}},#{==:#{@done},}}' "
            + "'set-option -g @done 1 ; respawn-pane -k \"exit 42\" ; run-shell \"sleep 0.5\"'";
        Assert.Equal(0, (await raw.ExecuteAsync(["set-hook", "-g", "after-display-message", once], token)).ExitCode);

        await Assert.ThrowsAsync<TmuxPaneException>(
            () => server.RunProgramAsync(new ProgramOptions("/bin/sh", ["-c", "echo mine; read reply"]), token));
        Assert.Equal(0, (await raw.ExecuteAsync(["set-hook", "-gu", "after-display-message"], token)).ExitCode);

        RawTmuxResult left = await raw.ExecuteAsync(
            ["list-panes", "-a", "-F", "#{pane_start_command}|#{pane_dead_status}"], token);
        Assert.Contains(left.StandardOutputLines, static line => line.Contains("exit 42", StringComparison.Ordinal)
            && line.EndsWith("|42", StringComparison.Ordinal));
    }

    // When @lt_recorded| stays cut across every retry during a start-time
    // respawn, StartAsync must fail closed and leave the replacement pane alone
    // rather than returning the replacement's exit as the program's.
    [UnixFact]
    public async Task A_start_whose_record_is_always_cut_fails_closed_and_leaves_the_pane_alone()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lt-");
        try
        {
            Server server = await ConnectThroughAsync(
                raw,
                directory,
                $$"""
                case " $* " in
                *@lt_recorded\|*)
                    '{{raw.TmuxBinaryPath}}' "$@" | sed -E 's/^(@lt_recorded\|[^ ]* ).*/\1/'
                    exit ;;
                esac
                """,
                token);
            const string once = "if-shell -F '#{&&:#{m:*mine*,#{pane_start_command}},#{==:#{@done},}}' "
                + "'set-option -g @done 1 ; respawn-pane -k \"echo theirs; exit 42\" ; run-shell \"sleep 0.5\"'";
            Assert.Equal(0, (await raw.ExecuteAsync(["set-hook", "-g", "after-display-message", once], token)).ExitCode);

            await Assert.ThrowsAsync<TmuxPaneException>(
                () => server.RunProgramAsync(new ProgramOptions("/bin/sh", ["-c", "echo mine; read reply"]), token));
            Assert.Equal(0, (await raw.ExecuteAsync(["set-hook", "-gu", "after-display-message"], token)).ExitCode);

            RawTmuxResult left = await raw.ExecuteAsync(
                ["list-panes", "-a", "-F", "#{pane_start_command}|#{pane_dead_status}"], token);
            Assert.Contains(
                left.StandardOutputLines,
                static line => line.Contains("exit 42", StringComparison.Ordinal)
                    && line.EndsWith("|42", StringComparison.Ordinal));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // After StartAsync latches _respawned on a cut record, a transient failure
    // during DisposeAfterFailureAsync's ReadExitAsync must not fall through to
    // RemoveAsync and delete the dead replacement pane.
    [UnixFact]
    public async Task A_cut_start_record_with_a_failing_cleanup_read_leaves_the_replacement_pane_alone()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lt-");
        try
        {
            string killed = Path.Combine(directory.FullName, "killed");
            string failState = Path.Combine(directory.FullName, "fail-state");
            Server server = await ConnectThroughAsync(
                raw,
                directory,
                $$"""
                case " $* " in
                *kill-pane*)
                    echo "$*" >> '{{killed}}' ;;
                *@lt_recorded\|*)
                    touch '{{failState}}'
                    '{{raw.TmuxBinaryPath}}' "$@" | sed -E 's/^(@lt_recorded\|[^ ]* ).*/\1/'
                    exit ;;
                *@lt_program\|*)
                    if [ -e '{{failState}}' ]; then
                        echo "forced cleanup read failure" >&2
                        exit 1
                    fi ;;
                esac
                """,
                token);
            const string once = "if-shell -F '#{&&:#{m:*mine*,#{pane_start_command}},#{==:#{@done},}}' "
                + "'set-option -g @done 1 ; respawn-pane -k \"echo theirs; exit 42\" ; run-shell \"sleep 0.5\"'";
            Assert.Equal(0, (await raw.ExecuteAsync(["set-hook", "-g", "after-display-message", once], token)).ExitCode);

            TmuxPaneException failure = await Assert.ThrowsAsync<TmuxPaneException>(
                () => server.RunProgramAsync(new ProgramOptions("/bin/sh", ["-c", "echo mine; read reply"]), token));
            Assert.Equal(0, (await raw.ExecuteAsync(["set-hook", "-gu", "after-display-message"], token)).ExitCode);

            Assert.IsType<TmuxPaneException>(failure.Data["LibTmux.CleanupFailure"]);
            Assert.False(File.Exists(killed));
            RawTmuxResult left = await raw.ExecuteAsync(
                ["list-panes", "-a", "-F", "#{pane_start_command}|#{pane_dead_status}"], token);
            Assert.Contains(
                left.StandardOutputLines,
                static line => line.Contains("exit 42", StringComparison.Ordinal)
                    && line.EndsWith("|42", StringComparison.Ordinal));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // A truncated spoofed receipt bypasses TmuxCreationReceipt.Find; its
    // stdout line must still be stripped from the thrown TmuxCommandException.
    [UnixFact]
    public async Task A_refused_start_with_a_truncated_spoofed_receipt_omits_the_foreign_pane_id()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lt-");
        try
        {
            string failFlag = Path.Combine(directory.FullName, "fail");
            Server server = await ConnectThroughAsync(
                raw,
                directory,
                $$"""
                if [ -e '{{failFlag}}' ]; then
                    case " $* " in
                    *new-session*)
                        left=$#
                        while [ "$left" -gt 0 ]; do
                            word=$(printf '%s' "$1" | sed 's/^80$/100000/'); shift
                            set -- "$@" "$word"; left=$((left - 1))
                        done ;;
                    esac
                fi
                """,
                token);
            string target = (await raw.ExecuteAsync(
                ["display-message", "-p", "-t", raw.SessionName + ":", "#{pane_id}"], token))
                .StandardOutputText.Trim();
            string before = await FormatAsync(raw, target, UntouchedFormat, token);
            Assert.Equal(
                0,
                (await raw.ExecuteAsync(
                    ["set-hook", "-g", "command-error", $"display-message -p -t {target} '#{{=65:#{{E:hook_flag_F}}}}'"],
                    token)).ExitCode);
            await File.WriteAllTextAsync(failFlag, string.Empty, token);

            TmuxCommandException refused = await Assert.ThrowsAsync<TmuxCommandException>(
                () => server.RunProgramAsync(new ProgramOptions("sleep", ["600"]) { Width = 80 }, token));

            Assert.DoesNotContain(target, refused.Message, StringComparison.Ordinal);
            Assert.All(refused.Result.StandardOutputLines, line => Assert.DoesNotContain(target, line, StringComparison.Ordinal));
            Assert.DoesNotContain(
                target,
                System.Text.Encoding.UTF8.GetString(refused.Result.StandardOutput.Span),
                StringComparison.Ordinal);
            Assert.Equal(before, await FormatAsync(raw, target, UntouchedFormat, token));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // The job that sends the signal is held up here once it has seen that the
    // program runs. Its client is ended then, and the pane and the program go
    // before the job tries to signal. Through tmux 3.7c a job that prints or
    // fails after that ends the server with every session.
    [UnixFact]
    public async Task A_signal_whose_caller_gave_up_leaves_the_server_running()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lt-");
        try
        {
            string seen = Path.Combine(directory.FullName, "seen");
            string grep = Path.Combine(directory.FullName, "grep");
            await File.WriteAllTextAsync(
                grep,
                $"#!/bin/sh\nPATH=/usr/bin:/bin\ngrep \"$@\"\ncode=$?\necho >'{seen}'\nsleep 1\nexit $code\n",
                token);
            File.SetUnixFileMode(grep, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            string path = $"{directory.FullName}:/usr/bin:/bin";
            Assert.Equal(0, (await raw.ExecuteAsync(["set-environment", "-g", "PATH", path], token)).ExitCode);
            Server server = await ConnectAsync(raw, token);
            await using OwnedProgram program = await server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), token);

            using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(token);
            Task signal = program.TerminateAsync(stop.Token);
            await TmuxWait.UntilAsync(
                _ => Task.FromResult(File.Exists(seen)),
                TestBudget.Settle,
                TimeSpan.FromMilliseconds(5),
                cancellationToken: token);
            await stop.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => signal);
            await ChangeAsync(raw, program, "kill-pane -t {0}", token);
            await Task.Delay(TimeSpan.FromSeconds(1.5), token);

            RawTmuxResult sessions = await raw.ExecuteAsync(["list-sessions", "-F", "#{session_name}"], token);
            Assert.Equal([raw.SessionName], sessions.StandardOutputLines);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // tmux evaluates the guard of a signal and a removal. Each part of it
    // refuses by itself.
    [UnixFact]
    public async Task The_guard_of_a_signal_and_a_removal_refuses_whatever_does_not_match()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        await using OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", "read reply; exit 7"]), token);
        await using OwnedProgram other = await server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), token);
        PaneId id = program.Pane.Id;
        string pane = id.ToString();
        string processId = await FormatAsync(raw, pane, "#{pane_pid}", token);
        string start = await FormatAsync(raw, pane, "#{@lt_program_start}", token);
        string mark = await FormatAsync(raw, pane, "#{@lt_program_mark}", token);

        Assert.Equal("1", await ExpandAsync(raw, pane, OwnedProgram.IsOwn(id, processId), token));
        Assert.Equal("1", await ExpandAsync(raw, pane, OwnedProgram.IsPlaced(id, mark), token));
        Assert.Contains(
            "kill",
            await ExpandAsync(raw, pane, OwnedProgram.TerminationCommand(id, processId), token),
            StringComparison.Ordinal);

        // A tmux that has no time for the comparison leaves it empty, and the
        // job must neither print nor fail then.
        string job = OwnedProgram.TerminationCommand(id, processId);
        string empty = job[..job.IndexOf("#{", StringComparison.Ordinal)] + job[(job.LastIndexOf('}') + 1)..];
        Assert.Equal(string.Empty, await RunAsync("/bin/sh", ["-c", empty + " 2>&1"], token));

        // Another process, and another pane that has all the rest.
        Assert.Equal("0", await ExpandAsync(raw, pane, OwnedProgram.IsOwn(id, processId + "0"), token));
        string neighbor = await FormatAsync(raw, other, "#{pane_pid}", token);
        Assert.Equal("1", await ExpandAsync(raw, other.Pane.Id.ToString(), OwnedProgram.IsOwn(other.Pane.Id, neighbor), token));
        Assert.Equal("0", await ExpandAsync(raw, other.Pane.Id.ToString(), OwnedProgram.IsOwn(id, neighbor), token));
        Assert.Equal("0", await ExpandAsync(raw, other.Pane.Id.ToString(), OwnedProgram.IsPlaced(id, mark), token));
        Assert.Equal(
            "0", await ExpandAsync(raw, other.Pane.Id.ToString(), OwnedProgram.IsPlaced(other.Pane.Id, mark), token));

        await ChangeAsync(raw, program, "set-option -p -t {0} @lt_program_start other", token);
        Assert.Equal("0", await ExpandAsync(raw, pane, OwnedProgram.IsOwn(id, processId), token));
        Assert.Equal(0, (await raw.ExecuteAsync(["set-option", "-p", "-t", pane, "@lt_program_start", start], token)).ExitCode);
        await ChangeAsync(raw, program, "set-option -p -t {0} @lt_respawned 1", token);
        Assert.Equal("0", await ExpandAsync(raw, pane, OwnedProgram.IsOwn(id, processId), token));
        Assert.Equal("0", await ExpandAsync(raw, pane, OwnedProgram.IsPlaced(id, mark), token));
        await ChangeAsync(raw, program, "set-option -pu -t {0} @lt_respawned", token);

        // Once the exit is known, the process id may be another program's.
        await program.Pane.SendEnterAsync(token);
        await WaitForStatusAsync(raw, pane, "7", token);
        Assert.Equal("1", await ExpandAsync(raw, pane, OwnedProgram.IsOwn(id, processId), token));
        Assert.DoesNotContain(
            "kill",
            await ExpandAsync(raw, pane, OwnedProgram.TerminationCommand(id, processId), token),
            StringComparison.Ordinal);
    }

    // The hook runs the same command again once disposal has read the pane for
    // the last time, before it asks tmux to remove it.
    [UnixFact]
    public async Task A_pane_respawned_between_the_last_read_and_the_removal_is_left_alone()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        OwnedProgram program = await server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), token);
        string pane = program.Pane.Id.ToString();
        string own = await FormatAsync(raw, pane, "#{pane_pid}", token);
        string then = "set-option -gF @reads '#{e|+|:#{@reads},1}' ; "
            + $"if-shell -F '#{{==:#{{@reads}},2}}' 'respawn-pane -k -t {pane}'";
        Assert.Equal(0, (await raw.ExecuteAsync(["set-option", "-g", "@reads", "0"], token)).ExitCode);
        Assert.Equal(0, (await raw.ExecuteAsync(["set-hook", "-g", "after-display-message", then], token)).ExitCode);

        await Assert.ThrowsAsync<TmuxPaneException>(async () => await program.DisposeAsync());
        Assert.Equal(0, (await raw.ExecuteAsync(["set-hook", "-gu", "after-display-message"], token)).ExitCode);

        string[] left = (await FormatAsync(raw, pane, "#{pane_pid}|#{pane_dead}", token)).Split('|');
        Assert.NotEqual(own, left[0]);
        Assert.Equal("0", left[1]);
    }

    // tmux 3.8 no longer names the process once it has ended, and keeps no
    // record of a respawn that came from a user's own event hook. The system
    // may give the terminal the same name, as the start record says here.
    [UnixFact]
    public async Task A_pane_found_respawned_is_not_taken_back_when_its_new_process_ends()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", "read reply; exit 7"]), token);
        string pane = program.Pane.Id.ToString();

        await ChangeAsync(raw, program, "respawn-pane -k -t {0}", token);
        await Assert.ThrowsAsync<TmuxPaneException>(() => program.WaitAsync(TimeSpan.FromSeconds(15), token));
        Assert.Equal(
            0,
            (await raw.ExecuteAsync(
                ["set-option", "-pF", "-t", pane, "@lt_program_start", "#{pane_tty} #{pane_start_command}"], token))
                .ExitCode);
        await ChangeAsync(raw, program, "set-option -pu -t {0} @lt_respawned", token);
        await ChangeAsync(raw, program, "send-keys -t {0} Enter", token);
        await WaitForStatusAsync(raw, pane, "7", token);

        await Assert.ThrowsAsync<TmuxPaneException>(() => program.WaitAsync(TimeSpan.FromSeconds(15), token));
        await Assert.ThrowsAsync<TmuxPaneException>(async () => await program.DisposeAsync());
        Assert.Contains(pane, await PanesAsync(raw, token));
    }

    // The tmux started here changes one answer of each kind to what tmux gives
    // when it runs out of time for a format: a false test among right fields.
    [UnixFact]
    public async Task An_answer_tmux_had_no_time_to_finish_is_not_read_as_a_respawn()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lt-");
        try
        {
            string state = Path.Combine(directory.FullName, "state");
            string test = Path.Combine(directory.FullName, "test");
            Server server = await ConnectThroughAsync(
                raw,
                directory,
                $$"""
                case " $* " in
                *@lt_removed*) if rm '{{test}}' 2>/dev/null; then
                    left=$#
                    while [ "$left" -gt 0 ]; do
                        word=$(printf '%s' "$1" | sed 's/#{==:#{pane_id},%[0-9]*}/0/'); shift
                        set -- "$@" "$word"; left=$((left - 1))
                    done
                fi ;;
                *@lt_program\|*) if rm '{{state}}' 2>/dev/null; then
                    '{{raw.TmuxBinaryPath}}' "$@" | sed -E 's/^(@lt_program\|[^|]*\|[^|]*)\|1\|(.*)\|1$/\1|0|\2|0/'
                    exit
                fi ;;
                esac
                """,
                token);

            await File.WriteAllTextAsync(state, string.Empty, token);
            OwnedProgram program = await server.RunProgramAsync(
                new ProgramOptions("/bin/sh", ["-c", "echo all; read reply; exit 7"]), token);
            Assert.False(File.Exists(state));
            await File.WriteAllTextAsync(state, string.Empty, token);
            ProgramResult result = await ReleaseAsync(program, "all", token);
            Assert.False(File.Exists(state));
            await File.WriteAllTextAsync(test, string.Empty, token);
            await program.DisposeAsync();

            Assert.False(File.Exists(test));
            Assert.Equal(7, result.ExitStatus);
            Assert.DoesNotContain(program.Pane.Id.ToString(), await PanesAsync(raw, token));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // The tmux started here fails the test for the right server once for each
    // call, as tmux does when it runs out of time for a format.
    [UnixFact]
    public async Task A_request_whose_server_tmux_had_no_time_to_check_is_sent_again()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lt-");
        try
        {
            string cut = Path.Combine(directory.FullName, "cut");
            Server server = await ConnectThroughAsync(
                raw,
                directory,
                $$"""
                case " $* " in
                *@lt_program\|*) if rm '{{cut}}' 2>/dev/null; then
                    left=$#
                    while [ "$left" -gt 0 ]; do
                        word=$(printf '%s' "$1" | sed 's/#{==:#{pid}:#{start_time},[0-9:]*}/0/'); shift
                        set -- "$@" "$word"; left=$((left - 1))
                    done
                fi ;;
                esac
                """,
                token);

            await File.WriteAllTextAsync(cut, string.Empty, token);
            OwnedProgram program = await server.RunProgramAsync(
                new ProgramOptions("/bin/sh", ["-c", "read reply; exit 7"]), token);
            Assert.False(File.Exists(cut));
            await program.Pane.SendEnterAsync(token);
            await File.WriteAllTextAsync(cut, string.Empty, token);
            ProgramResult result = await program.WaitAsync(TestBudget.Settle, token);
            Assert.False(File.Exists(cut));
            await File.WriteAllTextAsync(cut, string.Empty, token);
            await program.DisposeAsync();

            Assert.False(File.Exists(cut));
            Assert.Equal(7, result.ExitStatus);
            Assert.DoesNotContain(program.Pane.Id.ToString(), await PanesAsync(raw, token));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // tmux 3.8 reports no process for a dead pane, so there only its record of
    // the respawn tells the two apart.
    [UnixFact]
    public async Task Another_command_that_ended_in_the_pane_is_not_reported_as_the_program()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        OwnedProgram program = await server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), token);
        string pane = program.Pane.Id.ToString();
        Assert.Equal(
            0,
            (await raw.ExecuteAsync(["respawn-pane", "-k", "-t", pane, "--", "/bin/sh", "-c", "exit 3"], token))
                .ExitCode);
        await WaitForStatusAsync(raw, pane, "3", token);

        await Assert.ThrowsAsync<TmuxPaneException>(() => program.WaitAsync(TimeSpan.FromSeconds(15), token));
        await Assert.ThrowsAsync<TmuxPaneException>(() => program.CaptureAsync(token));
        await Assert.ThrowsAsync<TmuxPaneException>(() => program.TerminateAsync(token));
        await Assert.ThrowsAsync<TmuxPaneException>(async () => await program.DisposeAsync());

        Assert.Equal("3", await FormatAsync(raw, pane, "#{pane_dead_status}", token));
    }

    // A respawn that names no command runs the same one again, and the system
    // may give it the terminal name the first run had.
    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_same_command_run_again_in_the_pane_is_not_reported_as_the_program(bool readFirst)
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        OwnedProgram program = await server.RunProgramAsync(new ProgramOptions("/bin/sh", ["-c", "exit 7"]), token);
        string pane = program.Pane.Id.ToString();
        string terminal = await FormatAsync(raw, pane, "#{pane_tty}", token);
        await WaitForStatusAsync(raw, pane, "7", token);
        if (readFirst)
        {
            Assert.Equal(7, (await program.WaitAsync(TestBudget.Settle, token)).ExitStatus);
        }

        // Other tests take terminals too, so ask until the name comes back.
        for (int attempt = 0; attempt < 50; attempt++)
        {
            Assert.Equal(0, (await raw.ExecuteAsync(["respawn-pane", "-k", "-t", pane], token)).ExitCode);
            await WaitForStatusAsync(raw, pane, "7", token);
            if (await FormatAsync(raw, pane, "#{pane_tty}", token) == terminal)
            {
                break;
            }
        }

        await Assert.ThrowsAsync<TmuxPaneException>(() => program.WaitAsync(TimeSpan.FromSeconds(15), token));
        await Assert.ThrowsAsync<TmuxPaneException>(() => program.CaptureAsync(token));
        await Assert.ThrowsAsync<TmuxPaneException>(() => program.TerminateAsync(token));
        await Assert.ThrowsAsync<TmuxPaneException>(async () => await program.DisposeAsync());

        Assert.Equal("7", await FormatAsync(raw, pane, "#{pane_dead_status}", token));
    }

    // tmux 3.8 then reports the end of the program, which the respawn hung up.
    // From 3.8a it never does, and the pane has no terminal name any more; that
    // alone has to tell when the record of the respawn is late.
    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_pane_somebody_emptied_is_reported_and_left_alone(bool recorded)
    {
        TmuxFeatureSupport.RequireRespawnEmpty(clearsTerminal: !recorded);
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        OwnedProgram program = await server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), token);
        string pane = program.Pane.Id.ToString();

        if (!recorded)
        {
            Assert.Equal(0, (await raw.ExecuteAsync(["set-hook", "-up", "-t", pane, "pane-created"], token)).ExitCode);
        }

        Assert.Equal(0, (await raw.ExecuteAsync(["respawn-pane", "-k", "-E", "-t", pane], token)).ExitCode);
        await TmuxWait.UntilAsync(
            async probe =>
                (await FormatAsync(raw, pane, "#{pane_dead_signal}#{?pane_tty,,emptied}", probe)).Length > 0,
            TestBudget.Settle,
            TimeSpan.FromMilliseconds(20),
            cancellationToken: token);

        await Assert.ThrowsAsync<TmuxPaneException>(() => program.WaitAsync(TimeSpan.FromSeconds(15), token));
        await Assert.ThrowsAsync<TmuxPaneException>(() => program.CaptureAsync(token));
        await Assert.ThrowsAsync<TmuxPaneException>(() => program.TerminateAsync(token));
        await Assert.ThrowsAsync<TmuxPaneException>(async () => await program.DisposeAsync());

        Assert.Equal(pane, await FormatAsync(raw, pane, "#{pane_id}", token));
    }

    // The hook acts between the read that finds the exit, which asks for the
    // signal, and the capture.
    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData("kill-pane -t {0}", typeof(TmuxObjectNotFoundException))]
    [InlineData("respawn-pane -k -t {0} -- sleep 601", typeof(TmuxPaneException))]
    public async Task An_exit_already_read_is_kept_when_the_output_is_gone(string change, Type reported)
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        OwnedProgram program = await server.RunProgramAsync(new ProgramOptions("/bin/sh", ["-c", "exit 7"]), token);
        string pane = program.Pane.Id.ToString();
        await WaitForStatusAsync(raw, pane, "7", token);
        const string Found = "#{&&:#{pane_dead_status},#{m:*pane_dead_signal*,#{hook_arguments}}}";
        string then = $"if-shell -F -t {pane} '{Found}' '{string.Format(CultureInfo.InvariantCulture, change, pane)}'";
        Assert.Equal(0, (await raw.ExecuteAsync(["set-hook", "-g", "after-display-message", then], token)).ExitCode);

        Exception? failure = await Record.ExceptionAsync(() => program.WaitAsync(TestBudget.Settle, token));

        Assert.IsType(reported, failure);
        ProgramResult exit = Assert.IsType<ProgramResult>(failure.Data["LibTmux.ProgramResult"]);
        Assert.Equal((7, null), (exit.ExitStatus, exit.Signal));
        Assert.Empty(exit.Output);
    }

    [UnixFact]
    public async Task A_program_that_closed_its_terminal_is_still_ended_on_request()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        (OwnedProgram started, _) = await RunWithoutTerminalAsync(server, raw, token);
        await using OwnedProgram program = started;

        await program.TerminateAsync(token);
        ProgramResult result = await program.WaitAsync(TimeSpan.FromSeconds(15), token);

        Assert.Equal((null, "TERM"), (result.ExitStatus, result.Signal));
    }

    [UnixFact]
    public async Task A_process_tmux_did_not_start_is_not_signalled_for_a_pane_without_a_terminal()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        (OwnedProgram started, int own) = await RunWithoutTerminalAsync(server, raw, token);
        await using OwnedProgram program = started;
        using Process other = Process.Start("sleep", "120");
        try
        {
            // The pane reports no process from tmux 3.8, and the id is then the
            // only thing that names the program.
            await raw.ExecuteAsync(
                ["run-shell", "-t", program.Pane.Id.ToString(),
                    OwnedProgram.TerminationCommand(program.Pane.Id, other.Id.ToString(CultureInfo.InvariantCulture))],
                token);
            Assert.False(other.WaitForExit(500));

            await raw.ExecuteAsync(
                ["run-shell", "-t", program.Pane.Id.ToString(),
                    OwnedProgram.TerminationCommand(program.Pane.Id, own.ToString(CultureInfo.InvariantCulture))],
                token);
            Assert.Equal("TERM", (await program.WaitAsync(TimeSpan.FromSeconds(15), token)).Signal);
        }
        finally
        {
            other.Kill();
            await other.WaitForExitAsync(token);
        }
    }

    [UnixFact]
    public async Task Disposing_ends_a_program_that_closed_its_terminal()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        (OwnedProgram program, int processId) = await RunWithoutTerminalAsync(server, raw, token);
        bool before = IsRunning(processId);

        await program.DisposeAsync();
        bool ended = await EndedAsync(processId, token);

        Assert.True(before);
        Assert.True(ended, $"Process {processId} outlived the disposal.");
    }

    // A server that exits with its last session ends the jobs it still has.
    // The alias delays the request, so it is still waiting to run if the
    // removal of the session does not wait for it.
    [UnixFact]
    public async Task Disposing_the_last_session_still_ends_a_program_that_closed_its_terminal()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        (OwnedProgram program, int processId) = await RunWithoutTerminalAsync(server, raw, token);
        Assert.Equal(
            0,
            (await raw.ExecuteAsync(
                ["set-option", "-s", "command-alias[100]", "run-shell=run-shell -d 0.5"], token)).ExitCode);
        Assert.Equal(0, (await raw.ExecuteAsync(["kill-session", "-t", raw.SessionName], token)).ExitCode);

        await program.DisposeAsync();
        bool ended = await EndedAsync(processId, token);

        Assert.True(ended, $"Process {processId} outlived the disposal.");
    }

    [UnixFact]
    public async Task A_program_tmux_cannot_execute_is_reported_as_an_exit_on_both_paths()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        // tmux executes a program with arguments itself; one without is
        // started by /bin/sh, which says why it failed and tells a file that
        // may not be executed from one that is not there.
        string plain = Path.GetTempFileName();
        try
        {
            foreach ((string executable, int status) in new[] { ("/nonexistent/lt-no-such-program", 127), (plain, 126) })
            {
                await using OwnedProgram withArguments = await server.RunProgramAsync(
                    new ProgramOptions(executable, ["x"]), token);
                ProgramResult direct = await withArguments.WaitAsync(TestBudget.Settle, token);
                await using OwnedProgram alone = await server.RunProgramAsync(
                    new ProgramOptions(executable) { Width = 200 }, token);
                ProgramResult wrapped = await alone.WaitAsync(TestBudget.Settle, token);

                Assert.Equal((1, null), (direct.ExitStatus, direct.Signal));
                Assert.Empty(direct.Output);
                Assert.Equal((status, null), (wrapped.ExitStatus, wrapped.Signal));
            }
        }
        finally
        {
            File.Delete(plain);
        }
    }

    // The word after -e is a value, whatever it starts with.
    [UnixFact]
    public async Task An_environment_name_that_starts_with_a_dash_reaches_the_program()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        await using OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions("env", ["-u", "LT_NOT_SET"])
            {
                Environment = new Dictionary<string, string> { ["-trace"] = "on" },
            },
            token);
        await TmuxWait.UntilAsync(
            async probe => (await program.CaptureAsync(probe)).Contains("-trace=on"),
            TestBudget.Settle,
            TimeSpan.FromMilliseconds(20),
            cancellationToken: token);

        Assert.Equal(0, (await program.WaitAsync(TestBudget.Settle, token)).ExitStatus);
    }

    [UnixFact]
    public async Task The_session_made_for_a_program_names_the_process_that_made_it()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        await using OwnedProgram program = await server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), token);

        RawTmuxResult marked = await raw.ExecuteAsync(
            ["list-sessions", "-f", "#{@lt_owned_program}", "-F", "#{session_id} #{@lt_owned_program}"], token);

        Assert.Equal(
            [$"{await FormatAsync(raw, program, "#{session_id}", token)} {Environment.ProcessId}"],
            marked.StandardOutputLines);
    }

    // Asked after the server is gone: a call it was answering as it stopped
    // can report the pane as missing instead.
    [UnixFact]
    public async Task A_server_that_stopped_is_reported_and_disposal_completes()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        OwnedProgram program = await server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), token);
        await raw.ExecuteAsync(["kill-server"], token);
        await TmuxWait.UntilAsync(
            async probe => (await raw.ExecuteAsync(["list-sessions"], probe)).StandardErrorLines
                .Any(line => line.Contains("no server running", StringComparison.Ordinal)),
            TestBudget.Settle,
            TimeSpan.FromMilliseconds(20),
            cancellationToken: token);

        await Assert.ThrowsAsync<TmuxCommandException>(() => program.WaitAsync(TimeSpan.FromSeconds(15), token));
        await Assert.ThrowsAsync<TmuxCommandException>(() => program.CaptureAsync(token));
        await Assert.ThrowsAsync<TmuxCommandException>(() => program.TerminateAsync(token));
        await program.DisposeAsync();
    }

    // Both exit-1 and exit-0 command-error hooks can echo the failed
    // new-session's -F format (including this start's random mark) for another
    // pane. The start must refuse without touching or naming that foreign pane.
    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData("plain", false)]
    [InlineData("plain", true)]
    [InlineData("program", false)]
    [InlineData("program", true)]
    public async Task A_refused_start_with_a_spoofed_receipt_names_no_other_pane(string targetKind, bool exitZero)
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lt-");
        try
        {
            string failFlag = Path.Combine(directory.FullName, "fail");
            Server server = await ConnectThroughAsync(
                raw,
                directory,
                $$"""
                if [ -e '{{failFlag}}' ]; then
                    case " $* " in
                    *new-session*)
                        left=$#
                        while [ "$left" -gt 0 ]; do
                            word=$(printf '%s' "$1" | sed 's/^80$/100000/'); shift
                            set -- "$@" "$word"; left=$((left - 1))
                        done ;;
                    esac
                fi
                """,
                token);
            await using OwnedProgram existing = await server.RunProgramAsync(
                new ProgramOptions("sleep", ["600"]), token);
            string target = targetKind == "plain"
                ? (await raw.ExecuteAsync(["display-message", "-p", "-t", raw.SessionName + ":", "#{pane_id}"], token))
                    .StandardOutputText.Trim()
                : existing.Pane.Id.ToString();
            string before = await FormatAsync(raw, target, UntouchedFormat, token);
            string hook = exitZero
                ? $"display-message -p -t {target} '#{{E:hook_flag_F}}' ; run-shell 'true'"
                : $"display-message -p -t {target} '#{{E:hook_flag_F}}'";
            Assert.Equal(0, (await raw.ExecuteAsync(["set-hook", "-g", "command-error", hook], token)).ExitCode);
            await File.WriteAllTextAsync(failFlag, string.Empty, token);

            TmuxCommandException refused = await Assert.ThrowsAsync<TmuxCommandException>(
                () => server.RunProgramAsync(new ProgramOptions("sleep", ["600"]) { Width = 80 }, token));

            Assert.DoesNotContain(target, refused.Message, StringComparison.Ordinal);
            Assert.All(refused.Result.StandardOutputLines, line => Assert.DoesNotContain(target, line, StringComparison.Ordinal));
            Assert.DoesNotContain(
                target,
                System.Text.Encoding.UTF8.GetString(refused.Result.StandardOutput.Span),
                StringComparison.Ordinal);
            Assert.False(refused.Data.Contains("LibTmux.CleanupFailure"));
            Assert.Equal(before, await FormatAsync(raw, target, UntouchedFormat, token));

            Assert.Equal(0, (await raw.ExecuteAsync(["set-hook", "-gu", "command-error"], token)).ExitCode);
            File.Delete(failFlag);
            await using OwnedProgram followUp = await server.RunProgramAsync(
                new ProgramOptions("/bin/sh", ["-c", "exit 4"]), token);
            Assert.Equal(4, (await followUp.WaitAsync(TestBudget.Settle, token)).ExitStatus);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [UnixFact]
    public async Task Output_preserves_unicode_and_strips_terminal_escapes()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        const string script =
            "printf 'valid=\\303\\251\\nwide=\\344\\270\\255\\346\\226\\207\\ncomb=e\\314\\201\\n"
            + "bad=\\377\\376x\\n\\033[31mred\\033[0m\\n\\033]0;ignored\\007after\\n'; read reply";
        await using OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", script]), token);
        ProgramResult result = await ReleaseAsync(program, "after", token);

        Assert.Equal(
            ["valid=\u00e9", "wide=\u4e2d\u6587", "comb=e\u0301", "bad=\ufffd\ufffdx", "red", "after"],
            result.Output);
        Assert.False(result.OutputTruncated);
    }

    [UnixFact]
    public async Task Output_byte_limit_cuts_on_a_utf8_scalar_boundary()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        await using OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", "printf 'a\\303\\251\\303\\251\\n'; read reply"])
            {
                MaxOutputBytes = 4,
            },
            token);
        ProgramResult result = await ReleaseAsync(program, "\u00e9\u00e9", token);

        Assert.Equal(["\u00e9\u00e9"], result.Output);
        Assert.True(result.OutputTruncated);
        Assert.True(result.OmittedOutputBytes > 0);
    }

    [UnixFact]
    public async Task Waiting_can_be_cancelled_and_retried_while_the_program_runs()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        await using OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", "read reply; exit 7"]), token);
        using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(token);

        Task<ProgramResult> cancelled = program.WaitAsync(TimeSpan.FromSeconds(15), cancel.Token);
        await Task.Delay(TimeSpan.FromMilliseconds(150), token);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);

        await program.Pane.SendEnterAsync(token);
        ProgramResult result = await program.WaitAsync(TestBudget.Settle, token);
        Assert.Equal(7, result.ExitStatus);
    }

    [UnixFact]
    public async Task Two_concurrent_waits_both_observe_the_exit()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        await using OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", "read reply; exit 7"]), token);

        Task<ProgramResult> first = program.WaitAsync(TestBudget.Settle, token);
        Task<ProgramResult> second = program.WaitAsync(TestBudget.Settle, token);
        await Task.Delay(TimeSpan.FromMilliseconds(150), token);
        await program.Pane.SendEnterAsync(token);

        ProgramResult[] results = await Task.WhenAll(first, second);
        Assert.All(results, static result => Assert.Equal((7, null), (result.ExitStatus, result.Signal)));
    }

    [UnixFact]
    public async Task Disposing_during_a_wait_ends_the_program_and_removes_its_pane()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);
        OwnedProgram program = await server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), token);
        string pane = program.Pane.Id.ToString();

        Task<ProgramResult> wait = program.WaitAsync(TimeSpan.FromSeconds(15), token);
        await Task.Delay(TimeSpan.FromMilliseconds(150), token);
        await program.DisposeAsync();
        ProgramResult? observed = null;
        Exception? outcome = await Record.ExceptionAsync(async () => observed = await wait);

        if (outcome is null)
        {
            Assert.NotNull(observed);
            Assert.Equal((null, "TERM"), (observed.ExitStatus, observed.Signal));
        }
        else
        {
            Assert.IsType<TmuxObjectNotFoundException>(outcome);
        }

        Assert.DoesNotContain(pane, await PanesAsync(raw, token));
    }

    [UnixFact]
    public async Task Status_signal_bounds_and_missing_pane_work_on_the_process_transport()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token, processTransport: true);

        await using OwnedProgram exited = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", "echo one; echo two; read reply; exit 7"]) { MaxOutputLines = 1 },
            token);
        ProgramResult exitResult = await ReleaseAsync(exited, "two", token);
        Assert.Equal((7, null), (exitResult.ExitStatus, exitResult.Signal));
        Assert.Equal(["two"], exitResult.Output);
        Assert.True(exitResult.OutputTruncated);

        await using OwnedProgram signalled = await server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), token);
        await signalled.TerminateAsync(token);
        ProgramResult signalResult = await signalled.WaitAsync(TestBudget.Settle, token);
        Assert.Equal((null, "TERM"), (signalResult.ExitStatus, signalResult.Signal));

        await using OwnedProgram gone = await server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), token);
        Assert.Equal(0, (await raw.ExecuteAsync(["kill-pane", "-t", gone.Pane.Id.ToString()], token)).ExitCode);
        await Assert.ThrowsAsync<TmuxObjectNotFoundException>(() => gone.WaitAsync(TestBudget.Settle, token));
    }

    [UnixFact]
    public async Task Output_handles_astral_emoji_incomplete_utf8_and_carriage_returns()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token);

        const string script = "printf '\\360\\237\\230\\200\\ntrail=\\303\\nold\\rnew\\ndone\\n'; read reply";
        await using OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", script]), token);
        ProgramResult result = await ReleaseAsync(program, "done", token);

        Assert.Equal(["\U0001f600", "trail=\ufffd", "new", "done"], result.Output);
        Assert.False(result.OutputTruncated);
    }

    [UnixFact]
    public async Task A_payload_near_the_tmux_message_limit_fails_cleanly_on_the_process_transport()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token, processTransport: true);

        await Assert.ThrowsAnyAsync<LibTmuxException>(() => server.RunProgramAsync(
            new ProgramOptions("printf", [new string('y', 16_384)]), token));

        RawTmuxResult sessions = await raw.ExecuteAsync(["list-sessions", "-F", "#{session_name}"], token);
        Assert.Equal([raw.SessionName], sessions.StandardOutputLines);
    }

    // When capture-pane fails and ExplainFailureAsync looks up the pane while
    // WaitAsync's internal deadline fires during a printing hook, the lookup
    // client must not be killed (through 3.7c that crashes the entire server).
    [Theory(
        Skip = "Requires a Unix process environment.",
        SkipType = typeof(UnixTestEnvironment),
        SkipUnless = nameof(UnixTestEnvironment.IsUnix))]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_failing_capture_with_a_slow_printing_hook_keeps_the_server_running(bool processTransport)
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lt-");
        try
        {
            string failFlag = Path.Combine(directory.FullName, "fail");
            string wrapper = Path.Combine(directory.FullName, "tmux");
            string script = $$"""
                #!/bin/sh
                if [ -e '{{failFlag}}' ]; then
                    case " $* " in
                    *capture-pane*)
                        '{{raw.TmuxBinaryPath}}' -S '{{raw.SocketPath}}' set-option -g @lt_go 1 >/dev/null 2>&1
                        echo "forced capture failure" >&2
                        exit 1 ;;
                    esac
                fi
                exec '{{raw.TmuxBinaryPath}}' "$@"
                """;
            await File.WriteAllTextAsync(wrapper, script, token);
            File.SetUnixFileMode(wrapper, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Server server = await Server.ConnectAsync(
                new ServerConnectionOptions
                {
                    TmuxBinaryPath = wrapper,
                    SocketPath = raw.SocketPath,
                    ConfigurationFile = "/dev/null",
                    TransportMode = processTransport ? TmuxTransportMode.Process : TmuxTransportMode.Automatic,
                },
                token);
            await using OwnedProgram program = await server.RunProgramAsync(
                new ProgramOptions("/bin/sh", ["-c", "exit 7"]), token);
            await WaitForStatusAsync(raw, program.Pane.Id.ToString(), "7", token);

            string hook = "if-shell -F '#{==:#{@lt_go},1}' \"run-shell 'sleep 7; echo saved'\" ''";
            Assert.Equal(0, (await raw.ExecuteAsync(["set-hook", "-g", "after-display-message", hook], token)).ExitCode);
            Assert.Equal(0, (await raw.ExecuteAsync(["set-hook", "-g", "after-list-panes", hook], token)).ExitCode);
            await File.WriteAllTextAsync(failFlag, string.Empty, token);

            TmuxWaitTimeoutException timedOut = await Assert.ThrowsAsync<TmuxWaitTimeoutException>(
                () => program.WaitAsync(TimeSpan.FromMilliseconds(500), token));
            Assert.Equal(7, (timedOut.Data["LibTmux.ProgramResult"] as ProgramResult)?.ExitStatus);

            await Task.Delay(TimeSpan.FromSeconds(3), token);
            Assert.Equal(0, (await raw.ExecuteAsync(["set-hook", "-gu", "after-display-message"], token)).ExitCode);
            Assert.Equal(0, (await raw.ExecuteAsync(["set-hook", "-gu", "after-list-panes"], token)).ExitCode);
            File.Delete(failFlag);

            RawTmuxResult sessions = await raw.ExecuteAsync(["list-sessions", "-F", "#{session_name}"], token);
            Assert.Contains(raw.SessionName, sessions.StandardOutputLines);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // If StartAsync fails before _pane is assigned, cleanup's InterpretAsync
    // must use _paneId and preserve the original start failure instead of
    // throwing InvalidOperationException("The program has not been started.").
    [UnixFact]
    public async Task A_start_failing_before_pane_read_preserves_the_original_failure()
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("lt-");
        try
        {
            string failFlag = Path.Combine(directory.FullName, "fail-list");
            Server server = await ConnectThroughAsync(
                raw,
                directory,
                $$"""
                if [ -e '{{failFlag}}' ]; then
                    case " $* " in
                    *@lt_removed*)
                        printf '@lt_program|incomplete\n'
                        exit 0 ;;
                    *@lt_program\|*)
                        echo "forced state failure" >&2
                        exit 1 ;;
                    *@lt_*) ;;
                    *display-message*pane_id*)
                        echo "forced pane read failure" >&2
                        exit 1 ;;
                    esac
                fi
                """,
                token);
            await File.WriteAllTextAsync(failFlag, string.Empty, token);

            Exception failure = await Assert.ThrowsAnyAsync<LibTmuxException>(
                () => server.RunProgramAsync(new ProgramOptions("sleep", ["600"]), token));
            Assert.Contains("forced pane read failure", failure.Message, StringComparison.Ordinal);
            Assert.IsType<TmuxCommandException>(failure.Data["LibTmux.CleanupFailure"]);

            File.Delete(failFlag);
            RawTmuxResult leftover = await raw.ExecuteAsync(
                ["list-sessions", "-f", "#{@lt_owned_program}", "-F", "#{session_id}"], token);
            foreach (string session in leftover.StandardOutputLines)
            {
                await raw.ExecuteAsync(["kill-session", "-t", session], token);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static async Task AssertLiteralArgumentsAsync(bool processTransport)
    {
        TmuxFeatureSupport.RequireProgram();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using RawTmuxTestContext raw = await RawTmuxTestContext.StartAsync(token);
        Server server = await ConnectAsync(raw, token, processTransport);
        string[] arguments =
        [
            "two words",
            "$HOME",
            string.Empty,
            "ends;",

            // After a word that ends in ';', this one names a tmux command.
            "run-shell",
            ";",
            "escaped\\;",
            "#{pane_id}",
            "it's \"quoted\"",
            "na\u00efve \u2603",
            "-t",
        ];

        // The shell is the program here, and prints the arguments it was given.
        await using OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions("/bin/sh", ["-c", "printf '[%s]\\n' \"$@\"; read reply", "sh", .. arguments]),
            token);
        ProgramResult result = await ReleaseAsync(program, $"[{arguments[^1]}]", token);

        Assert.Equal(0, result.ExitStatus);
        Assert.Equal([.. arguments.Select(static argument => $"[{argument}]")], result.Output);
    }

    // The end of what a program writes can be missing from the pane when it
    // exits right after writing, so a program whose output is asserted reads a
    // line before it exits, and is sent one once that output is on the screen.
    private static async Task<ProgramResult> ReleaseAsync(OwnedProgram program, string shown, CancellationToken token)
    {
        await TmuxWait.UntilAsync(
            async probe => (await program.CaptureAsync(probe)).Contains(shown),
            TestBudget.Settle,
            TimeSpan.FromMilliseconds(20),
            cancellationToken: token);
        await program.Pane.SendEnterAsync(token);
        return await program.WaitAsync(TestBudget.Settle, token);
    }

    // The program ignores the hangup, gives up its terminal and stays as the
    // pane's own process. It reports its process id once the terminal is
    // closed, and this waits until tmux has seen that too: tmux 3.6 then reads
    // the pane as dead with no status and tmux 3.8 stops reporting its
    // process, while tmux 3.7 shows no change. The program ends by itself if
    // a failing test leaves it behind.
    private static async Task<(OwnedProgram OwnedProgram, int ProcessId)> RunWithoutTerminalAsync(
        Server server,
        RawTmuxTestContext raw,
        CancellationToken token)
    {
        string report = Path.Combine(Path.GetTempPath(), "lt-" + Guid.NewGuid().ToString("N"));
        OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions(
                "/bin/sh",
                ["-c", "trap '' HUP; exec >/dev/null 2>&1 </dev/null; echo $$ > \"$1\"; exec sleep 120", "sh", report]),
            token);
        bool unchanged = TmuxFeatureSupport.Version >= TmuxVersion.Parse("3.7")
            && TmuxFeatureSupport.Version < TmuxVersion.Parse("3.8");
        string processId = string.Empty;
        await TmuxWait.UntilAsync(
            async probe =>
            {
                processId = File.Exists(report) ? (await File.ReadAllTextAsync(report, probe)).Trim() : string.Empty;
                string state = await FormatAsync(
                    raw, program, "#{pane_pid}|#{pane_dead}|#{pane_dead_status}|#{pane_dead_signal}", probe);
                return processId.Length > 0 && (unchanged || state != $"{processId}|0||");
            },
            TestBudget.Settle,
            TimeSpan.FromMilliseconds(20),
            cancellationToken: token);
        File.Delete(report);
        return (program, int.Parse(processId, CultureInfo.InvariantCulture));
    }

    // Opens a pane from another client and returns its id.
    private static async Task<string> CreatedAsync(
        RawTmuxTestContext raw,
        string command,
        string target,
        CancellationToken token)
    {
        RawTmuxResult result = await raw.ExecuteAsync(
            [command, "-d", "-P", "-F", "#{pane_id}", "-t", target, "sleep 610"], token);
        Assert.Equal(0, result.ExitCode);
        return result.StandardOutputText.Trim();
    }

    private static async Task ChangeAsync(
        RawTmuxTestContext raw,
        OwnedProgram program,
        string commands,
        CancellationToken token)
    {
        string pane = program.Pane.Id.ToString();
        RawTmuxResult result = await raw.ExecuteAsync(
            [.. commands.Split(' ').Select(word => word == "{0}" ? pane : word)], token);
        Assert.Equal(0, result.ExitCode);
    }

    private static async Task<string> RunAsync(string executable, string[] arguments, CancellationToken token)
    {
        using Process process = Process.Start(
                new ProcessStartInfo(executable, arguments) { RedirectStandardOutput = true })
            ?? throw new InvalidOperationException($"{executable} did not start.");
        string output = await process.StandardOutput.ReadToEndAsync(token);
        await process.WaitForExitAsync(token);
        Assert.Equal(0, process.ExitCode);
        return output;
    }

    private static async Task<IReadOnlyList<string>> PanesAsync(RawTmuxTestContext raw, CancellationToken token) =>
        (await raw.ExecuteAsync(["list-panes", "-a", "-F", "#{pane_id}"], token)).StandardOutputLines;

    private static Task<bool> WaitForStatusAsync(
        RawTmuxTestContext raw,
        string pane,
        string status,
        CancellationToken token) =>
        TmuxWait.UntilAsync(
            async probe => await FormatAsync(raw, pane, "#{pane_dead_status}", probe) == status,
            TestBudget.Settle,
            TimeSpan.FromMilliseconds(20),
            cancellationToken: token);

    private static Task<bool> EndedAsync(int processId, CancellationToken token) =>
        TmuxWait.UntilAsync(
            _ => Task.FromResult(!IsRunning(processId)),
            TimeSpan.FromSeconds(15),
            TimeSpan.FromMilliseconds(20),
            throwOnTimeout: false,
            cancellationToken: token);

    private static bool IsRunning(int processId)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(processId);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static Task<string> FormatAsync(
        RawTmuxTestContext raw,
        OwnedProgram program,
        string format,
        CancellationToken token) =>
        FormatAsync(raw, program.Pane.Id.ToString(), format, token);

    private static async Task<string> FormatAsync(
        RawTmuxTestContext raw,
        string pane,
        string format,
        CancellationToken token)
    {
        RawTmuxResult result = await raw.ExecuteAsync(["display-message", "-p", "-t", pane, format], token);
        Assert.Equal(0, result.ExitCode);
        return result.StandardOutputText.Trim();
    }

    // Expands a format as the commands that act on a condition do.
    // display-message also replaces what looks like a date in it, and a pane
    // id does.
    private static async Task<string> ExpandAsync(
        RawTmuxTestContext raw,
        string pane,
        string format,
        CancellationToken token)
    {
        RawTmuxResult result = await raw.ExecuteAsync(["set-option", "-pF", "-t", pane, "@expanded", format], token);
        Assert.Equal(0, result.ExitCode);
        return await FormatAsync(raw, pane, "#{@expanded}", token);
    }

    // Connects through a script that changes what it is given and then runs tmux.
    private const string UntouchedFormat =
        "#{pane_pid}|#{pane_start_command}|#{pane_pipe}|#{remain-on-exit}|#{@lt_program_mark}";

    // Answers a request for a program's session with what is left of its own
    // line, and then with the same format for a pane of the user's.
    private static string PrintSecondPane(RawTmuxTestContext raw, string other, string own, string end) =>
        $$"""
        case " $* " in
        *'@lt_created|'*)
            for word in "$@"; do case "$word" in '@lt_created|'*) format=$word ;; esac; done
            answer=$('{{raw.TmuxBinaryPath}}' "$@")
            tab=$(printf '\t')
            case {{own}} in
            cut) edit="s/^\(@lt_created|.*\)$tab.*/\1/" ;;
            empty) edit='s/^@lt_created|.*//' ;;
            whole) edit= ;;
            esac
            printf '%s\n' "$answer" | sed "$edit"
            '{{raw.TmuxBinaryPath}}' -S '{{raw.SocketPath}}' display-message -p -t '{{other}}' "$format"
            {{end}} ;;
        esac
        """;

    private static async Task<Server> ConnectThroughAsync(
        RawTmuxTestContext raw,
        DirectoryInfo directory,
        string script,
        CancellationToken token)
    {
        string path = Path.Combine(directory.FullName, "tmux");
        await File.WriteAllTextAsync(path, $"#!/bin/sh\n{script}\nexec '{raw.TmuxBinaryPath}' \"$@\"\n", token);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return await Server.ConnectAsync(
            new ServerConnectionOptions
            {
                TmuxBinaryPath = path,
                SocketPath = raw.SocketPath,
                ConfigurationFile = "/dev/null",
            },
            token);
    }

    private static Task<Server> ConnectAsync(
        RawTmuxTestContext raw,
        CancellationToken token,
        bool processTransport = false) =>
        Server.ConnectAsync(
            new ServerConnectionOptions
            {
                TmuxBinaryPath = raw.TmuxBinaryPath,
                SocketPath = raw.SocketPath,
                ConfigurationFile = "/dev/null",
                TransportMode = processTransport ? TmuxTransportMode.Process : TmuxTransportMode.Automatic,
            },
            token);
}
