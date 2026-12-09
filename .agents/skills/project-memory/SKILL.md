---
name: project-memory
description: Consult and append StarBreaker shared repository memory (./memory/) and local environment notes (./.local/) while keeping memory workflows user-editable and self-updatable. Use when starting any repository task, troubleshooting failed commands or build/runtime issues, appending a command failure and fix, or updating project memory workflows.
---

# Project Memory

Cross-agent, open-source, user-editable Skill for reading and maintaining StarBreaker project memory across Antigravity, Codex, Claude Code, Gemini CLI, OpenCode, and Cursor.

## Authoritative Files

- [./memory/README.md](../../../memory/README.md) — Shared rules and index of topic memory files.
- [./memory/fna-native-libraries.md](../../../memory/fna-native-libraries.md) — Recorded FNA, build, sandbox, and runtime failures/fixes.
- [./coding-docs/To-AGENT-记忆.md](../../../coding-docs/To-AGENT-记忆.md) — Memory specification (scopes, required fields, forbidden content).
- `./.local/` — Gitignored machine-local environment notes only (optional).

## Workflow

1. **Before work:** Read `./memory/README.md` and every relevant `./memory/*.md` topic file (e.g., `./memory/fna-native-libraries.md`). Check `./.local/` when machine-specific configuration matters.
2. **On command failure or environment fix:** Append a record to the matching `./memory/<topic>.md` file (or add a new topic file and link it from `./memory/README.md`) with:
   - **Failed command (`失败的命令行`):** `git rev-parse HEAD` + exact failed command.
   - **Applied fix (`执行的修复`):** `git rev-parse HEAD` + `git diff` (or exact workaround/command delta if no tracked file changed) + brief factual summary (`修复方案 + 修复结果`, no narrative, no emotional wording).
3. **Verify before commit:** Run `git diff -- memory/` to confirm prior entries remain untouched and no forbidden content was added.

## Record Template & Example

```markdown
- 失败的命令行
  - `git rev-parse HEAD`: `<40-char-sha>`
  - 命令: `<exact-failed-command>`（<concise failure output or exit code>）
- 执行的修复
  - `git rev-parse HEAD`: `<40-char-sha>`
  - `git diff`: `<diff summary, modified files, or 无仓库文件修改>`
  - 描述: <修复方案 + 修复结果（严禁叙事与情绪化表达）>
```

Example (from `./memory/fna-native-libraries.md`):

```markdown
- 失败的命令行
  - `git rev-parse HEAD`: `d74bdd2c1667881218eeecd59e4d2ef70802cca7`
  - 命令: `gh issue list --repo DPapyru/StarBreaker --state open --limit 50 --json number,title,url`（沙箱内无法连接本机代理）
- 执行的修复
  - `git rev-parse HEAD`: `d74bdd2c1667881218eeecd59e4d2ef70802cca7`
  - `git diff`: 无仓库文件修改
  - 描述: 通过授权网络以相同命令重试并成功取得 Issue 列表，无需修改游戏代码或配置。
```

## Guardrails

- **Append-only:** NEVER remove or overwrite existing records in `./memory/` (`上述记忆内容禁止被移除`).
- **Forbidden content:** NEVER store architectural/product decisions, user conversations, plans, TODOs, or secrets in `./memory/` or `./.local/`. Decisions belong exclusively in remote GitHub Issues/PRs.

## User Editing & Self-Updating

- **User-editable:** Users may edit this Skill, `./memory/*.md`, or `./.local/` directly at any time to refine rules or add topics.
- **Self-updatable:**
  - Agents append command failures/fixes directly to `./memory/<topic>.md` and link any newly created topic file in `./memory/README.md`.
  - Updates to `SKILL.md` or `REFERENCE.md` follow `AGENTS.md` documentation permissions and Issue-first governance: preserve user edits, keep `SKILL.md` under 100 lines, and move extended details into [REFERENCE.md](REFERENCE.md).

## Reference

See [REFERENCE.md](REFERENCE.md) for extended valid/invalid examples, topic-file creation steps, and cross-agent compatibility notes.
