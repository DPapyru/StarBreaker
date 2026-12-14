#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace StarBreaker.Tools.SbCli;

public sealed record ShowDeclaration(
        string Kind,
        string Signature,
        string FilePath,
        int StartLine,
        int EndLine,
        List<string> SourceLines
);

public sealed partial class SymbolQueryEngine
{
        public List<ShowDeclaration> QueryShow(string symbolQuery, string? fileFilter, QueryScope scope)
        {
                ArgumentException.ThrowIfNullOrWhiteSpace(symbolQuery);
                ParsedSymbolSpec spec = SymbolSpecParser.Parse(symbolQuery);
                if (spec.NameSegments.Length == 0)
                        return new List<ShowDeclaration>();

                IReadOnlyList<LoadedProject> targetProjects = Host.GetTargetProjects(scope);
                List<ISymbol> symbols = ResolveSymbolsBySpec(spec, targetProjects);
                var declarations = new List<ShowDeclaration>();
                var seen = new HashSet<string>(StringComparer.Ordinal);

                foreach (ISymbol symbol in symbols)
                {
                        CollectShowDeclarations(symbol, fileFilter, declarations, seen);
                }

                return declarations
                        .OrderBy(d => d.FilePath, StringComparer.Ordinal)
                        .ThenBy(d => d.StartLine)
                        .ThenBy(d => d.Signature, StringComparer.Ordinal)
                        .ToList();
        }

        public static List<ISymbol> ResolveSymbolsBySpec(
                ParsedSymbolSpec spec,
                IReadOnlyList<LoadedProject> projects
        )
        {
                var matches = new List<ISymbol>();
                var seen = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
                foreach (LoadedProject project in projects)
                {
                        CollectSpecMatchesInNamespace(project.Compilation.Assembly.GlobalNamespace, spec, matches, seen);
                }

                return matches
                        .OrderBy(s => s is INamedTypeSymbol ? 0 : 1)
                        .ThenBy(s => CompactFormatter.FormatSymbolSignature(s), StringComparer.Ordinal)
                        .ToList();
        }

        public static void CollectSpecMatchesInNamespace(
                INamespaceSymbol namespaceSymbol,
                ParsedSymbolSpec spec,
                List<ISymbol> matches,
                HashSet<ISymbol> seen
        )
        {
                foreach (INamedTypeSymbol type in namespaceSymbol.GetTypeMembers())
                {
                        CollectSpecMatchesInType(type, spec, matches, seen);
                }

                foreach (INamespaceSymbol child in namespaceSymbol.GetNamespaceMembers())
                {
                        CollectSpecMatchesInNamespace(child, spec, matches, seen);
                }
        }

        public static void CollectSpecMatchesInType(
                INamedTypeSymbol type,
                ParsedSymbolSpec spec,
                List<ISymbol> matches,
                HashSet<ISymbol> seen
        )
        {
                if (spec.Parameters is null && !spec.TargetsConstructor)
                        TryAddSpecMatch(type, spec, matches, seen);

                foreach (INamedTypeSymbol nested in type.GetTypeMembers())
                {
                        CollectSpecMatchesInType(nested, spec, matches, seen);
                }

                foreach (ISymbol member in type.GetMembers())
                {
                        if (IsQueryableMember(member))
                                TryAddSpecMatch(member, spec, matches, seen);
                }
        }

        public static void TryAddSpecMatch(
                ISymbol symbol,
                ParsedSymbolSpec spec,
                List<ISymbol> matches,
                HashSet<ISymbol> seen
        )
        {
                if (symbol.IsImplicitlyDeclared || !MatchesSymbolSpec(symbol, spec))
                        return;

                ISymbol normalized = NormalizeSymbol(symbol);
                if (seen.Add(normalized))
                        matches.Add(normalized);
        }

        public static bool MatchesSymbolSpec(ISymbol symbol, ParsedSymbolSpec spec)
        {
                if (symbol is IMethodSymbol method && method.MethodKind == MethodKind.Constructor)
                        return MatchesConstructorSpec(method, spec);

                if (spec.TargetsConstructor)
                        return false;

                List<string> segments = BuildSymbolSegments(symbol);
                if (!SymbolSpecParser.MatchesNameSegments(segments, spec.NameSegments))
                        return false;

                if (spec.Parameters is null)
                        return true;

                return symbol is IMethodSymbol m && SymbolSpecParser.MatchesParameters(SymbolSpecParser.FromMethodSymbol(m), spec.Parameters);
        }

        public static bool MatchesConstructorSpec(IMethodSymbol ctor, ParsedSymbolSpec spec)
        {
                if (spec.Parameters is null && !spec.TargetsConstructor)
                        return false;

                List<string> typeSegments = BuildSymbolSegments(ctor.ContainingType);
                bool nameMatches = MatchesConstructorSegments(typeSegments, spec.NameSegments, spec.TargetsConstructor);
                if (!nameMatches)
                        return false;

                if (spec.Parameters is null)
                        return true;

                return SymbolSpecParser.MatchesParameters(SymbolSpecParser.FromMethodSymbol(ctor), spec.Parameters);
        }

        public static bool MatchesConstructorSegments(
                List<string> typeSegments,
                string[] querySegments,
                bool targetsConstructor
        )
        {
                if (targetsConstructor)
                {
                        var withCtor = new List<string>(typeSegments) { "#ctor" };
                        return SymbolSpecParser.MatchesNameSegments(withCtor, querySegments);
                }

                if (SymbolSpecParser.MatchesNameSegments(typeSegments, querySegments))
                        return true;

                if (typeSegments.Count > 0)
                {
                        var repeated = new List<string>(typeSegments) { typeSegments[^1] };
                        return SymbolSpecParser.MatchesNameSegments(repeated, querySegments);
                }

                return false;
        }

        public void CollectShowDeclarations(
                ISymbol symbol,
                string? fileFilter,
                List<ShowDeclaration> results,
                HashSet<string> seen
        )
        {
                string kind = CompactFormatter.GetSymbolKindLabel(symbol);
                string signature = CompactFormatter.FormatSymbolSignature(symbol);

                foreach (SyntaxReference syntaxRef in GetDeclaringSyntaxReferences(symbol))
                {
                        SyntaxNode node = NormalizeDeclarationNode(syntaxRef.GetSyntax());
                        SyntaxTree tree = node.SyntaxTree;
                        if (!Host.IsWithinRepo(tree.FilePath))
                                continue;

                        string relPath = Host.ToRepoRelativePath(tree.FilePath);
                        if (!MatchesShowFileFilter(relPath, fileFilter))
                                continue;

                        ShowDeclaration decl = BuildShowDeclaration(kind, signature, relPath, tree, node);
                        string key = $"{decl.FilePath}|{decl.StartLine}|{decl.EndLine}|{decl.Signature}";
                        if (seen.Add(key))
                                results.Add(decl);
                }
        }

        public static IEnumerable<SyntaxReference> GetDeclaringSyntaxReferences(ISymbol symbol)
        {
                if (symbol is IMethodSymbol method && method.PartialImplementationPart is not null)
                        return method.DeclaringSyntaxReferences.Concat(method.PartialImplementationPart.DeclaringSyntaxReferences);

                return symbol.DeclaringSyntaxReferences;
        }

        public static SyntaxNode NormalizeDeclarationNode(SyntaxNode node)
        {
                if (node is VariableDeclaratorSyntax declarator && declarator.Parent?.Parent is BaseFieldDeclarationSyntax fieldDecl)
                        return fieldDecl;

                return node;
        }

        public bool MatchesShowFileFilter(string relPath, string? fileFilter)
        {
                if (string.IsNullOrWhiteSpace(fileFilter))
                        return true;

                string normalized = ResolveRelativeFilterPath(fileFilter);
                if (string.Equals(relPath, normalized, StringComparison.OrdinalIgnoreCase))
                        return true;

                return relPath.EndsWith($"/{normalized}", StringComparison.OrdinalIgnoreCase);
        }

        public static ShowDeclaration BuildShowDeclaration(
                string kind,
                string signature,
                string relPath,
                SyntaxTree tree,
                SyntaxNode node
        )
        {
                SourceText text = tree.GetText();
                int startLineIndex = text.Lines.GetLineFromPosition(node.SpanStart).LineNumber;
                int endPosition = Math.Max(node.SpanStart, node.Span.End - 1);
                int endLineIndex = text.Lines.GetLineFromPosition(endPosition).LineNumber;

                var lines = new List<string>(endLineIndex - startLineIndex + 1);
                for (int i = startLineIndex; i <= endLineIndex; ++i)
                {
                        lines.Add(text.Lines[i].ToString());
                }

                return new ShowDeclaration(kind, signature, relPath, startLineIndex + 1, endLineIndex + 1, lines);
        }

        public static string FormatShowResult(
                IReadOnlyList<ShowDeclaration> declarations,
                string symbolQuery,
                int limit,
                bool hasExplicitLimit
        )
        {
                if (declarations.Count == 0)
                        return string.Empty;

                if (declarations.Count == 1)
                        return FormatSingleShowDeclaration(declarations[0], limit, hasExplicitLimit);

                return FormatAmbiguousShowDeclarations(declarations, symbolQuery, limit);
        }

        public static string FormatSingleShowDeclaration(ShowDeclaration decl, int limit, bool hasExplicitLimit)
        {
                var builder = new StringBuilder();
                builder.AppendLine(
                        string.Create(
                                CultureInfo.InvariantCulture,
                                $"SHOW {decl.Kind} {decl.Signature} @ {decl.FilePath}:{decl.StartLine}-{decl.EndLine}"
                        )
                );
                int take = hasExplicitLimit ? Math.Min(limit, decl.SourceLines.Count) : decl.SourceLines.Count;
                for (int i = 0; i < take; ++i)
                {
                        builder.AppendLine(decl.SourceLines[i]);
                }

                if (take < decl.SourceLines.Count)
                {
                        builder.AppendLine(
                                string.Create(
                                        CultureInfo.InvariantCulture,
                                        $"... +{decl.SourceLines.Count - take} more lines (limit {limit})"
                                )
                        );
                }

                return builder.ToString();
        }

        public static string FormatAmbiguousShowDeclarations(
                IReadOnlyList<ShowDeclaration> declarations,
                string symbolQuery,
                int limit
        )
        {
                var builder = new StringBuilder();
                builder.AppendLine(
                        string.Create(
                                CultureInfo.InvariantCulture,
                                $"AMBIGUOUS {declarations.Count} matches for '{symbolQuery}':"
                        )
                );
                int take = Math.Min(limit, declarations.Count);
                for (int i = 0; i < take; ++i)
                {
                        ShowDeclaration decl = declarations[i];
                        builder.AppendLine(
                                string.Create(
                                        CultureInfo.InvariantCulture,
                                        $"CAND {decl.Kind} {decl.Signature} @ {decl.FilePath}:{decl.StartLine}-{decl.EndLine}"
                                )
                        );
                }

                if (declarations.Count > limit)
                {
                        IEnumerable<string> remainingPaths = declarations.Skip(limit).Select(d => d.FilePath);
                        builder.AppendLine(CompactFormatter.FormatOverflowSummary(remainingPaths, declarations.Count - limit, limit));
                }

                return builder.ToString();
        }
}
