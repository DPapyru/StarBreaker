#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace StarBreaker.Tools.SbCli;

public sealed record QueryHit(
        string Category,
        string Label,
        string FilePath,
        int Line,
        int Column,
        string Snippet
);

public sealed record DiagnosticHit(
        DiagnosticSeverity Severity,
        string Id,
        string Message,
        string FilePath,
        int Line,
        int Column
);

public static class CompactFormatter
{
        public const int DefaultLimit = 30;
        public const int MaxSnippetLength = 100;
        public const int MaxOverflowFilesListed = 8;

        public static readonly SymbolDisplayFormat MemberSignatureFormat = new(
                globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
                typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
                genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
                memberOptions: SymbolDisplayMemberOptions.IncludeContainingType
                        | SymbolDisplayMemberOptions.IncludeType
                        | SymbolDisplayMemberOptions.IncludeParameters,
                parameterOptions: SymbolDisplayParameterOptions.IncludeParamsRefOut
                        | SymbolDisplayParameterOptions.IncludeType
                        | SymbolDisplayParameterOptions.IncludeName
                        | SymbolDisplayParameterOptions.IncludeDefaultValue,
                miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes
                        | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier
        );

        public static readonly SymbolDisplayFormat TypeSignatureFormat = new(
                globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
                typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
                genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
                miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes
                        | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier
        );

        public static readonly SymbolDisplayFormat ShortTypeFormat = new(
                globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
                typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
                genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
                miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes
                        | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier
        );

        public static string FormatHits(IReadOnlyList<QueryHit> hits, int limit)
        {
                ArgumentNullException.ThrowIfNull(hits);
                if (hits.Count == 0)
                {
                        return string.Empty;
                }

                var builder = new StringBuilder();
                int take = Math.Min(limit, hits.Count);
                for (int i = 0; i < take; ++i)
                {
                        builder.AppendLine(FormatHitLine(hits[i]));
                }

                if (hits.Count > limit)
                {
                        IEnumerable<string> remainingPaths = hits.Skip(limit).Select(h => h.FilePath);
                        builder.AppendLine(FormatOverflowSummary(remainingPaths, hits.Count - limit, limit));
                }

                return builder.ToString();
        }

        public static string FormatHitLine(QueryHit hit)
        {
                ArgumentNullException.ThrowIfNull(hit);
                string location = string.Create(
                        CultureInfo.InvariantCulture,
                        $"{hit.FilePath}:{hit.Line}"
                );
                if (string.IsNullOrEmpty(hit.Snippet))
                {
                        return $"{hit.Category} {hit.Label} @ {location}";
                }

                return $"{hit.Category} {hit.Label} @ {location} | {hit.Snippet}";
        }

        public static string FormatDiagnostics(IReadOnlyList<DiagnosticHit> diagnostics, int limit)
        {
                ArgumentNullException.ThrowIfNull(diagnostics);
                if (diagnostics.Count == 0)
                {
                        return string.Empty;
                }

                var builder = new StringBuilder();
                int take = Math.Min(limit, diagnostics.Count);
                for (int i = 0; i < take; ++i)
                {
                        DiagnosticHit diag = diagnostics[i];
                        builder.AppendLine(
                                string.Create(
                                        CultureInfo.InvariantCulture,
                                        $"{diag.FilePath}:{diag.Line} [{diag.Id}] {diag.Message}"
                                )
                        );
                }

                if (diagnostics.Count > limit)
                {
                        IEnumerable<string> remainingPaths = diagnostics.Skip(limit).Select(d => d.FilePath);
                        builder.AppendLine(FormatOverflowSummary(remainingPaths, diagnostics.Count - limit, limit));
                }

                return builder.ToString();
        }

        public static string FormatOverflowSummary(IEnumerable<string> remainingPaths, int remainingCount, int limit)
        {
                List<(string FilePath, int Count)> grouped = remainingPaths
                        .GroupBy(p => p, StringComparer.Ordinal)
                        .Select(g => (FilePath: g.Key, Count: g.Count()))
                        .OrderByDescending(x => x.Count)
                        .ThenBy(x => x.FilePath, StringComparer.Ordinal)
                        .ToList();

                int shownFiles = Math.Min(MaxOverflowFilesListed, grouped.Count);
                var parts = new List<string>(shownFiles + 1);
                for (int i = 0; i < shownFiles; ++i)
                {
                        parts.Add(
                                string.Create(
                                        CultureInfo.InvariantCulture,
                                        $"{grouped[i].FilePath} (+{grouped[i].Count})"
                                )
                        );
                }

                if (grouped.Count > shownFiles)
                {
                        parts.Add(
                                string.Create(
                                        CultureInfo.InvariantCulture,
                                        $"and {grouped.Count - shownFiles} other files"
                                )
                        );
                }

                return string.Create(
                        CultureInfo.InvariantCulture,
                        $"... +{remainingCount} more (limit {limit}): {string.Join(", ", parts)}"
                );
        }

        public static string FormatSymbolSignature(ISymbol symbol)
        {
                ArgumentNullException.ThrowIfNull(symbol);
                if (symbol is INamedTypeSymbol)
                {
                        return symbol.ToDisplayString(TypeSignatureFormat);
                }

                return symbol.ToDisplayString(MemberSignatureFormat);
        }

        public static string FormatShortType(ITypeSymbol type)
        {
                ArgumentNullException.ThrowIfNull(type);
                return type.ToDisplayString(ShortTypeFormat);
        }

        public static string GetSymbolKindLabel(ISymbol symbol)
        {
                ArgumentNullException.ThrowIfNull(symbol);
                if (symbol is INamedTypeSymbol namedType)
                {
                        return GetNamedTypeKindLabel(namedType);
                }

                if (symbol is IMethodSymbol method)
                {
                        return method.MethodKind == MethodKind.Constructor ? "ctor" : "method";
                }

                return symbol switch
                {
                        IPropertySymbol => "prop",
                        IFieldSymbol field when field.IsConst => "const",
                        IFieldSymbol => "field",
                        IEventSymbol => "event",
                        _ => "symbol",
                };
        }

        public static string GetNamedTypeKindLabel(INamedTypeSymbol namedType)
        {
                if (namedType.IsRecord)
                {
                        return namedType.TypeKind == TypeKind.Struct ? "record struct" : "record";
                }

                return namedType.TypeKind switch
                {
                        TypeKind.Class => "class",
                        TypeKind.Struct => "struct",
                        TypeKind.Interface => "interface",
                        TypeKind.Enum => "enum",
                        TypeKind.Delegate => "delegate",
                        _ => "type",
                };
        }

        public static string ExtractLineSnippet(SyntaxTree tree, int zeroBasedLine)
        {
                ArgumentNullException.ThrowIfNull(tree);
                SourceText text = tree.GetText();
                if ((uint)zeroBasedLine >= (uint)text.Lines.Count)
                {
                        return string.Empty;
                }

                string raw = text.Lines[zeroBasedLine].ToString();
                string collapsed = CollapseWhitespace(raw);
                if (collapsed.Length <= MaxSnippetLength)
                {
                        return collapsed;
                }

                return string.Concat(collapsed.AsSpan(0, MaxSnippetLength - 3), "...");
        }

        public static string CollapseWhitespace(string input)
        {
                if (string.IsNullOrWhiteSpace(input))
                {
                        return string.Empty;
                }

                var builder = new StringBuilder(input.Length);
                bool previousWasSpace = false;
                foreach (char ch in input.Trim())
                {
                        if (char.IsWhiteSpace(ch))
                        {
                                if (!previousWasSpace)
                                {
                                        builder.Append(' ');
                                        previousWasSpace = true;
                                }

                                continue;
                        }

                        builder.Append(ch);
                        previousWasSpace = false;
                }

                return builder.ToString();
        }
}
