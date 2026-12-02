# 墨鱼 AI Cloud API（server）

NestJS 11 + Prisma 6 + PostgreSQL：账号、设备、License、订阅/模块权益，以及阶段 2 新增的网页会话 BFF、公开导航与 Admin 用户管理。

## 本地启动

```powershell
cd server
Copy-Item .env.example .env
npm install
npx prisma migrate deploy
npx ts-node prisma/seed.ts
npm run build
npm start
```

健康检查：`GET http://127.0.0.1:3000/health`

## 测试

```powershell
npm test            # 单元测试（包含测试数据库守卫用例）
npm run test:e2e    # e2e，使用独立的 moyu_test 数据库
```

e2e 使用 `moyu_test` 独立库，见 `test/setup-env.ts`；`test/test-database.ts` 会在测试文件加载前拒绝 `moyu_local`、非 test 环境、空 URL 或非 PostgreSQL URL。e2e 会 TRUNCATE 测试库页面配置与管理数据。

需要在 e2e 后恢复 3002 验证实例的测试数据时，先确认命令窗口里的 `DATABASE_URL` 指向 `moyu_test`（不要对 `moyu_local` 执行）：

```powershell
$env:DATABASE_URL = "postgresql://designstudio:designstudio@127.0.0.1:5432/moyu_test?schema=public"
npm run prisma:seed
npm run sync:page-registry
Remove-Item Env:DATABASE_URL
```

全仓统一回归入口见根目录 `npm run test:phase4`，它会记录每一步的 PASS/FAIL 和日志目录。

## 主要模块

| 目录 | 职责 |
| --- | --- |
| `src/auth` / `src/devices` / `src/licenses` / `src/entitlements` | 插件侧账号、设备证明、激活/续期、权益 |
| `src/commerce` / `src/catalog` / `src/sync` | 套餐与订单、模块目录/发布、偏好同步（M4） |
| `src/web` | 网页会话 BFF（`/web/bff/*` Cookie 会话）与 `/web/me` |
| `src/public` | 公开导航 `GET /public/navigation`（只读、限流、字段白名单） |
| `src/admin` | Admin 控制面：登录/step-up、订单订阅审计、页面库、用户管理（`user.read`/`user.manage`） |
| `src/ops` / `src/notifications` | 发布、公告、反馈与通知投递 |

## 常用脚本

```powershell
npm run sync:page-registry                  # 把 contracts/page-registry.v1.json 单向同步进 PageConfig
npx ts-node scripts/backfill-admin-grants.ts --dry-run   # 存量管理员授权回填（先干跑）
node scripts/start-web-verify-instance.mjs 3002          # 测试库 + 测试密钥的临时验证实例
node scripts/admin-bootstrap.ts token|consume            # 首个 Admin 引导（需 LICENSE_JWT_* 与 MFA 密钥）
node scripts/dev-totp.mjs <bootstrap.json>               # 取当前 6 位 TOTP 用于本地复核
```

## 文档

- 实现说明：`../../docs/archive/m3/M3_B_SERVER_IMPLEMENTATION.md`
- 迁移说明：`../../docs/archive/m3/M3_B_MIGRATION.md`
- 契约基线：`../../docs/archive/m3/M3_A_PLATFORM_CONTRACT.md`
- 阶段 2 方案与逐卡验收：`../../docs/archive/15_PHASE2_USER_WEB_AUDIT_PLAN.md`、`../../docs/archive/user-web/`
- 证据：`../../docs/archive/m3/evidence/`、`../../docs/archive/user-web/evidence/`

## 环境变量

见 `.env.example`。生产必须提供 `LICENSE_JWT_PRIVATE_KEY` / `LICENSE_JWT_PUBLIC_KEY`、`ADMIN_MFA_ENCRYPTION_KEY`，并接真实邮件 Provider、Redis/网关限流；管理端写操作需配置 `ADMIN_BFF_ORIGIN`，用户端 BFF 需配置 `WEB_BFF_ORIGIN`。

通知投递通道由 `DS_NOTIFY_PROVIDER` 决定：`local`（默认，验证码只落 `server/.local/outbox` 文件，不外发）或 `smtp`（需同时配齐 `DS_SMTP_HOST/PORT/SECURE/USER/PASS/FROM`，缺失会自动降级 `local` 并告警）。
