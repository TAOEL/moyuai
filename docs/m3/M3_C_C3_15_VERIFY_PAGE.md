# C3-15 邮箱验证落地页（/verify-email）

> 2026-11-23。目标：邮件里给的不再只是一串验证码，用户点链接就能完成验证，不用复制粘贴。

## 1. 交付内容

| 项 | 位置 |
| :--- | :--- |
| 落地页 | `server/public/verify-email/index.html`（单文件、零依赖、内联 CSS/JS） |
| 静态挂载 | `server/src/main.ts` → `useStaticAssets(public/verify-email, { prefix: "/verify-email" })` |
| 邮件链接 | `server/src/auth/email.service.ts` → `${APP_BASE_URL}/verify-email?token=…` |
| 站点地址 | `APP_BASE_URL`（运行时读 env；缺省 `http://127.0.0.1:3000`，末尾斜杠自动去掉） |

页面行为：

1. 从 `?token=` 读取一次性验证码；
2. **读完立刻 `history.replaceState` 把 token 从地址栏抹掉**（截图、复制链接、浏览器历史都不再带凭证）；
3. `POST /auth/verify-email`；
4. 按结果展示三态：成功（绿）、无效/过期（红）、限流（黄）、网络失败（红）；
5. 不把 token 写进 DOM，也不回显邮箱地址。

## 2. 为什么单独挂 prefix

现在只把 `public/admin-console` 与 `public/verify-email` 两个目录按各自前缀挂出去。整目录挂根路径会让以后任何人往 `public` 丢文件都自动变成公开资源，没必要开这个口子。

## 3. 安全考虑

| 风险 | 处理 |
| :--- | :--- |
| token 留在地址栏被截图/复制 | 打开即 `replaceState` 清除；页面不显示 |
| token 进浏览器历史 | 同上；且 token 一次性、24 小时过期 |
| 页面被当成"验证码查看器" | 页面不回显 token 与邮箱，只显示结果 |
| 暴力猜 token | 仍是 32 字节随机 `evt_`；`verify-email` 每 IP 15 分钟 5 次限流 |
| 邮件客户端截断长链接 | 正文同时保留"可粘贴的验证码"，双通道兜底 |

## 4. 验证（2026-11-23）

- `npm run build` PASS；unit 5 suites / 20 tests（新增"链接主机取 APP_BASE_URL 且不出现双斜杠"）。
- e2e 6 suites / 61 tests PASS。
- Playwright 真实浏览器两态：
  - 有效链接 → 标题"邮箱已验证"、`class="card is-ok"`、地址栏 token 已被清除（只剩 `/verify-email/`）；
  - 同一链接再点 → 标题"链接无效或已过期"、`class="card is-bad"`，符合一次性语义。
- 证据截图：`evidence/verify-email-success-20261123.png`、`evidence/verify-email-invalid-20261123.png`。
- 验收账号 `verify-page-140456@example.test` 点击链接后 `emailVerifiedAt=2026-11-23T06:05:12Z`。

## 5. 边界与遗留

- **重置密码**落地页已补齐：`/reset-password`，见 `M3_C_C3_16_RESET_PAGE.md`（2026-11-23）。
- `APP_BASE_URL` 现在是 `http://127.0.0.1:3000`；部署到外网必须改成 `https://你的域名`，否则邮件链接指向用户本机。
- 页面已做 viewport 与移动端宽度适配，但未在真机手机上截图验收。
- 邮件正文里的长链接可能被个别客户端折行；保留验证码文本就是为此。
