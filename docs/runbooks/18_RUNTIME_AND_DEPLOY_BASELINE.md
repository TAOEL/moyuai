# 18｜本机运行与生产部署基线（阶段三 T-OPS-01）

- 日期：2026-11-25
- 性质：**运行脚本 + 部署基线文档**；未执行生产部署、域名切换或上线
- 适用：Windows 本机开发/验收；生产同源反向代理为后续上线方案

## 一、本机一键运行（PowerShell）

在仓库根目录（VS Code 终端）执行：

```powershell
# 启动常驻 3000（真实库）+ 3001（用户端，指向 3000），默认会先构建并在启动后做健康检查
pwsh scripts/dev/Start-MoyuStack.ps1

# 连同测试库验证实例 3002 与 admin-web 5173 一起启动
pwsh scripts/dev/Start-MoyuStack.ps1 -WithVerify -WithAdmin

# 已构建过、跳过构建（只启动）
pwsh scripts/dev/Start-MoyuStack.ps1 -SkipBuild

# 健康检查（默认 3000/3001/3002/5173；只启动 server/web 时可跳过可选组件）
pwsh scripts/dev/Test-MoyuStack.ps1
pwsh scripts/dev/Test-MoyuStack.ps1 -SkipVerify -SkipAdmin

# 停止本脚本记录的服务（不会动未记录的进程）
pwsh scripts/dev/Stop-MoyuStack.ps1 -IncludeVerify -IncludeAdmin
```

脚本行为：
- 端口已监听时跳过，不重复启动，并打印实际占用 PID 与命令行；不会结束或接管未知进程。
- 启动前清理 `artifacts/run/pids.json` 中已退出或与实际端口 owner 不一致的旧记录；PID 记录只用于停止本脚本确认过的进程。
- 日志写入 `artifacts/logs/`（已 gitignore），不打印任何密钥。
- 启动结束后默认执行健康检查；`-SkipHealthCheck` 可显式跳过，`-HealthWaitSeconds` 控制等待时间。健康检查失败会让启动脚本失败，但不会自动结束任何进程。
- 启动 user-web 时**构建和运行都注入 `API_PROXY_TARGET=http://127.0.0.1:<ServerPort>`**；这是阶段二踩过的坑。
- 启动 3000 时注入 `WEB_BFF_ORIGIN=http://127.0.0.1:<WebPort>`；启用 `-WithAdmin` 时同时注入 `ADMIN_BFF_ORIGIN=http://localhost:<AdminPort>`，否则 5173 管理端 step-up 会被 Origin 校验拒绝；启动验证实例时额外注入 `ADMIN_BFF_ORIGIN` 与测试密钥（密钥来自 `server/test/.keys`，不进仓库），并拒绝非 `moyu_test` 的数据库连接。

## 二、环境前提

| 项 | 要求 |
| :--- | :--- |
| Node | v22（当前 22.23.2），npm 10 |
| 数据库 | PostgreSQL，`moyu_local` 常驻；`moyu_test` 仅 e2e/验证 |
| server `.env` | 必填：`DATABASE_URL`、`LICENSE_JWT_*`、`ADMIN_MFA_ENCRYPTION_KEY`、`WEB_BFF_ORIGIN`、`ADMIN_BFF_ORIGIN`（本机脚本会注入部分） |
| 通知通道 | 验证环境 `DS_NOTIFY_PROVIDER=local`（验证码写 `server/.local/outbox`）；生产接真实 SMTP |
| 端口 | 3000 API、3001 user-web、3002 验证 API、5173 admin-web dev |
| 账号 | 3000/3001 用 `moyu_local` 真实账号；3002/5173 用 `moyu_test` 测试账号（e2e 后需重新 seed/bootstrap） |

## 三、生产同源部署基线（不执行）

目标形态：**一个域名、同源路径**，避免跨域 Cookie/CSRF 问题；TLS 在反向代理终止。

推荐路径分配：

| 路径 | 上游 |
| :--- | :--- |
| `/`、`/_next/*`、`/login`、`/register`、`/account`、`/market/*` | user-web `127.0.0.1:3001` |
| `/web/*`、`/public/*`、`/admin/*`、`/payments/*` | server `127.0.0.1:3000` |
| `/admin-next/*` | `admin-web/dist` 静态文件（或由 server 托管） |

Nginx 基线示例（仅文档，未落地）：

```nginx
server {
  listen 443 ssl;
  server_name example.com;

  location /web/    { proxy_pass http://127.0.0.1:3000; proxy_set_header Host $host; proxy_set_header X-Forwarded-Proto $scheme; }
  location /public/ { proxy_pass http://127.0.0.1:3000; proxy_set_header Host $host; proxy_set_header X-Forwarded-Proto $scheme; }
  location /admin/  { proxy_pass http://127.0.0.1:3000; proxy_set_header Host $host; proxy_set_header X-Forwarded-Proto $scheme; }
  location /payments/ { proxy_pass http://127.0.0.1:3000; proxy_set_header Host $host; proxy_set_header X-Forwarded-Proto $scheme; }

  location /admin-next/ {
    alias /srv/moyu/admin-web/dist/;
    try_files $uri $uri/ /admin-next/index.html;
  }

  location / {
    proxy_pass http://127.0.0.1:3001;
    proxy_set_header Host $host;
    proxy_set_header X-Forwarded-Proto $scheme;
  }
}
```

上线前必须确认：
1. 域名/证书/回调域名就绪；`WEB_BFF_ORIGIN=https://<域名>`、`ADMIN_BFF_ORIGIN=https://<域名>`。
2. user-web 构建时 `API_PROXY_TARGET` 指向同源 API（或保留 `/web/*` 反代，不再走重写）。
3. 生产数据库迁移先备份；`PaymentEvent`/`CreditLedger` 只追加，不允许手工改历史。
4. 真实 SMTP 与支付渠道凭证由用户提供后才配置；未提供前保持 `local`/`manual`。
5. 监控：`/public/navigation` 200、`/web/me` 401、登录页 200、后台登录页 200；日志不落 Token/密码。

## 四、验收与回退

- 本卡实测：备用端口 3010/3012/3013/5174 四端全部启动，健康检查 PASS；停止后端口释放；默认 3000/3001/3002/5173 仍 PASS。
- 回退：删除 `scripts/dev/*` 与本文档即可；不影响阶段二服务。
