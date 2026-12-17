Closes #<issue-number>

> **AI 身份声明**：本 PR 由 <Agent / 模型名称> 编写/协助并完成验证。

## 变更概述与目标

<!-- 简明说明本 PR 解决的问题、目标与核心设计 -->

## 文件级变更清单

### 新增文件（Add）

| 文件路径 | 职责与新增目的 |
| :--- | :--- |
| `path/to/new-file.cs` | 说明该文件的职责与为什么需要新增 |

### 修改文件（Modify）

| 文件路径 | 具体改动内容 | 修改目的 |
| :--- | :--- | :--- |
| `path/to/modified-file.cs` | 说明具体改了哪些符号/逻辑 | 说明为什么要这样改 |

## Modify → Add 依赖说明（专业名词 + 白话）

<!-- 若修改文件依赖了新增文件，按项目规范第 9 步先给出专业名词定义，再用白话解释为什么这样依赖；无则写“无新增跨文件依赖”。 -->

- **<符号/模块关系>**
  - **专业定义**：
  - **白话解释**：

## 架构与调用流程图

```mermaid
flowchart LR
    A["输入 / 调用入口"] --> B["核心处理模块"]
    B --> C["输出 / 状态更新"]
```

## 验证结果

- [ ] `dotnet format`（game / tests / tools）通过
- [ ] `dotnet build StarBreaker.sln -c Release` 通过
- [ ] `StyleCheck` 与 `ComplexityCheck` 通过
- [ ] `dotnet test StarBreaker.sln -c Release --no-build` 全量通过（填写通过数）

## 取舍与未覆盖范围

<!-- 说明已知取舍、未覆盖场景或待实机手感验证项 -->
