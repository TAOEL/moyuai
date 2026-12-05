# 决策记录（ADR）索引

这里的每份 ADR 只回答一件事：**这个决定为什么这样做、代价是什么、怎么验证、什么情况下不能照做**。
背景与目标见 `.spec-flow/archive/moyu-project-harness/design.md`；执行结果见 `docs/evidence/project-harness/`。

| 编号 | 决定 | 一句话理由 |
| :-- | :-- | :-- |
| [ADR-001](./ADR-001-role-based-directories.md) | 使用 `apps / services / packages / clients` 角色化目录 | 靠目录名就能判断职责，避免“按历史命名”继续劣化 |
| [ADR-002](./ADR-002-dual-backup.md) | 工作区快照 + Git bundle 双层备份 | 未提交工作和提交历史是两类资产，单层必漏一类 |
| [ADR-003](./ADR-003-module-docs-stay-local.md) | 模块文档留在模块旁，根索引统一导航 | 文档要在读代码的人手边，全局视图交给索引 |
| [ADR-004](./ADR-004-evidence-vs-output.md) | 历史证据与未来运行输出分离 | 证据被覆盖就等于没有证据 |
| [ADR-005](./ADR-005-no-new-monorepo-tool.md) | 不引入新的 monorepo 包管理工具 | 目标是可维护不是提速，引入新工具风险和收益不匹配 |
| [ADR-006](./ADR-006-legacy-contracts-exceptions.md) | `legacy`、`contracts`、`tests` 登记为例外保留 | 搬动它们收益为零、破坏面很大 |
| [ADR-007](./ADR-007-agent-roles-and-governance-phases.md) | 三 Agent 角色映射与 G0–G5 治理阶段 | 把角色和治理阶段固定成可追溯决定 |
| [ADR-008](./ADR-008-claude-review-skeleton-fixes.md) | 审查独立性、ADR 批准要求与人类授权边界 | 防止同一视角审两遍，并明确人类决定/授权、Muse 执行 |

## 与旧决策文档的关系

- `08_AI_AGENT_RULES_DECISIONS.md`：早期 AI 协作规则与产品技术决策，**仍是有效依据**。
- `09_DIRECTION_RESET.md`：方向重置决议，**在其适用范围内优先于 08 号**，但仍低于第 3 层根 `AGENTS.md` 与第 2 层人类当前明确决定（分层见根 `AGENTS.md` §十一 第 4 层）。
- 本目录的 ADR 覆盖底座整理的六个结构性取舍，以及 ADR-007/008 的治理决定（共八份）；不重复上述两份的内容。
