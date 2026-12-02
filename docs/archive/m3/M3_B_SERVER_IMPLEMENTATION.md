# M3-B｜NestJS + Prisma 云端服务端实现

状态：**IMPLEMENTED / TESTED（2026-11-20；M3-B 历史基线，计数已被 C1-8 扩展）**  
输入基线：`docs/archive/m3/M3_A_PLATFORM_CONTRACT.md` v1.1、`contracts/cloud.v1.json`、`contracts/license-token.v1.json`  
实现目录：`server/`

> 当前状态提示：C1-8 后 Cloud 契约为 20 operations / 19 paths / 34 schemas / 28 error codes / 19 fixtures，新增 OfflineGrant；本文的 19/18/31/28/16 与测试 6/6、2/2 是 M3-B 当时的历史结果。当前验收见 `M3_C_C1_SECOND_BATCH_ACCEPTANCE.md` 和 `M3_C_TASK_STATUS.md`。

---

## 1. 结论

M3-B 已在 `server/` 完成 NestJS 11 + Prisma 6 + PostgreSQL 的模块化单体实现，覆盖 M3-A 契约中的 19 个操作，并按 D1–D7 固化业务语义：

- 认证：注册、登录、Opaque Access Token 校验、Refresh Token 轮换、登出、邮箱验证、重发验证、密码重置请求/确认、`/me`。
- 设备：注册、列表、解绑、单次挑战（`operation` 必填 query）。
- 授权：激活码/已有 License 双来源互斥激活、LicenseToken 签发、刷新、状态、权益、客户端配置。
- 安全：Argon2id 密码、服务端只存 Token hash、RS256 LicenseToken、设备签名挑战、邮箱验证门禁、幂等与凭证不可重放、设备上限。
- 数据：Prisma schema + 首版 migration + 种子产品与开发激活码。

当前验证结果：

```text
npm run build                     PASS
npx prisma validate               PASS
npx prisma generate               PASS
npx prisma migrate dev --name init APPLIED 20261120084505_init
npm run prisma:seed               PASS
npm test                          PASS 2/2
npm run test:e2e                  PASS 6/6
GET /health                       PASS {"status":"ok"}
node contracts/validate-cloud.mjs PASS 19 operations, 18 paths, 31 schemas, 28 error codes, 16 fixtures
```

---

## 2. 目录与模块

```text
server/
├─ prisma/
│  ├─ schema.prisma
│  ├─ migrations/20261120084505_init/migration.sql
│  └─ seed.ts
├─ src/
│  ├─ main.ts                      # ValidationPipe、统一异常过滤器、启动
│  ├─ app.module.ts                # 模块装配、CorrelationMiddleware
│  ├─ config.ts                    # .env 读取与运行参数
│  ├─ common/
│  │  ├─ errors.ts                 # 28 个 CloudErrorCode + HTTP/retryable 映射
│  │  ├─ cloud-exception.filter.ts # 统一 ErrorResponse
│  │  ├─ correlation.middleware.ts # X-Correlation-Id 回填
│  │  ├─ access-token.guard.ts     # Opaque Access Token 校验
│  │  ├─ current-user.decorator.ts
│  │  ├─ idempotency.service.ts    # 普通重放 / 凭证不可重放
│  │  ├─ password.service.ts       # Argon2id + 15–128 策略
│  │  ├─ rate-limit.service.ts     # 内存限流（P0）
│  │  └─ token.service.ts          # CSPRNG opaque token / hash
│  ├─ auth/                        # AuthController、MeController、EmailService
│  ├─ devices/                     # 注册、列表、解绑、挑战、设备签名
│  ├─ licenses/                    # 激活、刷新、状态、权益、client-config
│  ├─ health/                      # /health
│  └─ prisma/                      # PrismaService / PrismaModule
└─ test/
   ├─ app.e2e-spec.ts              # D1–D7 端到端用例
   ├─ unit/security.spec.ts         # 限流与密码策略
   └─ jest-e2e.json / setup-env.ts
```

---

## 3. D1–D7 实现落点

| 决策 | 实现 |
|---|---|
| D1 Opaque Access Token | `TokenService.opaque()` 使用 `randomBytes(32)`（256 bit）；Access/Refresh 都以 `sha256` hash 落库；Access 默认 900 秒，Refresh 默认 2592000 秒；`AccessTokenGuard` 每次请求校验 hash、过期、撤销、Session、用户状态；Logout/密码重置/Refresh 重放会撤销。 |
| D2 LicenseToken RS256 | `LicenseKeyService` 固定 `RS256`、`kid`、`iss/aud`；验签只接受受信 `kid` 与 `RS256`，未知 kid / 算法降级拒绝；私钥只从服务端环境变量读取，不进入仓库；`LICENSE_JWT_TRUSTED_KEYS_JSON` 保留旧 kid 公钥轮换窗口。 |
| D3 Offline Grace | `OFFLINE_GRACE_SECONDS=604800`；`ClientConfig`、`LicenseTokenResult`、`LicenseStatus` 都返回 604800；LicenseToken `exp = min(now + LICENSE_TOKEN_TTL, license.validTo)`，不允许 Token 超过 License 到期时间；已过期/撤销/停用状态在激活/刷新时拒绝。 |
| D4 设备上限 | 激活时按 `userId + productId` 统计“active 设备且存在 active LicenseActivation 且 License 为 active”；上限 `MAX_ACTIVE_DEVICES_PER_PRODUCT=3`；超限返回 `DEVICE_LIMIT_REACHED` + `details.limit/activeDevices`；设备解绑撤销激活并释放名额。设备注册本身不占用授权名额。 |
| D5 双来源互斥 | `LicenseActivateRequest.authorizationSource` 必填；`activationCode` 与 `existingLicense` 同请求出现即 `INVALID_ARGUMENT`；激活码通过 `updateMany(status=available)` 原子消费，并在 `Serializable` 事务内创建/绑定 License；并发失败重试后识别已消费。 |
| D6 邮箱与密码 | 激活前检查 `emailVerifiedAt`，未验证返回 `EMAIL_NOT_VERIFIED`；密码 15–128、无组合强制、Argon2id（memory 19456 / time 2 / hash 32）；本地常见密码拒绝列表；新增 4 个认证接口；验证/重置 token 一次性、只存 hash、有 TTL；接口调用内存限流。 |
| D7 幂等与凭证重放 | 普通业务写操作保存 `resultJson` 并可重放；凭证类操作（注册/登录/刷新/激活/刷新 License）不保存 Token 响应，重复同 key+同请求返回 `CREDENTIAL_REPLAY_REJECTED`；同 key+不同请求返回 `IDEMPOTENCY_CONFLICT`；Auth Refresh 同 key 重复先命中幂等记录，不误判盗用；旧 Refresh Token + 不同 key 才触发 `SESSION_REUSE_DETECTED`。 |

---

## 4. 契约变更（相对 M3-A 的补充）

M3-A 契约主体未改变；M3-B 只补充了两项机器可读元数据，且与 M3-A 文档 §6.2/§6.3 对齐：

1. `POST /devices/{deviceId}/challenge` 增加必填 query `operation`，枚举 `license.activate|license.refresh`。
2. `licensesActivate` / `licensesRefresh` 增加 `x-signature-canonical`，明确设备签名串：

```text
DESIGNSTUDIO-DEVICE-PROOF-V1
license.activate
{challengeId}
{nonce}
{deviceId}
{productId}
{activationCodeSha256 或 -}
```

```text
DESIGNSTUDIO-DEVICE-PROOF-V1
license.refresh
{challengeId}
{nonce}
{deviceId}
{productId}
{licenseTokenJti}
```

`contracts/cloud.v1.json` 在 M3-B 当时为 **19 operations / 18 paths / 31 schemas / 28 error codes / 16 fixtures**；C1-8 后已扩展为 20/19/34/28/19，并新增 `contracts/offline-grant.v1.json`。

---

## 5. 数据库与迁移

首版迁移：`server/prisma/migrations/20261120084505_init/migration.sql`。

核心表：

- `User`、`UserProfile`、`Session`、`AccessToken`、`RefreshToken`
- `EmailVerificationToken`、`PasswordResetToken`
- `Device`、`DeviceChallenge`
- `Product`、`License`、`LicenseActivation`、`LicenseTokenRecord`、`Entitlement`、`ActivationCode`
- `IdempotencyRecord`、`AuditEvent`

关键约束：

- `RefreshToken.tokenHash @unique`、`AccessToken.tokenHash @unique`、`LicenseTokenRecord.jti @id`、`LicenseTokenRecord.tokenHash @unique`
- `Device @@unique([userId, installId, host])`、`Device @@unique([userId, keyFingerprint])`
- `LicenseActivation @@unique([licenseId, deviceId])`
- `ActivationCode.codeHash @unique`
- `IdempotencyRecord @@unique([scope, endpoint, key])`
- `Product.defaultEntitlements Json?` 用于新 License 的权益快照

> `IdempotencyRecord.scope` 为字符串，不使用 `User` 外键，以支持注册前匿名幂等作用域（IP）。

---

## 6. 测试结果

### 6.1 单元测试

```text
PASS test/unit/security.spec.ts
  ✓ rate limits the same key and isolates different keys
  ✓ enforces the 15-128 password policy without composition rules
Tests: 2 passed, 2 total
```

### 6.2 端到端测试（真实 PostgreSQL）

```text
PASS test/app.e2e-spec.ts
  ✓ D1/D6: issues opaque tokens, enforces password policy, rotates refresh and rejects replay/then reuse
  ✓ D7: ordinary device registration replays the original response but rejects a different body
  ✓ D5: activation code consumption is atomic across concurrent devices
  ✓ D4: rejects the fourth active device and allows three
  ✓ D5/D6/D7: mutually exclusive sources, email verification gate and credential replay rejection
  ✓ D2/D3: signs RS256 LicenseToken, refreshes it, and exposes 7-day/3-device client config
Tests: 6 passed, 6 total
```

e2e 使用独立数据库 `designstudio_test`，每个用例前 `TRUNCATE ... CASCADE` 并重新写入产品/激活码；不触碰开发库 `designstudio`。

补充：`POST /devices/{deviceId}/challenge` 按契约返回 200；设备解绑会撤销绑定、释放 3 台上限名额并递增相关 License 的 `revocationEpoch`。

---

## 7. 启动与迁移

本地：

```powershell
cd server
Copy-Item .env.example .env
# 填写 DATABASE_URL；本地可用 postgresql://designstudio:designstudio@127.0.0.1:5432/designstudio?schema=public
npm install
npx prisma migrate deploy
npm run prisma:seed
npm run build
npm start
```

健康检查：

```powershell
Invoke-RestMethod http://127.0.0.1:3000/health
```

生产：

1. 创建 PostgreSQL 数据库与最小权限账号。
2. 配置 `LICENSE_JWT_PRIVATE_KEY` / `LICENSE_JWT_PUBLIC_KEY`，不要使用自动生成的临时 key。
3. 配置 `LICENSE_JWT_TRUSTED_KEYS_JSON` 保留旧 kid 公钥。
4. 配置邮件 Provider 后再关闭 `DEV_EXPOSE_EMAIL_TOKENS`。
5. `npx prisma migrate deploy`，再执行仅创建产品（不含开发激活码）的种子。
6. 将内存限流替换为 Redis/网关限流后再对外。

---

## 8. 已知边界

| 项目 | 当前状态 | 影响 |
|---|---|---|
| 限流 | 进程内 `Map` | 单实例有效；多实例/重启后失效。生产需 Redis 或网关限流。 |
| 邮件发送 | `EmailService` 记录 token 并写日志；未接 SMTP/Provider | 生产必须接真实邮件服务；`DEV_EXPOSE_EMAIL_TOKENS` 只能本地使用。 |
| 审计事件 | 表已建，业务路径尚未写入 AuditEvent | M3-C 补管理/审计写入。 |
| 设备绑定会话 | `Session.deviceId` 字段存在，但登录/激活未回填 | 设备解绑目前撤销激活与 device 绑定的 Session（若有）；尚未把激活会话绑定到设备。 |
| License 有效期 | `LICENSE_VALID_DAYS=365` 默认 | 商业规则未定；按产品/套餐配置前使用默认。 |
| 默认权益 | `Product.defaultEntitlements` 种子；缺省 `core.app/host.bridge/max.objects` | 商业权益目录未定；当前只用于试点。 |
| 常见密码库 | 本地 deny list | 生产应接泄露密码服务/离线库。 |
| 多产品绑定 | 一产品一 License | 跨产品权益用 Entitlement 组合；产品目录由种子维护。 |
| Admin / Audit / 订单 / 支付 | 不在 M3-B | M3-C/P1。 |
| 客户端接线 | 未开始 | CDR / CEP 仍只到 M2 面板与 Bridge，不调用 Cloud API。 |

---

## 9. 证据

- 契约校验：`docs/archive/m3/evidence/cloud-contract-validation-20261120.txt`
- 服务端实现与测试：`docs/archive/m3/evidence/m3b-server-implementation-20261120.txt`
- 迁移说明：`docs/archive/m3/M3_B_MIGRATION.md`
- 首版迁移 SQL：`server/prisma/migrations/20261120084505_init/migration.sql`
