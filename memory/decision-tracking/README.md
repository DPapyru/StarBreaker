# Decision Tracking Directory (`memory/decision-tracking/`)

本目录用于存放由项目通用 Skill [issue-decision-tracker](../../.agents/skills/issue-decision-tracker/SKILL.md) 产出的 **GitHub Issue 决策演变与偏移追踪快照**（Issue #29）。

## 目录定位与边界

- **只读可追溯镜像**：本目录下的文件严格基于远程 GitHub Issues（先读取 Closed Issues 建立基线，再读取 Open Issues 捕获待定改动）整理，仅作决策演变的可视化快照与对照索引。
- **不充当本地决策源**：依据 [项目规范](../../coding-docs/项目规范.md)、[AGENT 记忆规范](../../coding-docs/To-AGENT-记忆.md) 与 [AGENTS.md](../../AGENTS.md)，远程 GitHub Issues / PRs 是项目决策的唯一真实来源；严禁在本目录写入未经 Issue 拍板的本地想法、对话过程或临时计划。
- **与命令失败记忆严格隔离**：构建/运行/环境的失败命令行与修复记录仍按 `project-memory` 规范追加至 `../<topic>.md`（禁止删改历史）；本目录不混入环境故障日志，也不替代 Git 提交历史充当代码 changelog。
- **触发约束**：仅在用户主动触发或明确批准调用 `issue-decision-tracker` 时生成或更新快照文件，Agent 不得后台自动写入。

## 文件命名规范

采用小写 kebab-case，按范围或时间切片命名，避免同一议题重复堆砌冗余文件：

- 全仓周期快照：`YYYY-MM-DD-<scope>.md`（例如 `2026-12-09-project-drift.md`）
- 专项主题追踪：`<topic>-drift.md`（例如 `entity-combat-drift.md`、`workflow-rules-drift.md`）

## 快照内容结构（Mermaid + 精简文字）

每个追踪快照应保持简明，仅包含可追溯到具体 `#N` / PR `#M` 的事实，按以下三部分组织：

1. **元信息头**：记录快照日期、覆盖的 Closed Issue 范围与 Open Issue 范围，以及只读追溯声明。
2. **GitHub 兼容 Mermaid 流程图（`flowchart TD` 或 `flowchart LR`）**：
   - 使用 `subgraph` 区分 `已关闭基线 (Closed Issues)` 与 `待推进与偏移演进 (Open Issues)`；
   - 含括号、方括号、冒号或 `#` 的节点标签必须加双引号（例如 `I19["#19 实体层重构 (Closed, PR #20)"]`）；
   - 禁止使用 HTML 标签（如 `<br/>`）或 GitHub 不支持的图表语法。
3. **精简文字对照表与待拍板清单**：
   - 列出 `变更链路 | 变更类型 | 依据 Issue / PR | 偏移说明`，每条结论必须注明 `#N`；
   - 单独标出 Open Issue 中标注「存疑 / 不确定」的待决策项，交由人类在远程 Issue 内拍板。
