# T-ADMIN-08 Admin 用户管理 验收记录

- 日期：2026-11-25
- 分支：`feat/user-web-base`
- 范围：docs/15 §13 T-ADMIN-08（D8 拍板口径：只读查询 + 禁用/启用）
- 状态：✅ 全部 AC 通过，待用户确认

## 一、交付内容

| 文件 | 作用 |
| --- | --- |
| `server/src/admin/admin-user.service.ts` | 用户列表（邮箱模糊、状态过滤、limit 1–100 默认 30，只回摘要字段）、详情（10 条会话 + 设备 + 授权）、禁用（事务内撤销全部会话/访问令牌/刷新令牌 + 审计）、启用（状态恢复，不复活旧会话） |
| `server/src/admin/admin-user.controller.ts` | `GET /admin/users`、`GET /admin/users/:userId`（`user.read`，无 step-up）；`POST /admin/users/:userId/disable|enable`（`user.manage` + step-up + 原因 1–256 字） |
| `server/src/admin/admin.module.ts` | 注册 AdminUserController / AdminUserService |
| `server/src/admin/admin-policy.ts` | 策略 v3：新增 `user.read`（owner/ops/auditor）、`user.manage`（owner/ops）；`user.disable`/`user.enable` 列为敏感操作（risk medium/high，带会话规则文案），`user.manage` 纳入 step-up 操作 |
| `server/test/admin.e2e-spec.ts` | 追加 D8 四例（权限矩阵/step-up+原因/会话撤销/启用后行为）；`api()` 辅助扩展到支持 cookie 与 setCookies |
| `server/scripts/backfill-admin-grants.ts` | 存量管理员授权回填：优先按 `admin.principal.create` 审计 metadata.role 还原角色，其次按"现有授权 ⊆ 角色授权"取最小超集兜底；无法判定则跳过并告警；支持 `--dry-run` 与幂等 |
| `server/scripts/start-web-verify-instance.mjs` | 新增 `ADMIN_BFF_ORIGIN`（默认 `http://localhost:5173`），否则管理端写操作因 Origin 校验被拒 |
| `contracts/admin-policy.v1.json` | 策略 v3（18 权限 / 4 角色 / 13 敏感操作），与 TS 同源 |
| `contracts/admin-api.v1.json` | 新增 4 个 paths + `AdminUserListResponse`/`AdminUserDetailResponse`/`AdminUserStatusResult`，GET 端点标注 `x-admin-step-up: false` |
| `contracts/validate-admin-policy.mjs` / `validate-admin-api.mjs` | 版本号与数量断言同步（34 paths / 38 operations / 34 protected / 3 schema） |
| `admin-web/src/pages/UsersPage.tsx` | 用户管理页：无 `user.read` 直接 403 不请求；仅 `user.manage` 显示禁用/启用；原因 1–256；403 step-up → 二次验证后原样重试；详情抽屉；结果提示 |
| `admin-web/src/api/types.ts` / `client.ts` | 用户摘要/详情/状态结果类型与四个接口方法 |
| `admin-web/src/components/AdminShell.tsx` / `App.tsx` | 新增「用户」菜单（`user.read` 才渲染）与 `/users` 路由 |
| `admin-web/src/styles.css` / `src/process-env.d.ts` | `.user-cell` 等样式；`process.env` 形状声明（工程无 `@types/node`，不装依赖解决 tsc 报错） |

服务端语义要点：

- 禁用为事务：`status=disabled` → 撤销全部 `Session`/`AccessToken`/`RefreshToken` → 写 `admin.sensitive_operation`（`operation=user.disable`、`reason`、撤销计数）；重复禁用幂等（`alreadyDisabled`）；禁止自我禁用（403）。
- 启用：`status=active`，`sessionsRestored=0`，旧会话保持撤销，用户必须重新登录；同样写审计（`operation=user.enable`）。
- 权限：`user.read` = owner/ops/auditor；`user.manage` = owner/ops 且必须 step-up（TOTP），否则 403 并写 `admin.permission.denied`（`reason=step_up_required`）。

## 二、AC 实测

| AC | 结果 | 证据 |
| --- | --- | --- |
| AC-08-01 列表/详情按权限矩阵放行，越权 403 并留审计，未知用户 404 | ✅ | e2e 用例 1（auditor 可读；secops 403 + `admin.permission.denied`；404）；浏览器：`user.read` 菜单可见，页面正常加载（artifacts/t-admin-08-users-page.png） |
| AC-08-02 禁用/启用需要 `user.manage` + step-up + 原因 1–256，成功写审计，幂等，禁止自禁 | ✅ | e2e 用例 2（无 step-up 403 + `reason=step_up_required`、无原因 400、257 字 400、成功 200、幂等、自禁 403、状态过滤、邮箱精确匹配） |
| AC-08-03 禁用立即撤销全部插件与网页会话及令牌 | ✅ | e2e 用例 3（双会话撤销、refresh 401/403、`/web/me` 401/403、库内会话全 revoked）；浏览器实测结果提示「已禁用该用户；撤销会话 3 个、访问令牌 3 个、刷新令牌 3 个」；库内核对 `plugin:revoked ×2 + web:revoked`；停用后网页与插件登录均返回 `ACCOUNT_LOCKED`（"Account is disabled"） |
| AC-08-04 启用后旧令牌仍失效、需重新登录 | ✅ | e2e 用例 4（启用后新登录 200、旧 token 401/403、旧会话保持撤销）；浏览器详情抽屉显示三条会话「已撤销」，`sessionsRestored=0` |
| AC-08-05 既有后台页面回归 | ✅ | 订单/订阅/审计/页面与导航四页逐一打开正常（菜单新增“用户”不影响其他入口） |
| AC-08-06 真实浏览器复核 + 截图 + 临时账号停用 | ✅ | artifacts：`t-admin-08-users-page.png`（列表）、`t-admin-08-user-detail.png`（详情抽屉）、`t-admin-08-audit.png`（审计页可见 `user.disable`/`user.enable`）、`t-admin-08-users-disabled.png`（终态"已停用"、会话 0/0）。临时账号 `t-verify08@example.com` 以原因「复核对完，停用临时账号」停用留档 |

审计数据实测（moyu_test）：

```
operation=user.disable  reason=T-ADMIN-08 浏览器复核：临时账号停用   revokedSessions=3
operation=user.enable   reason=T-ADMIN-08 浏览器复核：复核结束恢复账号  sessionsRestored=0
operation=user.disable  reason=T-ADMIN-08 复核对完，停用临时账号       revokedSessions=0（已无活动会话）
```

## 三、验证命令（可复跑）

```powershell
cd server; npm test; npm run test:e2e
node ..\contracts\validate-admin-policy.mjs
node ..\contracts\validate-admin-api.mjs
cd ..\admin-web; npm run build
# 存量管理员授权回填（先干跑再实跑）
cd ..\server
$env:DATABASE_URL='postgresql://designstudio:designstudio@127.0.0.1:5432/moyu_local?schema=public'
npx ts-node scripts/backfill-admin-grants.ts --dry-run
npx ts-node scripts/backfill-admin-grants.ts
```

浏览器复核步骤（内置浏览器 + Vite dev）：

1. `server: npm run build` 后 `node scripts/start-web-verify-instance.mjs 3002`（已默认放行 `ADMIN_BFF_ORIGIN=http://localhost:5173`）；
2. `admin-web: $env:ADMIN_API_TARGET='http://127.0.0.1:3002'; npm run dev`（Vite 只绑 localhost，内置浏览器必须用 `localhost:5173`）；
3. 临时管理员：`/auth/register` → 直改 `emailVerifiedAt` → `admin-bootstrap token/consume`（注入测试密钥对）→ `node scripts/dev-totp.mjs <凭据文件>` 取码 → 登录后访问 `/admin-next/users`。

## 四、环境观察项（沉淀）

- **管理端写操作校验 Origin**：`AdminAuthGuard` 仅在 Cookie 会话 + 写操作时校验 Origin，期望值取 `ADMIN_BFF_ORIGIN`，缺省按请求 host 判定；Vite dev 换端口/换 host 会触发 `Admin request origin is missing or not allowed`，验证实例已默认放行 5173。
- **登录与 step-up 有独立限流**：登录 5 次/900s（按邮箱+IP）、step-up 5 次/300s；反复登录会进入 `RATE_LIMITED`（"Too many requests"），本卡复核时清过测试库 `RateLimitBucket`，正式环境不要清库，等窗口过期即可。
- **停用后登录返回 429 + `ACCOUNT_LOCKED`**：状态码复用 429（既有错误映射），消息为 "Account is disabled"，语义正确；前端展示按错误码转人话。
- **内置浏览器动画冻结**：Ant Design 抽屉/弹窗的入场动画（`motion-appear-start`）在该浏览器里不推进，DOM 已打开但视觉留在屏幕外/叠层；复核时用脚本临时把 transform 归位截图。真实浏览器不受影响，但意味着**界面手感仍需用户亲自点一遍确认**。
- **管理员表格邮箱列偏窄**（窄屏会逐字换行），POC 可接受，后续可调列宽/加 tooltip。
- **回填脚本的角色来源**：`AdminPrincipal` 无 role 字段，只能靠创建审计 metadata 或授权集合推断；moyu_local 实跑补充 owner 缺失的 `user.read/user.manage` 各 1 条（1 principal、2 条授权，幂等可复跑）。
- e2e 仍会 TRUNCATE moyu_test 的管理员与页面数据，回归后需 `npx ts-node prisma/seed.ts` + `npm run sync:page-registry` 恢复。

## 五、提交

- `feat(admin): T-ADMIN-08 用户管理服务端、策略 v3、契约与回填脚本`
- `feat(admin-web): 用户管理页与权限/二次验证流程`
- `docs: T-ADMIN-08 验收记录`

## 六、回退方式

- 代码：`git revert` 上述三个提交；策略回退需同时把 `contracts/admin-policy.v1.json` 版本改回 v2 并重跑校验器。
- 数据：本次对 moyu_local 只新增 2 条 `AdminGrant`，如不需要可删除该 principal 的 `user.read`/`user.manage` 授权行；moyu_test 为临时库，直接重跑 seed 即可。
