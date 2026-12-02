# T-WEB-01 服务端 Web Session 地基 — 任务卡与验收记录

> 分支：`feat/user-web-base`（基于 `feat/admin-refine` @ `407c754`）｜ 档位：重 / 验证档 ｜ 日期：2026-11-25
> 方案依据：`docs/archive/15_PHASE2_USER_WEB_AUDIT_PLAN.md` §13 T-WEB-01；用户已批准 D1–D9 全部推荐项。
> 状态：**开发完成，自动化验证全部通过，待用户确认**（确认后进入 T-WEB-02）。

## 1. 目标与范围

让网页用户能注册 / 登录 / 刷新 / 注销 / 读取与修改自己的信息，且**插件与 Admin 行为零变化**。

做了：
- `AuthService.register/login` 增加可选 `sessionType` 参数（默认 `"plugin"`，插件调用方不传参，行为不变）。
- 新增 `server/src/web/` 模块：`/web/bff/register|login|refresh|logout` + `/web/me` GET/PATCH + `WebTokenGuard` + `WebSessionService`。
- D3 收紧：`POST /devices/register`、`POST /licenses/activate`、`POST /licenses/ensure` 挂 `PluginSessionGuard`（只放行 plugin 会话，不要求设备绑定）。
- `config.webBffOrigin`（留空按请求自身 origin 判定）；审计动作 `web.auth.denied`。
- 契约 `contracts/web-api.v1.json`（5 路径 6 操作）+ `validate-web-api.mjs` + 3 个 fixtures。
- `server/test/web.e2e-spec.ts` 17 例。

明确不做（后续卡）：功能市场、订单/订阅/设备页、Admin 改动、user-web 前端工程、数据库迁移（**本卡零迁移、零新表**）。

## 2. 关键设计落地说明

| 点 | 落地 | 为什么 |
| :--- | :--- | :--- |
| Cookie | `moyu_web_at`：HttpOnly / Lax / path=/ / 900s；`moyu_web_rt`：HttpOnly / Strict / path=/web/bff / 30 天；secure 仅生产 | Lax 保住邮件/外链回跳登录态；refresh 路径收窄，业务请求不携带 |
| CSRF | 双提交：Session.csrfHash + `x-csrf-token` 头 + Origin 校验（仅 Cookie 写操作） | 照 Admin 已验证模式，参数独立，不改 Admin 代码 |
| CSRF 补写 | 登录/刷新后由 WebSessionService 按新 accessToken 定位会话补写 csrfHash | 保持 AuthService 插件路径零改动 |
| 刷新幂等键 | 每次服务端随机生成 | 若从 refreshToken 派生固定键，24h 内重放会被幂等表拦成 409，推迟"被盗即撤销全会话"；随机键保持严格重放检测。跨标签页并发由 T-WEB-03 SDK 单飞处理（与 admin-web 现状一致） |
| BFF 刷新类型断言 | `assertWebRefreshToken`：非 web 会话的 refresh token → 403 | AuthService.refresh 只拒 admin；防止插件 token 经 web Cookie 轮换 |
| Token 明文 | 响应体只有 user + csrfToken + correlationId，**无任何 Token 明文** | 任务文档硬约束 |
| 注销 | 只撤当前 web 会话；allSessions 跨类型撤销保持现状（D4） | 安全默认 |

## 3. 验收口径与实测结果（本轮真实运行）

| AC | 内容 | 结果 |
| :--- | :--- | :--- |
| AC-01-01 | 注册/登录下发 HttpOnly Cookie（refresh Path=/web/bff）；响应体无 Token；DB 会话 sessionType=web、deviceId=null、csrfHash 非空；Bearer 路径可用 | PASS（web e2e 3 例） |
| AC-01-02 | 刷新轮换；旧 refresh 二次使用 → 401 SESSION_REUSE_DETECTED 且会话撤销、旧 access 失效 | PASS |
| AC-01-03 | 缺 CSRF / 错 CSRF / 跨 Origin 写操作 → 403，审计 web.auth.denied ≥3 条；合法 PATCH 改昵称成功 | PASS |
| AC-01-04 | 隔离矩阵：web→/me、/modules/catalog、/devices/register、/licenses/activate、/licenses/ensure、/admin/me 全 403；plugin→/web/me、/web/bff/logout 全 403；admin→/web/me 403 | PASS（D3 三路由含在内） |
| AC-01-05 | 注销 204、两个 Cookie 清除、/web/me 401 | PASS |
| AC-01-06 | **插件全量回归**：现有 e2e 71 例全过；plugin 登录仍返回 body.tokens、sessionType=plugin、refresh 正常轮换 | PASS |
| AC-01-07 | validate-web-api.mjs PASS（5 路径 / 6 操作 / 4 受保护 / 13 错误码 / 3 fixtures） | PASS |
| 补充 | 注册缺 Idempotency-Key → 400；无 Cookie 刷新 → 401；停用用户 web 访问 403 + 再登录 429 ACCOUNT_LOCKED；插件 rt 走 web BFF → 403；web 会话可读 /commerce/plans（200） | PASS |

**实测汇总（2026-11-25）：**
- `npm run build`：PASS（exit 0）。
- `npm test`：6 suites / **30 passed**。
- `npm run test:e2e`：7 suites / **88 passed**（现有 71 + 新增 17），53s。
- 契约：WebApi PASS、AdminPolicy PASS（16 权限 / 4 角色 / 11 敏感操作）、Cloud PASS（23 操作）。
- 证据日志（本地，artifacts/ 已 gitignore）：`artifacts/t-web-01-unit.log`、`artifacts/t-web-01-e2e.log`。

## 4. 本轮发现的既有问题（未擅自修）

1. **`validate-admin-api.mjs` 在基线上就 FAIL**：硬编码期望 28 路径 / 32 操作 / 28 受保护，实际契约自 T-ADMIN-06/07 起为 30 路径 / 34 操作 / 30 受保护。本轮 `git diff` 确认未触碰该契约与校验器，属阶段 1 遗留漂移。建议：单独小修复（改三个计数），等用户批准。
2. `docs/archive/15_PHASE2_USER_WEB_AUDIT_PLAN.md` 工作区存在编辑器自动格式化产生的排版差异（内容未变，866 行 vs 提交版 612 行），未纳入本卡提交，保留用户工作区状态。
3. 观察项（不影响安全）：`/auth/refresh` 仍接受 web 会话（只拒 admin）；web SDK 不会走该路径，无越权面，记录备查。

## 5. 兼容性与回退

- 插件兼容：合法插件调用全部 sessionType=plugin，D3 守卫直接放行；71 例插件相关 e2e 全过。**真机抽测（CDR 登录/ensure/刷新）按方案排在 T-WEB-06**，本卡以 API 全量回归为门禁。
- 常驻服务：3000 端口进程仍运行旧代码，未重启（遵守"不随意停常驻服务"）；如需本地体验新接口，需用户同意后重启。
- 数据库：零迁移、零新表；moyu_local 未动；moyu_test 由 e2e 按既有惯例 TRUNCATE。
- 回退：`git revert <feat 提交>` 即可完整回退本卡（无数据操作）；或弃用分支回到 feat/admin-refine。

## 6. 改动文件

修改：`server/src/auth/auth.service.ts`、`server/src/config.ts`、`server/src/common/audit-actions.ts`、`server/src/app.module.ts`、`server/src/devices/devices.controller.ts`、`server/src/devices/devices.module.ts`、`server/src/licenses/licenses.controller.ts`、`server/src/licenses/licenses.module.ts`
新增：`server/src/common/plugin-session.guard.ts`、`server/src/web/`（web.module / web-bff.controller / web-me.controller / web-token.guard / web-session.service）、`server/test/web.e2e-spec.ts`、`contracts/web-api.v1.json`、`contracts/validate-web-api.mjs`、`contracts/fixtures/web/`（3 个）

## 7. 下一步

用户确认本卡通过后 → T-WEB-02（user-web 工程骨架与首页）。D5（登录/注册入页面注册、不进导航、noindex）在 T-WEB-04 落实；D8（用户管理查询/禁用/启用 + 权限/二次验证/审计 + 会话授权规则）在 T-ADMIN-08 落实。