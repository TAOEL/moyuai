# C3-14 真实邮件通道（SMTP）

> 2026-11-23。目标：把"邮件只打日志、用户永远收不到"的两个缺口补上——反馈通知与认证邮件（邮箱验证、重置密码）。

## 1. 改造前的真实状态

| 位置 | 原行为 | 问题 |
| :--- | :--- | :--- |
| `server/src/auth/email.service.ts` | 把 token 存内存、打一条日志 | 注册后用户收不到验证码，账号永远停在 `emailVerified=false`；重置密码同理 |
| `server/src/notifications/local-outbox.provider.ts` | 写 `NotificationOutbox` + JSONL | 只是入队，没有外发 |
| `server/src/notifications/notification-delivery.worker.ts` | 把 queued 写成 `.eml` 落盘 | 状态标 `delivered`，但没有真正发信 |

所以"接 SMTP"不是补一个 Provider 就完了，认证邮件必须也走同一条队列。

## 2. 现在的结构

```
认证流程（注册 / 重置）
  └─ EmailService.sendVerification / sendPasswordReset
       └─ 写 NotificationOutbox（status=queued，正文含一次性验证码）
            └─ NotificationDeliveryWorker 定时扫描
                 ├─ local：写 .eml 落盘（默认，行为与以前一致）
                 └─ smtp ：SmtpMailer → nodemailer → 真实 SMTP 服务器
反馈流程
  └─ NotificationsService.notifyFeedbackSubmitted → LocalOutboxProvider 入队（同上）
```

- 入队在请求事务**之外**，发信失败不会让注册/重置失败（账号已经创建，抛错只会让用户重试撞 `EMAIL_TAKEN`）。
- `internal:admin-owner` 这类内部路由键由 `SmtpMailer.resolveRecipient` 换成真实邮箱（`DS_NOTIFY_ADMIN_EMAIL`，缺省为发件人）。
- 认证邮件正文只放验证码与有效期，不放密码、不放用户资料。

## 3. 开关与配置

| 变量 | 默认 | 作用 |
| :--- | :--- | :--- |
| `DS_NOTIFY_PROVIDER` | `local` | `local` 只落盘；`smtp` 真发 |
| `DS_SMTP_HOST` | 空 | 必填，SMTP 服务器 |
| `DS_SMTP_PORT` | `465` | 465 = SSL 直连；587 通常配 `DS_SMTP_SECURE=false` 走 STARTTLS |
| `DS_SMTP_SECURE` | 按端口推断（465=true） | 显式覆盖推断结果 |
| `DS_SMTP_USER` | 空 | 必填，登录账号 |
| `DS_SMTP_PASS` | 空 | 必填，授权码/密码；只存在于 `.env` |
| `DS_SMTP_FROM` | 空（回退到 USER） | 发件人地址 |
| `DS_NOTIFY_ADMIN_EMAIL` | 空（回退到 FROM） | 内部收件人最终投到哪个真实邮箱 |
| `DS_NOTIFY_MAX_ATTEMPTS` | `5` | 连续失败几次后转 `failed` |

降级规则：`DS_NOTIFY_PROVIDER=smtp` 但四项关键配置（HOST/USER/PASS/FROM 或 USER）缺任何一项 → **降级 local 并打 WARN**，不让服务起不来，也避免"以为在发信、其实只写文件"的静默故障。

测试保护：Jest 环境（`JEST_WORKER_ID`）下强制 local，e2e 反复注册账号不会真的往外发邮件。

## 4. 失败语义（与 local 模式的差异）

| 场景 | local（默认） | smtp |
| :--- | :--- | :--- |
| 投递失败 | 保持 `queued`，`attempts` 不变，记 `lastError` | `attempts+1`，记 `lastError=smtp: …` |
| 重试 | 每轮都试，无上限 | 达到 `DS_NOTIFY_MAX_ATTEMPTS` 转 `failed`，不再重试 |
| 并发 | 条件更新 `where id + status=queued`，被抢先者跳过 | 同左 |

local 行为保持不变是为了不推翻 C3-13 的验收（`notifications-worker.e2e-spec.ts` 依赖"失败不涨 attempts"）。

## 5. 安全与隐私

- 密码/授权码只在 `.env`，代码、日志、响应、审计都不出现；`SmtpMailer.describe()` 只输出 host/port/secure 与打码后的发件人。
- 日志里邮箱用 `maskEmail`（前 2 字符 + 域名）。
- 验证码只在 `DEV_EXPOSE_EMAIL_TOKENS=true` 时进日志（沿用既有开关）；其余情况只在邮件正文与 `NotificationOutbox.body` 里。
- 已知风险：验证码明文存在 `NotificationOutbox.body`（一次性、短期有效）。若后续要求"队列里也不能有明文"，可对 body 做库内加密，worker 发送前解密。

## 6. 验证（2026-11-23）

- `npm run build` PASS。
- unit 19/19（新增 `test/unit/email-queue.spec.ts` 3 例：验证邮件入队、重置邮件文案、入队失败不抛错）。
- e2e 6 suites / 61 tests PASS。调整两处断言以适配"注册也会产生一封验证邮件"：`ops.e2e-spec.ts` 从"整表 0 条/1 条"改成按 `targetType=feedback` 精确断言，原意（被拒反馈不产生通知、每条反馈恰好一条通知）不变。
- 实机降级验证：`DS_NOTIFY_PROVIDER=smtp` 且 `.env` 无 SMTP 配置 → 启动日志 `WARN … 已降级为 local`，服务正常监听。
- `node .local/smtp-check.mjs` 当前输出"缺少配置 …，exit=2"——如实反映 `.env` 尚未填 SMTP（见第 7 节）。
- 2026-11-23 13:56 配置补齐后复测：`smtp-check` 输出"连接与登录 OK / 发信 OK（收件人 52***@qq.com）"；切成 `DS_NOTIFY_PROVIDER=smtp` 重启，启动日志"SMTP 连接自检通过"，无降级告警。
- 2026-11-23 13:56 用收信邮箱真实注册：201，`emailVerified=false`；`NotificationOutbox` 的 `auth.verification` 在 56 秒后由 worker 投递，`status=delivered attempts=2 lastError=null`。SMTP 已接受该邮件（messageId 返回），用户已确认自检邮件到达收信邮箱。
- 2026-11-23 13:59 闭环：用邮件正文的 `evt_` 令牌 `POST /auth/verify-email` → 204；`User.emailVerifiedAt=2026-11-23T05:59:29.843Z`，令牌已消费；审计 `auth.email_verified`；同账号 `POST /auth/login` → 200 且 `user.emailVerified=true`。

## 7. 待办（按顺序）

1. **用户填 SMTP 配置**：已完成（2026-11-23）。`node .local/smtp-check.mjs` 输出"① 连接与登录：OK / ② 发信：OK"。
2. **切 `smtp` 并注册实测**：已完成闭环（见第 6 节）——注册 201 → 邮件 delivered → `verify-email` 204 → `emailVerified=true` → 登录返回 `emailVerified: true`。
3. 邮件里的点击链接（`APP_BASE_URL/verify-email?token=…`）需要一个落地页；当前只给验证码文本，落地页排在下一步。
4. 生产送达率：SPF/DKIM/DMARC、退信（bounce）处理、发信频率限制（QQ/163 有每日上限）。
