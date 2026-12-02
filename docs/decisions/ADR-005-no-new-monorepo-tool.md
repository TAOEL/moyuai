# ADR-005：不引入新的 monorepo 包管理工具

- 状态：已采纳（2026-12-02）
- 相关：`package.json`、`check:project`

## 背景

目录改成 `apps / services / packages / clients` 后，常见做法是引入 pnpm workspaces、Nx、Turborepo 等工具统一管理依赖与构建。但本仓库现状是：各工程有独立 `package.json` 与锁文件，根目录只用 `npm --prefix` 转发命令，云端的数据库迁移、Prisma 生成、CDR 的 .NET 构建都不在 npm 生态内。

## 选项

| 选项 | 做法 | 代价 |
| :-- | :-- | :-- |
| A | 引入 pnpm workspaces / Nx | 需重装依赖、改 CI 与发布脚本；与 .NET、Prisma 生成流程仍要单独编排 |
| B | 保持根 `npm --prefix` 转发 | 没有依赖统一提升与缓存优化，但零迁移风险 |
| C | 什么都不做 | 根目录没有统一入口，命令得记各工程路径 |

## 决定

采用 B：保留各工程独立依赖，根 `package.json` 只做命令转发与门禁（`test:*`、`build:*`、`check:*`）。

## 理由

本次目标是“目录可长期维护”，而不是“构建提速”。引入新工具会带来依赖重装、锁文件冲突、CI 改造三类风险，收益（缓存/并行）在当前规模下不明显；而 `--prefix` 方案已验证可用，且不需要装任何新东西（符合“不擅自装依赖”的红线）。

## 影响

- 根命令清单变长，但一目了然；新增工程时要记得在根 `package.json` 补一条转发。
- `check:project` 会校验 `--prefix` 指向的目录真实存在，防止搬目录后命令悄悄指向空气。
- 依赖安装仍需分别执行（README 已列全）。

## 验证

迁移后 `test:user-web`、`build:user-web`、`test:admin-web`、`build:admin-web`、`test:server` 全部通过；`check:project` 校验所有 `--prefix` 目录存在。

## 回退限制

若将来确实需要 workspace 能力（例如共享组件包要被两个应用直接引用），应单独立项评估，并同步改发布脚本与 CI；不能“顺手”切换，否则发布链路会在无人察觉时断掉。
