**READ ./coding-docs/项目规范.md**

工作前激活并遵循项目记忆 Skill [project-memory](./.agents/skills/project-memory/SKILL.md)，查阅 [通用记忆](./memory/README.md) 中与当前任务相关的记录，按 [记忆规范](./coding-docs/To-AGENT-记忆.md) 追加失败命令与修复记录。

查询或修改 `src/` 下 C# 代码时，遵循开源 CLI 协作工作流 Skill [cli-dotnet-workflow](./.agents/skills/cli-dotnet-workflow/SKILL.md)（优先经 `./src/tools/SbCli/sb`、`rg`、`sed -n` 查询，经 `.local/agent-edits/` 单文件草稿 + `sb apply` 批量编辑与静默增量诊断）。

## Global Rules

- **Comments & Code:** Limit code comments to an absolute minimum; only `TODO` comments with a concrete trigger condition or Issue reference (e.g. `// TODO(#15): ...`) are permitted. Avoid all other explanatory or narrative comments. Make the smallest necessary changes; reuse existing code whenever possible; avoid unnecessary scope expansion or template design patterns.
- **File Granularity & Architecture:** Do not write monolithic files, and do not over-fragment into tiny SOLID interfaces that inflate context tracking for humans and AI. Prefer cohesive modules or C# `partial class` splits. Follow the 9-step human-AI workflow in `./coding-docs/项目规范.md`; when modified files depend on newly added files and the user questions them, explain *why* and *what* with both formal term definitions and plain-language explanations.
- **Architecture Diagrams:** When replying or writing PR, Issue, or architecture explanations involving system structure, module relationships, call flows, or multi-file changes, draw GitHub-compatible Mermaid diagrams (using fenced `mermaid` blocks such as `flowchart`, `sequenceDiagram`, `classDiagram`, or `stateDiagram-v2`; quote labels containing parentheses or brackets, e.g. `id["Label (Info)"]`, and avoid unsupported diagram types, syntax, or HTML tags) so humans can quickly understand the architecture and perform Code Review.
- **Images:** With explicit user authorization, you may read images autonomously.
- **Skills:** Aside from the repository workflow skills ([project-memory](./.agents/skills/project-memory/SKILL.md) and, when querying or editing C# code under `src/`, [cli-dotnet-workflow](./.agents/skills/cli-dotnet-workflow/SKILL.md)), all other project or external skills MUST wait for explicit user approval or direct user invocation before an agent uses them.
- **Testing & Refactoring:** Do not enforce TDD/DDD. Write behavioral and usage-intent tests under `src/tests/` before/alongside refactoring so tests verify invariant behavior across changes. Test timestamps and git commit hashes are tracked by CI, not manually written in test files.
- **Documentation vs. Git:** Avoid redundant documentation. Documents must strictly reflect the current architecture, never act as a changelog (Git handles history). Do not create standalone `TODO.md`; manage TODOs through Git commit messages, PRs, or issues.
- **Agent Permissions:** Implementation agents MUST NOT modify documentation files directly. They may only propose documentation changes. Only designated documentation subagents (or the main agent acting as the doc writer) can write to docs.
- **Main Agent Role:** When sub-agents are authorized and deployed by the user, the main agent must only report/supervise and refrain from doing the work itself, unless explicitly instructed otherwise by the user.
- **Execution Pace:** Execute only one step per turn. Proceed step-by-step rather than completing everything at once, unless explicitly authorized by the user.

## Issues & Pull Requests

- **Issue First:** Any non-trivial change starts as an issue. Work discovered mid-flight gets a follow-up issue in the same PR, not a silent scope creep.
- **One Branch Per Issue:** Name the branch `<type>/<issue-number>-<slug>` (e.g. `feat/12-mud-tentacle`). Never commit directly to the integration branch.
- **Feature-Branch Micro-Commits & Squash PR Summary:** On feature branches, commit frequently in small batches (e.g. after each `sb apply`) to refresh `git HEAD` as the line-number and rollback baseline; summarize the complete changes, verification results, and trade-offs in the PR body for Squash Merge.
- **PR Closes The Issue:** The first line of the PR body is `Closes #N`. Below it: what changed, how it was verified, and anything deliberately left out.
- **PR Scope:** A PR contains only the issue's work. Unrelated fixes branch off separately.
- **Planning Lives In Issues:** Plans, progress notes, and acceptance criteria go into issue comments or the PR body — never into commits, temporary markdown, or the codebase.
- **AI Identity in Issues & PRs:** Any Issue, Issue comment, or PR body written or assisted by an agent MUST explicitly declare its AI identity at the top of the content. Decisions belong in remote Issues, never in local agent memory or temporary docs.
- **Agents Do Not Merge:** Agents may commit, push feature branches, open PRs, and respond to review. They never merge, never force-push a shared branch, and never close someone else's PR. Self-review by the author is a description, not an approval.
