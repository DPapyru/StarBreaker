using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace StarBreaker.Tools;

public static class Program
{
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

        public static int Main(string[] args)
        {
                (int maxAllowed, List<string> targets) = ParseArgs(args);
                List<string> files = CollectFiles(targets);
                if (files.Count == 0)
                {
                        Console.WriteLine($"No C# files to check (limit <= {maxAllowed}).");
                        return 0;
                }

                int violations = 0;
                int checkedMembers = 0;
                int peakComplexity = 0;

                foreach (string file in files)
                {
                        (int fileMembers, int fileViolations, int filePeak) = CheckFile(file, maxAllowed);
                        checkedMembers += fileMembers;
                        violations += fileViolations;
                        if (filePeak > peakComplexity)
                        {
                                peakComplexity = filePeak;
                        }
                }

                Console.WriteLine(
                        $"Checked {checkedMembers} members across {files.Count} files (max={peakComplexity}, limit<={maxAllowed})."
                );
                return violations > 0 ? 1 : 0;
        }

        public static (int MaxAllowed, List<string> Targets) ParseArgs(string[] args)
        {
                int? changedCount = null;
                int? explicitMax = null;
                var targets = new List<string>();

                for (int i = 0; i < args.Length; ++i)
                {
                        if (args[i] == "--changed-count" && i + 1 < args.Length)
                        {
                                changedCount = int.Parse(args[++i]);
                                continue;
                        }

                        if (args[i] == "--max" && i + 1 < args.Length)
                        {
                                explicitMax = int.Parse(args[++i]);
                                continue;
                        }

                        targets.Add(args[i]);
                }

                int maxAllowed = explicitMax ?? ResolveLimit(changedCount);
                return (maxAllowed, targets);
        }

        public static int ResolveLimit(int? changedCount)
        {
                if (changedCount is null)
                {
                        return 18;
                }

                if (changedCount.Value < 5)
                {
                        return 9;
                }

                if (changedCount.Value < 12)
                {
                        return 14;
                }

                return 18;
        }

        public static List<string> CollectFiles(List<string> targets)
        {
                var files = new List<string>();
                foreach (string target in targets)
                {
                        if (File.Exists(target) && target.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                        {
                                files.Add(target);
                                continue;
                        }

                        if (Directory.Exists(target))
                        {
                                files.AddRange(EnumerateCsFiles(target));
                        }
                }

                return files.Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList();
        }

        public static IEnumerable<string> EnumerateCsFiles(string root)
        {
                foreach (string path in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
                {
                        string normalized = path.Replace('\\', '/');
                        if (normalized.Contains("/obj/", StringComparison.Ordinal) || normalized.Contains("/bin/", StringComparison.Ordinal))
                        {
                                continue;
                        }

                        yield return path;
                }
        }

        public static (int CheckedMembers, int Violations, int Peak) CheckFile(string filePath, int maxAllowed)
        {
                SyntaxTree tree = CSharpSyntaxTree.ParseText(File.ReadAllText(filePath), path: filePath);
                SyntaxNode root = tree.GetRoot();
                int checkedMembers = 0;
                int violations = 0;
                int peak = 0;

                foreach (SyntaxNode node in root.DescendantNodes())
                {
                        if (!TryGetMemberBody(node, out string memberName, out SyntaxNode? body))
                        {
                                continue;
                        }

                        checkedMembers++;
                        int complexity = CalculateComplexity(body!);
                        if (complexity > peak)
                        {
                                peak = complexity;
                        }

                        if (complexity > maxAllowed)
                        {
                                int line = node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                                Console.Error.WriteLine(
                                        $"{filePath}({line}): error SB0001: '{memberName}' cyclomatic complexity is {complexity} (limit <= {maxAllowed})."
                                );
                                violations++;
                        }
                }

                return (checkedMembers, violations, peak);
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
                        {
                                complexity++;
                        }
                }

                return complexity;
        }

        public static bool IsBranchNode(SyntaxNode node)
        {
                if (node is SwitchExpressionArmSyntax arm)
                {
                        return arm.Pattern is not DiscardPatternSyntax;
                }

                return BranchKinds.Contains(node.Kind());
        }
}
