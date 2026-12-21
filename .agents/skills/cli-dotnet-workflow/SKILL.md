---
name: cli-dotnet-workflow
description: Query, batch-edit, and incrementally diagnose StarBreaker .NET C# code via the open-source ./src/tools/SbCli/sb CLI, ripgrep, sed, single-file drafts under .local/agent-edits/, background streaming execution, and high-frequency feature-branch micro-commits. Use when exploring, refactoring, or editing C# code under src/ across Antigravity, Claude Code, Codex, OpenCode, or Cursor.
---

# CLI .NET Workflow

Cross-agent, open-source workflow for navigating, editing, and verifying StarBreaker C# code via shell commands instead of repetitive single-file tool calls. Works across Antigravity (AGY), Claude Code, Codex, OpenCode, and Cursor.

## 1. Query & Read Priority

1. **Semantic .NET queries first (`./src/tools/SbCli/sb`)**:
   - Use `def`, `refs`, `instances`, `members`, `show`, `diag`, and `batch` to obtain typed symbol locations and member/type source (`sb show <Symbol>`) without dumping full files or running extra `sed -n` line lookups.
   - For unfamiliar usage, try `sb query <keyword> --limit 3` (e.g. `实体`) for test examples and source locations.
   - Prefer `sb batch` (commands on stdin) to run multiple semantic queries in one shell invocation.
2. **Literal / regex text search**: Use `rg -n` for string literals, config keys, or non-C# files.
3. **Direct file reads**: Use `cat` for small files or `sed -n 'a,bp'` for targeted line ranges returned by `sb` / `rg`.

## 2. Compound Shell Batching (One Call, Multiple Commands)

Minimize LLM round-trips by combining independent or pipelined shell commands into a **single** shell invocation (without preventing parallel tool calls when issuing genuinely independent read-only or background tasks):
- **Read/query batches (`;` + headers, never `&&` across `rg`)**: Combine `sb batch`, `rg -n ... || true`, and targeted `sed -n 'a,bp'` calls in one command separated by `printf '=== <label> ===\n'` (since `rg` exits `1` on zero matches, `&&` would abort later reads). Keep combined output bounded — do not dump multiple large files with `cat`.
- **Multi-draft + apply batches (`set -e` / `&&`)**: Keep one target file per draft, but write all drafts for a batch via sequential single-quoted heredocs (`cat <<'EOF' > .local/agent-edits/01-...`) and immediately run `./src/tools/SbCli/sb apply .local/agent-edits` in the **same** shell call so any failed write aborts before `apply`.
- **Verification chains**: Combine `dotnet format ... && dotnet build StarBreaker.sln -c Release && dotnet test StarBreaker.sln -c Release --no-build` into a single shell command.

## 3. Background Streaming & Concurrency Guardrails

- **Short wait / background streaming**: Run queries and heavy commands (`dotnet test`, `dotnet build`, cold `sb` warm-up) with a short synchronous wait or background notification mode. Warm daemon queries (~100 ms) finish inline; cold loads and test runs continue asynchronously while you draft edits or analyze other files.
- **Serialize all writes**: Never run concurrent `sb apply` commands or modify real source files while background queries are pending. When background results arrive, update draft files in `.local/agent-edits/` rather than editing tracked source directly.
- **Handle `[stale]` markers**: If `sb` output starts with `[stale]`, the workspace changed during the query or `--expect-rev` did not match the daemon revision. Re-query before editing affected lines.

## 4. Single-File Draft Batch Editing & Silent Diagnostics

1. **One target file per draft**: Write each target file's edits to its own file under `.local/agent-edits/` (gitignored), using single-quoted heredocs (`cat <<'EOF' > .local/agent-edits/01-Target.edit`) to avoid shell escaping:
   ```text
   @file src/game/Entities/EntitySystem.cs
   @a sym EntitySystem
           public const int MaxBatch = 64;
   @end
   @r match in EntitySystem.Despawn(Entity?)
   if (entity is null || !entity.Active)
           return false;
   @with
   if (entity is null || !entity.Active || entity.SlotIndex < 0)
           return false;
   @end
   ```
   Directives:
   - **Symbol-level (no line numbers)**: `@r sym <Symbol>` (replace member), `@d sym <Symbol>` (delete member, no `@end`), `@a sym <Symbol>` / `@i sym <Symbol>` (insert after/before member, or append to end / insert at start of a `<Type>` body). Disambiguate overloads via `Type.Method(int)`.
   - **Scoped snippet match**: `@r/@a/@i match [in <Symbol>]` with `<pattern>` -> `@with` -> `<replacement>` -> `@end` (indentation-normalized strict single match).
   - **Line-number (legacy/mixed)**: `@a <line>` (`0` = top), `@i <line>`, `@r <start>[-<end>]`, `@d <start>[-<end>]` (no `@end`), `@w` (overwrite whole file); optional `| <anchor>`.
2. **Pre-edit atomic baseline**: Line, `sym`, and `match` directives may be mixed in one draft; all resolve against the pre-edit `git HEAD` `SyntaxTree`, validate non-overlap atomically, and apply bottom-to-top internally.
3. **Apply once and read silent diagnostics (compile + `SbLint`)**:
   ```sh
   ./src/tools/SbCli/sb apply .local/agent-edits
   ```
   - **Validation failure (exit `2`)**: Zero files written; drafts stay intact with ambiguity/preview diagnostics.
   - **0 diagnostics (exit `0`)**: **0 bytes on stdout/stderr** and applied drafts are auto-deleted.
   - **Compile or `SbLint` diagnostics (default exit `0`)**: Edited files remain on disk and compact `path:line [ID] msg` lines print (Warnings labeled `warning:` do not trigger `--strict-exit` exit `1`; pass `--no-lint` to skip `SbLint`).

## 5. Apply results

- On `<type>/<issue>-<slug>`, `sb apply` commits changed targets before diagnostics. Use the new HEAD for fixes. On commit failure, inspect `git status` before retrying.
- `--worktree` skips clean-target checks and automatic commits. Review and commit these changes manually on your Issue branch.
- For recurring failures try `sb memory query <keyword>`. Link a verified repair with `sb memory resolve <id> "<summary>"`. Keep decisions in the Issue or PR.

## 6. AGY Guard Hook & Full Reference

- In Antigravity (AGY), `.agents/hooks.json` registers a reversible `PreToolUse` guard (`SB_CLI_GUARD=edit|strict|off`, default `edit`) that redirects built-in `src/**/*.cs` edits to this workflow while leaving docs, images, configs, and `.local/` untouched.
- See [REFERENCE.md](REFERENCE.md) for all `sb` commands, options, draft syntax, daemon controls, exit codes, AGY capability boundaries, and troubleshooting.
