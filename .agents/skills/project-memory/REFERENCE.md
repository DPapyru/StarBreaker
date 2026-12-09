# Project Memory Reference

Extended rules and examples for `.agents/skills/project-memory/SKILL.md`. The authoritative specification remains [./coding-docs/To-AGENT-记忆.md](../../../coding-docs/To-AGENT-记忆.md).

## Memory Scopes

| Location | Git Tracked | Purpose | Allowed Content |
| :--- | :--- | :--- | :--- |
| `./memory/` | Yes (Open Source) | Shared repository memory | Coding conventions in `README.md`; factual command failures and fixes in `<topic>.md` |
| `./.local/` | No (`.gitignore`) | Machine-local environment | Local SDK paths, proxy or environment notes |

## Valid vs. Invalid Entries

### Valid (Factual Fix Log)

```markdown
- 失败的命令行
  - `git rev-parse HEAD`: `d74bdd2c1667881218eeecd59e4d2ef70802cca7`
  - 命令: `bash ./start.sh`（从游戏目录运行时找不到 `libSDL3.so.0`）
- 执行的修复
  - `git rev-parse HEAD`: `d74bdd2c1667881218eeecd59e4d2ef70802cca7`
  - `git diff`: `src/game/start.sh` 加入 `#!/bin/sh` 并按脚本位置定位项目与原生库
  - 描述: 按脚本所在位置解析项目与 `LD_LIBRARY_PATH`，从仓库根目录、游戏目录和 `/tmp` 均通过 SDL 离屏启动验证。
```

### Invalid (Forbidden in `./memory/` and `./.local/`)

- **Decisions:** "We decided to adopt pattern X over Y after discussing with the user." -> Record decisions in remote GitHub Issues/PRs only.
- **Conversations / Narrative / Emotion:** "The user asked why CI failed and I spent two hours debugging..." -> Remove narrative; keep only command, diff, fix plan, and verified result.
- **Deleting History:** Removing or rewriting prior records in `./memory/*.md` -> Strictly forbidden (`上述记忆内容禁止被移除`).

## Adding Topic Files & Self-Updating

1. When a failure/fix belongs to a new domain not covered by `./memory/fna-native-libraries.md`, create `./memory/<kebab-case-topic>.md` and add a relative link in `./memory/README.md`.
2. When updating `.agents/skills/project-memory/`:
   - Follow `AGENTS.md` documentation permissions and Issue-first governance.
   - Keep `SKILL.md` under 100 lines with valid YAML frontmatter (`name: project-memory`, third-person `description` with `"Use when..."`).
   - Keep references one level deep (`SKILL.md` -> `REFERENCE.md`) and include repo-relative paths (`./memory/...`) alongside relative links (`../../../memory/...`) so Antigravity, Codex, Claude Code, Gemini CLI, OpenCode, and Cursor all resolve cleanly.
