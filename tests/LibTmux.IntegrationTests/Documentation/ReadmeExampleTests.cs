using System.Reflection;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using LibTmux.Engineering;
using LibTmux.IntegrationTests.Transport;
using LibTmux.Testing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Emit;

namespace LibTmux.IntegrationTests.Documentation;

/// <summary>Holds every documented example to what the library actually does.</summary>
/// <remarks>
/// A readme is the first thing a caller reads and the only part of the package
/// nobody compiles, which is how an example that cannot work survives to be
/// rendered on a package page. Every C# block in every shipped readme is
/// compiled here against the real assemblies, and the ones marked
/// <c>csharp run</c> are executed against a tmux server of their own, so an
/// example is either true or a failing test.
/// </remarks>
[UnsupportedOSPlatform("windows")]
public sealed class ReadmeExampleTests
{
    /// <summary>Every document that ships or teaches the API.</summary>
    /// <remarks>
    /// Decision records are deliberately absent: they quote what was run at the
    /// time, and an example edited later to keep compiling records nothing.
    /// </remarks>
    private static readonly string[] Documents =
    [
        "README.md",
        "src/LibTmux/README.md",
        "src/LibTmux.Psmux/README.md",
        "src/LibTmux.Extensions.DependencyInjection/README.md",
        "src/LibTmux.Query.Json/README.md",
        "src/LibTmux.Testing/README.md",
        "src/LibTmux.Workspace/README.md",
        "src/LibTmux.Mcp/README.md",
        "docs/mcp/README.md",
        "docs/modes/one-shot.md",
        "docs/modes/control-mode.md",
        "docs/modes/chaining.md",
        "docs/modes/matrix.md",
    ];

    /// <summary>Names the language and whether the block is meant to run.</summary>
    private static readonly Regex Fence = new(
        @"^```csharp(?<run> run(?: tmux-(?<minimum>[0-9]+\.[0-9]+))?)?\r?$\n(?<body>.*?)^```\r?$",
        RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.Compiled);

    /// <summary>A file-level using is not a statement, and the harness adds its own.</summary>
    private static readonly Regex UsingDirective = new(
        @"^using [A-Za-z_][\w.]*;\s*$",
        RegexOptions.Compiled);

    /// <summary>A type cannot be declared inside a method, so it is hoisted.</summary>
    private static readonly Regex TypeDeclaration = new(
        @"^\s*(internal|public|private)?\s*(sealed\s+|abstract\s+|static\s+)*"
        + @"(record|class|struct|enum|interface)\s",
        RegexOptions.Compiled);

    private const string Preamble = """
        #pragma warning disable
        using System;
        using System.Collections.Generic;
        using System.IO;
        using System.Linq;
        using System.Text.Json;
        using System.Threading;
        using System.Threading.Tasks;
        using LibTmux;
        using LibTmux.Mcp;
        using LibTmux.Psmux;
        using LibTmux.Query;
        using LibTmux.Query.Json;
        using LibTmux.Testing;
        using LibTmux.Workspace;
        using Microsoft.Extensions.DependencyInjection;
        using Microsoft.Extensions.Logging;
        using ModelContextProtocol.Client;
        using ModelContextProtocol.Protocol;

        """;

    [Theory]
    [InlineData("README.md")]
    [InlineData("src/LibTmux/README.md")]
    public void Quick_start_and_first_follow_on_compile_as_copied(string document)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        IReadOnlyList<Example> examples = Read(document);
        SyntaxTree quickStart = ParseCSharp(examples[0].Body);
        IReadOnlyList<MetadataReference> references = References();
        AssertConsoleCompiles(quickStart, "quick start");

        CompilationUnitSyntax program = quickStart.GetCompilationUnitRoot(token);
        CompilationUnitSyntax followOn = ParseCSharp(
            examples.Skip(1).First(example => example.Run).Body).GetCompilationUnitRoot(token);
        TryStatementSyntax scope = Assert.Single(program.Members.OfType<GlobalStatementSyntax>()
            .Select(member => member.Statement).OfType<TryStatementSyntax>());
        ExpressionStatementSyntax output = Assert.Single(
            scope.Block.Statements.OfType<ExpressionStatementSyntax>(),
            statement => statement.Expression is InvocationExpressionSyntax invocation
                && invocation.Expression.ToString() == "Console.WriteLine");
        SyntaxList<StatementSyntax> statements = scope.Block.Statements.InsertRange(
            scope.Block.Statements.IndexOf(output) + 1,
            followOn.Members.Select(member => Assert.IsType<GlobalStatementSyntax>(member).Statement));
        CompilationUnitSyntax combined = program.ReplaceNode(
            scope.Block, scope.Block.WithStatements(statements));
        combined = combined.AddUsings([.. followOn.Usings.Where(
            directive => !program.Usings.Any(existing => existing.IsEquivalentTo(directive)))]);
        AssertConsoleCompiles(ParseCSharp(combined.ToFullString()), "quick start with first follow-on");

        void AssertConsoleCompiles(SyntaxTree source, string example)
        {
            _ = Emit(
                "LibTmux.ReadmeQuickStart", source, references, OutputKind.ConsoleApplication,
                out IReadOnlyList<Diagnostic> errors);
            Assert.True(errors.Count == 0, $"{document} {example} does not compile:\n  "
                + string.Join("\n  ", errors.Select(Describe)));
        }
    }

    [UnixFact]
    public async Task Documented_examples_compile_and_run()
    {
        IReadOnlyList<Example> examples = Read(Documents);
        Assert.NotEmpty(examples);
        Example[] runnable = [.. examples.Where(example => example.Run)];
        Assert.True(
            runnable.Length > 0,
            "No example is marked to run. A readme nobody executes is a readme "
            + "that drifts.");

        byte[] assembly = Compile(examples, out IReadOnlyList<Diagnostic> errors);
        Assert.True(
            errors.Count == 0,
            "Documented examples do not compile:\n  "
            + string.Join("\n  ", errors.Select(Describe)));

        Type documented = Assembly.Load(assembly).GetType("Documented", throwOnError: true)!;

        TmuxTestFactory factory = new();
        TmuxVersion running = await TmuxVersion.DetectAsync(
            WorkspaceSocketRoot.TestTmux(),
            TestContext.Current.CancellationToken);
        List<string> failures = [];
        foreach (Example example in runnable)
        {
            // A block marked "run tmux-3.7" shows a feature promised from that
            // release, so an older tmux compiles it and does not run it.
            if (example.Minimum is { } minimum && running < minimum)
            {
                continue;
            }

            // A socket per example, named for what it is. Sharing one would
            // mean each example starting a server on a socket the previous
            // example's kill has not finished releasing, which is a race that
            // fails on a slow machine and passes on a fast one. It also keeps
            // one example's windows out of the next one's reads.
            TmuxTestOptions options = new(new ServerConnectionOptions
            {
                TmuxBinaryPath = WorkspaceSocketRoot.TestTmux(),
                SocketName = $"ltreadme-{Guid.NewGuid():N}"[..24],
                ConfigurationFile = "/dev/null",
                ChildEnvironment = new Dictionary<string, string?>
                {
                    ["SHELL"] = "/bin/sh",
                    ["ENV"] = null,
                    ["BASH_ENV"] = null,
                },
            });
            await using TemporaryHierarchyScope scope = await factory.CreateHierarchyAsync(
                options,
                TestContext.Current.CancellationToken);
            MethodInfo method = documented.GetMethod(example.Method)
                ?? throw new InvalidOperationException($"{example.Method} was not emitted.");
            Bind(documented, "server", scope.Server);
            Bind(documented, "session", scope.Session);
            Bind(documented, "window", scope.Window);
            Bind(documented, "pane", scope.Pane);
            Bind(documented, "ct", TestContext.Current.CancellationToken);

            try
            {
                await (Task)method.Invoke(null, [])!;
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                failures.Add(
                    $"{example.Document} example {example.Ordinal} failed against tmux: "
                    + ((error as TargetInvocationException)?.InnerException?.Message ?? error.Message));
            }
        }

        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    /// <summary>Hands a live object to the examples under the name they use.</summary>
    private static void Bind(Type documented, string name, object value) =>
        documented.GetField(name)!.SetValue(null, value);

    /// <summary>Returns every C# block in every shipped document.</summary>
    private static List<Example> Read(params string[] documents)
    {
        string root = RepositoryRoot();
        List<Example> examples = [];
        foreach (string document in documents)
        {
            string text = File.ReadAllText(Path.Combine(root, document));
            int ordinal = 0;
            foreach (Match match in Fence.Matches(text))
            {
                ordinal++;
                examples.Add(new Example(
                    document,
                    ordinal,
                    $"Block{examples.Count}",
                    match.Groups["run"].Success,
                    match.Groups["body"].Value.TrimEnd(),
                    match.Groups["minimum"].Success
                        ? TmuxVersion.Parse(match.Groups["minimum"].Value)
                        : null));
            }
        }

        return examples;
    }

    /// <summary>Compiles every example into one assembly.</summary>
    private static byte[] Compile(
        IReadOnlyList<Example> examples,
        out IReadOnlyList<Diagnostic> errors)
    {
        StringBuilder source = new(Preamble);
        StringBuilder methods = new();
        HashSet<string> declared = new(StringComparer.Ordinal);
        foreach (Example example in examples)
        {
            string[] lines =
            [
                .. example.Body.Split('\n')
                    .Where(line => !UsingDirective.IsMatch(line)),
            ];

            // The same row declared by two readmes is one type here.
            if (lines.Any(line => TypeDeclaration.IsMatch(line)))
            {
                string declaration = string.Join("\n", lines);
                if (declared.Add(declaration))
                {
                    source.AppendLine(declaration);
                }

                continue;
            }

            methods.Append("    public static async Task ").Append(example.Method).AppendLine("()");
            methods.AppendLine("    {");
            foreach (string line in lines)
            {
                methods.AppendLine("        " + line);
            }

            methods.AppendLine("    }");
            methods.AppendLine();
        }

        source.AppendLine();
        source.AppendLine("public static class Documented");
        source.AppendLine("{");

        // Fields rather than parameters: an example that opens with its own
        // "Server server = await Server.ConnectAsync()" shadows the field,
        // where it would collide with a parameter of the same name.
        source.AppendLine("    public static Server server = null!;");
        source.AppendLine("    public static Session session = null!;");
        source.AppendLine("    public static Window window = null!;");
        source.AppendLine("    public static Pane pane = null!;");
        source.AppendLine("    public static ILogger logger = null!;");
        source.AppendLine("    public static McpClient client = null!;");
        source.AppendLine("    public static string paneId = null!;");
        source.AppendLine("    public static CancellationToken ct;");
        source.AppendLine();
        source.Append(methods);
        source.AppendLine("}");

        return Emit(
            "LibTmux.DocumentedExamples",
            ParseCSharp(source.ToString()),
            References(),
            OutputKind.DynamicallyLinkedLibrary,
            out errors);
    }

    private static SyntaxTree ParseCSharp(string source) =>
        CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12));

    private static byte[] Emit(
        string name,
        SyntaxTree source,
        IReadOnlyList<MetadataReference> references,
        OutputKind outputKind,
        out IReadOnlyList<Diagnostic> errors)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            name,
            [source],
            references,
            new CSharpCompilationOptions(
                outputKind,
                nullableContextOptions: NullableContextOptions.Enable));

        using MemoryStream stream = new();
        EmitResult result = compilation.Emit(stream);
        errors =
        [
            .. result.Diagnostics.Where(
                diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
        ];
        return stream.ToArray();
    }

    /// <summary>Returns what the examples are compiled against.</summary>
    /// <remarks>
    /// The library assemblies are taken from this process rather than from a
    /// path, so the examples are held to the build under test rather than to
    /// whatever else is installed.
    /// </remarks>
    private static List<MetadataReference> References()
    {
        List<MetadataReference> references = [];
        string platform = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;
        foreach (string path in platform.Split(Path.PathSeparator))
        {
            if (path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                references.Add(MetadataReference.CreateFromFile(path));
            }
        }

        return references;
    }

    private static string Describe(Diagnostic diagnostic) =>
        $"{diagnostic.Id}: {diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture)} "
        + $"(line {diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1})";

    private static string RepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "LibTmux.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("The repository root was not found.");
    }

    /// <summary>One C# block in one document.</summary>
    private sealed record Example(
        string Document,
        int Ordinal,
        string Method,
        bool Run,
        string Body,
        TmuxVersion? Minimum);
}
