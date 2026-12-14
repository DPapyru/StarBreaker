#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace StarBreaker.Tools.SbLint;

public enum LintSeverity
{
        Warning,
        Error,
}

public enum LintFileCategory
{
        Game,
        Tools,
        Tests,
        Other,
}

public readonly record struct LintDiagnostic(
        string FilePath,
        int Line,
        string RuleId,
        LintSeverity Severity,
        string Message
);

public static class LintRunner
{
        public static LintFileCategory ClassifyFilePath(string filePath)
        {
                string normalized = NormalizePath(filePath);
                if (MatchesPathSegment(normalized, "src/tests/"))
                        return LintFileCategory.Tests;

                if (MatchesPathSegment(normalized, "src/game/"))
                        return LintFileCategory.Game;

                if (MatchesPathSegment(normalized, "src/tools/") || MatchesPathSegment(normalized, ".github/tools/"))
                        return LintFileCategory.Tools;

                return LintFileCategory.Other;
        }

        public static string NormalizePath(string filePath)
        {
                string normalized = filePath.Replace('\\', '/');
                while (normalized.StartsWith("./", StringComparison.Ordinal))
                {
                        normalized = normalized[2..];
                }

                return normalized;
        }

        public static bool MatchesPathSegment(string normalizedPath, string prefix) =>
                normalizedPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                || normalizedPath.Contains($"/{prefix}", StringComparison.OrdinalIgnoreCase);

        public static List<string> CollectCsFiles(IEnumerable<string> targets)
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
                                files.AddRange(EnumerateCsFiles(target));
                }

                return files.Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList();
        }

        public static IEnumerable<string> EnumerateCsFiles(string root)
        {
                foreach (string path in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
                {
                        string normalized = path.Replace('\\', '/');
                        if (normalized.Contains("/obj/", StringComparison.Ordinal) || normalized.Contains("/bin/", StringComparison.Ordinal))
                                continue;

                        yield return path;
                }
        }

        public static IReadOnlyList<LintDiagnostic> CheckStyleAndConventions(string source, string filePath = "<memory>")
        {
                SyntaxTree tree = CSharpSyntaxTree.ParseText(SourceText.From(source), path: filePath);
                return CheckStyleAndConventions(tree, filePath);
        }

        public static IReadOnlyList<LintDiagnostic> CheckStyleAndConventions(SyntaxTree tree, string filePath)
        {
                var diagnostics = new List<LintDiagnostic>();
                diagnostics.AddRange(StyleRules.CheckTree(tree, filePath));
                diagnostics.AddRange(RepoConventionRules.CheckTree(tree, filePath));
                return SortDiagnostics(diagnostics);
        }

        public static IReadOnlyList<LintDiagnostic> CheckFileAll(
                string source,
                string filePath = "<memory>",
                int complexityErrorLimit = ComplexityRules.MaxCap,
                int? complexityWarnLimit = ComplexityRules.SmallChangeLimit
        )
        {
                SyntaxTree tree = CSharpSyntaxTree.ParseText(SourceText.From(source), path: filePath);
                return CheckFileAll(tree, filePath, complexityErrorLimit, complexityWarnLimit);
        }

        public static IReadOnlyList<LintDiagnostic> CheckFileAll(
                SyntaxTree tree,
                string filePath,
                int complexityErrorLimit = ComplexityRules.MaxCap,
                int? complexityWarnLimit = ComplexityRules.SmallChangeLimit
        )
        {
                var diagnostics = new List<LintDiagnostic>();
                diagnostics.AddRange(StyleRules.CheckTree(tree, filePath));
                diagnostics.AddRange(RepoConventionRules.CheckTree(tree, filePath));
                if (ClassifyFilePath(filePath) != LintFileCategory.Tests)
                {
                        ComplexityFileResult complexity = ComplexityRules.CheckTree(
                                tree,
                                filePath,
                                complexityErrorLimit,
                                complexityWarnLimit
                        );
                        diagnostics.AddRange(complexity.Diagnostics);
                }

                return SortDiagnostics(diagnostics);
        }

        public static List<LintDiagnostic> SortDiagnostics(List<LintDiagnostic> diagnostics)
        {
                return diagnostics
                        .OrderBy(d => d.Line)
                        .ThenBy(d => d.Severity == LintSeverity.Error ? 0 : 1)
                        .ThenBy(d => d.RuleId, StringComparer.Ordinal)
                        .ThenBy(d => d.Message, StringComparer.Ordinal)
                        .ToList();
        }

        public static int GetLineNumber(SourceText text, int position) =>
                text.Lines.GetLineFromPosition(position).LineNumber + 1;

        public static int CountLines(SourceText text)
        {
                if (text.Length == 0)
                        return 0;

                int count = text.Lines.Count;
                if (count > 1 && text.Lines[count - 1].Span.Length == 0)
                        return count - 1;

                return count;
        }
}
