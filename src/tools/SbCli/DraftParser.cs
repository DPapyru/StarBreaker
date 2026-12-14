#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace StarBreaker.Tools.SbCli;

public sealed class DraftParseState
{
        public string DraftPath { get; }
        public string RepoRoot { get; }
        public List<string> Errors { get; }
        public string? TargetRelativePath { get; set; }
        public string? TargetFullPath { get; set; }
        public List<DraftOperation> Operations { get; } = new();
        public DraftOpKind? ActiveKind { get; set; }
        public int ActiveStartLine { get; set; }
        public int ActiveEndLine { get; set; }
        public string? ActiveAnchor { get; set; }
        public int ActiveDraftLineNumber { get; set; }
        public List<string>? ActiveLines { get; set; }
        public DraftTargetMode ActiveTargetMode { get; set; } = DraftTargetMode.Line;
        public string? ActiveTargetSymbol { get; set; }
        public List<string>? ActiveMatchLines { get; set; }
        public bool ActiveSeenWith { get; set; }

        public DraftParseState(string draftPath, string repoRoot, List<string> errors)
        {
                DraftPath = draftPath;
                RepoRoot = repoRoot;
                Errors = errors;
        }
}

public static partial class DraftParser
{
        public static List<string> CollectDraftFiles(
                IReadOnlyList<string> inputs,
                string repoRoot,
                List<string> errors
        )
        {
                ArgumentNullException.ThrowIfNull(inputs);
                ArgumentNullException.ThrowIfNull(errors);

                var collected = new List<string>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (string input in inputs)
                {
                        CollectSingleInput(input, repoRoot, collected, seen, errors);
                }

                return collected;
        }

        public static void CollectSingleInput(
                string input,
                string repoRoot,
                List<string> collected,
                HashSet<string> seen,
                List<string> errors
        )
        {
                string? resolved = ResolveDraftInputPath(input, repoRoot);
                if (resolved is null)
                {
                        errors.Add($"ERR draft not found: {input}");
                        return;
                }

                if (File.Exists(resolved))
                {
                        AddUniqueDraftPath(resolved, collected, seen);
                        return;
                }

                List<string> dirFiles = EnumerateNonHiddenDirectoryFiles(resolved);
                if (dirFiles.Count == 0)
                {
                        errors.Add($"ERR no draft files found in {input}");
                        return;
                }

                foreach (string file in dirFiles)
                {
                        AddUniqueDraftPath(file, collected, seen);
                }
        }

        public static string? ResolveDraftInputPath(string input, string repoRoot)
        {
                if (string.IsNullOrWhiteSpace(input))
                        return null;

                string cwdCandidate = Path.GetFullPath(input);
                if (File.Exists(cwdCandidate) || Directory.Exists(cwdCandidate))
                        return cwdCandidate;

                if (!Path.IsPathRooted(input) && !string.IsNullOrWhiteSpace(repoRoot))
                {
                        string repoCandidate = Path.GetFullPath(Path.Combine(repoRoot, input));
                        if (File.Exists(repoCandidate) || Directory.Exists(repoCandidate))
                                return repoCandidate;
                }

                return null;
        }

        public static List<string> EnumerateNonHiddenDirectoryFiles(string directoryPath)
        {
                var results = new List<string>();
                foreach (string fullPath in Directory.EnumerateFiles(directoryPath, "*", SearchOption.AllDirectories))
                {
                        string relative = Path.GetRelativePath(directoryPath, fullPath).Replace('\\', '/');
                        if (!HasHiddenRelativeSegment(relative))
                                results.Add(Path.GetFullPath(fullPath));
                }

                results.Sort(StringComparer.Ordinal);
                return results;
        }

        public static bool HasHiddenRelativeSegment(string relativePosixPath)
        {
                foreach (string segment in relativePosixPath.Split('/'))
                {
                        if (segment.StartsWith('.'))
                                return true;
                }

                return false;
        }

        public static void AddUniqueDraftPath(string fullPath, List<string> collected, HashSet<string> seen)
        {
                if (seen.Add(fullPath))
                        collected.Add(fullPath);
        }

        public static ParsedDraft? ParseDraftFile(string draftPath, string repoRoot, List<string> errors)
        {
                ArgumentNullException.ThrowIfNull(errors);
                string rawText = File.ReadAllText(draftPath, Encoding.UTF8);
                List<string> lines = SplitFileLines(rawText);
                int errorStartCount = errors.Count;

                var state = new DraftParseState(draftPath, RoslynWorkspaceHost.NormalizeRootPath(repoRoot), errors);
                for (int i = 0; i < lines.Count; ++i)
                {
                        ProcessDraftLine(state, lines[i], i + 1);
                }

                FinalizeDraftParse(state);
                if (errors.Count > errorStartCount || state.TargetRelativePath is null || state.TargetFullPath is null)
                        return null;

                return new ParsedDraft(draftPath, state.TargetRelativePath, state.TargetFullPath, state.Operations);
        }

        public static void ProcessDraftLine(DraftParseState state, string line, int lineNumber)
        {
                if (state.ActiveKind is not null)
                {
                        ProcessBlockBodyLine(state, line, lineNumber);
                        return;
                }

                if (string.IsNullOrWhiteSpace(line))
                        return;

                string trimmedEnd = line.TrimEnd();
                if (trimmedEnd == "@end")
                {
                        state.Errors.Add(FormatDraftError(state.DraftPath, lineNumber, "unexpected @end"));
                        return;
                }

                if (trimmedEnd == "@with")
                {
                        state.Errors.Add(FormatDraftError(state.DraftPath, lineNumber, "unexpected @with"));
                        return;
                }

                ProcessDirectiveLine(state, trimmedEnd, lineNumber);
        }

        public static void ProcessBlockBodyLine(DraftParseState state, string line, int lineNumber)
        {
                string trimmedEnd = line.TrimEnd();
                if (trimmedEnd == "@with")
                {
                        HandleWithSeparator(state, lineNumber);
                        return;
                }

                if (trimmedEnd == "@end")
                {
                        FinishActiveBlock(state, lineNumber);
                        return;
                }

                if (state.ActiveTargetMode == DraftTargetMode.Match && !state.ActiveSeenWith)
                        state.ActiveMatchLines!.Add(line);
                else
                        state.ActiveLines!.Add(line);
        }

        public static void ProcessDirectiveLine(DraftParseState state, string line, int lineNumber)
        {
                if (IsDirectivePrefix(line, "@file"))
                {
                        ParseFileDirective(state, line, lineNumber);
                        return;
                }

                if (state.TargetRelativePath is null)
                {
                        state.Errors.Add(FormatDraftError(state.DraftPath, lineNumber, "directive before @file header"));
                        return;
                }

                if (IsDirectivePrefix(line, "@w"))
                {
                        ParseWriteAllDirective(state, line, lineNumber);
                        return;
                }

                ProcessLineEditDirective(state, line, lineNumber);
        }

        public static void ProcessLineEditDirective(DraftParseState state, string line, int lineNumber)
        {
                if (IsDirectivePrefix(line, "@a"))
                {
                        ParseEditDirective(state, DraftOpKind.AppendAfter, line[2..], lineNumber, allowZero: true, expectsBlock: true);
                        return;
                }

                if (IsDirectivePrefix(line, "@i"))
                {
                        ParseEditDirective(state, DraftOpKind.InsertBefore, line[2..], lineNumber, allowZero: false, expectsBlock: true);
                        return;
                }

                if (IsDirectivePrefix(line, "@r"))
                {
                        ParseEditDirective(state, DraftOpKind.ReplaceRange, line[2..], lineNumber, allowZero: false, expectsBlock: true);
                        return;
                }

                if (IsDirectivePrefix(line, "@d"))
                {
                        ParseEditDirective(state, DraftOpKind.DeleteRange, line[2..], lineNumber, allowZero: false, expectsBlock: false);
                        return;
                }

                state.Errors.Add(FormatDraftError(state.DraftPath, lineNumber, $"unknown directive '{line.Trim()}'"));
        }

        public static void ParseFileDirective(DraftParseState state, string line, int lineNumber)
        {
                if (state.TargetRelativePath is not null)
                {
                        state.Errors.Add(
                                FormatDraftError(
                                        state.DraftPath,
                                        lineNumber,
                                        "multiple @file headers are forbidden (one target file per draft)"
                                )
                        );
                        return;
                }

                if (state.Operations.Count > 0)
                {
                        state.Errors.Add(FormatDraftError(state.DraftPath, lineNumber, "@file must appear before edits"));
                        return;
                }

                string rawTarget = line[5..].Trim();
                if (!TryValidateTargetPath(rawTarget, state.RepoRoot, out string relPath, out string fullPath, out string reason))
                {
                        state.Errors.Add(FormatDraftError(state.DraftPath, lineNumber, reason));
                        return;
                }

                state.TargetRelativePath = relPath;
                state.TargetFullPath = fullPath;
        }

        public static void ParseWriteAllDirective(DraftParseState state, string line, int lineNumber)
        {
                if (line.Length > 2 && !string.IsNullOrWhiteSpace(line[2..]))
                {
                        state.Errors.Add(FormatDraftError(state.DraftPath, lineNumber, "@w does not accept arguments"));
                        return;
                }

                BeginBlock(state, DraftOpKind.WriteAll, 0, 0, anchor: null, lineNumber);
        }

        public static void ParseSingleLineDirective(
                DraftParseState state,
                DraftOpKind kind,
                string remainder,
                int lineNumber,
                bool allowZero
        )
        {
                if (!TrySplitSpecAndAnchor(remainder, out string spec, out string? anchor, out string splitError))
                {
                        state.Errors.Add(FormatDraftError(state.DraftPath, lineNumber, splitError));
                        return;
                }

                int minLine = allowZero ? 0 : 1;
                if (!int.TryParse(spec, NumberStyles.Integer, CultureInfo.InvariantCulture, out int targetLine) || targetLine < minLine)
                {
                        state.Errors.Add(FormatDraftError(state.DraftPath, lineNumber, $"invalid line number '{spec}'"));
                        return;
                }

                if (targetLine == 0 && anchor is not null)
                {
                        state.Errors.Add(FormatDraftError(state.DraftPath, lineNumber, "@a 0 cannot specify an anchor"));
                        return;
                }

                BeginBlock(state, kind, targetLine, targetLine, anchor, lineNumber);
        }

        public static void ParseRangeDirective(
                DraftParseState state,
                DraftOpKind kind,
                string remainder,
                int lineNumber,
                bool expectsBlock
        )
        {
                if (!TrySplitSpecAndAnchor(remainder, out string spec, out string? anchor, out string splitError))
                {
                        state.Errors.Add(FormatDraftError(state.DraftPath, lineNumber, splitError));
                        return;
                }

                if (!TryParseLineRange(spec, out int startLine, out int endLine))
                {
                        state.Errors.Add(FormatDraftError(state.DraftPath, lineNumber, $"invalid line range '{spec}'"));
                        return;
                }

                if (expectsBlock)
                {
                        BeginBlock(state, kind, startLine, endLine, anchor, lineNumber);
                        return;
                }

                state.Operations.Add(new DraftOperation(kind, startLine, endLine, anchor, new List<string>(), lineNumber));
        }

        public static void BeginBlock(
                DraftParseState state,
                DraftOpKind kind,
                int startLine,
                int endLine,
                string? anchor,
                int draftLineNumber
        )
        {
                state.ActiveKind = kind;
                state.ActiveStartLine = startLine;
                state.ActiveEndLine = endLine;
                state.ActiveAnchor = anchor;
                state.ActiveDraftLineNumber = draftLineNumber;
                state.ActiveLines = new List<string>();
                state.ActiveTargetMode = DraftTargetMode.Line;
                state.ActiveTargetSymbol = null;
                state.ActiveMatchLines = null;
                state.ActiveSeenWith = false;
        }

        public static void FinalizeDraftParse(DraftParseState state)
        {
                if (state.ActiveKind is not null)
                {
                        state.Errors.Add(
                                FormatDraftError(
                                        state.DraftPath,
                                        state.ActiveDraftLineNumber,
                                        "unclosed edit block (missing @end)"
                                )
                        );
                }

                if (state.TargetRelativePath is null)
                {
                        state.Errors.Add($"ERR {Path.GetFileName(state.DraftPath)}: missing @file header");
                        return;
                }

                if (state.Operations.Count == 0 && state.ActiveKind is null)
                        state.Errors.Add($"ERR {Path.GetFileName(state.DraftPath)}: draft contains no edit operations");
        }

        public static bool TryValidateTargetPath(
                string rawTarget,
                string normalizedRepoRoot,
                out string relativePath,
                out string fullPath,
                out string errorReason
        )
        {
                relativePath = string.Empty;
                fullPath = string.Empty;
                errorReason = string.Empty;

                if (string.IsNullOrWhiteSpace(rawTarget))
                {
                        errorReason = "missing path after @file";
                        return false;
                }

                if (Path.IsPathRooted(rawTarget) || rawTarget.StartsWith('/') || rawTarget.StartsWith('\\'))
                {
                        errorReason = $"target path must be relative: '{rawTarget}'";
                        return false;
                }

                string candidate = Path.GetFullPath(Path.Combine(normalizedRepoRoot, rawTarget));
                if (
                        !RoslynWorkspaceHost.IsPathUnderRoot(candidate, normalizedRepoRoot)
                        || string.Equals(candidate, normalizedRepoRoot, StringComparison.Ordinal)
                )
                {
                        errorReason = $"target path escapes repository root: '{rawTarget}'";
                        return false;
                }

                string rel = Path.GetRelativePath(normalizedRepoRoot, candidate).Replace('\\', '/');
                if (TouchesGitDirectory(rel))
                {
                        errorReason = $"writing inside .git is forbidden: '{rawTarget}'";
                        return false;
                }

                relativePath = rel;
                fullPath = candidate;
                return true;
        }

        public static bool TouchesGitDirectory(string relativePosixPath)
        {
                return relativePosixPath
                        .Split('/')
                        .Any(segment => string.Equals(segment, ".git", StringComparison.OrdinalIgnoreCase));
        }

        public static bool TrySplitSpecAndAnchor(
                string remainder,
                out string spec,
                out string? anchor,
                out string error
        )
        {
                int pipeIndex = remainder.IndexOf('|');
                if (pipeIndex < 0)
                {
                        spec = remainder.Trim();
                        anchor = null;
                        error = spec.Length == 0 ? "missing line specification" : string.Empty;
                        return spec.Length > 0;
                }

                spec = remainder[..pipeIndex].Trim();
                string rawAnchor = remainder[(pipeIndex + 1)..].Trim();
                if (spec.Length == 0)
                {
                        anchor = null;
                        error = "missing line specification before '|'";
                        return false;
                }

                if (rawAnchor.Length == 0)
                {
                        anchor = null;
                        error = "empty anchor after '|'";
                        return false;
                }

                anchor = rawAnchor;
                error = string.Empty;
                return true;
        }

        public static bool TryParseLineRange(string spec, out int startLine, out int endLine)
        {
                int dashIndex = spec.IndexOf('-');
                if (dashIndex < 0)
                {
                        bool ok = int.TryParse(spec, NumberStyles.Integer, CultureInfo.InvariantCulture, out startLine)
                                && startLine >= 1;
                        endLine = startLine;
                        return ok;
                }

                string left = spec[..dashIndex].Trim();
                string right = spec[(dashIndex + 1)..].Trim();
                bool startOk = int.TryParse(left, NumberStyles.Integer, CultureInfo.InvariantCulture, out startLine);
                bool endOk = int.TryParse(right, NumberStyles.Integer, CultureInfo.InvariantCulture, out endLine);
                return startOk && endOk && startLine >= 1 && endLine >= startLine;
        }

        public static bool IsDirectivePrefix(string line, string directive)
        {
                if (!line.StartsWith(directive, StringComparison.Ordinal))
                        return false;

                return line.Length == directive.Length || char.IsWhiteSpace(line[directive.Length]);
        }

        public static List<string> SplitFileLines(string content)
        {
                if (content.Length == 0)
                        return new List<string>();

                string normalized = content.Replace("\r\n", "\n", StringComparison.Ordinal)
                        .Replace("\r", "\n", StringComparison.Ordinal);
                if (normalized.EndsWith('\n'))
                        normalized = normalized[..^1];

                return new List<string>(normalized.Split('\n'));
        }

        public static string JoinFileLines(IReadOnlyList<string> lines)
        {
                ArgumentNullException.ThrowIfNull(lines);
                if (lines.Count == 0)
                        return string.Empty;

                return string.Join('\n', lines) + "\n";
        }

        public static string FormatDraftError(string draftPath, int lineNumber, string message)
        {
                return string.Create(
                        CultureInfo.InvariantCulture,
                        $"ERR {Path.GetFileName(draftPath)}:{lineNumber}: {message}"
                );
        }
}
