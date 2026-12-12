using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LibTmux;

if (OperatingSystem.IsWindows())
{
    throw new PlatformNotSupportedException("This example requires a local tmux daemon.");
}

using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
CancellationToken token = deadline.Token;
string root = Directory.CreateTempSubdirectory("libtmux-example-").FullName;
try
{
    await using OwnedServerScope scope = await Server.CreateOwnedAsync(
        new ServerConnectionOptions
        {
            SocketPath = Path.Combine(root, "tmux.sock"),
            ConfigurationFile = "/dev/null",
            TmuxBinaryPath = Environment.GetEnvironmentVariable("LIBTMUX_TEST_TMUX")
                ?? Environment.GetEnvironmentVariable("LIBTMUX_TMUX") ?? "tmux",
        }, token);
    Server server = scope.Value;
    await using OwnedSessionScope anchor = await server.CreateOwnedSessionAsync(
        new NewSessionRequest { Name = "example", Command = "exec /bin/sh" }, token);

    var options = new ProgramOptions(
        "/bin/sh", ["-c", "IFS= read -r line; printf 'received <%s>\\n' \"$line\"; exit 7"]);
    await using (LibTmux.Program program = await server.RunProgramAsync(options, token))
    {
        using var observation = CancellationTokenSource.CreateLinkedTokenSource(token);
        Task<ProgramResult> first = program.WaitAsync(observation.Token);
        observation.Cancel();
        try
        {
            await first;
            throw new InvalidOperationException("The first observation completed early.");
        }
        catch (OperationCanceledException) when (observation.IsCancellationRequested)
        {
            Console.WriteLine("observation cancelled");
        }

        await program.SendTextAsync("hello; literally", pressEnter: true, token);
        ProgramResult result = await program.WaitAsync(token);
        const string output = "received <hello; literally>";
        if (result.ExitCode != 7 || !result.Screen.Contains(output))
        {
            throw new InvalidOperationException("The terminal output or exit status was lost.");
        }

        Console.WriteLine(output);
        Console.WriteLine($"exit {result.ExitCode}");
    }

    if ((await server.GetSessionsAsync(token)).Single().Id != anchor.Value.Id)
    {
        throw new InvalidOperationException("The application session remained after disposal.");
    }
}
finally
{
    Directory.Delete(root, recursive: true);
}
