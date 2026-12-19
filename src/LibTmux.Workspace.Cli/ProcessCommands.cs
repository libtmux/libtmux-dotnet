using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json.Nodes;

namespace LibTmux.Workspace.Cli;

internal sealed record ChildResult(int ExitCode, string StandardOutput, string StandardError, bool Truncated);

internal sealed class ProcessCommands(CliContext context, Invocation invocation, Output output)
{
    internal async Task<int> EditAsync()
    {
        string path = new DocumentStore(context).Resolve(invocation.Many("files")[0]);
        string[] editor = SplitArguments(context.Environment.GetValueOrDefault("EDITOR") ?? "vim");
        if (editor.Length == 0) throw new CliException("editor_required", "EDITOR must name an executable.");
        ChildResult result = await RunProcessAsync(context, output, editor[0], [.. editor.Skip(1), path], context.Directory, stream: false, interactive: !invocation.Machine).ConfigureAwait(false);
        await output.ResultAsync(new { schema_version = 1, command = "edit", status = result.ExitCode == 0 ? "ok" : "error", path, child_status = result.ExitCode, stdout = result.StandardOutput, stderr = result.StandardError, truncated = result.Truncated }, $"Editor exited with status {result.ExitCode}.").ConfigureAwait(false);
        return result.ExitCode;
    }

    internal async Task DebugAsync()
    {
        string Mask(string value) => string.IsNullOrEmpty(context.Home) ? value : value.Replace(context.Home, "~", StringComparison.Ordinal);
        JsonObject tmux = [];
        ChildResult version = await RunProcessAsync(context, output, "tmux", ["-V"], context.Directory, stream: false).ConfigureAwait(false);
        tmux["version"] = version.StandardOutput.TrimEnd();
        tmux["status"] = version.ExitCode;
        JsonObject result = new()
        {
            ["schema_version"] = 1,
            ["port"] = ".NET",
            ["runtime"] = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
            ["platform"] = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
            ["architecture"] = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString(),
            ["working_directory"] = Mask(context.Directory),
            ["config_directories"] = new JsonArray(new DocumentStore(context).Candidates().Select(path => JsonValue.Create(Mask(path))).ToArray()),
            ["tmux"] = tmux,
            ["redaction"] = "Home is masked in named paths. Environment values and raw server options are omitted.",
        };
        if (invocation.Machine) await output.ResultAsync(result).ConfigureAwait(false);
        else foreach (var item in result)
        {
            // schema_version identifies the --json record, not this prose.
            if (item.Key == "schema_version") continue;
            output.Human(item.Key + ": ", "heading", false);
            output.Human(item.Value?.ToString() ?? "", "information");
        }
    }

    internal async Task<int> ShellAsync()
    {
        bool interactive = invocation.Text("code") is null;
        if (interactive && (invocation.Machine || !context.Terminal)) throw new CliException("terminal_required", "An interactive Python shell requires a terminal. Use -c for machine output.", 2);
        using BridgeTmux? bridge = OperatingSystem.IsWindows() ? null : await PrepareBridgeTmuxAsync().ConfigureAwait(false);
        string python = await PythonAsync().ConfigureAwait(false);
        string[] args = StripExtensions(invocation.Arguments);
        ChildResult result = await RunProcessAsync(bridge?.Context ?? context, output, python, BridgeArguments(args), context.Directory, stream: !interactive, interactive: interactive).ConfigureAwait(false);
        var summary = new { schema_version = 1, command = "shell", status = result.ExitCode == 0 ? "ok" : "error", child_status = result.ExitCode, stdout = result.StandardOutput, stderr = result.StandardError, truncated = result.Truncated, encoding = "utf-8-replacement" };
        await output.EventAsync(result.ExitCode == 0 ? "completed" : "failed", summary).ConfigureAwait(false);
        if (invocation.Machine && !invocation.Flag("ndjson")) await output.ResultAsync(summary).ConfigureAwait(false);
        return result.ExitCode;
    }

    [UnsupportedOSPlatform("windows")]
    internal async Task<int> BridgeLoadAsync(bool detached)
    {
        using BridgeTmux bridge = await PrepareBridgeTmuxAsync().ConfigureAwait(false);
        string python = await PythonAsync().ConfigureAwait(false);
        await output.EventAsync("started", new { bridge = "tmuxp", version = "1.74.0" }).ConfigureAwait(false);
        await output.ProgressAsync(progress => progress.StartBridge(), force: true).ConfigureAwait(false);
        CliContext childContext = bridge.Context with { Environment = new Dictionary<string, string?>(bridge.Context.Environment, StringComparer.Ordinal) { [ProgressOptions.EnabledEnvironment] = "0" } };
        List<string> arguments = [.. StripExtensions(invocation.Arguments)];
        if (detached && !invocation.Flag("detached"))
        {
            int separator = arguments.IndexOf("--");
            arguments.Insert(separator < 0 ? arguments.Count : separator, "-d");
        }
        ChildResult result = await RunProcessAsync(childContext, output, python, BridgeArguments([.. arguments]), context.Directory, stream: true).ConfigureAwait(false);
        var summary = new { schema_version = 1, command = "load", status = result.ExitCode == 0 ? "ok" : "error", results = new[] { new { bridge = "tmuxp", child_status = result.ExitCode, stdout = result.StandardOutput, stderr = result.StandardError, truncated = result.Truncated } }, errors = result.ExitCode == 0 ? Array.Empty<object>() : [new { code = "bridge_failed", message = "Python workspace load failed." }] };
        try
        {
            await output.EventAsync(result.ExitCode == 0 ? "completed" : "failed", summary).ConfigureAwait(false);
            if (invocation.Machine)
            {
                if (!invocation.Flag("ndjson")) await output.ResultAsync(summary).ConfigureAwait(false);
            }
            else output.Human(result.ExitCode == 0 ? "Loaded Python workspace extensions." : "Python workspace extensions failed.", result.ExitCode == 0 ? "success" : "error");
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            await output.DiagnosticAsync(failure is OperationCanceledException ? "interrupted" : "output_failed", failure.Message, summary).ConfigureAwait(false);
            if (result.ExitCode == 0) return failure is OperationCanceledException ? 130 : 1;
        }
        return result.ExitCode;
    }

    // The attach is the one tmux this CLI starts itself rather than through
    // the library, so the library's version fence is not in front of it. -N
    // keeps it from starting a server if the one it was handed has gone.
    [UnsupportedOSPlatform("windows")]
    internal static IReadOnlyList<string> AttachArguments(Session target) =>
    [
        "-N",
        .. target.Server.EndpointArguments,
        .. Server.BuildGuardedCommandLine(
            target.Generation,
            "workspace-server-replaced",
            ["attach-session", "-t", target.Id.ToString()]),
    ];

    [UnsupportedOSPlatform("windows")]
    internal async Task<int> AttachAsync(Session target) =>
        (await RunProcessAsync(
                context,
                output,
                target.Server.ConnectionOptions.TmuxBinaryPath,
                AttachArguments(target),
                context.Directory,
                stream: false,
                interactive: true)
            .ConfigureAwait(false)).ExitCode;

    // The Python bridge starts or reaches tmux itself, past the library's
    // version check, so the tmux it will run is checked before it is spawned.
    // That is the tmux the CLI itself uses: LIBTMUX_TMUX when it is set, else
    // the one on PATH. The bridge looks `tmux` up on its own PATH, so a
    // configured tmux is handed to it as `tmux` in a private directory placed
    // first on that PATH.
    [UnsupportedOSPlatform("windows")]
    private async Task<BridgeTmux> PrepareBridgeTmuxAsync()
    {
        ServerConnectionOptions options = new ExecutionCommands(context, invocation, output).Connection();

        // Inspecting reads the version first and throws when it cannot be read;
        // a liveness check would take an unreadable probe for an absent server.
        _ = await Server.Open(options).InspectAsync(context.CancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(context.Environment.GetValueOrDefault("LIBTMUX_TMUX"))) return new BridgeTmux(context, null);
        string directory = Directory.CreateTempSubdirectory("libtmux-bridge-").FullName;
        try
        {
            File.CreateSymbolicLink(Path.Join(directory, "tmux"), options.TmuxBinaryPath!);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            Directory.Delete(directory, true);
            throw new CliException("tmux_unavailable", $"Cannot hand '{options.TmuxBinaryPath}' to the Python bridge: {failure.Message}");
        }
        Dictionary<string, string?> environment = new(context.Environment, StringComparer.Ordinal)
        {
            ["PATH"] = directory + Path.PathSeparator + context.Environment.GetValueOrDefault("PATH"),
        };
        return new BridgeTmux(context with { Environment = environment }, directory);
    }

    private sealed class BridgeTmux(CliContext context, string? directory) : IDisposable
    {
        internal CliContext Context => context;

        public void Dispose()
        {
            if (directory is null) return;
            try { Directory.Delete(directory, true); }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                // Best effort: the command has already run, and a temporary
                // directory left behind costs nothing.
            }
        }
    }

    private async Task<string> PythonAsync()
    {
        string python = context.Environment.GetValueOrDefault("TMUX_WORKSPACE_PYTHON") ?? "python3";
        ChildResult check = await RunProcessAsync(context, output, python, ["-c", "import importlib.metadata; print(importlib.metadata.version('tmuxp'))"], context.Directory, stream: false).ConfigureAwait(false);
        if (check.ExitCode != 0 || check.StandardOutput.Trim() != "1.74.0") throw new CliException("unsupported_runtime", "Python compatibility requires tmuxp 1.74.0. Set TMUX_WORKSPACE_PYTHON to its Python executable.");
        return python;
    }

    private static string[] StripExtensions(string[] args)
    {
        List<string> result = [];
        for (int index = 0; index < args.Length; index++)
        {
            if (args[index] == "--") { result.AddRange(args[index..]); break; }
            if (args[index] is "--json" or "--ndjson" or "--no-progress") continue;
            if (args[index] is "--color" or "--log-level" or "--log-file" or "--progress-format" or "--progress-lines") { index++; continue; }
            if (args[index].StartsWith("--color=", StringComparison.Ordinal) || args[index].StartsWith("--log-level=", StringComparison.Ordinal) || args[index].StartsWith("--log-file=", StringComparison.Ordinal) || args[index].StartsWith("--progress-format=", StringComparison.Ordinal) || args[index].StartsWith("--progress-lines=", StringComparison.Ordinal)) continue;
            result.Add(args[index]);
        }
        return result.ToArray();
    }

    private static string[] BridgeArguments(string[] args) => ["-u", "-c", "from tmuxp.cli import cli; import sys; cli(sys.argv[1:])", .. args];

    internal static async Task<ChildResult> RunProcessAsync(CliContext context, Output output, string executable, IReadOnlyList<string> arguments, string directory, bool stream, bool interactive = false, int? inputIndex = null)
    {
        ProcessStartInfo start = new(context.Executable(executable)) { WorkingDirectory = directory, UseShellExecute = false, RedirectStandardOutput = !interactive, RedirectStandardError = !interactive, RedirectStandardInput = !interactive, StandardOutputEncoding = interactive ? null : Encoding.UTF8, StandardErrorEncoding = interactive ? null : Encoding.UTF8 };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        start.Environment.Clear();
        foreach (var variable in context.Environment) start.Environment[variable.Key] = variable.Value;
        using Process process = new() { StartInfo = start };
        try { process.Start(); }
        catch (System.ComponentModel.Win32Exception failure) { throw new CliException("executable_unavailable", $"Cannot start '{executable}': {failure.Message}"); }
        if (!interactive) process.StandardInput.Close();
        bool truncated = false;
        async Task<string> Drain(StreamReader reader, string channel)
        {
            StringBuilder retained = new();
            char[] buffer = new char[4096];
            int count;
            while ((count = await reader.ReadAsync(buffer, context.CancellationToken).ConfigureAwait(false)) > 0)
            {
                string value = new(buffer, 0, count);
                int available = Math.Max(0, 65536 - retained.Length);
                retained.Append(value.AsSpan(0, Math.Min(count, available)));
                if (count > available) truncated = true;
                if (stream) await output.ScriptOutputAsync(channel, value, inputIndex).ConfigureAwait(false);
            }
            return retained.ToString();
        }
        Task<string> stdout = interactive ? Task.FromResult("") : Drain(process.StandardOutput, "stdout");
        Task<string> stderr = interactive ? Task.FromResult("") : Drain(process.StandardError, "stderr");
        Task exited = process.WaitForExitAsync(context.CancellationToken);
        try
        {
            List<Task> pending = [stdout, stderr, exited];
            while (pending.Count > 0)
            {
                Task finished = await Task.WhenAny(pending).ConfigureAwait(false);
                await finished.ConfigureAwait(false);
                pending.Remove(finished);
            }
        }
        catch
        {
            try
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
            {
                // Best-effort process cleanup while rethrowing the original failure.
            }
            throw;
        }
        return new ChildResult(process.ExitCode, await stdout.ConfigureAwait(false), await stderr.ConfigureAwait(false), truncated);
    }

    internal static string[] SplitArguments(string text)
    {
        List<string> result = [];
        StringBuilder word = new();
        char quote = '\0';
        bool escaped = false;
        bool started = false;
        foreach (char character in text)
        {
            if (escaped) { word.Append(character); escaped = false; started = true; }
            else if (character == '\\' && quote != '\'') { escaped = true; started = true; }
            else if (quote != '\0') { if (character == quote) quote = '\0'; else word.Append(character); }
            else if (character is '\'' or '"') { quote = character; started = true; }
            else if (char.IsWhiteSpace(character)) { if (started) { result.Add(word.ToString()); word.Clear(); started = false; } }
            else { word.Append(character); started = true; }
        }
        if (escaped || quote != '\0') throw new CliException("invalid_editor", "EDITOR contains an unfinished quote or escape.", 2);
        if (started) result.Add(word.ToString());
        return result.ToArray();
    }
}
