#nullable enable

using System.Collections.Generic;
using System.IO;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace StarBreaker.Tools.SbLint;

public readonly record struct ComplexityFileResult(
        int CheckedMembers,
        int PeakComplexity,
        IReadOnlyList<LintDiagnostic> Diagnostics
);

public static class ComplexityRules
{
        public const int SmallChangeLimit = 9;
        public const int MediumChangeLimit = 14;
        public const int MaxCap = 18;

        public static readonly HashSet<SyntaxKind> BranchKinds = new()
        {
                SyntaxKind.IfStatement,
                SyntaxKind.WhileStatement,
                SyntaxKind.ForStatement,
                SyntaxKind.ForEachStatement,
                SyntaxKind.ForEachVariableStatement,
                SyntaxKind.DoStatement,
                SyntaxKind.CatchClause,
                SyntaxKind.ConditionalExpression,
                SyntaxKind.CaseSwitchLabel,
                SyntaxKind.CasePatternSwitchLabel,
                SyntaxKind.LogicalAndExpression,
                SyntaxKind.LogicalOrExpression,
                SyntaxKind.CoalesceExpression,
                SyntaxKind.CoalesceAssignmentExpression,
                SyntaxKind.WhenClause,
        };

        public static int ResolveLimit(int? changedCount)
        {
                if (changedCount is null)
                        return MaxCap;

                if (changedCount.Value < 5)
                        return SmallChangeLimit;

                if (changedCount.Value < 12)
                        return MediumChangeLimit;

                return MaxCap;
        }

        public static ComplexityFileResult CheckFile(string filePath, int maxAllowed, int? warnThreshold = null) =>
                CheckSourceText(File.ReadAllText(filePath), maxAllowed, filePath, warnThreshold);

        public static ComplexityFileResult CheckSourceText(
                string source,
                int maxAllowed,
                string filePath = "<memory>",
                int? warnThreshold = null
        )
        {
                SyntaxTree tree = CSharpSyntaxTree.ParseText(SourceText.From(source), path: filePath);
                return CheckTree(tree, filePath, maxAllowed, warnThreshold);
        }

        public static ComplexityFileResult CheckTree(
                SyntaxTree tree,
                string filePath,
                int maxAllowed,
                int? warnThreshold = null
        )
        {
                SyntaxNode root = tree.GetRoot();
                var diagnostics = new List<LintDiagnostic>();
                int checkedMembers = 0;
                int peak = 0;

                foreach (SyntaxNode node in root.DescendantNodes())
                {
                        if (!TryGetMemberBody(node, out string memberName, out SyntaxNode? body))
                                continue;

                        checkedMembers++;
                        int complexity = CalculateComplexity(body!);
                        if (complexity > peak)
                                peak = complexity;

                        TryAddComplexityDiagnostic(filePath, node, memberName, complexity, maxAllowed, warnThreshold, diagnostics);
                }

                return new ComplexityFileResult(checkedMembers, peak, diagnostics);
        }

        public static void TryAddComplexityDiagnostic(
                string filePath,
                SyntaxNode node,
                string memberName,
                int complexity,
                int maxAllowed,
                int? warnThreshold,
                List<LintDiagnostic> diagnostics
        )
        {
                int line = node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                if (complexity > maxAllowed)
                {
                        diagnostics.Add(
                                new LintDiagnostic(
                                        filePath,
                                        line,
                                        "SB0001",
                                        LintSeverity.Error,
                                        $"'{memberName}' cyclomatic complexity is {complexity} (limit <= {maxAllowed})."
                                )
                        );
                        return;
                }

                if (warnThreshold.HasValue && complexity > warnThreshold.Value)
                {
                        diagnostics.Add(
                                new LintDiagnostic(
                                        filePath,
                                        line,
                                        "SB0001",
                                        LintSeverity.Warning,
                                        $"'{memberName}' cyclomatic complexity is {complexity} (small-change limit <= {warnThreshold.Value}, cap <= {maxAllowed})."
                                )
                        );
                }
        }

        public static bool TryGetMemberBody(SyntaxNode node, out string name, out SyntaxNode? body)
        {
                if (node is MethodDeclarationSyntax method)
                {
                        name = method.Identifier.Text;
                        body = (SyntaxNode?)method.Body ?? method.ExpressionBody;
                        return body is not null;
                }

                if (node is ConstructorDeclarationSyntax ctor)
                {
                        name = ctor.Identifier.Text;
                        body = (SyntaxNode?)ctor.Body ?? ctor.ExpressionBody;
                        return body is not null;
                }

                if (node is AccessorDeclarationSyntax accessor)
                {
                        name = accessor.Keyword.Text;
                        body = (SyntaxNode?)accessor.Body ?? accessor.ExpressionBody;
                        return body is not null;
                }

                if (node is LocalFunctionStatementSyntax localFn)
                {
                        name = localFn.Identifier.Text;
                        body = (SyntaxNode?)localFn.Body ?? localFn.ExpressionBody;
                        return body is not null;
                }

                name = string.Empty;
                body = null;
                return false;
        }

        public static int CalculateComplexity(SyntaxNode body)
        {
                int complexity = 1;
                foreach (
                        SyntaxNode child in body.DescendantNodes(
                                n => n == body || n is not LocalFunctionStatementSyntax
                        )
                )
                {
                        if (IsBranchNode(child))
                                complexity++;
                }

                return complexity;
        }

        public static bool IsBranchNode(SyntaxNode node)
        {
                if (node is SwitchExpressionArmSyntax arm)
                        return arm.Pattern is not DiscardPatternSyntax;

                return BranchKinds.Contains(node.Kind());
        }
}
