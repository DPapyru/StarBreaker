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

public static partial class DraftSemanticResolver
{
        public static List<ResolvedTextEdit> ResolveDraftOperations(
                ParsedDraft draft,
                string normalizedText,
                IReadOnlyList<string> sourceLines,
                List<string> errors
        )
        {
                var sourceText = SourceText.From(normalizedText);
                SyntaxNode? syntaxRoot = null;
                var resolved = new List<ResolvedTextEdit>(draft.Operations.Count);

                foreach (DraftOperation op in draft.Operations)
                {
                        ResolvedTextEdit? edit = ResolveSingleOperation(
                                draft,
                                op,
                                sourceText,
                                sourceLines,
                                ref syntaxRoot,
                                errors
                        );
                        if (edit is not null)
                                resolved.Add(edit);
                }

                ValidateNoOverlappingEdits(draft.TargetRelativePath, resolved, errors);
                return resolved;
        }

        public static ResolvedTextEdit? ResolveSingleOperation(
                ParsedDraft draft,
                DraftOperation op,
                SourceText sourceText,
                IReadOnlyList<string> sourceLines,
                ref SyntaxNode? syntaxRoot,
                List<string> errors
        )
        {
                if (op.TargetMode == DraftTargetMode.Line)
                        return ResolveLineOperation(draft, op, sourceText, sourceLines, errors);

                if (op.TargetMode == DraftTargetMode.Symbol)
                {
                        syntaxRoot ??= ParseSyntaxRoot(sourceText, draft.TargetFullPath);
                        return ResolveSymbolOperation(draft, op, sourceText, syntaxRoot, errors);
                }

                if (op.TargetSymbol is not null)
                        syntaxRoot ??= ParseSyntaxRoot(sourceText, draft.TargetFullPath);

                return ResolveMatchOperation(draft, op, sourceText, sourceLines, syntaxRoot, errors);
        }

        public static SyntaxNode ParseSyntaxRoot(SourceText sourceText, string filePath) =>
                CSharpSyntaxTree.ParseText(sourceText, path: filePath).GetRoot();

        public static ResolvedTextEdit? ResolveLineOperation(
                ParsedDraft draft,
                DraftOperation op,
                SourceText sourceText,
                IReadOnlyList<string> sourceLines,
                List<string> errors
        )
        {
                int before = errors.Count;
                DraftEditApplier.ValidateOperationBoundsAndAnchor(draft, op, sourceLines, errors);
                if (errors.Count > before)
                        return null;

                string blockText = FormatBlockLines(op.Lines);
                string label = string.Create(CultureInfo.InvariantCulture, $"line {op.StartLine}-{op.EndLine}");
                if (op.Kind == DraftOpKind.AppendAfter)
                {
                        int pos = op.StartLine == 0 ? 0 : sourceText.Lines[op.StartLine - 1].EndIncludingLineBreak;
                        return new ResolvedTextEdit(pos, pos, blockText, op.Kind, label);
                }

                if (op.Kind == DraftOpKind.InsertBefore)
                {
                        int pos = sourceText.Lines[op.StartLine - 1].Start;
                        return new ResolvedTextEdit(pos, pos, blockText, op.Kind, label);
                }

                int start = sourceText.Lines[op.StartLine - 1].Start;
                int end = sourceText.Lines[op.EndLine - 1].EndIncludingLineBreak;
                string replacement = op.Kind == DraftOpKind.ReplaceRange ? blockText : string.Empty;
                return new ResolvedTextEdit(start, end, replacement, op.Kind, label);
        }

        public static ResolvedTextEdit? ResolveSymbolOperation(
                ParsedDraft draft,
                DraftOperation op,
                SourceText sourceText,
                SyntaxNode syntaxRoot,
                List<string> errors
        )
        {
                SyntaxSymbolEntry? entry = ResolveUniqueSymbol(
                        draft.TargetRelativePath,
                        op.TargetSymbol ?? string.Empty,
                        sourceText,
                        syntaxRoot,
                        errors
                );
                if (entry is null)
                        return null;

                if (entry.IsMultiVariableField && op.Kind is DraftOpKind.ReplaceRange or DraftOpKind.DeleteRange)
                {
                        errors.Add(
                                $"ERR sym '{op.TargetSymbol}' in {draft.TargetRelativePath} is part of a multi-variable field declaration; use match or line edit"
                        );
                        return null;
                }

                return BuildSymbolTextEdit(entry, op, sourceText, errors, draft.TargetRelativePath);
        }

        public static SyntaxSymbolEntry? ResolveUniqueSymbol(
                string targetRelativePath,
                string rawSymbol,
                SourceText sourceText,
                SyntaxNode syntaxRoot,
                List<string> errors
        )
        {
                ParsedSymbolSpec spec = SymbolSpecParser.Parse(rawSymbol);
                List<SyntaxSymbolEntry> allEntries = CollectSyntaxSymbols(syntaxRoot, sourceText);
                List<SyntaxSymbolEntry> matches = FilterMatchingSyntaxSymbols(allEntries, spec);

                if (matches.Count == 1)
                        return matches[0];

                if (matches.Count == 0)
                {
                        errors.Add(FormatSymbolNotFound(targetRelativePath, rawSymbol, allEntries));
                        return null;
                }

                errors.Add(FormatSymbolAmbiguity(targetRelativePath, rawSymbol, matches));
                return null;
        }

        public static ResolvedTextEdit? BuildSymbolTextEdit(
                SyntaxSymbolEntry entry,
                DraftOperation op,
                SourceText sourceText,
                List<string> errors,
                string relPath
        )
        {
                string label = $"sym {op.TargetSymbol} (line {entry.StartLine}-{entry.EndLine})";
                if (op.Kind == DraftOpKind.ReplaceRange)
                        return BuildSymbolReplaceEdit(entry, op.Lines, sourceText, label);

                if (op.Kind == DraftOpKind.DeleteRange)
                        return BuildSymbolDeleteEdit(entry, sourceText, label);

                if (entry.IsType && TryGetTypeBraces(entry.Node, out SyntaxToken openBrace, out SyntaxToken closeBrace))
                        return BuildTypeBodyInsertEdit(entry, op, openBrace, closeBrace, sourceText, label);

                if (entry.IsType)
                {
                        errors.Add($"ERR sym '{op.TargetSymbol}' in {relPath} has no type body braces for insertion");
                        return null;
                }

                return BuildMemberRelativeInsertEdit(entry, op, sourceText, label);
        }

        public static ResolvedTextEdit BuildSymbolReplaceEdit(
                SyntaxSymbolEntry entry,
                IReadOnlyList<string> draftLines,
                SourceText sourceText,
                string label
        )
        {
                TextLine startLine = sourceText.Lines[entry.StartLine - 1];
                TextLine endLine = sourceText.Lines[entry.EndLine - 1];
                string targetIndent = GetLeadingSpaces(startLine.ToString());
                List<string> indented = ReindentUnindentedLines(draftLines, targetIndent);
                return new ResolvedTextEdit(
                        startLine.Start,
                        endLine.EndIncludingLineBreak,
                        FormatBlockLines(indented),
                        DraftOpKind.ReplaceRange,
                        label
                );
        }

        public static ResolvedTextEdit BuildSymbolDeleteEdit(
                SyntaxSymbolEntry entry,
                SourceText sourceText,
                string label
        )
        {
                TextLine startLine = sourceText.Lines[entry.StartLine - 1];
                TextLine endLine = sourceText.Lines[entry.EndLine - 1];
                int deleteEnd = endLine.EndIncludingLineBreak;

                if (entry.EndLine < sourceText.Lines.Count)
                {
                        TextLine nextLine = sourceText.Lines[entry.EndLine];
                        if (nextLine.Span.Length == 0 || string.IsNullOrWhiteSpace(nextLine.ToString()))
                                deleteEnd = nextLine.EndIncludingLineBreak;
                }

                return new ResolvedTextEdit(startLine.Start, deleteEnd, string.Empty, DraftOpKind.DeleteRange, label);
        }

        public static ResolvedTextEdit BuildTypeBodyInsertEdit(
                SyntaxSymbolEntry entry,
                DraftOperation op,
                SyntaxToken openBrace,
                SyntaxToken closeBrace,
                SourceText sourceText,
                string label
        )
        {
                TextLine typeStartLine = sourceText.Lines[entry.StartLine - 1];
                string memberIndent = GetLeadingSpaces(typeStartLine.ToString()) + "        ";
                List<string> indented = ReindentUnindentedLines(op.Lines, memberIndent);
                bool hasMembers = HasTypeBodyMembers(entry.Node);

                if (op.Kind == DraftOpKind.AppendAfter)
                {
                        TextLine closeLine = sourceText.Lines.GetLineFromPosition(closeBrace.SpanStart);
                        string text = FormatBlockLines(indented);
                        if (hasMembers && NeedsLeadingBlankLine(sourceText, closeLine.LineNumber - 1, indented))
                                text = "\n" + text;

                        return new ResolvedTextEdit(closeLine.Start, closeLine.Start, text, DraftOpKind.AppendAfter, label);
                }

                TextLine openLine = sourceText.Lines.GetLineFromPosition(openBrace.SpanStart);
                string insertText = FormatBlockLines(indented);
                if (hasMembers && NeedsTrailingBlankLine(sourceText, openLine.LineNumber + 1, indented, isSingleLineField: false))
                        insertText += "\n";

                return new ResolvedTextEdit(
                        openLine.EndIncludingLineBreak,
                        openLine.EndIncludingLineBreak,
                        insertText,
                        DraftOpKind.InsertBefore,
                        label
                );
        }

        public static ResolvedTextEdit BuildMemberRelativeInsertEdit(
                SyntaxSymbolEntry entry,
                DraftOperation op,
                SourceText sourceText,
                string label
        )
        {
                TextLine startLine = sourceText.Lines[entry.StartLine - 1];
                TextLine endLine = sourceText.Lines[entry.EndLine - 1];
                string targetIndent = GetLeadingSpaces(startLine.ToString());
                List<string> indented = ReindentUnindentedLines(op.Lines, targetIndent);
                bool isSingleField = entry.Node is BaseFieldDeclarationSyntax && entry.StartLine == entry.EndLine;
                string blockText = FormatBlockLines(indented);

                if (op.Kind == DraftOpKind.AppendAfter)
                {
                        if (!isSingleField && indented.Count > 0 && !string.IsNullOrWhiteSpace(indented[0]))
                                blockText = "\n" + blockText;

                        return new ResolvedTextEdit(
                                endLine.EndIncludingLineBreak,
                                endLine.EndIncludingLineBreak,
                                blockText,
                                DraftOpKind.AppendAfter,
                                label
                        );
                }

                if (NeedsTrailingBlankLine(sourceText, entry.StartLine - 1, indented, isSingleField))
                        blockText += "\n";

                return new ResolvedTextEdit(startLine.Start, startLine.Start, blockText, DraftOpKind.InsertBefore, label);
        }

        public static bool NeedsLeadingBlankLine(SourceText sourceText, int previousLineIndex, IReadOnlyList<string> lines)
        {
                if (lines.Count == 0 || string.IsNullOrWhiteSpace(lines[0]))
                        return false;

                if (previousLineIndex < 0 || previousLineIndex >= sourceText.Lines.Count)
                        return false;

                string prev = sourceText.Lines[previousLineIndex].ToString().Trim();
                return prev.Length > 0 && !prev.EndsWith('{');
        }

        public static bool NeedsTrailingBlankLine(
                SourceText sourceText,
                int nextLineIndex,
                IReadOnlyList<string> lines,
                bool isSingleLineField
        )
        {
                if (lines.Count == 0 || string.IsNullOrWhiteSpace(lines[^1]))
                        return false;

                if (isSingleLineField && lines.Count == 1)
                        return false;

                if (nextLineIndex < 0 || nextLineIndex >= sourceText.Lines.Count)
                        return false;

                string next = sourceText.Lines[nextLineIndex].ToString().Trim();
                return next.Length > 0 && !next.StartsWith('}');
        }

        public static bool TryGetTypeBraces(
                MemberDeclarationSyntax node,
                out SyntaxToken openBrace,
                out SyntaxToken closeBrace
        )
        {
                if (node is TypeDeclarationSyntax typeDecl && !typeDecl.OpenBraceToken.IsMissing && !typeDecl.CloseBraceToken.IsMissing)
                {
                        openBrace = typeDecl.OpenBraceToken;
                        closeBrace = typeDecl.CloseBraceToken;
                        return true;
                }

                if (node is EnumDeclarationSyntax enumDecl && !enumDecl.OpenBraceToken.IsMissing && !enumDecl.CloseBraceToken.IsMissing)
                {
                        openBrace = enumDecl.OpenBraceToken;
                        closeBrace = enumDecl.CloseBraceToken;
                        return true;
                }

                openBrace = default;
                closeBrace = default;
                return false;
        }

        public static bool HasTypeBodyMembers(MemberDeclarationSyntax node)
        {
                if (node is TypeDeclarationSyntax typeDecl)
                        return typeDecl.Members.Count > 0;

                if (node is EnumDeclarationSyntax enumDecl)
                        return enumDecl.Members.Count > 0;

                return false;
        }

        public static void ValidateNoOverlappingEdits(
                string targetRelativePath,
                IReadOnlyList<ResolvedTextEdit> edits,
                List<string> errors
        )
        {
                for (int i = 0; i < edits.Count; ++i)
                {
                        for (int j = i + 1; j < edits.Count; ++j)
                        {
                                if (EditsOverlap(edits[i], edits[j]))
                                {
                                        errors.Add(
                                                $"ERR overlapping edits in {targetRelativePath}: {edits[i].Description} and {edits[j].Description}"
                                        );
                                }
                        }
                }
        }

        public static bool EditsOverlap(ResolvedTextEdit first, ResolvedTextEdit second)
        {
                bool firstRange = first.Start < first.End;
                bool secondRange = second.Start < second.End;
                if (firstRange && secondRange)
                        return first.Start < second.End && second.Start < first.End;

                if (firstRange)
                        return PointOverlapsRange(second, first);

                if (secondRange)
                        return PointOverlapsRange(first, second);

                return first.Start == second.Start && first.Kind == second.Kind;
        }

        public static bool PointOverlapsRange(ResolvedTextEdit point, ResolvedTextEdit range)
        {
                if (point.Start > range.Start && point.Start < range.End)
                        return true;

                if (point.Start == range.Start && point.Kind == DraftOpKind.InsertBefore)
                        return true;

                return point.Start == range.End && point.Kind == DraftOpKind.AppendAfter;
        }

        public static string ApplyResolvedEdits(string preEditText, IReadOnlyList<ResolvedTextEdit> edits)
        {
                List<ResolvedTextEdit> ordered = edits
                        .OrderByDescending(e => e.Start)
                        .ThenBy(GetSameOffsetApplyPriority)
                        .ToList();

                var builder = new StringBuilder(preEditText);
                foreach (ResolvedTextEdit edit in ordered)
                {
                        if (edit.End > edit.Start)
                                builder.Remove(edit.Start, edit.End - edit.Start);

                        if (edit.Replacement.Length > 0)
                                builder.Insert(edit.Start, edit.Replacement);
                }

                string result = builder.ToString();
                if (result.Length > 0 && !result.EndsWith('\n'))
                        result += "\n";

                return result;
        }

        public static int GetSameOffsetApplyPriority(ResolvedTextEdit edit)
        {
                if (edit.End > edit.Start)
                        return 0;

                return edit.Kind == DraftOpKind.InsertBefore ? 1 : 2;
        }

        public static string FormatBlockLines(IReadOnlyList<string> lines)
        {
                if (lines.Count == 0)
                        return string.Empty;

                return string.Join('\n', lines) + "\n";
        }

        public static List<string> ReindentUnindentedLines(IReadOnlyList<string> lines, string targetIndent)
        {
                if (lines.Count == 0 || targetIndent.Length == 0)
                        return new List<string>(lines);

                int minIndent = GetMinimumNonBlankIndent(lines);
                if (minIndent != 0)
                        return new List<string>(lines);

                var adjusted = new List<string>(lines.Count);
                foreach (string line in lines)
                {
                        adjusted.Add(string.IsNullOrWhiteSpace(line) ? string.Empty : targetIndent + line);
                }

                return adjusted;
        }

        public static int GetMinimumNonBlankIndent(IReadOnlyList<string> lines)
        {
                int min = int.MaxValue;
                foreach (string line in lines)
                {
                        if (string.IsNullOrWhiteSpace(line))
                                continue;

                        int indent = CountLeadingSpaces(line);
                        if (indent < min)
                                min = indent;
                }

                return min == int.MaxValue ? 0 : min;
        }

        public static string GetLeadingSpaces(string line) => line[..CountLeadingSpaces(line)];

        public static int CountLeadingSpaces(string line)
        {
                int i = 0;
                while (i < line.Length && line[i] == ' ')
                {
                        ++i;
                }

                return i;
        }
}
