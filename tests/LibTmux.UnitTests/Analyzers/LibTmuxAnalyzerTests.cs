using System.Collections.Immutable;
using LibTmux.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace LibTmux.UnitTests.Analyzers;

public sealed class LibTmuxAnalyzerTests
{
    private const string Preamble = """
        using System.Threading;
        using System.Threading.Tasks;
        using LibTmux;

        static class Consumer
        {
        """;

    private const string Epilogue = "\n}";

    [Fact]
    public async Task LIBTMUX001_reports_discarded_replacement_handles()
    {
        const string code = Preamble + """
                static async Task Run(Session session, Window window, Pane pane, CancellationToken ct)
                {
                    await session.RefreshAsync(ct);
                    await session.RenameAsync("work", ct);
                    await window.RenameAsync("build", ct);
                    await window.MoveAsync(new MoveWindowRequest { Session = "other" }, ct);
                    await pane.SetWidthAsync(40, ct);
                    await pane.SetTitleAsync("logs", ct).ConfigureAwait(false);
                    await (session.RefreshAsync(ct));
                }
            """ + Epilogue;

        var diagnostics = await AnalyzeAsync(code, new DiscardedReplacementHandleAnalyzer());

        Assert.Equal(7, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal("LIBTMUX001", d.Id));
    }

    [Fact]
    public async Task LIBTMUX001_ignores_captured_explicitly_discarded_and_carved_out_calls()
    {
        const string code = Preamble + """
                static async Task Run(Session session, Window window, Pane pane, CancellationToken ct)
                {
                    session = await session.RefreshAsync(ct);
                    _ = await window.RenameAsync("build", ct);
                    var resized = await pane.SetHeightAsync(20, ct);
                    _ = resized;
                    await pane.SendEnterAsync(ct);
                    await session.CreateWindowAsync("w", ct);
                }
            """ + Epilogue;

        var diagnostics = await AnalyzeAsync(code, new DiscardedReplacementHandleAnalyzer());

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task LIBTMUX002_reports_double_enter_after_default_or_true_SendTextAsync()
    {
        const string code = Preamble + """
                static async Task Run(Pane pane, CancellationToken ct)
                {
                    await pane.SendTextAsync("echo hi", cancellationToken: ct);
                    await pane.SendEnterAsync(ct);

                    await pane.SendTextAsync("echo again", true, ct).ConfigureAwait(false);
                    var next = await pane.SendEnterAsync(ct).ConfigureAwait(false);
                    _ = next;

                    await (pane.SendTextAsync("wrapped", cancellationToken: ct)).ConfigureAwait(false);
                    await pane.SendEnterAsync(ct);
                }
            """ + Epilogue;

        var diagnostics = await AnalyzeAsync(code, new DoubleEnterAnalyzer());

        Assert.Equal(3, diagnostics.Length);
        Assert.All(diagnostics, d => Assert.Equal("LIBTMUX002", d.Id));
    }

    [Fact]
    public async Task LIBTMUX002_reports_double_enter_in_top_level_statements()
    {
        const string code = """
            using System.Threading;
            using LibTmux;

            Pane? maybe = null;
            if (maybe is not { } pane)
            {
                return;
            }

            await pane.SendTextAsync("echo top");
            await pane.SendEnterAsync(CancellationToken.None);
            """;

        var diagnostics = await AnalyzeAsync(code, new DoubleEnterAnalyzer(), executable: true);

        Assert.Single(diagnostics);
        Assert.Equal("LIBTMUX002", diagnostics[0].Id);
    }

    [Fact]
    public async Task LIBTMUX002_ignores_enter_false_variable_other_receiver_and_separated_calls()
    {
        const string code = Preamble + """
                static async Task Run(Pane pane, Pane other, bool sendEnter, CancellationToken ct)
                {
                    await pane.SendTextAsync("echo hi", enter: false, cancellationToken: ct);
                    await pane.SendEnterAsync(ct);

                    await pane.SendTextAsync("echo hi", false, ct);
                    await pane.SendEnterAsync(ct);

                    await pane.SendTextAsync("echo hi", sendEnter, ct);
                    await pane.SendEnterAsync(ct);

                    await pane.SendTextAsync("echo hi", cancellationToken: ct);
                    await other.SendEnterAsync(ct);

                    await pane.SendTextAsync("echo hi", cancellationToken: ct);
                    var id = pane.Id;
                    _ = id;
                    await pane.SendEnterAsync(ct);
                }
            """ + Epilogue;

        var diagnostics = await AnalyzeAsync(code, new DoubleEnterAnalyzer());

        Assert.Empty(diagnostics);
    }

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(
        string source,
        DiagnosticAnalyzer analyzer,
        bool executable = false)
    {
        var syntaxTree = CSharpSyntaxTree.ParseText(source);
        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrWhiteSpace(a.Location))
            .Select(a => a.Location)
            .Append(typeof(Pane).Assembly.Location)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => MetadataReference.CreateFromFile(path))
            .Cast<MetadataReference>()
            .ToArray();

        var compilation = CSharpCompilation.Create(
            "LibTmux.AnalyzerTestInput",
            [syntaxTree],
            references,
            new CSharpCompilationOptions(
                executable ? OutputKind.ConsoleApplication : OutputKind.DynamicallyLinkedLibrary));

        var errors = compilation.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToArray();
        Assert.Empty(errors);

        var withAnalyzers = compilation.WithAnalyzers([analyzer]);
        return await withAnalyzers.GetAnalyzerDiagnosticsAsync();
    }
}
