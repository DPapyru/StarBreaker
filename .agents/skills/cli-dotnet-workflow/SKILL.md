---
name: cli-dotnet-workflow
description: Query, batch-edit, and incrementally diagnose StarBreaker .NET C# code via the open-source ./src/tools/SbCli/sb CLI, ripgrep, sed, single-file drafts under .local/agent-edits/, background streaming execution, and high-frequency feature-branch micro-commits. Use when exploring, refactoring, or editing C# code under src/ across Antigravity, Claude Code, Codex, OpenCode, or Cursor.
---

# CLI .NET Workflow

Cross-agent, open-source workflow for navigating, editing, and verifying StarBreaker C# code via shell commands instead of repetitive single-file tool calls. Works across Antigravity (AGY), Claude Code, Codex, OpenCode, and Cursor.

## 1. Query & Read Priority

1. **Semantic .NET queries first (`./src/tools/SbCli/sb`)**:
   - Use `def`, `refs`, `instances`, `members`, `diag`, and `batch` to obtain typed symbol locations without dumping full files into context.
   - Prefer `sb batch` (commands on stdin) to run multiple semantic queries in one shell invocation.
2. **Literal / regex text search**: Use `rg -n` for string literals, config keys, or non-C# files.
3. **Direct file reads**: Use `cat` for small files or `sed -n 'a,bp'` for targeted line ranges returned by `sb` / `rg`.

## 2. Background Streaming & Concurrency Guardrails

- **Short wait / background streaming**: Run queries and heavy commands (`dotnet test`, `dotnet build`, cold `sb` warm-up) with a short synchronous wait or background notification mode. Warm daemon queries (~100 ms) finish inline; cold loads and test runs continue asynchronously while you draft edits or analyze other files.
- **Serialize all writes**: Never run concurrent `sb apply` commands or modify real source files while background queries are pending. When background results arrive, update draft files in `.local/agent-edits/` rather than editing tracked source directly.
- **Handle `[stale]` markers**: If `sb` output starts with `[stale]`, the workspace changed during the query or `--expect-rev` did not match the daemon revision. Re-query before editing affected lines.

## 3. Single-File Draft Batch Editing & Silent Diagnostics

1. **One target file per draft**: Write each target file's edits to its own file under `.local/agent-edits/` (gitignored), using single-quoted heredocs (`cat <<'EOF' > .local/agent-edits/01-Target.edit`) to avoid shell escaping:
   ```text
   @file src/game/Entities/EntitySystem.cs
   @a 15 | public const int DefaultCapacity
           public const int MaxBatch = 64;
   @end
   ```
   Directives: `@a <line>` (append after, `0` = top), `@i <line>` (insert before), `@r <start>[-<end>]` (replace), `@d <start>[-<end>]` (delete, no `@end`), `@w` (create/overwrite entire file). Optional `| <anchor>` validates target line content.
2. **Anchor line numbers to `git HEAD`**: Every line number in a draft refers to the current `git HEAD` file; `sb apply` validates all drafts atomically and applies edits bottom-to-top internally.
3. **Apply once and read silent diagnostics**:
   ```sh
   ./src/tools/SbCli/sb apply .local/agent-edits
   ```
   - **Validation failure (exit `2`)**: Zero files written; drafts stay intact for correction.
   - **0 compile errors (exit `0`)**: **0 bytes on stdout/stderr** and applied drafts are auto-deleted.
   - **Compile errors (default exit `0`)**: Edited files remain on disk and only compact `path:line [CSxxxx] msg` lines print (pass `--strict-exit` for exit `1`).

## 4. High-Frequency Micro-Commits & PR Squash Summary

- On feature branches (`<type>/<issue-number>-<slug>`), commit immediately after each applied batch (e.g., `git commit -m "wip: ..."`) to refresh the `git HEAD` line baseline.
- Rollback uses Git (`git checkout -- <file>`, `git reset`), never a custom `undo` tool.
- If `sb apply` reports compile errors, commit or pass `--worktree` and draft the next fix batch against the updated baseline.
- Summarize the complete change set, verification results, and trade-offs in the PR body for Squash Merge.

## 5. AGY Guard Hook & Full Reference

- In Antigravity (AGY), `.agents/hooks.json` registers a reversible `PreToolUse` guard (`SB_CLI_GUARD=edit|strict|off`, default `edit`) that redirects built-in `src/**/*.cs` edits to this workflow while leaving docs, images, configs, and `.local/` untouched.
- See [REFERENCE.md](REFERENCE.md) for all `sb` commands, options, draft syntax, daemon controls, exit codes, AGY capability boundaries, and troubleshooting.
