# M3-C 本地部署（Windows 单机）

> 版本：1.0
> 日期：2026-11-21
> 状态：**LOCAL DEV DEPLOYED / VERIFIED**
> 范围：单机 Windows、PostgreSQL 本机、NestJS 监听 `127.0.0.1:3000`；不是生产部署
> 关联：`M3_C_DEPLOY_SECRETS_BASELINE.md`、`M3_C_C2_ADMIN_IMPLEMENTATION.md`

## 1. 已验证结果

2026-11-21 在本机实际执行并观察到：

- 数据库 `designstudio_local` 建成，7 个迁移全部 APPLIED。
- 服务端 `npm run build` PASS，启动监听 `127.0.0.1:3000`。
- 注册用户、开发态邮箱验证、Admin bootstrap 均成功。
- Admin 登录 200；`/admin/me` 返回 owner 的 8 个权限。
- BFF 登录 200，返回 2 个 HttpOnly Cookie 与 `csrfToken`，响应不含 access/refresh token；用 Cookie 访问 `/admin/me` 成功。
- `/admin/licenses` 返回 0 条；`/admin/products/prod_designstudio/policy` 返回 6 个默认权益、4 个离线权益。
- 重启服务后，Admin 登录仍 200，说明固化的签名私钥与数据库公钥指纹一致。

## 2. 前置

- Windows + PowerShell 7
- PostgreSQL 18，本机 `127.0.0.1:5432`
- 数据库角色 `designstudio` / `designstudio`（本地开发）
- `server/` 依赖已安装

## 3. 首次部署步骤

### 3.1 建本地库

```powershell
createdb -h 127.0.0.1 -U designstudio designstudio_local
```

### 3.2 生成本地密钥并补齐 `.env`

```powershell
Set-Location server
npm run dev:local-setup
```

该脚本会：

- 拒绝修改 `NODE_ENV=production` 的 `.env`
- 拒绝非 localhost/127.0.0.1 的 `DATABASE_URL`
- 缺失时补 `DATABASE_URL` 为本地 `designstudio_local`
- 生成 `ADMIN_MFA_ENCRYPTION_KEY`
- 生成 online / offline 两对 RSA 签名密钥并写入 `.env`；若一对里只有私钥或只有公钥，直接报错而不是覆盖
- 设置 `NODE_ENV=development`、`HOST=127.0.0.1`、`ADMIN_BFF_ORIGIN=http://127.0.0.1:3000`
- 修改前把旧 `.env` 备份为 `.env.bak-<时间>`

脚本幂等：第二次运行 `changed` 应为空。

### 3.3 迁移与种子

```powershell
npx prisma migrate deploy
npm run prisma:seed
```

### 3.4 构建并启动

```powershell
npm run build
npm run start
```

开发态也可用 `npm run start:dev`。服务只监听 `127.0.0.1`，局域网其他机器默认访问不到。

### 3.5 创建第一个管理员

1. 通过 `POST /auth/register` 注册一个用户。
2. 设置 `DEV_EXPOSE_EMAIL_TOKENS=true` 时，验证 token 会打印在服务日志中：

```text
DEV verification token for <email>: evt_...
```

3. 用该 token 调 `POST /auth/verify-email`。
4. 创建一次性 bootstrap token 并消费：

```powershell
npm run admin:bootstrap -- token
npm run admin:bootstrap -- consume <token> <verified-email>
```

消费输出包含 MFA secret 与 8 个恢复码，只显示一次。本地已保存到 `server/.local/admin-bootstrap.json`，该目录被 `.gitignore` 排除。

### 3.6 登录 Admin

```powershell
npm run dev:totp
```

输出当前 6 位 TOTP 和剩余秒数，用于本地 curl/Postman 登录。真实使用时把 bootstrap 输出的 secret 录入认证器 App。

## 4. 本地凭据位置

| 文件 | 内容 |
|---|---|
| `server/.local/admin-bootstrap.json` | principalId、MFA secret、恢复码 |
| `server/.local/local-admin.txt` | 本地管理员邮箱与密码 |
| `server/.env` | 本地密钥和配置 |
| `server/.env.bak-*` | 脚本修改前的备份 |

这些文件都不能提交 Git、不能发到聊天、不能放进发布包。

## 5. 常用命令

```powershell
Set-Location server

# 当前 TOTP
npm run dev:totp

# 重新构建并启动
npm run build
npm run start

# 查看日志
Get-Content local-server.log -Tail 50

# 本地登录限流 5 次/15 分钟；仅本地可清空桶
psql postgresql://designstudio:designstudio@127.0.0.1:5432/designstudio_local -c 'delete from "RateLimitBucket";'
```

不要为了省事关掉 `RATE_LIMIT_DISABLED`，否则登录/MFA/Step-up 探针失真。

## 6. 当前限制

- CDR 面板还没有接本地服务端；真实客户端到 Cloud 的请求属于 C3。
- 只有 `127.0.0.1`，其他机器访问需要改 `HOST=0.0.0.0` 并自行承担局域网明文 HTTP 风险。
- 没有 HTTPS；`NODE_ENV=development` 下 Cookie 不带 Secure，只适合本机。
- 没有进程守护、自动重启、备份与监控；这些属于目标服务器部署。
- 本地库、本地密钥只用于开发，不得当生产数据。

## 7. 以后搬到 VPS

1. 备份 `designstudio_local`。
2. 把 `LICENSE_JWT_PRIVATE_KEY`、`OFFLINE_GRANT_PRIVATE_KEY`、`ADMIN_MFA_ENCRYPTION_KEY` 原样带到 VPS 的受管文件目录；**不要重新生成**，否则已签发 Token 与 MFA secret 会失效。
3. 在 VPS 建库、导入 dump、跑 `prisma migrate deploy`。
4. 设置 `HOST=127.0.0.1`，用 Nginx 反代并上 HTTPS。
5. 按 `M3_C_DEPLOY_SECRETS_BASELINE.md` 设目录 700、文件 600、离线备份和面板加固。
