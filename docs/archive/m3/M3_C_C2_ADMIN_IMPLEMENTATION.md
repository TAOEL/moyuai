# M3-C C2 Admin 实现与验证

> 版本：1.4
> 日期：2026-11-21
> 状态：**SERVER SCOPE CONDITIONAL PASS / ADMIN UI DEFERRED**
> 依据：`M3_C_C1_9_ADMIN_AUTH_MODEL.md`、`M3_C_C1_10_HOST_ENTITLEMENT.md`
> 证据：`docs/archive/m3/evidence/c2-admin-verification-20261120.txt`、`docs/archive/m3/evidence/c2-local-deployment-20261121.txt`
> 本地部署：`docs/archive/m3/M3_C_LOCAL_DEPLOY.md`
> 密钥部署基线：`docs/archive/m3/M3_C_DEPLOY_SECRETS_BASELINE.md`

## 1. 结论先行

C2 的 Admin 服务端控制面已经接通：Admin 认证、显式权限、Step-up、敏感操作审计、产品策略受控编辑、密钥轮换 request/approve/execute（CLI）、BFF Cookie + CSRF、角色×操作 403 矩阵、限流探针、Admin API 契约、MFA 密钥环与 `admin:mfa-rekey`，构建、单测、e2e 与契约校验均通过。

2026-11-21 已在 Windows 单机完成本地部署并实测：独立库 `designstudio_local`、7 个迁移、Admin 登录、BFF Cookie 会话、`/admin/me` 8 项 owner 权限、产品策略读取、重启后仍可登录，详见 `M3_C_LOCAL_DEPLOY.md`。该部署只监听 `127.0.0.1`，不是生产部署。

2026-11-21 经用户确认，C2 范围收敛为**服务端控制面**，并按 `M3_C_DEPLOY_SECRETS_BASELINE.md` 的受管文件基线部署：

1. **Admin UI 不纳入 C2**，状态为 `DEFERRED`，后续单独立项。
2. **生产密钥托管采用受管文件基线**（Web 根目录之外、目录 700、文件 600、离线备份）；KMS/HSM `DEFERRED`，不得写成已实现。
3. C2 服务端范围可标 `CONDITIONAL PASS`；这不等同于生产级验收，也不代表 Admin UI 或 KMS/HSM 已完成。

## 2. 本轮落地内容

### 2.1 数据模型与迁移

在 `server/prisma/schema.prisma` 新增：

- `AdminPrincipal`：与 `User` 一对一；MFA secret 加密保存；恢复码只存哈希。
- `AdminGrant`：`(principalId, permission, scopeType, scopeId)` 唯一；默认拒绝，权限必须显式授予。
- `AdminApproval`：密钥轮换请求与批准；`requestId` 唯一；记录 requester / approver / payload / expiresAt。
- `AdminBootstrapToken`：一次性 CLI token，只存 SHA-256 哈希。
- `Session` 扩展：`adminPrincipalId`、`mfaVerifiedAt`、`stepUpAt`、`absoluteExpiresAt`、`csrfHash`；Admin 使用 `sessionType="admin"`。
- `LicenseActivation` 恢复声明 `@@index([deviceId, revocationEpoch])`。

迁移：

| 迁移 | 说明 |
|---|---|
| `20261120123001_c2_admin` | 创建 Admin 表与 Session 字段；`DROP INDEX` 改为 `IF EXISTS` |
| `20261120155000_c2_restore_activation_index` | 恢复被前一迁移删除的 `LicenseActivation_deviceId_revocationEpoch_idx` |
| `20261121101000_c2_admin_csrf` | `Session` 增加 `csrfHash`，用于 BFF 双提交 CSRF |

已对 `designstudio` 与 `designstudio_test` 执行 `prisma migrate deploy`，当前 7 个迁移；索引已在 dev 库核验存在。

> 说明：C2 原迁移时间戳早于 C1-8 的 `20261120153000_activation_revocation_epoch`，在 shadow database 重放时会先删不存在的索引。已改为 `DROP INDEX IF EXISTS` 并同步 `_prisma_migrations.checksum`，没有 reset 开发库。

### 2.2 Admin 会话与认证

- `POST /admin/auth/login`：邮箱 + 15–128 位密码 + 必填 TOTP；登录限流 5/15min/account+ip，MFA 限流 5/5min/principal。
- Admin session 固定 `sessionType="admin"`，与普通 `plugin` session 分离。
- Access 900s、idle 1800s、absolute 28800s、Step-up 窗口 300s，均来自配置。
- `POST /admin/auth/refresh`：只接受 admin refresh token；检查 session 类型、absolute lifetime、idle timeout、principal 状态。
- `POST /admin/auth/step-up`：重新校验 TOTP，写 `admin.auth.step_up`。
- `POST /admin/auth/logout`：撤销该 Admin session 的 session / access / refresh。
- `GET /admin/me`：返回 principal 与当前有效 grants。

隔离：

- `AccessTokenGuard` 显式拒绝 `sessionType="admin"`，Admin token 不能调 `/me` 等普通接口。
- `AdminTokenGuard` 显式拒绝非 admin session。
- `AuthService.refresh` 拒绝 admin refresh token。
- `AuthService.logout(allSessions=true)` 只撤销非 admin session 的 session/access/refresh，不影响 Admin session。

### 2.2.1 BFF HttpOnly Cookie 与双提交 CSRF

新增 `AdminBffController`：

- `POST /admin/bff/login`：校验邮箱/密码/TOTP，设置 `ds_admin_at`（路径 `/admin`，HttpOnly、SameSite=Strict、生产 Secure）与 `ds_admin_rt`（路径 `/admin/bff`）；响应只返回 principal 与一次性的 `csrfToken`，不返回 access/refresh token。
- `POST /admin/bff/refresh`：从 `ds_admin_rt` 读取 refresh token，轮换 refresh 与 CSRF，重新设置 cookies。
- `POST /admin/bff/logout`：要求 Admin access cookie 与 CSRF header，撤销 session/token 并清除 cookies。

`AdminTokenGuard` 现在同时接受 Bearer 与 `ds_admin_at` Cookie。Cookie 模式下的非 GET/HEAD/OPTIONS 请求必须先通过 Origin/Referer 校验，再校验 `x-csrf-token`：CSRF 的 SHA-256 必须与 `Session.csrfHash` 匹配；任一失败返回 403 并写 `admin.permission_denied`（`reason=origin_mismatch` 或 `csrf_token_invalid`）。允许来源由 `ADMIN_BFF_ORIGIN` 指定；未配置时按请求 Host 与协议推导同源地址。Bearer 模式行为保持不变，供 CLI 与服务间调用使用。

`AdminAuthService` 在创建 Admin session 时生成 CSRF token 并只存哈希；refresh 时同步轮换 `csrfHash`。

### 2.3 权限与敏感操作

`AdminPermissionGuard` 从 handler 元数据读取 `@RequireAdminPermission(permission, stepUp?)`；无权限或无 Step-up 均拒绝，并写 `admin.permission_denied`。

角色与权限严格来自 `contracts/admin-policy.v1.json`，并由 `test/unit/admin-policy.spec.ts` 校验常量一致。

已注册路由：

| 方法 | 路径 | 权限 | Step-up |
|---|---|---|---|
| POST | `/admin/bff/login` | 无（公开，TOTP + 限流） | 否 |
| POST | `/admin/bff/refresh` | Refresh cookie | 否 |
| POST | `/admin/bff/logout` | Admin cookie + CSRF | 否 |
| GET | `/admin/principals` | `admin.principal.manage` | 否 |
| POST | `/admin/principals` | `admin.principal.manage` | 是 |
| PATCH | `/admin/principals/:id/disable` | `admin.principal.manage` | 是 |
| POST | `/admin/principals/:id/grants` | `admin.principal.manage` | 是 |
| GET | `/admin/licenses` | `license.read` | 否 |
| POST | `/admin/licenses/:id/revoke` | `license.revoke` | 是 |
| POST | `/admin/licenses/:id/extend` | `license.extend` | 是 |
| GET | `/admin/devices` | `device.read` | 否 |
| POST | `/admin/devices/:id/unbind` | `device.unbind` | 是 |
| GET | `/admin/audit` | `audit.read` | 否 |
| POST | `/admin/audit/export` | `audit.export` | 是 |
| GET | `/admin/products/:id/policy` | `product.read` + product scope | 否 |
| PUT | `/admin/products/:id/policy` | `product.write` + product scope | 是 |
| GET | `/admin/key-rotations` | `audit.read` | 否 |
| POST | `/admin/key-rotations/online` | `key.online.rotate.request` | 是 |
| POST | `/admin/key-rotations/offline` | `key.offline.rotate.request` | 是 |
| POST | `/admin/key-rotations/online/:id/approve` | `key.online.rotate.approve` | 是 |
| POST | `/admin/key-rotations/offline/:id/approve` | `key.offline.rotate.approve` | 是 |

所有写操作通过 `AdminPrincipalService` / `AdminLicenseService` / `AdminDeviceService` / `AdminProductService` / `AdminKeyRotationService` 执行，业务写入与 `admin.sensitive_operation` 审计在同一 Prisma 事务内完成（审计写入失败会回滚事务）。

管理员禁用时同时撤销其 Admin session、access/refresh token，并把其作为 requester 或 approver 的 pending `AdminApproval` 置为 `cancelled`。

敏感操作 reason：

- license revoke / extend、device unbind、key rotation、principal create / disable / grant、product policy、audit export 均要求 `reason`，并写入脱敏审计 metadata。

### 2.4 产品策略受控编辑

`AdminProductService` 只接受产品策略字段：

- `defaultEntitlements`
- `offlineGraceSeconds`
- `offlineAllowedEntitlements`

校验规则来自 `contracts/entitlement-policy.v1.json`：

- 拒绝 `ai.*` / `cloud.*` / `admin` 等高风险项进入产品 License 策略。
- 只允许 6 个产品 License entitlement。
- `core.app` 与 `host.bridge` 必须存在。
- `max.objects` 必须是 1–1000 的整数。
- 离线 allowlist 只允许 4 个离线项，且必须已出现在 `defaultEntitlements`。
- `offlineGraceSeconds` 限制 0–604800。

C2 没有新增 Entitlement 规则，也没有把 `max.objects` 的运行时宿主上限 200 写进产品策略；实际消费仍按 `min(权益值, 宿主硬上限 200)`。

### 2.5 密钥轮换双人控制

已实现：

- `POST /admin/key-rotations/{online|offline}`：校验 kid 命名空间、SPKI 公钥 PEM、公钥指纹；写 pending `AdminApproval`，15 分钟有效；只保存公钥，不接收私钥。
- `POST .../{approvalId}/approve`：要求 `requestedBy != approvedBy`，写 approved 审计；同一 principal 自批返回 409。
- 权限分离：`secops` 只有 request，`owner` 只有 approve，单一角色不能独立完成。
- Offline 轮换在 request 阶段校验 `OFFLINE_GRANT_DISTRIBUTED_KEY_IDS`，未分发的新 kid 直接拒绝。

执行：

- 只通过部署侧 CLI 执行，不提供 HTTP execute 端点，Admin 前端无法自动触发。
- `npm run admin:key-rotate -- <approvalId> <privateKeyFile>`。
- 执行前校验：approval 必须是 `approved`、未过期、有 approver、公钥指纹未变、kid 命名空间匹配且未被使用。
- `KeyRotationService` 在同一事务内完成 KeyIdRegistry 写入、旧 active 降为 trusted、`AdminApproval.status=executed`、`executedAt` 写入和 `admin.sensitive_operation / stage=executed` 审计；事务提交后才切换内存 KeyProvider。
- 失败时写 `stage=failed` 审计，旧 active key 保留；不自动重试。
- 私钥只从 CLI 读取的文件进入内存，不写数据库、不写审计、不经 HTTP。

### 2.6 Bootstrap CLI

新增 `server/scripts/admin-bootstrap.ts` 与 npm script：

```powershell
npm run admin:bootstrap -- token
npm run admin:bootstrap -- consume <token> <verified-user-email>
```

- 没有默认管理员、默认密码或 `/admin/bootstrap` HTTP 端点。
- token 只存哈希，单次消费；消费时要求用户邮箱已验证。
- 消费后输出一次 MFA secret 与恢复码，之后无法再次获取。

### 2.7 密钥轮换执行 CLI

新增 `server/scripts/admin-key-rotate.ts` 与 npm script：

```powershell
npm run admin:key-rotate -- <approvalId> <privateKeyFile>
```

- 只执行已批准且未过期的 `AdminApproval`。
- 私钥文件由部署侧提供，脚本不打印私钥。
- 事务成功后才激活新 KeyProvider；失败保留旧 active key。

### 2.8 Admin API 契约

新增 `contracts/admin-api.v1.json`，覆盖 24 个路径、26 个操作：

- 22 个受保护操作全部声明 `x-admin-permission`、`x-admin-step-up` 和 Bearer/Cookie 双认证方案。
- 4 个公开操作：`/admin/auth/login`、`/admin/auth/refresh`、`/admin/bff/login`、`/admin/bff/refresh`。
- Cookie 写操作声明 `x-csrf-token`；认证失败统一返回 `AdminError`。
- 错误码清单与 `server/src/common/errors.ts` 对齐，当前 13 个 Admin 相关错误码。
- 提供 `contracts/fixtures/admin/login.response.json`、`me.response.json`、`error.response.json`。
- `node contracts/validate-admin-api.mjs` 校验路径、操作、权限、错误码与 fixture。
- `server/test/unit/admin-api-contract.spec.ts` 反射读取 Nest 控制器元数据，逐条比对 OpenAPI 路径、权限和 Step-up，防止契约与代码漂移。
- 生成脚本为 `contracts/generate-admin-api.mjs`，修改路由后重新生成并运行上述两项校验。

### 2.9 MFA 密钥环与轮换

`AdminSecretService` 改为版本化密钥环：

- 密文格式为 `v2.<keyId>.<iv>.<tag>.<ciphertext>`，AES-256-GCM，AAD 绑定 `v2.<keyId>`。
- 支持 `ADMIN_MFA_ENCRYPTION_KEYS=k1:<base64>,k2:<base64>` 多把密钥，`ADMIN_MFA_ENCRYPTION_ACTIVE_KEY_ID` 指定新加密使用的 key id。
- 保留 `ADMIN_MFA_ENCRYPTION_KEY` 单密钥模式，key id 为 `legacy`；旧 `v1.<iv>.<tag>.<ciphertext>` 密文可用该密钥继续解密。
- 启动时校验配置：缺少密钥、base64 非法、长度不是 32 字节、key id 重复或 active id 不存在时直接失败，不再等到首次登录才报错。
- 新增 `npm run admin:mfa-rekey`：在事务内把所有非 active key 加密的 MFA secret 重新加密；任一 principal 解密失败则整批回滚，不输出 secret。

轮换步骤：

1. 在 `ADMIN_MFA_ENCRYPTION_KEYS` 加入新 key，设置 `ADMIN_MFA_ENCRYPTION_ACTIVE_KEY_ID` 为新 id。
2. 运行 `npm run admin:mfa-rekey`，确认 `rotated` 数量与预期一致。
3. 再次运行应得到 `rotated=0`，证明幂等。
4. 确认无 `v1`/旧 key id 密文后再从环境移除旧 key。

边界：该机制解决应用层密钥轮换与恢复路径；当前生产部署按 `M3_C_DEPLOY_SECRETS_BASELINE.md` 的受管文件基线执行，**KMS/HSM 仍 DEFERRED**，不等于生产级密钥托管已完成。

## 3. 修改文件

新增：

- `server/prisma/migrations/20261120123001_c2_admin/migration.sql`
- `server/prisma/migrations/20261120155000_c2_restore_activation_index/migration.sql`
- `server/prisma/migrations/20261121101000_c2_admin_csrf/migration.sql`
- `server/src/admin/*`（policy、entitlement policy、TOTP、secret、access、guard、auth、BFF、dto、principal、bootstrap、audit、license、device、product、key rotation、controllers、module、decorator）
- `server/scripts/admin-bootstrap.ts`
- `server/scripts/admin-key-rotate.ts`
- `server/scripts/admin-mfa-rekey.ts`
- `server/test/admin.e2e-spec.ts`
- `server/test/admin-rate-limit.e2e-spec.ts`
- `server/test/unit/admin-policy.spec.ts`
- `server/test/unit/admin-api-contract.spec.ts`
- `server/test/unit/admin-secret.spec.ts`
- `contracts/admin-api.v1.json`
- `contracts/generate-admin-api.mjs`
- `contracts/validate-admin-api.mjs`
- `contracts/fixtures/admin/login.response.json`
- `contracts/fixtures/admin/me.response.json`
- `contracts/fixtures/admin/error.response.json`
- `docs/archive/m3/M3_C_DEPLOY_SECRETS_BASELINE.md`（新建：受管文件密钥基线）

修改：

- `server/prisma/schema.prisma`
- `server/src/app.module.ts`：注册 `AdminModule`
- `server/src/config.ts`：Admin 配置
- `server/src/common/audit-actions.ts`：Admin audit action
- `server/src/common/access-token.guard.ts`：拒绝 admin session
- `server/src/auth/auth.service.ts`：refresh 拒绝 admin；logout-all 隔离 admin
- `server/test/setup-env.ts`：Admin 测试密钥与 TTL
- `server/test/app.e2e-spec.ts`：TRUNCATE 增加 Admin 表
- `server/.env.example`：Admin 配置
- `server/package.json`：`admin:bootstrap`、`admin:key-rotate`、`admin:mfa-rekey` script

## 4. 验证结果

事实结果见 `docs/archive/m3/evidence/c2-admin-verification-20261120.txt`：

- `npm run build`：PASS。
- `npm test -- --runInBand`：17/17 PASS（新增 `admin-secret.spec.ts` 5 项：密钥环加解密、轮换后旧密文解密、v1 兼容、未知 key id 拒绝、缺配置 fail-fast）。
- `npm run test:e2e -- --runInBand`：38/38 PASS（C1 20 + C2 Admin 15 + Admin 限流 3）。
- `node contracts/validate-admin-api.mjs`：PASS（24 paths、26 operations、22 protected、13 error codes、3 fixtures）。
- 五个 contract validator：全部 PASS（Admin 策略、Entitlement 策略、Cloud、OfflineGrant、Admin API）。
- Admin bootstrap token CLI：exit 0。
- Key rotation execute：E2E 已验证 `approved → executed`、`executedAt` 写入、`stage=executed` 审计、active kid 切换。
- `npm run admin:mfa-rekey`：测试库植入 1 条 `v1` 密文后运行，输出 `rotated=1, skipped=3, total=4`；第二次输出 `rotated=0, skipped=4`；4 条密文均转为 `v2.legacy`。
- 部署侧验收（目录/权限/备份/面板加固）尚未在目标 VPS 执行，按 `M3_C_DEPLOY_SECRETS_BASELINE.md` 清单待办。

## 5. C1-9 验收清单核对

- [x] Plugin Session 调 Admin API → 403；Admin Bearer 调 Plugin API → 403。
- [x] BFF 登录只下发 HttpOnly Cookie，响应不含 access/refresh token；Cookie 可访问 `/admin/me`。
- [x] Cookie 模式下缺少 Origin、错误 Origin、缺少 CSRF 均 403；正确 Origin + CSRF → logout 204，随后 Cookie 失效 401。
- [x] Admin Session 调 Plugin/Cloud 客户端 API → 403。
- [x] 无权限角色调用写操作 → 403，并产生 `admin.permission_denied`（已测 auditor revoke、ops export）。
- [x] 每个写操作 × 每个角色的完整 403 矩阵：E2E 遍历 owner/ops/secops/auditor 与 18 个受保护操作，未授权组合全部 403 且错误包含权限名。
- [x] `ops` 不能导出 audit：E2E 已测。
- [x] `auditor` 不能执行写操作：已测 license revoke。
- [x] 只有 `owner` 拥有 `product.write`：策略常量与合同测试已证明。
- [x] `product.write` 拒绝高风险/未知/非法离线项：E2E 已测高风险项。
- [x] `owner` 不能单独发起 key rotation：策略上 owner 无 request 权限。
- [x] `secops` 不能批准 key rotation：策略上 secops 无 approve 权限。
- [x] 同一 principal 同时 request + approve → 409：显式授予 approve 后 E2E 已测。
- [x] 已批准请求可执行并写 executed 审计：E2E 已验证，执行仅 CLI。
- [x] 未分发 Offline kid 拒绝：E2E 已验证 400。
- [x] 缺 Step-up → 403：E2E 已测。
- [x] Step-up 过期 / MFA 未验证 → 403：E2E 已测。
- [x] 审计写入失败 → 事务回滚：E2E 已注入失败，license 保持 active 且无敏感审计。
- [x] 审计 metadata 不含私钥：密钥轮换 payload 断言无 `PRIVATE KEY`。
- [x] 登录/MFA/Step-up/权限拒绝审计：登录、失败、Step-up、权限拒绝、导出、敏感操作均有写入路径。
- [x] 登录限流生效：独立 E2E 探针 5×401 → 第 6 次 429；第 5 次在实例 A、第 6 次在实例 B 仍返回 429。
- [x] MFA 限流生效：清零 login bucket 后，同一 principal 第 6 次错误 TOTP 返回 429，MFA bucket count=6。
- [x] Step-up 限流生效：第 5 次在实例 A、第 6 次在实例 B 返回 429，step-up bucket count=6。
- [x] bootstrap 无默认管理员，token 单次使用：E2E 已测。
- [x] `validate-admin-policy.mjs` PASS。
- [x] Admin OpenAPI、fixtures、错误码审查：`contracts/admin-api.v1.json` 与 validator PASS；Nest 控制器元数据逐条比对 PASS。
- [x] MFA 密钥环与轮换：`admin-secret.spec.ts` 5 项 PASS；`admin:mfa-rekey` 在测试库完成 v1→v2 重加密且二次运行幂等；生产托管载体仍 OPEN。

## 6. 未完成与风险

| 项 | 状态 | 说明 |
|---|---|---|
| Admin BFF Cookie / CSRF | DONE | HttpOnly `ds_admin_at` / `ds_admin_rt`，`Session.csrfHash`，写请求双提交校验；Bearer 保留给 CLI |
| Key rotation execution | DONE（CLI） | request / approve / execute 已接通；生产私钥按 `M3_C_DEPLOY_SECRETS_BASELINE.md` 受管文件基线，KMS/HSM DEFERRED |
| Offline rotation 分发校验 | DONE | request 与 execute 均校验 `OFFLINE_GRANT_DISTRIBUTED_KEY_IDS` |
| 审计失败回滚探针 | DONE | E2E 注入 AuditService 失败，业务事务回滚 |
| Admin 限流探针 | DONE | 登录、MFA、Step-up 均有 6 次探针；登录与 Step-up 已跨两个应用实例共享 DB bucket |
| Admin OpenAPI / fixtures | DONE | `contracts/admin-api.v1.json`：24 paths、26 operations、22 protected；validator 与控制器元数据比对 PASS |
| MFA 密钥环 / 轮换 | DONE（应用层） | 多 key、active id、`v1` 兼容、启动 fail-fast、`admin:mfa-rekey` 事务重加密与幂等 |
| 生产 MFA / 私钥托管 | DEFERRED（接受受管文件基线） | 单机 VPS + 宝塔按 600/700 权限、Web 根目录之外、离线备份执行；KMS/HSM/访问审计/双人 custody 未做，不得写成生产级托管完成 |
| Admin 前端 | OUT OF SCOPE（C2） / DEFERRED | 无登录页、MFA 绑定页、审计导出 UI；后续独立任务 |
| Entitlement 运行时消费 | PARTIAL | 产品策略可写，运行时仍未统一消费该策略 |
| C1 R-02/R-03 | OPEN | CDR 全链路、生产多实例压测仍未完成 |

## 7. 下一步建议

1. 按 `M3_C_DEPLOY_SECRETS_BASELINE.md` 在目标服务器执行目录、权限、systemd 注入、备份与恢复演练，逐项勾选验收清单。
2. Admin UI 单独立项：先确认是否真的需要非技术人员日常操作，再决定技术栈与范围；C2 不以 UI 为验收条件。
3. 保留 KMS/HSM 升级触发条件：多人运维、多实例、合规审计、密钥泄露或签发量扩大时再立项。
4. C2 可标 `SERVER SCOPE CONDITIONAL PASS`；不得写成生产级验收完成，也不得把 Admin UI 或 KMS/HSM 写成已实现。
