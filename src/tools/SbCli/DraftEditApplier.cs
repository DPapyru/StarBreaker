#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace StarBreaker.Tools.SbCli;

public sealed record PlannedFileWrite(
        string DraftPath,
        string TargetRelativePath,
        string TargetFullPath,
        string NewContent
);

public static class DraftEditApplier
{
        public static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

        public static DraftApplyResult Apply(IReadOnlyList<string> draftInputs, DraftApplyOptions options)
        {
                ArgumentNullException.ThrowIfNull(draftInputs);
                ArgumentNullException.ThrowIfNull(options);

                var result = new DraftApplyResult();
                string normalizedRoot = RoslynWorkspaceHost.NormalizeRootPath(options.RepoRoot);
                List<string> draftFiles = DraftParser.CollectDraftFiles(draftInputs, normalizedRoot, result.Errors);
                if (result.Errors.Count > 0)
                {
                        return result;
                }

                List<ParsedDraft> drafts = ParseAllDrafts(draftFiles, normalizedRoot, result.Errors);
                ValidateUniqueTargets(drafts, result.Errors);
                if (result.Errors.Count > 0)
                {
                        return result;
                }

                if (!options.UseWorktree)
                {
                        List<string> targetRelPaths = drafts.Select(d => d.TargetRelativePath).ToList();
                        GitBaselineChecker.CheckTargetsClean(normalizedRoot, targetRelPaths, result.Errors);
                        if (result.Errors.Count > 0)
                        {
                                return result;
                        }
                }

                List<PlannedFileWrite> plans = BuildAllPlans(drafts, result.Errors);
                if (result.Errors.Count > 0)
                {
                        return result;
                }

                CommitPlansAndCleanup(plans, options.KeepDrafts, result);
                result.Success = true;
                return result;
        }

        public static List<ParsedDraft> ParseAllDrafts(
                IReadOnlyList<string> draftFiles,
                string normalizedRoot,
                List<string> errors
        )
        {
                var drafts = new List<ParsedDraft>(draftFiles.Count);
                foreach (string draftFile in draftFiles)
                {
                        ParsedDraft? parsed = DraftParser.ParseDraftFile(draftFile, normalizedRoot, errors);
                        if (parsed is not null)
                        {
                                drafts.Add(parsed);
                        }
                }

                return drafts;
        }

        public static void ValidateUniqueTargets(IReadOnlyList<ParsedDraft> drafts, List<string> errors)
        {
                var seenTargets = new HashSet<string>(StringComparer.Ordinal);
                foreach (ParsedDraft draft in drafts)
                {
                        if (!seenTargets.Add(draft.TargetRelativePath))
                        {
                                errors.Add($"ERR duplicate target {draft.TargetRelativePath} in draft batch");
                        }
                }
        }

        public static List<PlannedFileWrite> BuildAllPlans(IReadOnlyList<ParsedDraft> drafts, List<string> errors)
        {
                var plans = new List<PlannedFileWrite>(drafts.Count);
                foreach (ParsedDraft draft in drafts)
                {
                        PlannedFileWrite? plan = BuildSinglePlan(draft, errors);
                        if (plan is not null)
                        {
                                plans.Add(plan);
                        }
                }

                return plans;
        }

        public static PlannedFileWrite? BuildSinglePlan(ParsedDraft draft, List<string> errors)
        {
                int startErrors = errors.Count;
                bool hasWriteAll = draft.Operations.Any(op => op.Kind == DraftOpKind.WriteAll);
                if (hasWriteAll)
                {
                        return BuildWriteAllPlan(draft, errors);
                }

                if (!File.Exists(draft.TargetFullPath))
                {
                        errors.Add($"ERR target not found: {draft.TargetRelativePath} (use @w to create new file)");
                        return null;
                }

                List<string> sourceLines = DraftParser.SplitFileLines(File.ReadAllText(draft.TargetFullPath, Encoding.UTF8));
                ValidateLineOperations(draft, sourceLines, errors);
                if (errors.Count > startErrors)
                {
                        return null;
                }

                string newContent = ApplyOperationsInMemory(sourceLines, draft.Operations);
                return new PlannedFileWrite(draft.DraftPath, draft.TargetRelativePath, draft.TargetFullPath, newContent);
        }

        public static PlannedFileWrite? BuildWriteAllPlan(ParsedDraft draft, List<string> errors)
        {
                if (draft.Operations.Count > 1)
                {
                        errors.Add($"ERR {Path.GetFileName(draft.DraftPath)}: @w cannot be mixed with other directives");
                        return null;
                }

                string content = DraftParser.JoinFileLines(draft.Operations[0].Lines);
                return new PlannedFileWrite(draft.DraftPath, draft.TargetRelativePath, draft.TargetFullPath, content);
        }

        public static void ValidateLineOperations(
                ParsedDraft draft,
                IReadOnlyList<string> sourceLines,
                List<string> errors
        )
        {
                foreach (DraftOperation op in draft.Operations)
                {
                        ValidateOperationBoundsAndAnchor(draft, op, sourceLines, errors);
                }

                ValidateNoOverlappingOperations(draft, errors);
        }

        public static void ValidateOperationBoundsAndAnchor(
                ParsedDraft draft,
                DraftOperation op,
                IReadOnlyList<string> sourceLines,
                List<string> errors
        )
        {
                if (!IsOperationWithinBounds(op, sourceLines.Count))
                {
                        errors.Add(
                                string.Create(
                                        CultureInfo.InvariantCulture,
                                        $"ERR line out of bounds {draft.TargetRelativePath}:{op.StartLine}-{op.EndLine} (file has {sourceLines.Count} lines)"
                                )
                        );
                        return;
                }

                if (op.Anchor is null || op.StartLine <= 0)
                {
                        return;
                }

                string actualLine = sourceLines[op.StartLine - 1];
                if (!actualLine.Contains(op.Anchor, StringComparison.Ordinal))
                {
                        errors.Add(FormatAnchorMismatch(draft.TargetRelativePath, op.StartLine, op.Anchor, sourceLines));
                }
        }

        public static bool IsOperationWithinBounds(DraftOperation op, int lineCount)
        {
                if (op.Kind == DraftOpKind.AppendAfter)
                {
                        return op.StartLine >= 0 && op.StartLine <= lineCount;
                }

                return op.StartLine >= 1 && op.EndLine >= op.StartLine && op.EndLine <= lineCount;
        }

        public static void ValidateNoOverlappingOperations(ParsedDraft draft, List<string> errors)
        {
                List<DraftOperation> ops = draft.Operations;
                for (int i = 0; i < ops.Count; ++i)
                {
                        for (int j = i + 1; j < ops.Count; ++j)
                        {
                                if (OperationsOverlap(ops[i], ops[j]))
                                {
                                        errors.Add(
                                                string.Create(
                                                        CultureInfo.InvariantCulture,
                                                        $"ERR overlapping edits in {draft.TargetRelativePath}: line {ops[i].StartLine}-{ops[i].EndLine} and {ops[j].StartLine}-{ops[j].EndLine}"
                                                )
                                        );
                                }
                        }
                }
        }

        public static bool OperationsOverlap(DraftOperation first, DraftOperation second)
        {
                bool firstIsRange = IsRangeOperation(first.Kind);
                bool secondIsRange = IsRangeOperation(second.Kind);
                if (firstIsRange && secondIsRange)
                {
                        return first.StartLine <= second.EndLine && second.StartLine <= first.EndLine;
                }

                if (firstIsRange)
                {
                        return second.StartLine >= first.StartLine && second.StartLine <= first.EndLine;
                }

                if (secondIsRange)
                {
                        return first.StartLine >= second.StartLine && first.StartLine <= second.EndLine;
                }

                return first.StartLine == second.StartLine && first.Kind == second.Kind;
        }

        public static bool IsRangeOperation(DraftOpKind kind)
        {
                return kind is DraftOpKind.ReplaceRange or DraftOpKind.DeleteRange;
        }

        public static string ApplyOperationsInMemory(
                IReadOnlyList<string> sourceLines,
                IReadOnlyList<DraftOperation> operations
        )
        {
                var working = new List<string>(sourceLines);
                List<DraftOperation> ordered = operations
                        .OrderByDescending(op => op.StartLine)
                        .ThenByDescending(op => GetKindSortPriority(op.Kind))
                        .ToList();

                foreach (DraftOperation op in ordered)
                {
                        ApplySingleOperation(working, op);
                }

                return DraftParser.JoinFileLines(working);
        }

        public static int GetKindSortPriority(DraftOpKind kind)
        {
                return kind switch
                {
                        DraftOpKind.AppendAfter => 3,
                        DraftOpKind.ReplaceRange => 2,
                        DraftOpKind.DeleteRange => 2,
                        DraftOpKind.InsertBefore => 1,
                        _ => 0,
                };
        }

        public static void ApplySingleOperation(List<string> working, DraftOperation op)
        {
                if (op.Kind == DraftOpKind.AppendAfter)
                {
                        working.InsertRange(op.StartLine, op.Lines);
                        return;
                }

                if (op.Kind == DraftOpKind.InsertBefore)
                {
                        working.InsertRange(op.StartLine - 1, op.Lines);
                        return;
                }

                int startIndex = op.StartLine - 1;
                int count = op.EndLine - op.StartLine + 1;
                working.RemoveRange(startIndex, count);
                if (op.Kind == DraftOpKind.ReplaceRange && op.Lines.Count > 0)
                {
                        working.InsertRange(startIndex, op.Lines);
                }
        }

        public static string FormatAnchorMismatch(
                string targetRelativePath,
                int targetLine,
                string expectedAnchor,
                IReadOnlyList<string> sourceLines
        )
        {
                var builder = new StringBuilder();
                builder.AppendLine(
                        string.Create(
                                CultureInfo.InvariantCulture,
                                $"ERR anchor mismatch {targetRelativePath}:{targetLine} (expected \"{expectedAnchor}\")"
                        )
                );

                int fromLine = Math.Max(1, targetLine - 2);
                int toLine = Math.Min(sourceLines.Count, targetLine + 2);
                for (int line = fromLine; line <= toLine; ++line)
                {
                        string marker = line == targetLine ? ">" : " ";
                        builder.Append(
                                string.Create(
                                        CultureInfo.InvariantCulture,
                                        $"{marker} {line,4} | {sourceLines[line - 1]}"
                                )
                        );
                        if (line < toLine)
                        {
                                builder.Append('\n');
                        }
                }

                return builder.ToString();
        }

        public static void CommitPlansAndCleanup(
                IReadOnlyList<PlannedFileWrite> plans,
                bool keepDrafts,
                DraftApplyResult result
        )
        {
                foreach (PlannedFileWrite plan in plans)
                {
                        string? parentDir = Path.GetDirectoryName(plan.TargetFullPath);
                        if (!string.IsNullOrWhiteSpace(parentDir))
                        {
                                Directory.CreateDirectory(parentDir);
                        }

                        File.WriteAllText(plan.TargetFullPath, plan.NewContent, Utf8NoBom);
                        result.AppliedTargetRelativePaths.Add(plan.TargetRelativePath);
                        result.AppliedTargetFullPaths.Add(plan.TargetFullPath);
                        result.AppliedDraftPaths.Add(plan.DraftPath);
                }

                if (keepDrafts)
                {
                        return;
                }

                foreach (string draftPath in result.AppliedDraftPaths)
                {
                        if (File.Exists(draftPath))
                        {
                                File.Delete(draftPath);
                        }
                }
        }
}
