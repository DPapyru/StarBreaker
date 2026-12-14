#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using StarBreaker.Tools.SbLint;

namespace StarBreaker.Tools.SbCli;

public sealed partial class SymbolQueryEngine
{
        public List<DiagnosticHit> QueryDiagnostics(
                IReadOnlyList<string> fileFilters,
                QueryScope scope,
                bool includeLint = true
        )
        {
                ArgumentNullException.ThrowIfNull(fileFilters);
                HashSet<string> normalizedFilters = NormalizeFileFilters(fileFilters);
                IReadOnlyList<LoadedProject> targetProjects = Host.GetTargetProjects(scope);
                var results = new List<DiagnosticHit>();
                var seen = new HashSet<string>(StringComparer.Ordinal);

                foreach (LoadedProject project in targetProjects)
                {
                        CollectProjectDiagnostics(project, normalizedFilters, results, seen);
                }

                if (includeLint)
                        CollectLintDiagnostics(targetProjects, normalizedFilters, results, seen);

                return results
                        .OrderBy(d => d.Severity == DiagnosticSeverity.Error ? 0 : 1)
                        .ThenBy(d => d.FilePath, StringComparer.Ordinal)
                        .ThenBy(d => d.Line)
                        .ThenBy(d => d.Column)
                        .ThenBy(d => d.Id, StringComparer.Ordinal)
                        .ToList();
        }

        public void CollectProjectDiagnostics(
                LoadedProject project,
                HashSet<string> normalizedFilters,
                List<DiagnosticHit> results,
                HashSet<string> seen
        )
        {
                foreach (Diagnostic diagnostic in project.Compilation.GetDiagnostics())
                {
                        if (!IsReportableDiagnostic(diagnostic))
                                continue;

                        (string relPath, int line, int column) = GetDiagnosticLocation(project.Name, diagnostic);
                        if (normalizedFilters.Count > 0 && !normalizedFilters.Contains(relPath))
                                continue;

                        string message = CompactFormatter.CollapseWhitespace(diagnostic.GetMessage(CultureInfo.InvariantCulture));
                        string key = $"{relPath}|{line}|{column}|{diagnostic.Id}|{message}";
                        if (seen.Add(key))
                                results.Add(new DiagnosticHit(diagnostic.Severity, diagnostic.Id, message, relPath, line, column));
                }
        }

        public void CollectLintDiagnostics(
                IReadOnlyList<LoadedProject> targetProjects,
                HashSet<string> normalizedFilters,
                List<DiagnosticHit> results,
                HashSet<string> seen
        )
        {
                var lintedPaths = new HashSet<string>(StringComparer.Ordinal);
                foreach (LoadedProject project in targetProjects)
                {
                        CollectProjectLintDiagnostics(project, normalizedFilters, lintedPaths, results, seen);
                }

                if (Host._isInMemory || normalizedFilters.Count == 0)
                        return;

                foreach (string relPath in normalizedFilters)
                {
                        CollectDiskFallbackLintDiagnostics(relPath, lintedPaths, results, seen);
                }
        }

        public void CollectProjectLintDiagnostics(
                LoadedProject project,
                HashSet<string> normalizedFilters,
                HashSet<string> lintedPaths,
                List<DiagnosticHit> results,
                HashSet<string> seen
        )
        {
                foreach (SyntaxTree tree in project.Compilation.SyntaxTrees)
                {
                        if (!Host.IsWithinRepo(tree.FilePath))
                                continue;

                        string relPath = Host.ToRepoRelativePath(tree.FilePath);
                        if (normalizedFilters.Count > 0 && !normalizedFilters.Contains(relPath))
                                continue;

                        if (lintedPaths.Add(relPath))
                                AddLintDiagnosticsForTree(tree, relPath, results, seen);
                }
        }

        public void CollectDiskFallbackLintDiagnostics(
                string relPath,
                HashSet<string> lintedPaths,
                List<DiagnosticHit> results,
                HashSet<string> seen
        )
        {
                if (lintedPaths.Contains(relPath) || !relPath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                        return;

                string fullPath = Path.GetFullPath(Path.Combine(Host.RepoRoot, relPath));
                if (!Host.IsWithinRepo(fullPath) || !File.Exists(fullPath))
                        return;

                SyntaxTree tree = CSharpSyntaxTree.ParseText(SourceText.From(File.ReadAllText(fullPath)), path: fullPath);
                if (lintedPaths.Add(relPath))
                        AddLintDiagnosticsForTree(tree, relPath, results, seen);
        }

        public static void AddLintDiagnosticsForTree(
                SyntaxTree tree,
                string relPath,
                List<DiagnosticHit> results,
                HashSet<string> seen
        )
        {
                foreach (LintDiagnostic lint in LintRunner.CheckFileAll(tree, relPath))
                {
                        DiagnosticSeverity severity = lint.Severity == LintSeverity.Error
                                ? DiagnosticSeverity.Error
                                : DiagnosticSeverity.Warning;
                        string message = CompactFormatter.CollapseWhitespace(lint.Message);
                        string key = $"{relPath}|{lint.Line}|1|{lint.RuleId}|{message}";
                        if (seen.Add(key))
                                results.Add(new DiagnosticHit(severity, lint.RuleId, message, relPath, lint.Line, 1));
                }
        }

        public (string RelPath, int Line, int Column) GetDiagnosticLocation(string projectName, Diagnostic diagnostic)
        {
                if (!diagnostic.Location.IsInSource || diagnostic.Location.SourceTree is null)
                        return (projectName, 0, 0);

                FileLinePositionSpan span = diagnostic.Location.GetLineSpan();
                string relPath = Host.ToRepoRelativePath(diagnostic.Location.SourceTree.FilePath);
                return (relPath, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1);
        }

        public HashSet<string> NormalizeFileFilters(IReadOnlyList<string> fileFilters)
        {
                var set = new HashSet<string>(StringComparer.Ordinal);
                foreach (string filter in fileFilters)
                {
                        if (string.IsNullOrWhiteSpace(filter))
                                continue;

                        string candidate = Path.IsPathRooted(filter)
                                ? Host.ToRepoRelativePath(filter)
                                : ResolveRelativeFilterPath(filter);
                        set.Add(candidate);
                }

                return set;
        }

        public string ResolveRelativeFilterPath(string filter)
        {
                string fromCwd = Path.GetFullPath(filter);
                if (Host.IsWithinRepo(fromCwd))
                        return Host.ToRepoRelativePath(fromCwd);

                return RoslynWorkspaceHost.TrimLeadingDotSlash(filter.Replace('\\', '/'));
        }

        public static bool IsReportableDiagnostic(Diagnostic diagnostic)
        {
                if (diagnostic.IsSuppressed)
                        return false;

                return diagnostic.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning;
        }
}
