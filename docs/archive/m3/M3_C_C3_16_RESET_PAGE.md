# C3-16 重置密码落地页（/reset-password）

> 2026-11-23。补上 C3-15 留下的缺口：重置密码那封邮件此前只给验证码，用户得回客户端粘贴；现在点链接就能直接设置新密码。

## 1. 交付内容

| 项 | 位置 |
| :--- | :--- |
| 落地页 | `server/public/reset-password/index.html`（单文件、零依赖、与验证页同一套视觉） |
| 静态挂载 | `server/src/main.ts` → `useStaticAssets(public/reset-password, { prefix: "/reset-password" })` |
| 邮件链接 | `server/src/auth/email.service.ts` → `${APP_BASE_URL}/reset-password?token=…`（标题改为「重置你的密码」） |
| 后端契约 | `POST /auth/password-reset/confirm`，body `{ token, newPassword }`，成功 204（未改动） |

页面行为：

1. 读 `?token=`，**立刻 `replaceState` 抹除地址栏凭证**；
2. 展示两个输入框（新密码 / 再输入一次），前端只校验两件能立刻判断的事：8–128 位、两次一致；
3. 提交 `POST /auth/password-reset/confirm`；
4. 成功 → 绿勾「密码已更新」，并明确提示**之前登录的设备都已退出**；
5. 失败按错误码分流：`VERIFICATION_INVALID`（链接失效）、`INVALID_ARGUMENT`（口令不合格，留在表单上让用户改）、`RATE_LIMITED`（限流）、网络失败。

## 2. 为什么前端不复制弱口令名单

后端 `PasswordService` 有一份 P0 阶段的常见口令黑名单。前端若也维护一份，两边迟早漂移：后端新增一条、前端没加，用户就会看到"前端放行、后端拒绝"的鬼打墙。所以前端只做长度与一致性校验，密码强度判定一律以后端返回的 `INVALID_ARGUMENT` 为准。

## 3. 安全考虑

| 风险 | 处理 |
| :--- | :--- |
| token 留在地址栏 / 浏览器历史 | 打开即 `replaceState`；页面不显示 token |
| 链接被二次使用 | 后端 `PasswordResetToken.consumedAt` 条件更新，第二个请求必失败 |
| 密码被中间人读走 | 生产必须 `https://`（`APP_BASE_URL` 配域名 + TLS），当前本机 http 仅限开发 |
| 暴力尝试 | `password-reset-confirm` 每 IP 15 分钟 5 次 |
| **改密后旧设备仍在线** | 后端在事务里吊销该用户全部 `session` / `refreshToken` / `accessToken`，页面文案同步告知 |

最后一条是本页最容易被漏掉的语义：重置密码不只是改一个字段，而是**把之前所有登录态踢下线**。实测已确认两个历史 session 在同一时刻被标记 `revokedAt`。

## 4. 验证（2026-11-23）

- `npm run build` PASS；unit 5 suites / 20 tests；e2e 6 suites / 61 tests。
- Playwright 三态实测（本机 `http://127.0.0.1:3000`）：
  - 表单态：标题「设置新密码」，两输入框 + 按钮可用；
  - 成功态：`card is-ok`、标题「密码已更新」、表单隐藏；
  - 失效态（同一 token 再提交）：`card is-bad`、标题「链接无效或已过期」。
- 前端预校验：7 位 → 「密码需要 8–128 位。」；两次不一致 → 「两次输入的密码不一致。」两次都**没有发请求**，token 未被消耗。
- 服务端闭环：旧密码 `Test1234` → 401 `INVALID_CREDENTIALS`；新密码 `Studio5678` → 200 + 双令牌；`resetToken.consumedAt` 落库；审计 `auth.password_reset_requested` / `auth.password_reset_completed` 各 2 条。
- 证据截图：`evidence/reset-password-form-20261123.png`、`-success-`、`-invalid-`。

## 5. 边界与遗留

- `APP_BASE_URL` 仍指本机；上外网需改 `https://域名`，否则邮件链接指向用户自己电脑。
- 邮件客户端可能把长链接折行；正文保留"可粘贴验证码"作为兜底通道。
- 未在真机手机上截图；页面已做 viewport 与窄屏适配。
- 改密成功后旧设备是被"下次请求即失效"地踢掉，不是实时推送下线通知。
