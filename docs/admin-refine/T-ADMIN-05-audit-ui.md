# T-ADMIN-05 · Admin 审计查询与导出 UI

- 卡号：`T-ADMIN-05`
- 分支：`feat/admin-refine`
- 日期：2026-11-25
- 档位：重
- 验收档：验证档
- 归属：M3 待办“审计治理”的 Admin 查询/导出部分
- 状态：**完成（验证档）；导出角色已用临时 `auditor` 真实验收并停用；AC-05-04 无权限视图仍由自动化覆盖**

## 1. 目标

在不改服务端审计逻辑的前提下，为 Refine 后台补一个审计查询页：

1. 有 `audit.read` 的账号可查看最近审计事件，并按动作精确筛选。
2. 有 `audit.export` 的账号可导出最近 500 条 JSON。
3. 导出必须填写原因并经过 TOTP step-up；导出原因由服务端写入 `admin.sensitive_operation`。
4. 没有权限时页面明确提示，不发送列表请求、不渲染空表。

## 2. 服务端契约（沿用，不改）

| 接口 | 权限 | 约束 |
| :--- | :--- | :--- |
| `GET /admin/audit?action=&limit=` | `audit.read` | `limit` 1–100，默认最多 50；返回 `id/actorId/action/targetType/targetId/correlationId/metadataRedacted/createdAt` |
| `POST /admin/audit/export` | `audit.export` + step-up | `reason` 1–256 字；固定最近 500 条；返回 `{exportedAt,count,events}`；写入 `admin.sensitive_operation` |

角色权限现状：`owner`/`ops` 有 `audit.read`，无 `audit.export`；`secops`/`auditor` 有 `audit.read` + `audit.export`。四角色均有 `audit.read`。

## 3. UI 契约

- 入口：`/admin-next/audit`，左侧菜单“审计”，页头标题“审计日志”。
- 页面结构：页头 + 权限标签；筛选卡（动作输入、刷新、导出入口）+ 表格卡。
- 表格列：时间、动作、操作者、目标、关联号、附加字段。
- 附加字段列只显示字段数量；点击打开 Drawer，查看脱敏 JSON。
- 空态：无筛选时“暂无审计事件”；有筛选时“当前筛选没有审计事件”。
- 无 `audit.read`：只显示黄色提示，不渲染筛选卡和表格。
- 无 `audit.export`：不显示“导出审计”按钮，权限标签显示“只读查询”。
- 导出弹窗：原因必填 2–256 字；step-up 过期时先弹 TOTP，验证成功后自动重试导出；成功后下载 JSON，文件名含导出时间。
- 明确不做：编辑/删除审计事件、按时间范围查询、分页、导出 CSV、改保留期。

## 4. 验收口径

| 编号 | 检查项 |
| :--- | :--- |
| AC-05-01 | `/admin-next/audit` 可加载，菜单与页头正确 |
| AC-05-02 | 有 `audit.read` 时列表来自 `GET /admin/audit`，字段与接口一致 |
| AC-05-03 | 动作筛选精确生效，刷新后筛选保持 |
| AC-05-04 | 无 `audit.read` 时不发请求、不渲染表格，只显示权限提示 |
| AC-05-05 | 无 `audit.export` 时不显示导出入口；有 `audit.export` 时显示 |
| AC-05-06 | 导出原因少于 2 字或超过 256 字被拦截 |
| AC-05-07 | 导出遇到 403 step-up 先弹 TOTP，验证后自动重试，成功下载 JSON |
| AC-05-08 | 附加字段 Drawer 显示脱敏 JSON |
| AC-05-09 | 订单页和旧 `/admin-console` 回归正常 |
| AC-05-10 | 前端测试、构建、服务端单测与 e2e 通过 |

## 5. 明确边界

- 本轮只做 Admin 查询与导出 UI；审计保留期、导出策略、审计数据清理仍属 M3 审计治理未完成项。
- 不修改用户、订单、订阅、审计数据。
- 不依赖 CDR 窗口，不触碰 CDR 2026 用户实例。
- 不 push、不合并、不发版。

## 6. 回滚

- 前端回退：`git revert <本卡提交>` 可撤销审计页、菜单、API 封装与样式。
- 服务端未改代码，无需数据库迁移。
- 旧 `/admin-console` 始终保留，可继续作为回退入口。
