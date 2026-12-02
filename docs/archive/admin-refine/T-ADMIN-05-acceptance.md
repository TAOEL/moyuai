# T-ADMIN-05 验收记录 · Admin 审计查询与导出 UI

- 卡号：`T-ADMIN-05`
- 分支：`feat/admin-refine`
- 日期：2026-11-25
- 验收环境：Windows 本地；NestJS `http://127.0.0.1:3000`；Refine 同源 `/admin-next`
- 判定：**通过（验证档）；导出角色已用临时 `auditor` 真实验收，验收后已停用**

## 1. 逐条验收

| 编号 | 检查项 | 结果 | 证据 |
| :--- | :--- | :--- | :--- |
| AC-05-01 | `/admin-next/audit` 可加载，菜单与页头正确 | 通过 | 真实浏览器加载 `/admin-next/audit`；左侧“审计”选中，页头“审计日志”，页面标题“审计”；截图 `tadmin05-audit-owner-final-20261125.png` |
| AC-05-02 | 列表来自 `GET /admin/audit`，字段一致 | 通过 | 页面显示时间、动作、操作者、目标、关联号、附加字段；首屏 50 条真实审计事件 |
| AC-05-03 | 动作筛选精确生效 | 通过 | 输入 `admin.auth.login` 后列表只剩该动作；截图 `tadmin05-audit-filter-final-20261125.png` |
| AC-05-04 | 无 `audit.read` 时不请求、不渲染表格 | 通过（自动化） | `audit-page.test.tsx`：`queryOptions.enabled=false`，无 `<table>`，只显示权限提示。真实无权限账号未单独造号 |
| AC-05-05 | 无 `audit.export` 不显示导出入口；有则显示 | 通过（真实 UI） | 本地 `owner` 页面只有“只读查询”，无“导出审计”；临时 `auditor` 页面显示“可导出”和“导出审计”；截图 `tadmin05-audit-auditor-export-20261125.png` |
| AC-05-06 | 导出原因少于 2 字或超过 256 字被拦截 | 通过（真实 UI + 自动化） | 临时 `auditor` 在导出弹窗输入 1 个字，点击后提示“请填写至少 2 个字符的导出原因”，未发导出请求；`validateExportReason` 覆盖空白、1 字、2 字、256 字、257 字五种输入 |
| AC-05-07 | 403 step-up 后 TOTP，验证后自动重试，成功下载 JSON | 通过（真实 UI） | 临时 `auditor` 清除 step-up 后导出返回 403，弹出“需要安全验证”；输入 TOTP 后自动重试并下载 `moyu-audit-20261125-103837.json`，`count=500`、`events=500`；审计列表出现 `admin.sensitive_operation`，Drawer 显示 `reason=T-ADMIN-05 导出验收`、`operation=audit.export`、`exportedEvents=500`；截图 `tadmin05-audit-stepup-20261125.png`、`tadmin05-audit-export-audit-20261125.png` |
| AC-05-08 | 附加字段 Drawer 显示脱敏 JSON | 通过 | 点击“2 项”打开“审计事件详情”，显示 `mfaVerified`、`sessionType` 脱敏 JSON；截图 `tadmin05-audit-drawer-final-20261125.png` |
| AC-05-09 | 订单页和旧 `/admin-console` 回归正常 | 通过 | `/admin-next/orders` 显示筛选卡与空态；旧台登录页正常；截图 `tadmin05-orders-regression-20261125.png`、`tadmin05-legacy-console-regression-20261125.png` |
| AC-05-10 | 测试、构建、服务端回归通过 | 通过 | 见第 2 节 |

补充：1000px 窄屏下表格保持横向滚动，筛选卡换行不溢出；截图 `tadmin05-audit-narrow-20261125.png`。

## 2. 自动化检查

- `admin-web` → `npm test`：**3 个测试文件 / 12 个测试全部通过**
  - `tests/audit-page.test.tsx`：5/5
  - `tests/subscriptions-page.test.tsx`：4/4
  - `tests/data-provider.test.ts`：3/3
- `admin-web` → `npm run build`：`tsc --noEmit` + Vite 通过；3306 modules；产物 `index-DoSUBktA.css` / `index-C5HFj-Rz.js`；仅单包 1,334.94 kB 体积告警，不是错误
- `server` → `npm test -- --runInBand`：6 suites / **30 tests PASS**
- `server` → `npm run test:e2e`：6 suites / **69 tests PASS**
- 服务端未改代码，本轮未新增迁移。

## 3. 实现要点

- 新增 `admin-web/src/pages/AuditPage.tsx`，路由 `/admin-next/audit`。
- `api/client.ts` 新增 `listAuditEvents`、`exportAuditEvents`；`api/types.ts` 新增审计类型。
- `providers/data-provider.ts` 扩展 `audit` 资源，`action` 过滤统一由 `textFromFilters` 读取。
- `AdminShell` 新增“审计”菜单和标题切换。
- 表格列宽收窄到 1440px 下完整可见；长 ID 省略并保留 tooltip，附加字段列只显示字段数量，完整内容进 Drawer。
- 导出固定最近 500 条，原因 2–256 字；下载文件名为 `moyu-audit-YYYYMMDD-HHmmss.json`。

## 4. 导出角色真实验收（2026-11-25）

临时 `auditor` 账号（principal `adm_ff8002f06f17d1c93c9f9f59`）按以下步骤验收；完成后已通过 `AdminPrincipalService.disable` 停用 principal，并把对应用户置为 `disabled`，凭据文件中的密码与 TOTP secret 已移除：

1. 登录后进入 `/admin-next/audit`，页面显示“可导出”和“导出审计”；截图 `tadmin05-audit-auditor-export-20261125.png`。
2. 导出弹窗输入 1 个字符，点击“验证并导出”，被前端拦截并提示“请填写至少 2 个字符的导出原因”。
3. 输入有效原因后导出，因 step-up 过期返回 403，弹出“需要安全验证”；截图 `tadmin05-audit-stepup-20261125.png`。
4. 输入 TOTP 后自动重试，下载 JSON；两次导出均为 `count=500`、`events=500`，首个事件为 `admin.auth.step_up`，证明 step-up 在重试前完成。
5. 审计列表按 `admin.sensitive_operation` 筛选，顶部出现本次导出记录；Drawer 显示 `{"reason":"T-ADMIN-05 导出验收","operation":"audit.export","exportedEvents":500}`；截图 `tadmin05-audit-export-audit-20261125.png`。
6. 退出后回到登录页；数据库核对 principal `disabled`、user `disabled`、activeSessions=0。

## 5. 未完成与边界

- **无 `audit.read` 的真实账号视图未单独造号**：当前由 `audit-page.test.tsx` 自动化覆盖（`queryOptions.enabled=false`，不渲染表格，只显示权限提示）。
- 审计保留期、导出策略、审计数据清理仍未完成，属于 M3 审计治理剩余项。
- T-ADMIN-04 订阅页仍为“AI 侧完成、人工待验”，与本卡独立。
- 本轮验收未修改业务代码；临时账号脚本与记录位于 `server/.local/`，已被 `.gitignore` 忽略，不进入版本库。

## 6. 截图

- `docs/archive/admin-refine/evidence/tadmin05-audit-owner-final-20261125.png`
- `docs/archive/admin-refine/evidence/tadmin05-audit-filter-final-20261125.png`
- `docs/archive/admin-refine/evidence/tadmin05-audit-drawer-final-20261125.png`
- `docs/archive/admin-refine/evidence/tadmin05-audit-narrow-20261125.png`
- `docs/archive/admin-refine/evidence/tadmin05-orders-regression-20261125.png`
- `docs/archive/admin-refine/evidence/tadmin05-legacy-console-regression-20261125.png`
- `docs/archive/admin-refine/evidence/tadmin05-audit-auditor-export-20261125.png`
- `docs/archive/admin-refine/evidence/tadmin05-audit-stepup-20261125.png`
- `docs/archive/admin-refine/evidence/tadmin05-audit-export-audit-20261125.png`
