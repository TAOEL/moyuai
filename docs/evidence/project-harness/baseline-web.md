# 迁移前基线：用户端与管理端（T-010）

| 项目 | 值 |
| :--- | :--- |
| 执行日期 | 2026-12-02 |
| 分支 / HEAD | `feat/web-v2-delivery` / `efc0bb9…` |
| 原始输出 | `.spec-flow/active/moyu-project-harness/evidence/t010-web.txt` |

| 命令 | 退出码 |
| :--- | ---: |
| `npm run test:user-web` | 0 |
| `npm run build:user-web` | 0 |
| `npm run test:admin-web` | 0 |
| `npm run build:admin-web` | 0 |

四条命令全部通过，无既有失败。迁移后比对口径：同四条命令在 `apps/user-web`、`apps/admin-web` 下退出码 0。

补充：`user-web/tsconfig.tsbuildinfo` 属于构建产物且当前被 Git 跟踪出现修改（未提交），迁移时按排除规则处理，不进快照清单的可重建类别之外的部分需在 B3 单独确认。
