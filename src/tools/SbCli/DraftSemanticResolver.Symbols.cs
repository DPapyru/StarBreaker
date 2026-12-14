#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace StarBreaker.Tools.SbCli;

public sealed record SyntaxSymbolEntry(
        MemberDeclarationSyntax Node,
        string Kind,
        string Signature,
        List<string> Segments,
        List<SymbolParamSpec>? Parameters,
        bool IsType,
        bool IsConstructor,
        bool IsMultiVariableField,
        int StartLine,
        int EndLine
);

public static partial class DraftSemanticResolver
{
        public static List<SyntaxSymbolEntry> CollectSyntaxSymbols(SyntaxNode root, SourceText sourceText)
        {
                var entries = new List<SyntaxSymbolEntry>();
                foreach (MemberDeclarationSyntax member in root.DescendantNodes().OfType<MemberDeclarationSyntax>())
                {
                        AddSyntaxSymbolEntries(member, sourceText, entries);
                }

                return entries;
        }

        public static void AddSyntaxSymbolEntries(
                MemberDeclarationSyntax member,
                SourceText sourceText,
                List<SyntaxSymbolEntry> entries
        )
        {
                if (member is BaseTypeDeclarationSyntax typeDecl)
                {
                        entries.Add(CreateTypeSymbolEntry(typeDecl, sourceText));
                        return;
                }

                if (member is BaseFieldDeclarationSyntax fieldDecl)
                {
                        AddFieldSymbolEntries(fieldDecl, sourceText, entries);
                        return;
                }

                SyntaxSymbolEntry? entry = TryCreateMemberSymbolEntry(member, sourceText);
                if (entry is not null)
                        entries.Add(entry);
        }

        public static SyntaxSymbolEntry CreateTypeSymbolEntry(BaseTypeDeclarationSyntax typeDecl, SourceText sourceText)
        {
                List<string> segments = BuildAstSegments(typeDecl, typeDecl.Identifier.Text);
                (int start, int end) = GetDeclarationLineRange(typeDecl, sourceText);
                string kind = GetSyntaxTypeKindLabel(typeDecl);
                return new SyntaxSymbolEntry(
                        typeDecl,
                        kind,
                        string.Join('.', segments),
                        segments,
                        null,
                        IsType: true,
                        IsConstructor: false,
                        IsMultiVariableField: false,
                        start,
                        end
                );
        }

        public static void AddFieldSymbolEntries(
                BaseFieldDeclarationSyntax fieldDecl,
                SourceText sourceText,
                List<SyntaxSymbolEntry> entries
        )
        {
                (int start, int end) = GetDeclarationLineRange(fieldDecl, sourceText);
                bool multi = fieldDecl.Declaration.Variables.Count > 1;
                string kind = fieldDecl.Modifiers.Any(SyntaxKind.ConstKeyword) ? "const" : "field";
                string typeText = fieldDecl.Declaration.Type.ToString();
                foreach (VariableDeclaratorSyntax variable in fieldDecl.Declaration.Variables)
                {
                        List<string> segments = BuildAstSegments(fieldDecl, variable.Identifier.Text);
                        string ownerPrefix = segments.Count > 1 ? $"{segments[^2]}." : string.Empty;
                        entries.Add(
                                new SyntaxSymbolEntry(
                                        fieldDecl,
                                        kind,
                                        $"{typeText} {ownerPrefix}{variable.Identifier.Text}",
                                        segments,
                                        null,
                                        IsType: false,
                                        IsConstructor: false,
                                        IsMultiVariableField: multi,
                                        start,
                                        end
                                )
                        );
                }
        }

        public static SyntaxSymbolEntry? TryCreateMemberSymbolEntry(MemberDeclarationSyntax member, SourceText sourceText)
        {
                (int start, int end) = GetDeclarationLineRange(member, sourceText);
                if (member is MethodDeclarationSyntax method)
                {
                        List<string> segments = BuildAstSegments(method, method.Identifier.Text);
                        string owner = segments.Count > 1 ? $"{segments[^2]}." : string.Empty;
                        return new SyntaxSymbolEntry(
                                method,
                                "method",
                                $"{method.ReturnType} {owner}{method.Identifier.Text}{method.ParameterList}",
                                segments,
                                SymbolSpecParser.FromSyntaxParameters(method.ParameterList),
                                false,
                                false,
                                false,
                                start,
                                end
                        );
                }

                if (member is ConstructorDeclarationSyntax ctor)
                {
                        List<string> segments = BuildAstSegments(ctor, "#ctor");
                        string owner = segments.Count > 1 ? $"{segments[^2]}." : string.Empty;
                        return new SyntaxSymbolEntry(
                                ctor,
                                "ctor",
                                $"{owner}{ctor.Identifier.Text}{ctor.ParameterList}",
                                segments,
                                SymbolSpecParser.FromSyntaxParameters(ctor.ParameterList),
                                false,
                                true,
                                false,
                                start,
                                end
                        );
                }

                return TryCreateSecondaryMemberSymbolEntry(member, start, end);
        }

        public static SyntaxSymbolEntry? TryCreateSecondaryMemberSymbolEntry(
                MemberDeclarationSyntax member,
                int start,
                int end
        )
        {
                if (member is PropertyDeclarationSyntax prop)
                {
                        List<string> segments = BuildAstSegments(prop, prop.Identifier.Text);
                        string owner = segments.Count > 1 ? $"{segments[^2]}." : string.Empty;
                        return new SyntaxSymbolEntry(prop, "prop", $"{prop.Type} {owner}{prop.Identifier.Text}", segments, null, false, false, false, start, end);
                }

                if (member is EventDeclarationSyntax evt)
                {
                        List<string> segments = BuildAstSegments(evt, evt.Identifier.Text);
                        string owner = segments.Count > 1 ? $"{segments[^2]}." : string.Empty;
                        return new SyntaxSymbolEntry(evt, "event", $"{evt.Type} {owner}{evt.Identifier.Text}", segments, null, false, false, false, start, end);
                }

                if (member is DelegateDeclarationSyntax del)
                {
                        List<string> segments = BuildAstSegments(del, del.Identifier.Text);
                        return new SyntaxSymbolEntry(del, "delegate", string.Join('.', segments), segments, null, false, false, false, start, end);
                }

                return null;
        }

        public static List<SyntaxSymbolEntry> FilterMatchingSyntaxSymbols(
                IReadOnlyList<SyntaxSymbolEntry> entries,
                ParsedSymbolSpec spec
        )
        {
                var matches = new List<SyntaxSymbolEntry>();
                foreach (SyntaxSymbolEntry entry in entries)
                {
                        if (MatchesSyntaxSymbolEntry(entry, spec))
                                matches.Add(entry);
                }

                return matches;
        }

        public static bool MatchesSyntaxSymbolEntry(SyntaxSymbolEntry entry, ParsedSymbolSpec spec)
        {
                if (entry.IsConstructor)
                        return MatchesSyntaxConstructor(entry, spec);

                if (spec.TargetsConstructor)
                        return false;

                if (!SymbolSpecParser.MatchesNameSegments(entry.Segments, spec.NameSegments))
                        return false;

                if (spec.Parameters is null)
                        return true;

                return entry.Parameters is not null && SymbolSpecParser.MatchesParameters(entry.Parameters, spec.Parameters);
        }

        public static bool MatchesSyntaxConstructor(SyntaxSymbolEntry entry, ParsedSymbolSpec spec)
        {
                if (spec.Parameters is null && !spec.TargetsConstructor)
                        return false;

                List<string> ownerSegments = entry.Segments.Take(entry.Segments.Count - 1).ToList();
                if (!SymbolQueryEngine.MatchesConstructorSegments(ownerSegments, spec.NameSegments, spec.TargetsConstructor))
                        return false;

                if (spec.Parameters is null)
                        return true;

                return entry.Parameters is not null && SymbolSpecParser.MatchesParameters(entry.Parameters, spec.Parameters);
        }

        public static List<string> BuildAstSegments(SyntaxNode node, string leafName)
        {
                var reversed = new List<string> { leafName };
                for (SyntaxNode? current = node.Parent; current is not null; current = current.Parent)
                {
                        if (current is BaseTypeDeclarationSyntax parentType)
                                reversed.Add(parentType.Identifier.Text);
                        else if (current is BaseNamespaceDeclarationSyntax ns)
                                AddNamespaceSegmentsReversed(ns.Name.ToString(), reversed);
                }

                reversed.Reverse();
                return reversed;
        }

        public static void AddNamespaceSegmentsReversed(string nsName, List<string> reversed)
        {
                string[] parts = nsName.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                for (int i = parts.Length - 1; i >= 0; --i)
                {
                        reversed.Add(parts[i]);
                }
        }

        public static (int StartLine, int EndLine) GetDeclarationLineRange(SyntaxNode node, SourceText sourceText)
        {
                int start = sourceText.Lines.GetLineFromPosition(node.SpanStart).LineNumber + 1;
                int endPos = Math.Max(node.SpanStart, node.Span.End - 1);
                int end = sourceText.Lines.GetLineFromPosition(endPos).LineNumber + 1;
                return (start, end);
        }

        public static string GetSyntaxTypeKindLabel(BaseTypeDeclarationSyntax typeDecl)
        {
                return typeDecl switch
                {
                        ClassDeclarationSyntax => "class",
                        StructDeclarationSyntax => "struct",
                        InterfaceDeclarationSyntax => "interface",
                        EnumDeclarationSyntax => "enum",
                        RecordDeclarationSyntax r => r.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword) ? "record struct" : "record",
                        _ => "type",
                };
        }

        public static string FormatSymbolNotFound(
                string relPath,
                string rawSymbol,
                IReadOnlyList<SyntaxSymbolEntry> available
        )
        {
                var builder = new StringBuilder();
                builder.Append(CultureInfo.InvariantCulture, $"ERR sym not found in {relPath}: '{rawSymbol}'");
                int hintCount = Math.Min(MaxSymbolHints, available.Count);
                for (int i = 0; i < hintCount; ++i)
                {
                        SyntaxSymbolEntry item = available[i];
                        builder.Append(
                                CultureInfo.InvariantCulture,
                                $"\n  - {item.Kind} {item.Signature} @ {relPath}:{item.StartLine}-{item.EndLine}"
                        );
                }

                return builder.ToString();
        }

        public static string FormatSymbolAmbiguity(
                string relPath,
                string rawSymbol,
                IReadOnlyList<SyntaxSymbolEntry> matches
        )
        {
                var builder = new StringBuilder();
                builder.Append(
                        CultureInfo.InvariantCulture,
                        $"ERR ambiguous sym '{rawSymbol}' in {relPath} ({matches.Count} matches):"
                );
                foreach (SyntaxSymbolEntry item in matches)
                {
                        builder.Append(
                                CultureInfo.InvariantCulture,
                                $"\n  - {item.Kind} {item.Signature} @ {relPath}:{item.StartLine}-{item.EndLine}"
                        );
                }

                return builder.ToString();
        }
}
