# M3-B｜迁移说明

状态：**APPLIED（本地 PostgreSQL 18.3）**  
迁移目录：`server/prisma/migrations/`  
首版迁移：`20261120084505_init`

---

## 1. 迁移范围

M3-B 是云端服务端的**首版建库**，没有历史数据迁移：

- 新建 Auth / Session / Opaque Token / 邮箱验证 / 密码重置表
- 新建设备、挑战、产品、License、激活、Token 记录、权益、激活码表
- 新建幂等记录与审计事件表
- 不修改 M2 Bridge 契约、不改动 0.1.0 发布包、不改动 CDR / CEP 面板

迁移 SQL 全文：`server/prisma/migrations/20261120084505_init/migration.sql`。

---

## 2. 前置条件

- PostgreSQL 16+（本地验证版本 18.3）
- Node.js 22+
- 数据库账号具备建表权限；本地开发使用 `designstudio` 账号
- `server/.env` 至少包含：

```text
DATABASE_URL=postgresql://designstudio:designstudio@127.0.0.1:5432/designstudio?schema=public
LICENSE_KEY_ID=license-2026-11
LICENSE_JWT_PRIVATE_KEY=<PEM>
LICENSE_JWT_PUBLIC_KEY=<PEM>
OFFLINE_GRACE_SECONDS=604800
MAX_ACTIVE_DEVICES_PER_PRODUCT=3
```

生产必须显式提供 `LICENSE_JWT_PRIVATE_KEY`；未提供时服务端会生成临时 key，仅用于本地开发，重启后已签发 Token 无法再验签。

---

## 3. 应用步骤

```powershell
cd server
npm install
npx prisma validate
npx prisma generate
npx prisma migrate deploy
npm run prisma:seed
npm run build
npm start
```

`prisma migrate deploy` 只应用已有 migration，不在生产生成新 migration。

---

## 4. 本地开发库

本地已创建：

```text
database: designstudio
owner:    designstudio
host:     127.0.0.1:5432
migration: 20261120084505_init
```

种子数据：

- 产品 `prod_designstudio`（code `designstudio`）
- 默认权益：`core.app`、`host.bridge`、`host.cdr`、`host.photoshop`、`host.illustrator`、`max.objects=1000`
- 开发激活码 `ACT-EXAMPLE-ONLY`（仅本地/测试，不得进入生产）

---

## 5. 测试库

独立测试库：

```text
database: designstudio_test
owner:    designstudio
```

e2e 用例在每个测试前执行：

```sql
TRUNCATE TABLE
  "AuditEvent","IdempotencyRecord","ActivationCode","Entitlement",
  "LicenseTokenRecord","LicenseActivation","License","Product",
  "DeviceChallenge","Device","PasswordResetToken","EmailVerificationToken",
  "AccessToken","RefreshToken","Session","UserProfile","User"
CASCADE;
```

测试不会触碰开发库 `designstudio`。

---

## 6. 生产部署清单

1. 创建独立数据库与最小权限账号，不复用开发账号。
2. 设置 `LICENSE_JWT_PRIVATE_KEY` / `LICENSE_JWT_PUBLIC_KEY`；公钥进入客户端发布清单。
3. `LICENSE_JWT_TRUSTED_KEYS_JSON` 配置旧 kid 公钥，保留 Token 有效期 + 过渡窗口。
4. 接真实邮件 Provider 后关闭 `DEV_EXPOSE_EMAIL_TOKENS`。
5. 将内存限流替换为 Redis 或网关限流。
6. `npx prisma migrate deploy`。
7. 只执行产品种子，不执行开发激活码种子。
8. 部署 `dist/`，设置 `node dist/main.js`，前置 TLS 终止与 CORS allowlist。

---

## 7. 回滚

首版迁移只新增表，没有旧数据需要回滚。若部署失败：

- 应用层：回退到上一版 `dist/`，数据库保留新表不会影响旧代码。
- 数据层：从部署前数据库快照恢复；不建议用 `DROP DATABASE` 处理生产回滚。
- 如果要撤销本次迁移，必须先确认没有生产数据，再删除新增表；生产环境按备份恢复流程执行。

---

## 8. 验证

```text
npx prisma validate    PASS
npx prisma generate    PASS
npx prisma migrate dev --name init
                       APPLIED 20261120084505_init
npx prisma migrate deploy (test DB)
                       APPLIED 20261120084505_init
npm run prisma:seed    PASS
```

迁移后健康检查：

```powershell
Invoke-RestMethod http://127.0.0.1:3000/health
```

证据见：`docs/archive/m3/evidence/m3b-server-implementation-20261120.txt`。
