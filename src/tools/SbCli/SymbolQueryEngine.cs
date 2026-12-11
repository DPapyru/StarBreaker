#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace StarBreaker.Tools.SbCli;

public enum RefKindFilter
{
        All,
        Call,
        Type,
        Read,
        Write,
}

public enum MemberKindFilter
{
        All,
        Method,
        Field,
        Prop,
}

public sealed partial class SymbolQueryEngine
{
        public RoslynWorkspaceHost Host { get; }

        public SymbolQueryEngine(RoslynWorkspaceHost host)
        {
                ArgumentNullException.ThrowIfNull(host);
                Host = host;
        }

        public List<QueryHit> QueryDefinitions(string symbolQuery, QueryScope scope)
        {
                ArgumentException.ThrowIfNullOrWhiteSpace(symbolQuery);
                IReadOnlyList<LoadedProject> targetProjects = Host.GetTargetProjects(scope);
                List<ISymbol> matches = ResolveSymbols(symbolQuery, targetProjects, typesOnly: false);

                var hits = new List<QueryHit>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (ISymbol symbol in matches)
                {
                        CollectDefinitionHits(symbol, hits, seen);
                }

                return SortHits(hits);
        }

        public void CollectDefinitionHits(ISymbol symbol, List<QueryHit> hits, HashSet<string> seen)
        {
                string kind = CompactFormatter.GetSymbolKindLabel(symbol);
                string signature = CompactFormatter.FormatSymbolSignature(symbol);
                string label = $"{kind} {signature}";

                foreach (Location location in GetSourceLocations(symbol))
                {
                        if (location.SourceTree is null || !Host.IsWithinRepo(location.SourceTree.FilePath))
                        {
                                continue;
                        }

                        FileLinePositionSpan span = location.GetLineSpan();
                        string relPath = Host.ToRepoRelativePath(location.SourceTree.FilePath);
                        int line = span.StartLinePosition.Line + 1;
                        int column = span.StartLinePosition.Character + 1;
                        string dedupKey = $"{label}|{relPath}|{line}";
                        if (seen.Add(dedupKey))
                        {
                                hits.Add(new QueryHit("DEF", label, relPath, line, column, string.Empty));
                        }
                }
        }

        public List<QueryHit> QueryReferences(string symbolQuery, RefKindFilter kindFilter, QueryScope scope)
        {
                ArgumentException.ThrowIfNullOrWhiteSpace(symbolQuery);
                IReadOnlyList<LoadedProject> allProjects = Host.GetAllProjects(scope);
                List<ISymbol> resolved = ResolveSymbols(symbolQuery, allProjects, typesOnly: false);
                if (resolved.Count == 0)
                {
                        return new List<QueryHit>();
                }

                var targets = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
                foreach (ISymbol symbol in resolved)
                {
                        targets.Add(NormalizeSymbol(symbol));
                }

                var hits = new List<QueryHit>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (LoadedProject project in Host.GetTargetProjects(scope))
                {
                        ScanProjectReferences(project.Compilation, targets, kindFilter, hits, seen);
                }

                return SortHits(hits);
        }

        public void ScanProjectReferences(
                CSharpCompilation compilation,
                HashSet<ISymbol> targets,
                RefKindFilter kindFilter,
                List<QueryHit> hits,
                HashSet<string> seen
        )
        {
                foreach (SyntaxTree tree in compilation.SyntaxTrees)
                {
                        if (!Host.IsWithinRepo(tree.FilePath))
                        {
                                continue;
                        }

                        SemanticModel model = compilation.GetSemanticModel(tree);
                        SyntaxNode root = tree.GetRoot();
                        ScanTreeReferences(tree, root, model, targets, kindFilter, hits, seen);
                }
        }

        public void ScanTreeReferences(
                SyntaxTree tree,
                SyntaxNode root,
                SemanticModel model,
                HashSet<ISymbol> targets,
                RefKindFilter kindFilter,
                List<QueryHit> hits,
                HashSet<string> seen
        )
        {
                foreach (SyntaxNode node in root.DescendantNodes())
                {
                        if (node is SimpleNameSyntax name)
                        {
                                TryAddSimpleNameReference(tree, name, model, targets, kindFilter, hits, seen);
                        }
                        else if (node is ImplicitObjectCreationExpressionSyntax implicitNew)
                        {
                                TryAddImplicitNewReference(tree, implicitNew, model, targets, kindFilter, hits, seen);
                        }
                }
        }

        public void TryAddSimpleNameReference(
                SyntaxTree tree,
                SimpleNameSyntax name,
                SemanticModel model,
                HashSet<ISymbol> targets,
                RefKindFilter kindFilter,
                List<QueryHit> hits,
                HashSet<string> seen
        )
        {
                ISymbol? matched = ResolveReferenceSymbol(name, model, targets);
                if (matched is null)
                {
                        return;
                }

                RefKindFilter refKind = ClassifyReferenceKind(name, matched);
                if (kindFilter != RefKindFilter.All && refKind != kindFilter)
                {
                        return;
                }

                AddReferenceHit(tree, name.GetLocation(), refKind, matched, hits, seen);
        }

        public void TryAddImplicitNewReference(
                SyntaxTree tree,
                ImplicitObjectCreationExpressionSyntax implicitNew,
                SemanticModel model,
                HashSet<ISymbol> targets,
                RefKindFilter kindFilter,
                List<QueryHit> hits,
                HashSet<string> seen
        )
        {
                if (model.GetSymbolInfo(implicitNew).Symbol is not IMethodSymbol ctor)
                {
                        return;
                }

                bool matchesCtor = targets.Contains(NormalizeSymbol(ctor));
                bool matchesType = targets.Contains(NormalizeSymbol(ctor.ContainingType));
                if (!matchesCtor && !matchesType)
                {
                        return;
                }

                RefKindFilter refKind = matchesCtor ? RefKindFilter.Call : RefKindFilter.Type;
                if (kindFilter != RefKindFilter.All && refKind != kindFilter)
                {
                        return;
                }

                ISymbol displaySymbol = matchesCtor ? ctor : ctor.ContainingType;
                AddReferenceHit(tree, implicitNew.GetLocation(), refKind, displaySymbol, hits, seen);
        }

        public void AddReferenceHit(
                SyntaxTree tree,
                Location location,
                RefKindFilter refKind,
                ISymbol resolvedSymbol,
                List<QueryHit> hits,
                HashSet<string> seen
        )
        {
                FileLinePositionSpan span = location.GetLineSpan();
                string relPath = Host.ToRepoRelativePath(tree.FilePath);
                int line = span.StartLinePosition.Line + 1;
                int column = span.StartLinePosition.Character + 1;
                string category = $"REF {FormatRefKind(refKind)}";
                string label = $"[{CompactFormatter.FormatSymbolSignature(resolvedSymbol)}]";
                string key = $"{category}|{label}|{relPath}|{line}|{column}";
                if (seen.Add(key))
                {
                        string snippet = CompactFormatter.ExtractLineSnippet(tree, span.StartLinePosition.Line);
                        hits.Add(new QueryHit(category, label, relPath, line, column, snippet));
                }
        }

        public List<QueryHit> QueryMembers(string typeName, MemberKindFilter kindFilter, QueryScope scope)
        {
                ArgumentException.ThrowIfNullOrWhiteSpace(typeName);
                IReadOnlyList<LoadedProject> targetProjects = Host.GetTargetProjects(scope);
                List<ISymbol> matchedTypes = ResolveSymbols(typeName, targetProjects, typesOnly: true);

                var hits = new List<QueryHit>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (INamedTypeSymbol type in matchedTypes.OfType<INamedTypeSymbol>())
                {
                        CollectTypeMembers(type, kindFilter, hits, seen);
                }

                return SortHits(hits);
        }

        public void CollectTypeMembers(
                INamedTypeSymbol type,
                MemberKindFilter kindFilter,
                List<QueryHit> hits,
                HashSet<string> seen
        )
        {
                foreach (ISymbol member in type.GetMembers())
                {
                        if (!ShouldIncludePublicMember(member, kindFilter))
                        {
                                continue;
                        }

                        AddMemberHit(member, hits, seen);
                }
        }

        public void AddMemberHit(ISymbol member, List<QueryHit> hits, HashSet<string> seen)
        {
                string kind = CompactFormatter.GetSymbolKindLabel(member);
                string signature = CompactFormatter.FormatSymbolSignature(member);
                string label = $"{kind} {signature}";

                Location? location = GetSourceLocations(member)
                        .FirstOrDefault(l => l.SourceTree is not null && Host.IsWithinRepo(l.SourceTree.FilePath));
                if (location?.SourceTree is null)
                {
                        return;
                }

                FileLinePositionSpan span = location.GetLineSpan();
                string relPath = Host.ToRepoRelativePath(location.SourceTree.FilePath);
                int line = span.StartLinePosition.Line + 1;
                int column = span.StartLinePosition.Character + 1;
                string key = $"{label}|{relPath}|{line}";
                if (seen.Add(key))
                {
                        hits.Add(new QueryHit("MEM", label, relPath, line, column, string.Empty));
                }
        }

        public List<DiagnosticHit> QueryDiagnostics(IReadOnlyList<string> fileFilters, QueryScope scope)
        {
                ArgumentNullException.ThrowIfNull(fileFilters);
                HashSet<string> normalizedFilters = NormalizeFileFilters(fileFilters);
                var results = new List<DiagnosticHit>();
                var seen = new HashSet<string>(StringComparer.Ordinal);

                foreach (LoadedProject project in Host.GetTargetProjects(scope))
                {
                        CollectProjectDiagnostics(project, normalizedFilters, results, seen);
                }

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
                        {
                                continue;
                        }

                        (string relPath, int line, int column) = GetDiagnosticLocation(project.Name, diagnostic);
                        if (normalizedFilters.Count > 0 && !normalizedFilters.Contains(relPath))
                        {
                                continue;
                        }

                        string message = CompactFormatter.CollapseWhitespace(diagnostic.GetMessage(CultureInfo.InvariantCulture));
                        string key = $"{relPath}|{line}|{column}|{diagnostic.Id}|{message}";
                        if (seen.Add(key))
                        {
                                results.Add(new DiagnosticHit(diagnostic.Severity, diagnostic.Id, message, relPath, line, column));
                        }
                }
        }

        public (string RelPath, int Line, int Column) GetDiagnosticLocation(string projectName, Diagnostic diagnostic)
        {
                if (!diagnostic.Location.IsInSource || diagnostic.Location.SourceTree is null)
                {
                        return (projectName, 0, 0);
                }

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
                        {
                                continue;
                        }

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
                {
                        return Host.ToRepoRelativePath(fromCwd);
                }

                return RoslynWorkspaceHost.TrimLeadingDotSlash(filter.Replace('\\', '/'));
        }

        public static List<ISymbol> ResolveSymbols(
                string query,
                IReadOnlyList<LoadedProject> projects,
                bool typesOnly
        )
        {
                string[] querySegments = SplitQuerySegments(query);
                if (querySegments.Length == 0)
                {
                        return new List<ISymbol>();
                }

                var matches = new List<ISymbol>();
                var seen = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
                foreach (LoadedProject project in projects)
                {
                        CollectMatchingSymbolsInNamespace(
                                project.Compilation.Assembly.GlobalNamespace,
                                querySegments,
                                typesOnly,
                                matches,
                                seen
                        );
                }

                return matches
                        .OrderBy(s => s is INamedTypeSymbol ? 0 : 1)
                        .ThenBy(s => CompactFormatter.FormatSymbolSignature(s), StringComparer.Ordinal)
                        .ToList();
        }

        public static void CollectMatchingSymbolsInNamespace(
                INamespaceSymbol namespaceSymbol,
                string[] querySegments,
                bool typesOnly,
                List<ISymbol> matches,
                HashSet<ISymbol> seen
        )
        {
                foreach (INamedTypeSymbol type in namespaceSymbol.GetTypeMembers())
                {
                        CollectMatchingSymbolsInType(type, querySegments, typesOnly, matches, seen);
                }

                foreach (INamespaceSymbol childNamespace in namespaceSymbol.GetNamespaceMembers())
                {
                        CollectMatchingSymbolsInNamespace(childNamespace, querySegments, typesOnly, matches, seen);
                }
        }

        public static void CollectMatchingSymbolsInType(
                INamedTypeSymbol type,
                string[] querySegments,
                bool typesOnly,
                List<ISymbol> matches,
                HashSet<ISymbol> seen
        )
        {
                TryAddMatchingSymbol(type, querySegments, matches, seen);
                foreach (INamedTypeSymbol nestedType in type.GetTypeMembers())
                {
                        CollectMatchingSymbolsInType(nestedType, querySegments, typesOnly, matches, seen);
                }

                if (typesOnly)
                {
                        return;
                }

                foreach (ISymbol member in type.GetMembers())
                {
                        if (IsQueryableMember(member))
                        {
                                TryAddMatchingSymbol(member, querySegments, matches, seen);
                        }
                }
        }

        public static void TryAddMatchingSymbol(
                ISymbol symbol,
                string[] querySegments,
                List<ISymbol> matches,
                HashSet<ISymbol> seen
        )
        {
                if (symbol.IsImplicitlyDeclared || !MatchesSymbolQuery(symbol, querySegments))
                {
                        return;
                }

                ISymbol normalized = NormalizeSymbol(symbol);
                if (seen.Add(normalized))
                {
                        matches.Add(normalized);
                }
        }

        public static bool IsQueryableMember(ISymbol member)
        {
                if (member.IsImplicitlyDeclared || member is INamedTypeSymbol)
                {
                        return false;
                }

                if (member is IMethodSymbol method)
                {
                        return method.MethodKind is MethodKind.Ordinary
                                or MethodKind.Constructor
                                or MethodKind.UserDefinedOperator;
                }

                return member is IPropertySymbol or IFieldSymbol or IEventSymbol;
        }

        public static bool ShouldIncludePublicMember(ISymbol member, MemberKindFilter kindFilter)
        {
                if (member.DeclaredAccessibility != Accessibility.Public || !IsQueryableMember(member))
                {
                        return false;
                }

                return kindFilter switch
                {
                        MemberKindFilter.Method => member is IMethodSymbol,
                        MemberKindFilter.Field => member is IFieldSymbol,
                        MemberKindFilter.Prop => member is IPropertySymbol,
                        _ => true,
                };
        }

        public static bool MatchesSymbolQuery(ISymbol symbol, string[] querySegments)
        {
                List<string> symbolSegments = BuildSymbolSegments(symbol);
                if (querySegments.Length > symbolSegments.Count)
                {
                        return false;
                }

                int offset = symbolSegments.Count - querySegments.Length;
                for (int i = 0; i < querySegments.Length; ++i)
                {
                        if (!string.Equals(symbolSegments[offset + i], querySegments[i], StringComparison.Ordinal))
                        {
                                return false;
                        }
                }

                return true;
        }

        public static List<string> BuildSymbolSegments(ISymbol symbol)
        {
                var reversed = new List<string>();
                ISymbol? current = symbol;
                while (current is not null)
                {
                        if (current is INamespaceSymbol ns && ns.IsGlobalNamespace)
                        {
                                break;
                        }

                        reversed.Add(current.Name);
                        current = current.ContainingSymbol;
                }

                reversed.Reverse();
                return reversed;
        }

        public static string[] SplitQuerySegments(string query)
        {
                string trimmed = query.Trim();
                if (trimmed.Length == 0)
                {
                        return Array.Empty<string>();
                }

                string[] parts = trimmed.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                for (int i = 0; i < parts.Length; ++i)
                {
                        parts[i] = StripGenericSuffix(parts[i]);
                }

                return parts;
        }

        public static string StripGenericSuffix(string segment)
        {
                int angleIndex = segment.IndexOf('<');
                if (angleIndex > 0)
                {
                        return segment[..angleIndex];
                }

                int tickIndex = segment.IndexOf('`');
                if (tickIndex > 0)
                {
                        return segment[..tickIndex];
                }

                return segment;
        }

        public static ISymbol NormalizeSymbol(ISymbol symbol)
        {
                if (symbol is IMethodSymbol method)
                {
                        IMethodSymbol unwrapped = method.ReducedFrom ?? method;
                        unwrapped = unwrapped.PartialDefinitionPart ?? unwrapped;
                        return unwrapped.OriginalDefinition;
                }

                return symbol.OriginalDefinition;
        }

        public static ISymbol? ResolveReferenceSymbol(
                SimpleNameSyntax name,
                SemanticModel model,
                HashSet<ISymbol> targets
        )
        {
                SymbolInfo info = model.GetSymbolInfo(name);
                if (info.Symbol is not null)
                {
                        return MatchTargetSymbol(name, info.Symbol, targets);
                }

                foreach (ISymbol candidate in info.CandidateSymbols)
                {
                        ISymbol? matched = MatchTargetSymbol(name, candidate, targets);
                        if (matched is not null)
                        {
                                return matched;
                        }
                }

                return null;
        }

        public static ISymbol? MatchTargetSymbol(
                SimpleNameSyntax name,
                ISymbol candidate,
                HashSet<ISymbol> targets
        )
        {
                if (targets.Contains(NormalizeSymbol(candidate)))
                {
                        return candidate;
                }

                if (
                        name.Parent is AttributeSyntax
                        && candidate is IMethodSymbol attrCtor
                        && targets.Contains(NormalizeSymbol(attrCtor.ContainingType))
                )
                {
                        return attrCtor.ContainingType;
                }

                return null;
        }

        public static RefKindFilter ClassifyReferenceKind(SimpleNameSyntax name, ISymbol symbol)
        {
                if (symbol is ITypeSymbol or INamespaceSymbol)
                {
                        return RefKindFilter.Type;
                }

                ExpressionSyntax expr = GetEffectiveExpression(name);
                if (symbol is IMethodSymbol)
                {
                        bool isCall = (expr.Parent is InvocationExpressionSyntax inv && inv.Expression == expr)
                                || name.Parent is AttributeSyntax;
                        return isCall ? RefKindFilter.Call : RefKindFilter.Read;
                }

                return IsWriteAccess(expr) ? RefKindFilter.Write : RefKindFilter.Read;
        }

        public static ExpressionSyntax GetEffectiveExpression(SimpleNameSyntax name)
        {
                if (name.Parent is MemberAccessExpressionSyntax memberAccess && memberAccess.Name == name)
                {
                        return memberAccess;
                }

                if (name.Parent is MemberBindingExpressionSyntax memberBinding && memberBinding.Name == name)
                {
                        return memberBinding;
                }

                return name;
        }

        public static bool IsWriteAccess(ExpressionSyntax expr)
        {
                if (expr.Parent is AssignmentExpressionSyntax assign && assign.Left == expr)
                {
                        return true;
                }

                if (expr.Parent is PrefixUnaryExpressionSyntax prefix)
                {
                        return prefix.Kind() is SyntaxKind.PreIncrementExpression or SyntaxKind.PreDecrementExpression;
                }

                if (expr.Parent is PostfixUnaryExpressionSyntax postfix)
                {
                        return postfix.Kind() is SyntaxKind.PostIncrementExpression or SyntaxKind.PostDecrementExpression;
                }

                if (expr.Parent is ArgumentSyntax arg)
                {
                        return arg.RefKindKeyword.Kind() is SyntaxKind.OutKeyword or SyntaxKind.RefKeyword;
                }

                return false;
        }

        public static IEnumerable<Location> GetSourceLocations(ISymbol symbol)
        {
                if (symbol is IMethodSymbol method && method.PartialImplementationPart is not null)
                {
                        return method.Locations.Concat(method.PartialImplementationPart.Locations)
                                .Where(l => l.IsInSource);
                }

                return symbol.Locations.Where(l => l.IsInSource);
        }

        public static bool IsReportableDiagnostic(Diagnostic diagnostic)
        {
                if (diagnostic.IsSuppressed)
                {
                        return false;
                }

                return diagnostic.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning;
        }

        public static string FormatRefKind(RefKindFilter kind)
        {
                return kind switch
                {
                        RefKindFilter.Call => "call",
                        RefKindFilter.Type => "type",
                        RefKindFilter.Read => "read",
                        RefKindFilter.Write => "write",
                        _ => "all",
                };
        }

        public static List<QueryHit> SortHits(List<QueryHit> hits)
        {
                return hits
                        .OrderBy(h => h.FilePath, StringComparer.Ordinal)
                        .ThenBy(h => h.Line)
                        .ThenBy(h => h.Column)
                        .ThenBy(h => h.Label, StringComparer.Ordinal)
                        .ToList();
        }
}
