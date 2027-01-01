using System.Runtime.Versioning;

namespace LibTmux.IntegrationTests.Infrastructure;

/// <summary>Skips a test whose feature the running tmux does not promise.</summary>
/// <remarks>
/// Each requirement is a per-feature promise rather than a floor, so a test
/// that needs one skips on an older tmux while every ordinary test still runs.
/// </remarks>
[UnsupportedOSPlatform("windows")]
internal static class TmuxFeatureSupport
{
    private static readonly Lazy<TmuxVersion> Running = new(() =>
        TmuxVersion.DetectAsync(RawTmuxTestContext.ConfiguredBinary)
            .GetAwaiter()
            .GetResult());

    /// <summary>Gets the version of the tmux executable the tests run against.</summary>
    internal static TmuxVersion Version => Running.Value;

    /// <summary>Skips unless library-managed control clients are promised.</summary>
    internal static void RequireControl() =>
        Assert.SkipWhen(
            Version < TmuxVersion.Parse("3.7"),
            "Library-managed control clients need tmux 3.7.");

    /// <summary>Skips unless named buffers can be deleted exactly.</summary>
    internal static void RequireNamedBuffers() =>
        Assert.SkipWhen(
            Version < TmuxVersion.Parse("3.4"),
            "Staging and cleaning up a named buffer need tmux 3.4.");

    /// <summary>Skips unless an owned program is promised.</summary>
    internal static void RequireProgram() =>
        Assert.SkipWhen(
            Version < TmuxVersion.Parse("3.6"),
            "An owned program needs tmux 3.6.");

    /// <summary>Skips unless a pane can be respawned without a process.</summary>
    /// <param name="clearsTerminal">Whether that must also clear the pane's terminal name.</param>
    internal static void RequireRespawnEmpty(bool clearsTerminal) =>
        Assert.SkipWhen(
            Version < TmuxVersion.Parse(clearsTerminal ? "3.8a" : "3.8"),
            clearsTerminal
                ? "An emptied pane keeps its terminal name before tmux 3.8a."
                : "Emptying a pane with respawn-pane -E needs tmux 3.8.");

    /// <summary>Skips unless a foreground run-shell returns its output.</summary>
    internal static void RequireCapturedRunShell() =>
        Assert.SkipWhen(
            Version < TmuxVersion.Parse("3.5"),
            "A returned run-shell output needs tmux 3.5.");
}
