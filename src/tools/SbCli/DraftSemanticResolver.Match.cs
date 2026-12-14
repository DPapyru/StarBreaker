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

public readonly record struct SnippetMatchHit(int StartLineIndex, int EndLineIndex, string BaseIndent);

public static partial class DraftSemanticResolver
{
        public const int MaxPreviewLines = 25;
        public const int MaxSymbolHints = 8;

        public static ResolvedTextEdit? ResolveMatchOperation(
                ParsedDraft draft,
                DraftOperation op,
                SourceText sourceText,
                IReadOnlyList<string> sourceLines,
                SyntaxNode? syntaxRoot,
                List<string> errors
        )
        {
                if (!TryResolveMatchScope(draft, op, sourceText, sourceLines.Count, syntaxRoot, errors, out int scopeStart, out int scopeEnd, out string scopeLabel))
                        return null;

                List<string> patternLines = op.MatchLines ?? new List<string>();
                int patternBaseIndent = GetMinimumNonBlankIndent(patternLines);
                List<string> normalizedPattern = NormalizePatternLines(patternLines, patternBaseIndent);
                List<SnippetMatchHit> hits = FindSnippetMatches(sourceLines, scopeStart, scopeEnd, normalizedPattern);

                if (hits.Count == 0)
                {
                        errors.Add(FormatMatchNotFound(draft.TargetRelativePath, scopeLabel, scopeStart, scopeEnd, sourceLines));
                        return null;
                }

                if (hits.Count > 1)
                {
                        errors.Add(FormatMatchAmbiguity(draft.TargetRelativePath, scopeLabel, hits));
                        return null;
                }

                return BuildMatchTextEdit(op, hits[0], patternBaseIndent, sourceText);
        }

        public static bool TryResolveMatchScope(
                ParsedDraft draft,
                DraftOperation op,
                SourceText sourceText,
                int lineCount,
                SyntaxNode? syntaxRoot,
                List<string> errors,
                out int scopeStartIndex,
                out int scopeEndIndex,
                out string scopeLabel
        )
        {
                if (op.TargetSymbol is null)
                {
                        scopeStartIndex = 0;
                        scopeEndIndex = lineCount - 1;
                        scopeLabel = "file";
                        return true;
                }

                SyntaxSymbolEntry? entry = ResolveUniqueSymbol(
                        draft.TargetRelativePath,
                        op.TargetSymbol,
                        sourceText,
                        syntaxRoot!,
                        errors
                );
                if (entry is null)
                {
                        scopeStartIndex = 0;
                        scopeEndIndex = -1;
                        scopeLabel = string.Empty;
                        return false;
                }

                scopeStartIndex = entry.StartLine - 1;
                scopeEndIndex = entry.EndLine - 1;
                scopeLabel = op.TargetSymbol;
                return true;
        }

        public static List<string> NormalizePatternLines(IReadOnlyList<string> patternLines, int baseIndent)
        {
                var normalized = new List<string>(patternLines.Count);
                foreach (string line in patternLines)
                {
                        if (string.IsNullOrWhiteSpace(line))
                        {
                                normalized.Add(string.Empty);
                                continue;
                        }

                        int strip = Math.Min(CountLeadingSpaces(line), baseIndent);
                        normalized.Add(line[strip..].TrimEnd());
                }

                return normalized;
        }

        public static List<SnippetMatchHit> FindSnippetMatches(
                IReadOnlyList<string> sourceLines,
                int scopeStartIndex,
                int scopeEndIndex,
                IReadOnlyList<string> normalizedPattern
        )
        {
                var hits = new List<SnippetMatchHit>();
                int patternLen = normalizedPattern.Count;
                if (patternLen == 0 || scopeEndIndex < scopeStartIndex || scopeEndIndex - scopeStartIndex + 1 < patternLen)
                        return hits;

                int lastStart = scopeEndIndex - patternLen + 1;
                for (int start = scopeStartIndex; start <= lastStart; ++start)
                {
                        if (TryMatchWindow(sourceLines, start, normalizedPattern, out string baseIndent))
                                hits.Add(new SnippetMatchHit(start, start + patternLen - 1, baseIndent));
                }

                return hits;
        }

        public static bool TryMatchWindow(
                IReadOnlyList<string> sourceLines,
                int startIndex,
                IReadOnlyList<string> normalizedPattern,
                out string baseIndent
        )
        {
                baseIndent = FindWindowBaseIndent(sourceLines, startIndex, normalizedPattern.Count);
                for (int offset = 0; offset < normalizedPattern.Count; ++offset)
                {
                        string sourceLine = sourceLines[startIndex + offset];
                        string expected = normalizedPattern[offset];
                        if (expected.Length == 0)
                        {
                                if (!string.IsNullOrWhiteSpace(sourceLine))
                                        return false;

                                continue;
                        }

                        if (!sourceLine.StartsWith(baseIndent, StringComparison.Ordinal))
                                return false;

                        string stripped = sourceLine[baseIndent.Length..].TrimEnd();
                        if (!string.Equals(stripped, expected, StringComparison.Ordinal))
                                return false;
                }

                return true;
        }

        public static string FindWindowBaseIndent(IReadOnlyList<string> sourceLines, int startIndex, int count)
        {
                int minSpaces = int.MaxValue;
                for (int i = 0; i < count; ++i)
                {
                        string line = sourceLines[startIndex + i];
                        if (string.IsNullOrWhiteSpace(line))
                                continue;

                        int spaces = CountLeadingSpaces(line);
                        if (spaces < minSpaces)
                                minSpaces = spaces;
                }

                return minSpaces == int.MaxValue || minSpaces == 0 ? string.Empty : new string(' ', minSpaces);
        }

        public static ResolvedTextEdit BuildMatchTextEdit(
                DraftOperation op,
                SnippetMatchHit hit,
                int patternBaseIndent,
                SourceText sourceText
        )
        {
                TextLine startLine = sourceText.Lines[hit.StartLineIndex];
                TextLine endLine = sourceText.Lines[hit.EndLineIndex];
                string label = string.Create(
                        CultureInfo.InvariantCulture,
                        $"match line {hit.StartLineIndex + 1}-{hit.EndLineIndex + 1}"
                );
                List<string> reindented = ReindentMatchLines(op.Lines, patternBaseIndent, hit.BaseIndent);
                string blockText = FormatBlockLines(reindented);

                if (op.Kind == DraftOpKind.AppendAfter)
                        return new ResolvedTextEdit(endLine.EndIncludingLineBreak, endLine.EndIncludingLineBreak, blockText, op.Kind, label);

                if (op.Kind == DraftOpKind.InsertBefore)
                        return new ResolvedTextEdit(startLine.Start, startLine.Start, blockText, op.Kind, label);

                string replacement = op.Kind == DraftOpKind.ReplaceRange ? blockText : string.Empty;
                return new ResolvedTextEdit(startLine.Start, endLine.EndIncludingLineBreak, replacement, op.Kind, label);
        }

        public static List<string> ReindentMatchLines(
                IReadOnlyList<string> replacementLines,
                int patternBaseIndent,
                string matchedBaseIndent
        )
        {
                var result = new List<string>(replacementLines.Count);
                foreach (string line in replacementLines)
                {
                        if (string.IsNullOrWhiteSpace(line))
                        {
                                result.Add(string.Empty);
                                continue;
                        }

                        int strip = Math.Min(CountLeadingSpaces(line), patternBaseIndent);
                        result.Add(matchedBaseIndent + line[strip..]);
                }

                return result;
        }

        public static string FormatMatchNotFound(
                string relPath,
                string scopeLabel,
                int scopeStartIndex,
                int scopeEndIndex,
                IReadOnlyList<string> sourceLines
        )
        {
                var builder = new StringBuilder();
                builder.Append(
                        string.Create(
                                CultureInfo.InvariantCulture,
                                $"ERR match not found in {relPath} (scope {scopeLabel} lines {scopeStartIndex + 1}-{scopeEndIndex + 1})"
                        )
                );
                int previewEnd = Math.Min(scopeEndIndex, scopeStartIndex + MaxPreviewLines - 1);
                for (int i = scopeStartIndex; i <= previewEnd && i < sourceLines.Count; ++i)
                {
                        builder.Append(
                                string.Create(
                                        CultureInfo.InvariantCulture,
                                        $"\n  {i + 1,4} | {sourceLines[i]}"
                                )
                        );
                }

                if (previewEnd < scopeEndIndex)
                {
                        builder.Append(
                                string.Create(
                                        CultureInfo.InvariantCulture,
                                        $"\n  ... +{scopeEndIndex - previewEnd} more lines"
                                )
                        );
                }

                return builder.ToString();
        }

        public static string FormatMatchAmbiguity(
                string relPath,
                string scopeLabel,
                IReadOnlyList<SnippetMatchHit> hits
        )
        {
                IEnumerable<string> ranges = hits.Select(
                        static h => string.Create(CultureInfo.InvariantCulture, $"{h.StartLineIndex + 1}-{h.EndLineIndex + 1}")
                );
                return string.Create(
                        CultureInfo.InvariantCulture,
                        $"ERR ambiguous match in {relPath} ({hits.Count} hits in scope {scopeLabel}): lines {string.Join(", ", ranges)}"
                );
        }

        public static bool IsFirstMemberSingleLineField(MemberDeclarationSyntax node, SourceText sourceText)
        {
                if (node is not TypeDeclarationSyntax typeDecl || typeDecl.Members.Count == 0)
                        return false;

                if (typeDecl.Members[0] is not BaseFieldDeclarationSyntax field)
                        return false;

                (int start, int end) = GetDeclarationLineRange(field, sourceText);
                return start == end;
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
