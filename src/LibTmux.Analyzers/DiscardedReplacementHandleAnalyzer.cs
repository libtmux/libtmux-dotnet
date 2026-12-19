using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace LibTmux.Analyzers;

/// <summary>Reports discarded immutable replacement handles returned by LibTmux entity methods.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DiscardedReplacementHandleAnalyzer : DiagnosticAnalyzer
{
    private static readonly ImmutableHashSet<string> ReplacementMethods = ImmutableHashSet.Create(
        System.StringComparer.Ordinal,
        "RefreshAsync",
        "RenameAsync",
        "ResizeAsync",
        "SetWidthAsync",
        "SetHeightAsync",
        "SetTitleAsync",
        "MoveAsync",
        "SelectLayoutAsync",
        "SelectNextLayoutAsync",
        "SelectPreviousLayoutAsync",
        "RotateAsync",
        "BreakAsync");

    private static readonly ImmutableHashSet<string> EntityTypes = ImmutableHashSet.Create(
        System.StringComparer.Ordinal,
        "Session",
        "Window",
        "Pane");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.DiscardedReplacementHandle);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeExpressionStatement, SyntaxKind.ExpressionStatement);
    }

    private static void AnalyzeExpressionStatement(SyntaxNodeAnalysisContext context)
    {
        if (context.Node is not ExpressionStatementSyntax statement)
        {
            return;
        }

        if (statement.Expression is not AwaitExpressionSyntax awaitExpression)
        {
            return;
        }

        var invocation = AnalyzerSyntax.UnwrapConfigureAwait(awaitExpression.Expression);
        if (invocation is null)
        {
            return;
        }

        if (context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol method)
        {
            return;
        }

        if (!ReplacementMethods.Contains(method.Name))
        {
            return;
        }

        if (!IsLibTmuxEntity(method.ContainingType))
        {
            return;
        }

        if (method.ReturnType is not INamedTypeSymbol returnType ||
            returnType.Name != "Task" ||
            returnType.ContainingNamespace?.ToDisplayString() != "System.Threading.Tasks" ||
            returnType.TypeArguments.Length != 1 ||
            returnType.TypeArguments[0] is not INamedTypeSymbol innerType ||
            !IsLibTmuxEntity(innerType))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.DiscardedReplacementHandle,
            invocation.GetLocation(),
            method.Name,
            innerType.Name));
    }

    private static bool IsLibTmuxEntity(INamedTypeSymbol? type) =>
        type is not null &&
        EntityTypes.Contains(type.Name) &&
        type.ContainingNamespace?.ToDisplayString() == "LibTmux";
}
