#nullable enable

using System.Collections.Generic;

namespace StarBreaker.Tools.SbCli;

public enum DraftOpKind
{
        AppendAfter,
        InsertBefore,
        ReplaceRange,
        DeleteRange,
        WriteAll,
}

public enum DraftTargetMode
{
        Line,
        Symbol,
        Match,
}

public sealed record DraftOperation(
        DraftOpKind Kind,
        int StartLine,
        int EndLine,
        string? Anchor,
        List<string> Lines,
        int DraftLineNumber,
        DraftTargetMode TargetMode = DraftTargetMode.Line,
        string? TargetSymbol = null,
        List<string>? MatchLines = null
);

public sealed record ResolvedTextEdit(
        int Start,
        int End,
        string Replacement,
        DraftOpKind Kind,
        string Description,
        bool AllowBoundaryAdjacency = false
);

public sealed class ParsedDraft
{
        public string DraftPath { get; }
        public string TargetRelativePath { get; }
        public string TargetFullPath { get; }
        public List<DraftOperation> Operations { get; }

        public ParsedDraft(
                string draftPath,
                string targetRelativePath,
                string targetFullPath,
                List<DraftOperation> operations
        )
        {
                DraftPath = draftPath;
                TargetRelativePath = targetRelativePath;
                TargetFullPath = targetFullPath;
                Operations = operations;
        }
}

public sealed class DraftApplyOptions
{
        public string RepoRoot { get; set; } = string.Empty;
        public bool UseWorktree { get; set; }
        public bool KeepDrafts { get; set; }
}

public sealed class DraftApplyResult
{
        public bool Success { get; set; }
        public List<string> Errors { get; } = new();
        public List<string> AppliedTargetRelativePaths { get; } = new();
        public List<string> AppliedTargetFullPaths { get; } = new();
        public List<string> AppliedDraftPaths { get; } = new();
}
