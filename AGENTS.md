- **Memory:** Before work, read `memory/README.md` and task-relevant `memory/*.md`. Load `.agents/skills/project-memory/SKILL.md` (per `coding-docs/To-AGENT-记忆.md`) only when recording command/env failures.
- **C# CLI Workflow:** For `src/` C# queries/edits, follow `.agents/skills/cli-dotnet-workflow/SKILL.md` (`./src/tools/SbCli/sb`, `rg`, `sed -n` for query; `.local/agent-edits/` single-file drafts + `sb apply` for batch edit & silent diag; batch multiple queries/reads, multi-draft writes + `sb apply`, or build/test chains into one shell command).

## Global Rules

- **Code & Comments:** Minimal diff; reuse existing code; no scope creep or boilerplate design patterns. No comments except trigger/Issue-linked `TODO` (e.g. `// TODO(#15): ...`). Reserve `const` for immutable constants/local magic-number elimination; use `public static readonly` presets and configurable instance properties/configs for tunable defaults (computed values as expression properties). Prefer C# property `set` over single-arg `SetXxx()` duplicating a property, name overwrite methods explicitly (e.g. `AddOrReplace*`), and avoid hot-path allocations/string interpolation.
- **Structure:** Cohesive modules or C# `partial class`; avoid monoliths and tiny SOLID interfaces. 9-step workflow in `coding-docs/项目规范.md` (read on demand); if user questions modified files depending on new files, explain why/what in formal terms + plain language.
- **Mermaid:** For architecture, flows, or multi-file changes, include GitHub `mermaid` (`flowchart`/`sequenceDiagram`/`classDiagram`/`stateDiagram-v2`; quote `()`/`[]` labels, no HTML).
- **Testing:** No TDD/DDD; write behavioral/intent tests in `src/tests/` before or alongside refactors. Use Chinese XML `<summary>` comments, keep tests unitized (one clear behavior per test), and compress repetitive scenarios with `[Theory]`/`[MemberData]` (+ assertion delegates).
- **Approvals & Pace:** Other skills (beyond `project-memory` / `cli-dotnet-workflow` above) and autonomous image reads require explicit user approval. One step per turn unless authorized otherwise.
- **Docs & Roles:** Docs reflect current architecture only (no changelogs/`TODO.md`). Impl agents propose doc changes only; only doc subagents or main agent as doc writer edit docs. When user-authorized subagents run, main agent supervises/reports only unless instructed otherwise.

## Issues & PRs

- **Issue & Branch:** Non-trivial work starts as an Issue; mid-flight findings -> follow-up Issues. One branch per Issue (`<type>/<issue>-<slug>`); never commit to integration branches. Feature branches: frequent micro-commits (e.g. after `sb apply`) to refresh `git HEAD`.
- **PRs, Decisions & AI Identity:** PRs stay single-Issue scoped, start with `Closes #N`, follow `.github/PULL_REQUEST_TEMPLATE.md` (Add/Modify file-level change list & purpose, formal + plain-language explanation for Modify→Add dependencies, Mermaid diagram, verification, trade-offs, and omissions) for Squash Merge. Plans, progress, acceptance criteria, and decisions live in remote Issues/PRs only (never commits, temp markdown, or local memory). Declare AI identity at top of every agent-authored/assisted Issue, comment, or PR.
- **Permissions:** Agents may commit, push feature branches, open PRs, and reply to review — never merge, force-push shared branches, or close others' PRs (self-review ≠ approval).
