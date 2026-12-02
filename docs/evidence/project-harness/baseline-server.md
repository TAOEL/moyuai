# 迁移前基线：Cloud（T-009）

| 项目 | 值 |
| :--- | :--- |
| 执行日期 | 2026-12-02 |
| 分支 / HEAD | `feat/web-v2-delivery` / `efc0bb9…` |
| 原始输出 | `.spec-flow/active/moyu-project-harness/evidence/t009-server.txt` |

| 命令 | 退出码 | 说明 |
| :--- | ---: | :--- |
| `npm run test:server` | 0 | Jest `--runInBand` 全量单测通过 |
| `npm --prefix server run build` | 0 | `nest build` 通过 |

**未执行**：`npm run test:server:e2e`（需数据库、会改业务数据）、`test:health`（需要宿主与常驻服务）。这两项按设计不纳入迁移前基线，迁移后仅在隔离环境补测。

迁移后比对口径：同两条命令在 `services/cloud` 下退出码 0。注意 `scripts/release` 里的 `serverRoot` 必须在 B4 与目录同批切换，不能提前指向尚不存在的 `services/cloud`。
