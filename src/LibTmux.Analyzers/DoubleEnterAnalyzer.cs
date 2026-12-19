using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace LibTmux.Analyzers;

/// <summary>Reports SendEnterAsync calls immediately after SendTextAsync calls that already press Enter.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DoubleEnterAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.DoubleEnter);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeStatements(ctx, ((BlockSyntax)ctx.Node).Statements),
            SyntaxKind.Block);
        context.RegisterSyntaxNodeAction(
            ctx => AnalyzeStatements(ctx, ((SwitchSectionSyntax)ctx.Node).Statements),
            SyntaxKind.SwitchSection);
        context.RegisterSyntaxNodeAction(
            AnalyzeCompilationUnit,
            SyntaxKind.CompilationUnit);
    }

    private static void AnalyzeCompilationUnit(SyntaxNodeAnalysisContext context)
    {
        if (context.Node is not CompilationUnitSyntax unit)
        {
            return;
        }

        List<StatementSyntax>? run = null;
        foreach (var member in unit.Members)
        {
            if (member is GlobalStatementSyntax global)
            {
                run ??= [];
                run.Add(global.Statement);
            }
            else if (run is { Count: > 0 })
            {
                AnalyzeStatements(context, run);
                run.Clear();
            }
        }

        if (run is { Count: > 0 })
        {
            AnalyzeStatements(context, run);
        }
    }

    private static void AnalyzeStatements(
        SyntaxNodeAnalysisContext context,
        IReadOnlyList<StatementSyntax> statements)
    {
        for (int i = 0; i < statements.Count - 1; i++)
        {
            var firstInvocation = AnalyzerSyntax.GetAwaitedInvocation(statements[i], allowAssignment: false);
            var secondInvocation = AnalyzerSyntax.GetAwaitedInvocation(statements[i + 1], allowAssignment: true);
            if (firstInvocation is null || secondInvocation is null)
            {
                continue;
            }

            if (AnalyzerSyntax.GetReceiver(firstInvocation) is not { } firstReceiver ||
                AnalyzerSyntax.GetReceiver(secondInvocation) is not { } secondReceiver)
            {
                continue;
            }

            if (!SyntaxFactory.AreEquivalent(firstReceiver, secondReceiver))
            {
                continue;
            }

            if (context.SemanticModel.GetSymbolInfo(firstInvocation, context.CancellationToken).Symbol is not IMethodSymbol firstMethod ||
                !IsPaneMethod(firstMethod, "SendTextAsync"))
            {
                continue;
            }

            if (context.SemanticModel.GetSymbolInfo(secondInvocation, context.CancellationToken).Symbol is not IMethodSymbol secondMethod ||
                !IsPaneMethod(secondMethod, "SendEnterAsync"))
            {
                continue;
            }

            if (!SendsEnterByDefaultOrTrue(firstInvocation, firstMethod, context))
            {
                continue;
            }

            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.DoubleEnter,
                secondInvocation.GetLocation(),
                firstMethod.Name));
        }
    }

    private static bool IsPaneMethod(IMethodSymbol method, string name) =>
        method.Name == name &&
        method.ContainingType?.Name == "Pane" &&
        method.ContainingType.ContainingNamespace?.ToDisplayString() == "LibTmux";

    private static bool SendsEnterByDefaultOrTrue(
        InvocationExpressionSyntax invocation,
        IMethodSymbol method,
        SyntaxNodeAnalysisContext context)
    {
        int enterIndex = -1;
        for (int i = 0; i < method.Parameters.Length; i++)
        {
            if (method.Parameters[i].Name == "enter")
            {
                enterIndex = i;
                break;
            }
        }

        if (enterIndex < 0)
        {
            return false;
        }

        var args = invocation.ArgumentList.Arguments;
        ArgumentSyntax? enterArg = null;
        for (int i = 0; i < args.Count; i++)
        {
            if (args[i].NameColon is { Name.Identifier.ValueText: "enter" })
            {
                enterArg = args[i];
                break;
            }

            if (args[i].NameColon is null && i == enterIndex)
            {
                enterArg = args[i];
                break;
            }
        }

        if (enterArg is null)
        {
            return method.Parameters[enterIndex].HasExplicitDefaultValue &&
                   method.Parameters[enterIndex].ExplicitDefaultValue is true;
        }

        var constant = context.SemanticModel.GetConstantValue(enterArg.Expression, context.CancellationToken);
        return constant.HasValue && constant.Value is true;
    }
}

internal static class AnalyzerSyntax
{
    internal static InvocationExpressionSyntax? GetAwaitedInvocation(
        StatementSyntax statement,
        bool allowAssignment)
    {
        ExpressionSyntax? expression = statement switch
        {
            ExpressionStatementSyntax exprStmt => exprStmt.Expression switch
            {
                AwaitExpressionSyntax awaitExpr => awaitExpr.Expression,
                AssignmentExpressionSyntax { Right: AwaitExpressionSyntax rightAwait } when allowAssignment => rightAwait.Expression,
                _ => null,
            },
            LocalDeclarationStatementSyntax localDecl when allowAssignment =>
                localDecl.Declaration.Variables.Count == 1 &&
                localDecl.Declaration.Variables[0].Initializer?.Value is AwaitExpressionSyntax initAwait
                    ? initAwait.Expression
                    : null,
            _ => null,
        };

        return expression is null ? null : UnwrapConfigureAwait(expression);
    }

    internal static InvocationExpressionSyntax? UnwrapConfigureAwait(ExpressionSyntax expression)
    {
        while (expression is ParenthesizedExpressionSyntax parenthesized)
        {
            expression = parenthesized.Expression;
        }

        if (expression is not InvocationExpressionSyntax invocation)
        {
            return null;
        }

        if (invocation.Expression is MemberAccessExpressionSyntax
            {
                Name.Identifier.ValueText: "ConfigureAwait",
                Expression: ExpressionSyntax innerExpression,
            })
        {
            while (innerExpression is ParenthesizedExpressionSyntax innerParenthesized)
            {
                innerExpression = innerParenthesized.Expression;
            }

            return innerExpression as InvocationExpressionSyntax;
        }

        return invocation;
    }

    internal static ExpressionSyntax? GetReceiver(InvocationExpressionSyntax invocation) =>
        invocation.Expression is MemberAccessExpressionSyntax memberAccess
            ? memberAccess.Expression
            : null;
}
