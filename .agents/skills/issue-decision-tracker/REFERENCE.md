# Issue Decision Tracker Reference

Extended CLI recipes, drift taxonomy, and output templates for `.agents/skills/issue-decision-tracker/SKILL.md`. Authoritative project rules remain [./AGENTS.md](../../../AGENTS.md), [./coding-docs/To-AGENT-记忆.md](../../../coding-docs/To-AGENT-记忆.md), and [./memory/decision-tracking/README.md](../../../memory/decision-tracking/README.md).

## Verified `gh` CLI Recipes (`DPapyru/StarBreaker`)

Tested on `gh v2.45.0` against `DPapyru/StarBreaker`:

```bash
# 1. Inspect a single Issue safely (avoids deprecated GraphQL projectCards query)
gh issue view <N> --repo DPapyru/StarBreaker \
  --json number,title,state,createdAt,closedAt,labels,body,comments,url

# 2. Inspect PR cross-references and closing commit for Issue #N
gh api repos/DPapyru/StarBreaker/issues/<N>/timeline \
  --jq '[.[] | select(.event == "cross-referenced" or .event == "referenced" or .event == "closed") | {event, pr: .source.issue.number, commit_id}]'
```

### Known CLI & Environment Pitfalls

- **Do NOT run bare `gh issue view <N>`:** On `gh v2.45.0`, the default query requests `projectCards`, which fails with `GraphQL: Projects (classic) is being deprecated`. Always include `--json ...`.
- **Do NOT query `closedByPullRequestsReferences` or `closingIssuesReferences`:** Both fail with `Unknown JSON field` on `gh v2.45.0`. Use `gh pr list --json ...,body` (`Closes #N`) or `gh api repos/DPapyru/StarBreaker/issues/<N>/timeline` instead.
- **Sandboxed environments:** If `gh` fails with auth/proxy errors in sandbox, retry with explicit network authorization (`BypassSandbox: true`) rather than guessing offline data.

## Decision Drift Classification

| Category | Meaning | Example in `DPapyru/StarBreaker` |
| :--- | :--- | :--- |
| **Baseline (`基线确立`)** | Closed Issue + merged PR defining active behavior | `#4` + `#6` -> PR `#5`; `#9` -> PR `#10` |
| **Superseded (`替代/推翻`)** | Later Issue replaces or reverses an earlier decision | `#1` (`struct Entity`) -> `#19` (`partial class Entity`); `#11` -> `#28` (`.sln`, XML docs scope) |
| **Re-scoped (`范围回流/重构`)** | Deferred item (`非目标`) reopened or redesigned | `#7` (no key rebinding) -> `#27` (settings rebind); `#19` (4 components) -> `#21` (damage/defense refactor) |
| **Extension (`新增依赖/演进`)** | Open Issue introduces new subsystem or dependency chain | `#24` (Assets) -> `#27` (Loading); `#25` (Audio) -> `#26` (BPM) |
| **Pending (`待拍板/存疑`)** | Open Issue explicitly marks uncertainty (`存疑` / `不确定`) | `#24` (YAML asset priority), `#25` (struct vs. class SFX) |

## Snapshot Output Template

Save snapshots under `./memory/decision-tracking/<scope-or-date>.md` using this structure:

````markdown
# Decision Tracking Snapshot: <Scope>

- **Generated Date:** YYYY-MM-DD
- **Source:** `DPapyru/StarBreaker` remote GitHub Issues & PRs
- **Closed Issues Covered:** `#...`
- **Open Issues Covered:** `#...`
- **Traceability Note:** Read-only snapshot of remote GitHub Issues (`#N`). Remote Issues remain the single source of truth for decisions.

## Decision Evolution Flowchart

```mermaid
flowchart TD
    subgraph Closed["已关闭基线 (Closed Issues)"]
        I1["#1 实体起步 (Closed, PR #3)"]
        I19["#19 实体层重构 (Closed, PR #20)"]
    end
    subgraph Open["待推进与偏移演进 (Open Issues)"]
        I21["#21 碰撞与伤害重构 (Open)"]
    end

    I1 -->|"架构升级 (struct -> class)"| I19
    I19 -->|"伤害公式未对齐, 拆分重构"| I21
```

## Change & Drift Summary

| Lineage | Type | Source Issues / PRs | Summary & Drift Note |
| :--- | :--- | :--- | :--- |
| `#1 -> #19` | Superseded | `#1` (PR `#3`), `#19` (PR `#20`) | Replaced `struct Entity` with `partial class Entity`, `EntityBlueprint`, and unified 500-slot pool. |
| `#19 -> #21` | Re-scoped | `#19` (PR `#20`), `#21` (Open) | Splits collision/damage into Entity Collision, Damage, Health, and Defense components. |

## Pending Questions (Waiting on Remote Issue Decisions)

- `#24`: Whether YAML-configured asset loading priority is required (`存疑`).
````

## Boundary Matrix

| Artifact | Purpose | Allowed Content | Forbidden Content |
| :--- | :--- | :--- | :--- |
| `./memory/<topic>.md` (`project-memory`) | Operational command memory | `git rev-parse HEAD`, failed command, `git diff`, factual fix summary | Decisions, chat logs, plans, deleting history |
| `./memory/decision-tracking/*.md` (`issue-decision-tracker`) | Decision traceability snapshots | Mermaid flowcharts + concise text citing remote Issue `#N` / PR `#M` | Unapproved local decisions, invented specs, commit changelogs |
| Remote GitHub Issues / PRs | Authoritative governance | User-approved requirements, decisions, patches, acceptance criteria | — |

## Maintenance & Verification Checklist

- [ ] Triggered only by explicit user invocation or approval.
- [ ] Closed Issues read before Open Issues in ascending order.
- [ ] Every node, edge, and bullet cites exact `#N` (and PR `#M` where applicable).
- [ ] Mermaid uses `flowchart TD` or `flowchart LR`, quotes labels with special characters, and avoids HTML tags.
- [ ] No existing `./memory/*.md` failure/fix records altered; `git diff --check` exits 0.
