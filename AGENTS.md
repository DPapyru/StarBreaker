**READ ./coding-docs/项目规范.md**

工作前查阅 [通用记忆](./memory/README.md) 中与当前任务相关的记录，按 [记忆规范](./coding-docs/To-AGENT-记忆.md) 追加失败命令与修复记录。

## Global Rules

- **Comments & Code:** Limit code comments to an absolute minimum; almost never add comments. Make the smallest necessary changes; reuse existing code whenever possible; avoid unnecessary scope expansion.
- **Images:** With explicit user authorization, you may read images autonomously.
- **Documentation vs. Git:** Avoid redundant documentation. Documents must strictly reflect the current architecture, never act as a changelog (Git handles history). Do not create standalone `TODO.md`; manage TODOs through Git commit messages, PRs, or issues.
- **Agent Permissions:** Implementation agents MUST NOT modify documentation files directly. They may only propose documentation changes. Only designated documentation subagents (or the main agent acting as the doc writer) can write to docs.
- **Main Agent Role:** When sub-agents are authorized and deployed by the user, the main agent must only report/supervise and refrain from doing the work itself, unless explicitly instructed otherwise by the user.
- **Execution Pace:** Execute only one step per turn. Proceed step-by-step rather than completing everything at once, unless explicitly authorized by the user.

## Issues & Pull Requests

- **Issue First:** Any non-trivial change starts as an issue. Work discovered mid-flight gets a follow-up issue in the same PR, not a silent scope creep.
- **One Branch Per Issue:** Name the branch `<type>/<issue-number>-<slug>` (e.g. `feat/12-mud-tentacle`). Never commit directly to the integration branch.
- **PR Closes The Issue:** The first line of the PR body is `Closes #N`. Below it: what changed, how it was verified, and anything deliberately left out.
- **PR Scope:** A PR contains only the issue's work. Unrelated fixes branch off separately.
- **Planning Lives In Issues:** Plans, progress notes, and acceptance criteria go into issue comments or the PR body — never into commits, temporary markdown, or the codebase.
- **Agents Do Not Merge:** Agents may commit, push feature branches, open PRs, and respond to review. They never merge, never force-push a shared branch, and never close someone else's PR. Self-review by the author is a description, not an approval.
