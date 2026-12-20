using System.Diagnostics;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.MSBuild;

namespace LibTmux.Engineering;

internal static class ApiInventory
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    internal static async Task WriteAsync(string root, string output)
    {
        using var workspace = MSBuildWorkspace.Create(new Dictionary<string, string>
        {
            ["TargetFramework"] = "net10.0",
            ["Configuration"] = "Release",
        });
        var entries = new List<object>();
        var frameworkMembers = new Dictionary<string, Dictionary<string, List<string>>>(StringComparer.Ordinal)
        {
            ["net10.0"] = new(StringComparer.Ordinal),
        };
        var extraFrameworks = new HashSet<string>(StringComparer.Ordinal);
        var fsharpArtifacts = new List<object>();
        var projectsToScan = new List<string>();
        using (var evaluated = new Microsoft.Build.Evaluation.ProjectCollection(new Dictionary<string, string> { ["Configuration"] = "Release" }))
        {
            foreach (var candidate in Directory.EnumerateFiles(Path.Join(root, "src"), "*.csproj", SearchOption.AllDirectories).Order())
            {
                var loaded = evaluated.LoadProject(candidate);
                if (loaded.GetPropertyValue("IsPackable") == "true")
                {
                    projectsToScan.Add(candidate);
                    foreach (var tfm in loaded.GetPropertyValue("TargetFrameworks").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        if (tfm != "net10.0")
                        {
                            extraFrameworks.Add(tfm);
                        }
                    }
                }
            }
        }

        foreach (var path in projectsToScan)
        {
            var project = workspace.CurrentSolution.Projects.FirstOrDefault(p => p.FilePath == Path.GetFullPath(path))
                ?? await workspace.OpenProjectAsync(path);
            var compilation = await project.GetCompilationAsync() ?? throw new InvalidOperationException($"No compilation for {path}.");
            var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
            if (errors.Length != 0)
            {
                throw new InvalidOperationException(string.Join(Environment.NewLine, errors.Select(d => d.ToString())));
            }

            Visit(compilation.Assembly.GlobalNamespace, project.AssemblyName!, entries);
            var docIds = new List<string>();
            CollectDocumentedIds(compilation.Assembly.GlobalNamespace, docIds);
            docIds.Sort(StringComparer.Ordinal);
            frameworkMembers["net10.0"][project.AssemblyName!] = docIds;
        }

        var failures = workspace.Diagnostics.Where(d => d.Kind == WorkspaceDiagnosticKind.Failure).ToArray();
        if (failures.Length != 0)
        {
            throw new InvalidOperationException(string.Join(Environment.NewLine, failures.Select(d => d.Message)));
        }

        // Source generators in newer frameworks can emit XML docs on internal
        // members (for example LoggerMessage in 11.x), so record each
        // framework's exact documented member identities for package checks.
        foreach (var framework in extraFrameworks.Order(StringComparer.Ordinal))
        {
            var byPackage = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            using var frameworkWorkspace = MSBuildWorkspace.Create(new Dictionary<string, string>
            {
                ["TargetFramework"] = framework,
                ["Configuration"] = "Release",
            });
            foreach (var path in projectsToScan)
            {
                var project = frameworkWorkspace.CurrentSolution.Projects.FirstOrDefault(p => p.FilePath == Path.GetFullPath(path))
                    ?? await frameworkWorkspace.OpenProjectAsync(path);
                var compilation = await project.GetCompilationAsync() ?? throw new InvalidOperationException($"No {framework} compilation for {path}.");
                var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
                if (errors.Length != 0)
                {
                    throw new InvalidOperationException(string.Join(Environment.NewLine, errors.Select(d => d.ToString())));
                }

                var docIds = new List<string>();
                CollectDocumentedIds(compilation.Assembly.GlobalNamespace, docIds);
                docIds.Sort(StringComparer.Ordinal);
                byPackage[project.AssemblyName!] = docIds;
            }

            var frameworkFailures = frameworkWorkspace.Diagnostics.Where(d => d.Kind == WorkspaceDiagnosticKind.Failure).ToArray();
            if (frameworkFailures.Length != 0)
            {
                throw new InvalidOperationException(string.Join(Environment.NewLine, frameworkFailures.Select(d => d.Message)));
            }

            frameworkMembers[framework] = byPackage;
        }

        var fsharpProjects = Directory.EnumerateFiles(Path.Join(root, "src"), "*.fsproj", SearchOption.AllDirectories).ToArray();
        if (fsharpProjects.Length > 0)
        {
            var start = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = root,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                ArgumentList = { "fsi", "--warnaserror+", "--exec", Path.Join(root, "eng", "LibTmux.Engineering", "FSharpInventory.fsx") },
            };
            foreach (var path in fsharpProjects)
            {
                using var projects = new Microsoft.Build.Evaluation.ProjectCollection(new Dictionary<string, string> { ["Configuration"] = "Release" });
                var project = projects.LoadProject(path);
                foreach (var framework in project.GetPropertyValue("TargetFrameworks").Split(';'))
                {
                    var evaluated = new Microsoft.Build.Evaluation.Project(path, new Dictionary<string, string> { ["Configuration"] = "Release", ["TargetFramework"] = framework }, null, projects);
                    start.ArgumentList.Add(evaluated.GetPropertyValue("TargetPath"));
                }
            }

            using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start F# signature analysis.");
            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            var declarations = await outputTask;
            var error = await errorTask;
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException($"F# signature analysis failed: {error}");
            }

            using var fsharp = JsonDocument.Parse(declarations);
            foreach (var package in fsharp.RootElement.GetProperty("assemblies").EnumerateArray().GroupBy(assembly => assembly.GetProperty("package").GetString()))
            {
                var expected = package.First().GetProperty("members");
                foreach (var assembly in package)
                {
                    if (assembly.GetProperty("members").GetRawText() != expected.GetRawText())
                    {
                        throw new InvalidOperationException($"{package.Key}: compiled F# API or XML differs between frameworks.");
                    }

                    var fsharpFramework = assembly.GetProperty("framework").GetString()!;
                    if (!frameworkMembers.TryGetValue(fsharpFramework, out var fsharpByPackage))
                    {
                        fsharpByPackage = new(StringComparer.Ordinal);
                        frameworkMembers[fsharpFramework] = fsharpByPackage;
                    }

                    fsharpByPackage[package.Key!] = assembly.GetProperty("members").EnumerateArray()
                        .Where(member => !string.IsNullOrWhiteSpace(member.GetProperty("documentation").GetString()))
                        .Select(member => member.GetProperty("id").GetString()!)
                        .Order(StringComparer.Ordinal)
                        .ToList();

                    fsharpArtifacts.Add(new
                    {
                        package = package.Key,
                        framework = fsharpFramework,
                        assemblySha256 = assembly.GetProperty("assemblySha256").GetString(),
                        xmlSha256 = assembly.GetProperty("xmlSha256").GetString(),
                        compiler = fsharp.RootElement.GetProperty("compiler").GetString(),
                    });
                }

                entries.AddRange(expected.EnumerateArray().Select(member => (object)member.Clone()));
            }

            await VerifyFSharpConstructionAsync(root, fsharpProjects);
        }

        using var git = Process.Start(new ProcessStartInfo("git")
        {
            WorkingDirectory = root,
            RedirectStandardOutput = true,
            ArgumentList = { "rev-parse", "HEAD" },
        }) ?? throw new InvalidOperationException("Could not read the source revision.");
        var revision = (await git.StandardOutput.ReadToEndAsync()).Trim();
        await git.WaitForExitAsync();
        if (git.ExitCode != 0)
        {
            throw new InvalidOperationException("Could not read the source revision.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        await File.WriteAllTextAsync(output, JsonSerializer.Serialize(new { revision, members = entries, documentedIdsByFramework = frameworkMembers, fsharpArtifacts }, JsonOptions) + "\n");
    }

    private static async Task VerifyFSharpConstructionAsync(string root, IReadOnlyList<string> projects)
    {
        string? facadeProject = projects.SingleOrDefault(path => string.Equals(
            Path.GetFileName(path),
            "LibTmux.FSharp.fsproj",
            StringComparison.Ordinal));
        if (facadeProject is null)
        {
            return;
        }

        string facadeAssembly = Path.Join(
            Path.GetDirectoryName(facadeProject)!,
            "bin",
            "Release",
            "net10.0",
            "LibTmux.FSharp.dll");
        string coreAssembly = Path.Join(
            root,
            "src",
            "LibTmux",
            "bin",
            "Release",
            "net10.0",
            "LibTmux.dll");
        string queryJsonAssembly = Path.Join(
            root,
            "src",
            "LibTmux.Query.Json",
            "bin",
            "Release",
            "net10.0",
            "LibTmux.Query.Json.dll");

        // The guides also teach the test scopes and workspace builder.
        string testingAssembly = Path.Join(
            root, "src", "LibTmux.Testing", "bin", "Release", "net10.0", "LibTmux.Testing.dll");
        string workspaceAssembly = Path.Join(
            root, "src", "LibTmux.Workspace", "bin", "Release", "net10.0", "LibTmux.Workspace.dll");
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList =
            {
                "fsi",
                "--warnaserror+",
                "--exec",
                Path.Join(root, "eng", "LibTmux.Engineering", "FSharpContract.fsx"),
                coreAssembly,
                facadeAssembly,
                queryJsonAssembly,
                testingAssembly,
                workspaceAssembly,
                Path.Join(Path.GetDirectoryName(facadeProject)!, "README.md"),
                Path.Join(root, "docs", "fsharp"),
            },
        };
        using var process = Process.Start(start)
            ?? throw new InvalidOperationException("Could not start F# construction validation.");
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        string output = await outputTask;
        string error = await errorTask;
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"F# construction validation failed:\n{output}{error}");
        }
    }

    private static void CollectDocumentedIds(ISymbol symbol, List<string> ids)
    {
        if (symbol is INamespaceSymbol ns)
        {
            foreach (var member in ns.GetMembers())
            {
                CollectDocumentedIds(member, ids);
            }

            return;
        }

        var id = symbol.GetDocumentationCommentId();
        if (id is not null
            && symbol is INamedTypeSymbol or IMethodSymbol or IPropertySymbol or IFieldSymbol or IEventSymbol
            && !string.IsNullOrWhiteSpace(symbol.GetDocumentationCommentXml(expandIncludes: true)))
        {
            ids.Add(id);
        }

        if (symbol is INamedTypeSymbol namedType)
        {
            foreach (var member in namedType.GetMembers())
            {
                CollectDocumentedIds(member, ids);
            }
        }
    }

    private static void Visit(ISymbol symbol, string package, List<object> entries)
    {
        if (symbol is INamespaceSymbol ns)
        {
            foreach (var member in ns.GetMembers())
            {
                Visit(member, package, entries);
            }

            return;
        }

        var id = symbol.GetDocumentationCommentId();
        if (id is not null && symbol is INamedTypeSymbol or IMethodSymbol or IPropertySymbol or IFieldSymbol or IEventSymbol)
        {
            var method = symbol as IMethodSymbol;
            var type = symbol as INamedTypeSymbol;
            var visible = IsPublic(symbol);
            entries.Add(new
            {
                id,
                package,
                name = symbol.Name,
                declaringType = symbol.ContainingType?.GetDocumentationCommentId(),
                visibility = visible ? "public" : "internal",
                implicitDeclaration = symbol.IsImplicitlyDeclared,
                accessor = method?.AssociatedSymbol is not null,
                signature = symbol.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat),
                documentation = symbol.GetDocumentationCommentXml(expandIncludes: true),
                interfaces = type?.AllInterfaces.Select(i => i.ToDisplayString()).ToArray() ?? [],
                sealedType = type?.IsSealed ?? false,
                returnType = method?.ReturnType.ToDisplayString(),
                exposedTypes = ExposedTypes(symbol).Select(t => t.ToDisplayString()).ToArray(),
                parameters = method?.Parameters.Select(p => new { name = p.Name, type = p.Type.ToDisplayString(), optional = p.IsOptional }).ToArray(),
                attributes = symbol.GetAttributes().Select(a => new { type = a.AttributeClass?.ToDisplayString(), arguments = a.ConstructorArguments.Select(v => v.Value?.ToString()).ToArray() }).ToArray(),
            });
        }

        if (symbol is INamedTypeSymbol namedType)
        {
            foreach (var member in namedType.GetMembers())
            {
                Visit(member, package, entries);
            }
        }
    }

    private static IEnumerable<ITypeSymbol> ExposedTypes(ISymbol symbol) => symbol switch
    {
        IMethodSymbol method => method.Parameters.Select(p => p.Type)
            .Append(method.ReturnType)
            .Concat(method.TypeParameters.SelectMany(p => p.ConstraintTypes)),
        IPropertySymbol property => property.Parameters.Select(p => p.Type).Append(property.Type),
        IFieldSymbol field => [field.Type],
        IEventSymbol @event => [@event.Type],
        INamedTypeSymbol type => type.Interfaces.Cast<ITypeSymbol>()
            .Concat(type.TypeParameters.SelectMany(p => p.ConstraintTypes))
            .Concat(type.BaseType is null ? [] : new[] { type.BaseType }),
        _ => [],
    };

    private static bool IsPublic(ISymbol symbol) =>
        symbol.DeclaredAccessibility is Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal
        && (symbol.ContainingType is null || IsPublic(symbol.ContainingType));
}
