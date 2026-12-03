# 三 Agent 角色分工（骨架 v2）

> 本文件只补充三 Agent 的角色、账号和成本原则，不覆盖 main 的 `AGENTS.md`。
> 与 main 的 `AGENTS.md` 冲突时，以 main 的 `AGENTS.md` 为准。
> `AGENTS.md` 是唯一正式规则入口：全程简体中文、说人话、先对齐后动手；未经用户明确同意，严禁 commit、push、rebase、删文件。

## 角色与账号

| 角色 | 谁 | GitHub 账号 | 职责 |
| --- | --- | --- | --- |
| 项目负责人 / 大脑 | 云端 ChatGPT / Codex，由 nicelinke 操作 | nicelinke | 顶层规划、拆任务、定优先级、最终审核 |
| 员工 | 本地编程助手 | taoel | 按 Issue 执行，一个任务一个分支，做完提 PR |
| 秘书 / 监工 | Muse | nowtao | 传话、拆任务、盯进度、首轮对抗审查 |

## 成本原则

- Codex 额度贵，只做规划和终审，不做轮询监控，不拿它盯进度。
- 日常检查和首轮审查交给 Muse（nowtao）。
- 执行用低成本模型，任务切小，每个任务控制在 1 小时内。

## 规划来源（不另建空模板）

本骨架不建空的 `docs/PLAN.md`。规划以仓库现有的文件为准：

- 现在做到哪、下一步做什么：`HANDOFF.md`
- 每个目录是干嘛的、以后搬到哪：`PROJECT_MAP.md`
- 产品定义与范围、M0–M4 / P0 / P1：`docs/product/01_PRODUCT.md`
- 决策记录：`docs/decisions/`（ADR-001–006、`08_AI_AGENT_RULES_DECISIONS.md`、`09_DIRECTION_RESET.md`）
- 审查流程：`docs/REVIEW.md`
- 工作空间：`docs/WORKSPACE.md`
- 给大脑的提示词：`docs/CODEX_PROMPT.md`

## 第一个里程碑：待 nicelinke 填

- 目标：（待 nicelinke 补全）
- 第一个 1 小时内可执行的小任务：（待 nicelinke 补全）
- 验收标准：（待 nicelinke 补全）

## 工作流

1. 人类给目标。
2. nicelinke（云端 Codex）写规划，重大决定记进 `docs/decisions/`，并同步到 GitHub。
3. Muse（nowtao）把规划拆成小任务，写成 Issue，写清目标、验收标准、能改哪些文件、分支名。
4. taoel 按 Issue 干活，一个任务一个分支，推分支、提 PR。
5. Muse 首轮对抗审查：对照规划、检查幻觉和漏洞，不合格打回。
6. nicelinke 第二轮审查：方向、架构、验收。
7. 人类最终决定部署。
