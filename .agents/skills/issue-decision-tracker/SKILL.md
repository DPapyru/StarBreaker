---
name: issue-decision-tracker
description: Tracks StarBreaker decision changes and scope drift across Closed and Open GitHub Issues using GitHub-compatible Mermaid flowcharts and concise text snapshots under ./memory/decision-tracking/. Use when and ONLY when explicitly invoked or approved by the user (仅用户主动触发) to audit decision drift, trace superseding issues, or update decision-tracking snapshots.
---

# Issue Decision Tracker

Cross-agent Skill (Antigravity, Codex, Claude Code, Gemini CLI, OpenCode, Cursor) for reconstructing project decision evolution from remote GitHub Issues in `DPapyru/StarBreaker`.

## Trigger Mode (Strict)

- **User-initiated only (仅用户主动触发):** NEVER auto-load or auto-run this Skill proactively. Wait for explicit user invocation or approval before executing it (aligned with `#23` and `#29`).

## Storage & Governance Boundary

- **Output directory:** [./memory/decision-tracking/README.md](../../../memory/decision-tracking/README.md) (`./memory/decision-tracking/`).
- **Authoritative rules:** [./AGENTS.md](../../../AGENTS.md) and [./coding-docs/To-AGENT-记忆.md](../../../coding-docs/To-AGENT-记忆.md).
- **Read-only traceability mirror:** Records under `./memory/decision-tracking/` MUST strictly reflect remote GitHub Issues (`#N`) and linked PRs (`#M`). NEVER invent decisions, record chat transcripts, or store unapproved local plans.
- **Isolation from command-failure memory:** Never edit or delete prior entries in `./memory/*.md` (`上述记忆内容禁止被移除`). Command failures belong in `./memory/<topic>.md`, never in `decision-tracking/`.

## Workflow

1. **Read Closed Issues first (Baseline):** Fetch all Closed Issues (titles, bodies, comments, timestamps) sorted ascending by `#number`, plus linked PRs, to establish accepted baseline decisions.
2. **Read Open Issues second (Pending & Drift):** Fetch all Open Issues (titles, bodies, comments) sorted ascending by `#number` to capture pending proposals, rule patches, and uncertainty flags.
3. **Detect Decision Changes & Drift:** Compare Closed vs. Open Issues (and earlier vs. later Issues) to classify:
   - **Superseded / Reversed** decisions (e.g., `#1 -> #19`, `#11 -> #28`).
   - **Refactored / Re-scoped** commitments (e.g., `#19 -> #21`, `#7 -> #27`).
   - **New Dependencies / Open Questions** (`存疑` / `不确定` items awaiting human sign-off).
   - Cite exact Issue `#N` and PR `#M` for every node and transition.
4. **Output & Save Mermaid + Text Snapshot:** Present a GitHub-compatible Mermaid `flowchart TD` or `flowchart LR` plus concise text summary/table, and save it under `./memory/decision-tracking/<scope-or-date>.md` (following `AGENTS.md` documentation permissions):
   - Always quote labels containing parentheses, brackets, colons, or `#` (e.g., `I19["#19 实体层重构 (Closed, PR #20)"]`).
   - Avoid HTML tags (no `<br/>`) and unsupported Mermaid diagram types.
   - Separate Closed baseline nodes from Open pending/drift nodes using `subgraph`.
5. **Verify:** Confirm every claim cites `#N`/`#M`, `git diff --check` passes, and no unrelated `./memory/*.md` logs were modified.

## Verified `gh` Commands (`DPapyru/StarBreaker`)

Pass `--json` explicitly (`gh issue view` without `--json` fails on `gh v2.45.0` due to deprecated `projectCards`; `closedByPullRequestsReferences` and `closingIssuesReferences` are also unavailable):

```bash
gh issue list --repo DPapyru/StarBreaker --state closed --limit 100 \
  --json number,title,createdAt,closedAt,body,comments,url --jq 'sort_by(.number)'

gh issue list --repo DPapyru/StarBreaker --state open --limit 100 \
  --json number,title,createdAt,updatedAt,body,comments,url --jq 'sort_by(.number)'

gh pr list --repo DPapyru/StarBreaker --state all --limit 100 \
  --json number,title,state,baseRefName,headRefName,mergedAt,body,url --jq 'sort_by(.number)'
```

## Reference

See [REFERENCE.md](REFERENCE.md) for single-issue `gh issue view --json` / `timeline` recipes, drift classification taxonomy, Mermaid + text snapshot template, and verification checklist.
