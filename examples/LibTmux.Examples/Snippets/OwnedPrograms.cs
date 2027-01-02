using System.Runtime.Versioning;

namespace LibTmux.Examples.Snippets;

/// <summary>Runs a program from literal arguments and owns its pane until disposal.</summary>
[UnsupportedOSPlatform("windows")]
public static class OwnedPrograms
{
    /// <summary>Runs a scoped program with a working directory, environment, and output bounds.</summary>
    [Example("Run a scoped program with directory, environment, and bounded output", RequiresTmux = "3.6")]
    public static async Task WithProgramWithOptions(Server server, CancellationToken ct)
    {
        #region WithProgramWithOptions
        DirectoryInfo work = Directory.CreateTempSubdirectory("lt-example-");
        try
        {
            ProgramOptions options = new(
                "/bin/sh",
                ["-c", "printf '%s\\n' \"$GREETING\" \"$(pwd -P)\"; echo old-line; echo last-line; read reply; exit 0"])
            {
                StartDirectory = work.FullName,
                Environment = new Dictionary<string, string> { ["GREETING"] = "hello world" },
                Width = 100,
                Height = 20,
                MaxOutputLines = 2,
                MaxOutputBytes = 64,
            };

            ProgramResult result = await server.WithProgramAsync(
                options,
                async (program, token) =>
                {
                    await program.Pane.WaitForTextAsync("last-line", TimeSpan.FromSeconds(10), token);
                    await program.Pane.SendEnterAsync(token);
                    return await program.WaitAsync(TimeSpan.FromSeconds(10), token);
                },
                ct);

            if (!result.Succeeded || !result.OutputTruncated || result.Output[^1] != "last-line")
            {
                throw new InvalidOperationException("Unexpected program result.");
            }
        }
        finally
        {
            work.Delete(recursive: true);
        }
        #endregion
    }

    /// <summary>Terminates a running program and checks the signal that ended it.</summary>
    [Example("Terminate a running program and read its signal", RequiresTmux = "3.6")]
    public static async Task TerminateRunningProgram(Server server, CancellationToken ct)
    {
        #region TerminateRunningProgram
        await using OwnedProgram program = await server.RunProgramAsync(
            new ProgramOptions("sleep", ["60"]), ct);

        await program.TerminateAsync(ct);
        ProgramResult result = await program.WaitAsync(TimeSpan.FromSeconds(10), ct);

        if (result.ExitStatus is not null || result.Signal != "TERM")
        {
            throw new InvalidOperationException($"Expected TERM signal, got exit={result.ExitStatus}, signal={result.Signal}.");
        }
        #endregion
    }
}
