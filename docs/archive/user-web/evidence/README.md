# 阶段 2 证据索引（docs/archive/user-web/evidence）

阶段 2 验收（T-WEB-01…05、T-ADMIN-08、T-WEB-06）的截图与探针输出，均为真实浏览器 / 真实接口重跑结果，不是历史记录值。

| 文件 | 对应用收 | 说明 |
| --- | --- | --- |
| `step01-home.png` | AC-06-02 步骤 1 | 首页 `/`（页头导航来自 DB + 代码清单交集） |
| `step02-login.png` | AC-06-02 步骤 2 | 登录页 `/login`，noindex，未进导航 |
| `step03-register.png` | AC-06-02 步骤 3 | 注册页 `/register`，昵称/邮箱/密码三段校验文案 |
| `step04-account.png` | AC-06-02 步骤 4 | 注册成功服务端落地 `/account`（真实 `/web/me` 数据：昵称/邮箱/未验证/正常） |
| `step05-refresh-account.png` | AC-06-02 步骤 5 | 整页刷新后登录态恢复（bootstrap refresh 生效） |
| `step06-logged-out.png` | AC-06-02 步骤 6 | 退出后回 `/login`，页内 `/web/me` = 401 |
| `step07-gate-redirect.png` | 服务端门禁 | 未登录直访 `/account`：HTTP 307 → `/login?next=/account`，浏览器同样落到带 next 的登录页 |
| `step08-wrong-password.png` | AC-03-04 回归 | 错密码：保留邮箱/密码输入，提示「邮箱或密码不对，请检查后重试（密码区分大小写）。」 |
| `step09-relogin-account.png` | AC-06-02 步骤 9 | 正确登录后按 `next` 回到 `/account` |
| `step10-final-logout.png` | AC-06-02 步骤 10 | 最终退出，`/web/me` 再次 401 |
| `plugin-probe.txt` | AC-06-03 | 插件链路抽测：登录 → 设备注册 → `licenses/ensure` → `licenses/refresh` → `licenses/status` 全 200，licenseId 前后一致 |

AC-06-01 自动化结果（2026-11-25 真实重跑）：server unit 30/30、e2e 96/96；user-web 21/21 + `next build` PASS；admin-web `npm run build` PASS；`validate-admin-policy`（v3 18/4/13）、`validate-admin-api`（34 paths / 38 operations）、`validate-cloud`（31/28/54）、`validate-entitlement-policy`、`validate-web-api`（6/7）全部 PASS。

其他证据位置：

- T-ADMIN-08 截图：`artifacts/t-admin-08-users-page.png`、`t-admin-08-user-detail.png`、`t-admin-08-audit.png`、`t-admin-08-users-disabled.png`（`artifacts/` 为本地忽略目录，不入库）。
- 逐卡验收与复跑命令：`docs/archive/user-web/T-WEB-01…05、T-ADMIN-08、T-WEB-06`。
