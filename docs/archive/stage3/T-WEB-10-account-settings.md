# T-WEB-10 账户设置页（资料 / 邮箱 / 密码 / 设备）

- 日期：2026-11-25
- 依赖：T-WEB-08、T-WEB-07
- 结论：PASS

## 一、交付内容

### 1. 页面
- `/account/profile`：昵称修改（沿用 `PATCH /web/me` 的内容安全规则）、邮箱与验证状态、重发验证邮件、重置密码入口、账号状态。
- `/account/devices`：设备只读列表、游标加载更多、“网页 v1 只读，解绑请回插件”说明；不展示 publicKey、keyFingerprint、会话 Token 等敏感字段。
- `/verify-email`：读取 `?token`，调用验证接口，区分验证中 / 成功 / 失效；不进入导航，`noindex`。
- `/reset-password`：无 token 时申请重置邮件（支持 `?email=` 预填）；有 token 时设置新密码；不进入导航，`noindex`。
- `/account` 概览增加订单、订阅、设备、资料四个入口。

### 2. 接口
- `POST /web/me/resend-verification`：登录态 + CSRF，只给当前登录用户邮箱重发，202 `{status:"accepted"}`，不接受任意邮箱参数。
- `POST /web/verify-email`：公开，204；复用 `AuthService.verifyEmail`。
- `POST /web/password-reset/request`：公开，202；复用 `AuthService.requestPasswordReset`，统一返回 accepted，避免邮箱枚举。
- `POST /web/password-reset/confirm`：公开，204；复用 `AuthService.confirmPasswordReset`，成功后旧密码与旧会话失效。
- 网页公开认证统一走同源 `/web/*` BFF，不直连 `/auth/*`；三个公开动作仍使用 `AuthService` 原有的邮箱 + IP 双维度限流，且不回传 Token 明文。

### 3. 契约与注册
- `contracts/web-api.v1.json`：15 paths / 17 operations / 11 protected / 13 error codes / 4 fixtures；`validate-web-api.mjs` PASS。
- `page-registry.ts` 扩到 13 页，新增 `verify-email`、`reset-password`（public、noindex、不进导航）；`page-registry.test.ts` 期望 13。
- `contracts/page-registry.v1.json` 已导出 13 页；本地 `prisma/seed.ts` + `sync-page-registry.ts` 结果 `registered:2 / kept:11 / reverted:0 / missing:0 / totalRows:19`。

## 二、验收

| AC | 结果 |
| :--- | :--- |
| 昵称修改成功 | PASS：浏览器把“账户验收五”改为“账户验收六”，出现“昵称已更新”；`web.e2e AC-01-03` 回归通过 |
| 昵称被拒有理由 | PASS：内容安全与原因文案沿用 `nickname-policy` 单测与注册/改名 e2e，未在网页另造一套规则 |
| 邮箱状态准确 | PASS：资料页如实显示“未验证”，验证落地页成功后显示“邮箱已验证” |
| 重发验证 | PASS：资料页点击“重新发送验证邮件”提示已发送；e2e 校验无 CSRF 403、只给当前邮箱发、outbox 取 `evt_` token 后 `/web/verify-email` 204、`/web/me` 变 `emailVerified=true` |
| 密码重置链路 | PASS：e2e 从 outbox 取 `prt_` token，申请 202 → 确认 204 → 新密码登录 200、旧密码 401；浏览器从 3012 重置页提交成功，实测 200 / 401 |
| 设备只读、无敏感字段 | PASS：浏览器显示“设计部-Workstation”与“网页 v1 只读”，页面不含 `demo-public-key` |
| 所有写操作 CSRF | PASS：昵称、重发验证均带 CSRF；无 token 403 由 e2e 覆盖 |
| 构建/测试 | PASS：server build；web-account e2e 10/10；user-web 33/33；next build 13 条路由 |
| 真实浏览器 | PASS：资料、设备、验证邮件、重置密码四条链路均完成 |

## 三、证据
- `docs/archive/user-web/evidence/t-web-10-account-profile.png`
- `docs/archive/user-web/evidence/t-web-10-account-devices.png`
- `docs/archive/user-web/evidence/t-web-10-verify-email.png`
- `docs/archive/user-web/evidence/t-web-10-reset-password.png`
- `docs/archive/user-web/evidence/t-web-10-account-interaction.json`

## 四、已知边界
- 邮件发送仍为占位通道：本地从服务端日志或 outbox 取 token，不做真实投递；生产需接真实邮件服务。
- `APP_BASE_URL` 未写入版本库时默认 `http://127.0.0.1:3000`，而网页本地在 3012；本次已在本机 `server/.env` 配为 `http://127.0.0.1:3012`，部署环境必须显式配置，否则邮件回跳会指错端口。
- 设备 v1 只读，不提供网页解绑；解绑仍回插件。
- `/account/credits` 仍在账户侧栏占位，实际路由由 T-WEB-12 落地，本卡不提前伪造积分页。
- 公开认证 BFF 是为了同源与统一入口，实际限流/一次性 Token 语义仍由 `AuthService` 承担，没有新增信任边界。

## 五、提交
- `feat(web): 新增账户设置、邮箱验证与密码重置页`
- `docs(web): 补充账户设置页验收卡与证据`
