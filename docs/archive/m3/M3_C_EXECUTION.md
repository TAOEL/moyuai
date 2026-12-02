# DESIGN STUDIO · M3-C C1 第二批执行记录

> **2026-11-21 更新：离线授权已退役。** 所有 CDR 业务命令必须联网并完成在线 License 校验。本文涉及 OfflineGrant、离线宽限或离线 allowlist 的内容为历史设计记录；当前口径见 `docs/archive/m3/M3_C_ONLINE_ONLY_AUTHORIZATION.md`。


> 版本：1.4
> 日期：2026-11-20
> 范围：C1-3、C1-4、C1-6、C1-8（服务端、契约、CDR 离线验证库）
> 状态：**C1 第二批已冻结为 CONDITIONAL PASS；M3-C 总体仍为 PARTIAL / BLOCKED**
> 验收记录：`M3_C_C1_SECOND_BATCH_ACCEPTANCE.md`；冻结清单：`evidence/c1-second-batch-freeze-20261120.txt`
> 边界：未进入 C2/C3/C4；未修改 CDR 已通过 Bridge、Adobe 宿主对象语义、M3-A/M3-B 已通过模块、D1–D7

## 1. 结论先行

| 工作项 | 状态 | 结论 |
|---|---|---|
| C1-3 全局 AuditEvent | **实现与测试证据通过** | 跨 Auth/Session/Device/License/Entitlement/Refresh 重放/Admin 预留；审计与业务尽量同事务；metadata 清洗 |
| C1-4 KeyProvider | **实现与测试证据通过（生产密钥托管除外）** | Online/Offline 独立密钥、kid、信任集；生产无密钥安全失败；轮换 + 审计；重启旧 Token 验签 |
| C1-6 RateLimitProvider | **实现与测试证据通过（生产压测除外）** | 跨进程共享、原子计数、DB 故障 fail closed；双实例证据 |
| C1-8 契约 | **实现与测试证据通过** | 20 operations / 19 paths / 34 schemas / 19 fixtures；独立 OfflineGrant Validator |
| C1-8 服务端 | **实现与测试证据通过** | 独立签发端点、设备指纹、产品宽限、allowlist、严格在线 exp、过期恢复、credential replay 拒绝 |
| C1-8 CDR 离线库 | **实现与测试证据通过（离线库）** | 独立 C# 验证器、DPAPI、原子替换、设备持有证明、时钟回拨、在线撤销同步、安全降级 |
| C1-8 CDR 面板云同步 | **NotStarted（C3）** | 本轮不伪造“客户端已接线” |
| C1-8 CEP | **NotImplemented（已批准）** | v1 不保存/不解码 OfflineGrant |

**独立风险（不随本冻结转为通过）：** 生产密钥托管（R-01）、CDR 全链路（R-02）、生产压测（R-03）仍 OPEN。

三个安全责任分别实现、分别测试：

- **AuditEvent**：重要授权行为是否可追溯。
- **KeyProvider**：凭证由谁签发、如何信任、如何轮换。
- **OfflineGrant**：离线设备在什么条件下仍拥有权限。
- **RateLimit**：跨进程资源滥用边界既有独立证据，不混入上述三者。

## 2. 修改文件清单

### 2.1 数据库与种子

| 文件 | 变更 |
|---|---|
| `server/prisma/schema.prisma` | 新增 `RateLimitBucket`、`KeyIdRecord`；`Product.offlineGraceSeconds`、`Product.offlineAllowedEntitlements`；`LicenseActivation.revocationEpoch` |
| `server/prisma/migrations/20261120150000_c1_security_foundation/migration.sql` | 审计索引、RateLimitBucket、KeyIdRecord、产品离线字段 |
| `server/prisma/migrations/20261120153000_activation_revocation_epoch/migration.sql` | 设备级 epoch、回填、索引 |
| `server/prisma/seed.ts` | 产品 604800 秒 + `core.app/host.bridge/host.cdr/max.objects` allowlist |

模型数：17 → 19；**未新增 OfflineGrantRecord**。

### 2.2 服务端

| 文件 | 变更 |
|---|---|
| `server/src/common/audit-actions.ts`（新） | 统一动作/目标类型常量 |
| `server/src/common/audit.service.ts`（新） | 事务感知审计、metadata 白名单、admin 预留 |
| `server/src/common/rate-limit.service.ts`（重写） | PostgreSQL 固定窗口原子计数、SHA-256 key、fail closed |
| `server/src/common/common.module.ts` | 注册 AuditService |
| `server/src/auth/auth.service.ts` | 全 Auth 审计、事务、async 限流 |
| `server/src/auth/auth.controller.ts` | 传 IP/correlation |
| `server/src/devices/devices.service.ts` | 设备审计、activation epoch 递增 |
| `server/src/licenses/licenses.service.ts` | OfflineGrant 签发、严格在线 Token、审计、设备/许可 epoch |
| `server/src/licenses/licenses.controller.ts` | `POST /licenses/offline-grant` |
| `server/src/licenses/license.dto.ts` | `OfflineGrantRequestDto` |
| `server/src/licenses/licenses.module.ts` | 新 provider 注册 |
| `server/src/licenses/license-key.service.ts` | Online provider；`TOKEN_EXPIRED` 精确映射 |
| `server/src/licenses/key-provider.types.ts`（新） | PEM 规范化/公钥一致性/指纹 |
| `server/src/licenses/offline-grant-key.service.ts`（新） | 独立 Offline RSA、kid、分发门禁、验签 |
| `server/src/licenses/offline-grant.types.ts`（新） | 19 claims 类型 |
| `server/src/licenses/key-id-registry.service.ts`（新） | kid 唯一、active/trusted、不可重映射、单 active、生产启动不一致拒绝 |
| `server/src/licenses/key-rotation.service.ts`（新） | online/offline 运行时轮换 + 审计 |
| `server/.env.example` | Online/Offline 密钥、分发 kid、`ALLOW_KEY_REACTIVATION` 说明 |
| `server/test/setup-env.ts` | 固定测试密钥、Offline env、限流默认 |
| `server/test/unit/security.spec.ts` | 8 个安全原语/key/审计/限流测试 |
| `server/test/app.e2e-spec.ts` | 新增 5 个第二批次 E2E，合计 20 |

### 2.3 契约与脚本

| 文件 | 变更 |
|---|---|
| `contracts/cloud.v1.json` | 新增 `/licenses/offline-grant` + 3 schemas |
| `contracts/cloud.v1.ts` | 新增 OfflineGrant 类型 |
| `contracts/offline-grant.v1.json`（新） | 独立 header/claims 闭合 schema |
| `contracts/cloud.fixtures.json` | 16 → 19 |
| `contracts/fixtures/cloud/licenses-offline-grant.request.json`（新） | 请求 fixture |
| `contracts/fixtures/cloud/licenses-offline-grant.response.json`（新） | 201 响应 fixture |
| `contracts/fixtures/cloud/offline-grant.example.json`（新） | token fixture |
| `contracts/validate-cloud.mjs` | 计数/集合/字段断言 |
| `contracts/validate-offline-grant.mjs`（新） | 独立 Validator |
| `scripts/apply-c1-offline-contract.mjs`（新） | 一次性契约补丁脚本 |
| `server/scripts/c1-rate-limit-probe.mjs`（新） | 双实例限流探针 |
| `server/scripts/sign-offline-grant-fixture.mjs`（新） | Node→C# 互操作 token |

### 2.4 CDR 客户端（离线库）

| 文件 | 变更 |
|---|---|
| `src/DesignStudio.Cdr2024/Licensing/LicensingModels.cs`（新） | claims/state/status 模型 |
| `.../RsaPem.cs`（新） | net48 SPKI DER 读写、指纹 |
| `.../OfflineGrantVerifier.cs`（新） | RS256、kid/aud/tokenUse、绑定、grace/exp、entitlement |
| `.../DeviceKeyStore.cs`（新） | DPAPI 私钥、持有证明 |
| `.../OfflineLicenseStore.cs`（新） | DPAPI 状态 |
| `.../OfflineLicenseManager.cs`（新） | 安装、评估、回拨、撤销同步、安全降级 |
| `.../AtomicFile.cs`（新） | 临时文件 + `File.Replace` |
| `src/DesignStudio.Cdr2024/DesignStudio.Cdr2024.csproj` | 增加 `System.Security` |
| `tools/DesignStudio.LicensingProbe/`（新） | 21 项离线探针 + 2 项 Node→C# 互操作 |

未修改 `src/DesignStudio.AdobeCep`、`Bridge/*`、`Host/*`、`UI/*`。

## 3. 契约变更

- 新增 operation：`licensesOfflineGrant`，`POST /licenses/offline-grant`，201。
- `x-idempotency: required`、`x-credential-response: true`、`x-device-binding: required`、`x-rate-limit: 10/min/user`。
- 新增 schemas：`OfflineGrantRequest`、`OfflineGrant`、`OfflineGrantResponse`。
- `OfflineGrantRequest` 仅 `productId` + `deviceId`，`additionalProperties=false`。
- `OfflineGrant.offlineKeyId` 必须 `offline-YYYY-MM`；`offlineGraceSeconds <= 604800`。
- `OfflineGrant.offlineGrant` 描述明确“must not be sent as a Cloud API bearer token”。
- 现有 `activate` / `refresh` / `status` schema 与响应结构未改。
- 契约计数：20 operations、19 paths、34 schemas、28 error codes、19 fixtures。

命令与结果：

```text
node contracts/validate-cloud.mjs
PASS 20 operations, 19 paths, 34 schemas, 28 error codes, 19 fixtures

node contracts/validate-offline-grant.mjs
PASS OfflineGrant v1: 19 claims, 3 offline entitlements
```

## 4. 数据库迁移

已应用到开发库 `designstudio` 与测试库 `designstudio_test`：

```text
20261120150000_c1_security_foundation
20261120153000_activation_revocation_epoch
```

- AuditEvent：`(action, createdAt)`、`(targetType, targetId, createdAt)` 索引。
- RateLimitBucket：`unique(keyHash, windowStart)`，`expiresAt` 清理。
- KeyIdRecord：`unique(kid)`、`unique(keyType, publicKeyFingerprint)`。
- Product：`offlineGraceSeconds`、`offlineAllowedEntitlements`。
- LicenseActivation：`revocationEpoch`，回填 `License.revocationEpoch`，`(deviceId, revocationEpoch)` 索引。

原始证据：`docs/archive/m3/evidence/c1-db-migration-20261120.txt`（4 migrations found / up to date；5 张目标表存在；3 个目标列类型正确）。

## 5. 测试命令与实际结果

| 命令 | 结果 |
|---|---|
| `cd server; npx prisma generate` | PASS |
| `cd server; npx prisma migrate deploy` | PASS（开发库/测试库各 4 个 migration） |
| `cd server; npm run build` | exit 0 |
| `cd server; npm test` | **8/8 PASS** |
| `cd server; npm run test:e2e` | **20/20 PASS** |
| `dotnet build src/DesignStudio.Cdr2024/DesignStudio.Cdr2024.csproj -c Release` | 0 warnings / 0 errors |
| `dotnet build tools/DesignStudio.LicensingProbe/... -c Release` | 0 warnings / 0 errors |
| `DesignStudio.LicensingProbe.exe <node-token.json>` | 21 项 PASS + 互操作 2 项 PASS |
| `node contracts/validate-cloud.mjs` | PASS |
| `node contracts/validate-offline-grant.mjs` | PASS |
| `node server/scripts/c1-rate-limit-probe.mjs` | PASS |

E2E 新增用例：

1. C1-3 跨模块审计、同事务回滚、metadata 清洗、Admin 预留。
2. C1-8 独立 OfflineGrant、设备指纹、Bearer/Refresh 拒绝、credential replay 拒绝、审计。
3. C1-8 产品宽限 3600 秒、online-only entitlement 过滤、空 allowlist 403。
4. C1-8 过期 LicenseToken 401 `TOKEN_EXPIRED`，existingLicense 恢复 201。
5. C1-4 online/offline 轮换、旧 Token/Grant 验签、新 kid、重复 kid 拒绝、单 active、审计 2 条；生产模式下旧配置 kid 与持久 active 不一致时拒绝同步。

原始日志：`docs/archive/m3/evidence/c1-second-batch-e2e-20261120.log`、`.../c1-second-batch-unit-20261120.log`。

## 6. 安全探针

静态探针：

```text
rg -n "ignoreExpiration" server/src contracts src
NO MATCHES

rg -n "OfflineGrantRecord" server/prisma server/src
NO MATCHES

rg -n "OfflineGrant|offline-grant" src/DesignStudio.AdobeCep
NO MATCHES

rg -n "BEGIN .*PRIVATE KEY" contracts src server/src
NO MATCHES

rg -n "admin\.\$\{" server/src
NO MATCHES（审计 Admin 动作不得动态拼接）
```

运行探针：

- grant 当 Cloud Bearer → `401`。
- grant 当 offline-grant 的 Bearer → `401`。
- grant 当 `licenses/refresh` 的 licenseToken → `400 SIGNATURE_INVALID`。
- grant 当 `auth/refresh` 的 `refreshToken` → `400 INVALID_ARGUMENT`（DTO 长度边界拒绝）。
- 过期 LicenseToken refresh → `401 TOKEN_EXPIRED`；恢复 → `201`。
- 空 allowlist → `403 ENTITLEMENT_REQUIRED`。
- 产品宽限 3600 → grant grace 3600。
- `cloud.ai` 在 allowlist 中仍被排除。
- 双实例限流：A 前 5 次 401、第 6 次 429；B 首次 429；同一 RateLimitBucket count=7。
- DPAPI 文件不含 grant 明文；设备私钥 XML 不含明文字样。
- 时钟回拨 → `ClockRollback`；到期 → `Expired`；epoch 前进/在线撤销 → `Revoked`。

静态探针完整输出：`docs/archive/m3/evidence/c1-security-probes-20261120.txt`；运行时探针输出见 `docs/archive/m3/evidence/c1-second-batch-e2e-20261120.log`。

## 7. 密钥轮换证据

E2E 结果：

```json
{"probe":"c1-4-key-rotation","online":"license-2026-11->license-2026-12","offline":"offline-2026-11->offline-2026-12","oldTokenStillVerifies":true,"oldGrantStillVerifies":true,"newTokenKid":"license-2026-12","newGrantKid":"offline-2026-12","rotationAudits":2,"startupGuard":"stale-active-kid-refused"}
```

持久状态：

- `license-2026-11`：trusted
- `license-2026-12`：active
- `offline-2026-11`：trusted
- `offline-2026-12`：active
- 每类仅 1 个 active
- 审计：`key.online.rotated`、`key.offline.rotated`，metadata 仅 keyType/previousKid

重启验签：

- unit：旧 online LicenseToken + 旧 OfflineGrant 在新 provider（新 active + 旧 trusted）下仍 PASS。

原始证据：`docs/archive/m3/evidence/c1-key-rotation-20261120.txt`。

未完成：生产新私钥自动写入 KMS 的流程；当前按 `M3_C_DEPLOY_SECRETS_BASELINE.md` 由部署侧更新受管文件并重启。已加固：生产启动时若环境配置的 active kid 与数据库持久 active kid 不一致，`KeyIdRegistryService` 直接抛 `INTERNAL_ERROR` 拒绝启动，不会静默回退到旧 key；E2E 已覆盖该拒绝。部署仍必须把与持久 active kid 对应的私钥写入部署环境。

## 8. 跨实例限流证据

```json
{"probe":"c1-6-cross-process-shared-rate-limit","instances":[18101,18102],"sequenceOnA":["401:INVALID_CREDENTIALS","401:INVALID_CREDENTIALS","401:INVALID_CREDENTIALS","401:INVALID_CREDENTIALS","401:INVALID_CREDENTIALS","429:RATE_LIMITED"],"firstRequestOnB":"429:RATE_LIMITED","retryAfterSeconds":32,"sharedBuckets":1,"persistedCounter":7}
```

结论：两个独立 server 进程共享同一 PostgreSQL 计数器；不是单实例内存 Map。

覆盖调用点：

- 登录 5/900
- 注册 3/3600
- 邮箱验证 5/900
- 重发验证 3/3600
- 密码重置请求 3/3600
- 密码重置确认 5/900
- Refresh 10/60
- Device 注册 5/3600
- 解绑 5/3600
- Device Challenge 10/60
- License 激活 10/60
- License 刷新 10/60
- OfflineGrant 10/60
- Admin 敏感操作 5/60 预留

原始证据：`docs/archive/m3/evidence/c1-cross-process-rate-limit-20261120.txt`。

## 9. 离线验证证据

C# 探针：

```text
PASS device fingerprint
PASS device proof
PASS install grant
PASS offline active
PASS state reload
PASS DPAPI at rest
PASS entitlement missing
PASS device binding rejection
PASS signature rejection
PASS online-only rejection
PASS license bound rejection
PASS clock advance
PASS clock rollback
PASS offline expiry
PASS online epoch revocation
PASS online revocation sync
PASS grace ceiling rejection
PASS issuer rejection
PASS future issuance rejection
PASS revocation epoch regression
PASS no plaintext credential files
PASS node-to-csharp offline grant interop
PASS interop claims
PASS
```

- RS256/SPKI：net48 自实现 DER 解析，不依赖第三方库。
- 设备持有证明：每次安装/评估都用 DPAPI 私钥签名并验签。
- 存储：DPAPI CurrentUser；临时文件 + `File.Replace`；无明文 token。
- 时钟：lastObserved 超出 ±60 秒 → `ClockRollback`。
- 撤销：在线 snapshot revoked / epoch 前进 → 清空 grant，返回 `Revoked`；拒绝低于本地已见 epoch 的旧 grant/快照，防止回放恢复权限。
- 降级：所有异常收敛为 `OfflineLicenseStatus`，不抛出到文档操作路径。

原始证据：`docs/archive/m3/evidence/c1-8-cdr-offline-probe-20261120.txt`、`.../c1-8-cdr-interop-20261120.log`。

## 10. 未完成事项与风险

| 项 | 状态 | 影响 |
|---|---|---|
| 生产私钥托管 | 受管文件基线（早期部署）；KMS/HSM DEFERRED | 当前 `NODE_ENV=production` 无私钥直接失败；按 `M3_C_DEPLOY_SECRETS_BASELINE.md` 使用 Web 根目录外 600 文件与离线备份 |
| 生产密钥轮换流程 | 部分 | 运行时轮换已实现且审计；生产启动不一致会拒绝启动，但新私钥自动写入部署环境/KMS 未完成 |
| CDR 面板云同步 | 未完成（C3） | 离线库已验证，但真实 UI 尚未调用 `/licenses/offline-grant` |
| 真实 CDR 宿主离线 UI | 未完成 | 未在真实宿主验证状态提示/降级 |
| 产品正式宽限/allowlist | 待产品确认 | 当前是开发种子默认 |
| `licenseExpiresAt=null` | 待确认 | 技术允许，产品策略未确认 |
| Audit 保留期/导出/Admin 查询 | 未定义 | 基础设施可用，治理未闭合 |
| 旧客户端未知字段 oracle | UNKNOWN | 未宣称已验证 |
| 生产多实例压测 | 未做 | 仅本机双进程 |
| 邮件/内容安全 Provider | 本地 Provider 已接（真实通道未接） | C3-13 部分 |
| Docker/生产部署 | 本机不可用 | 未实测 |
| C2/C3/C4 | 未开始 | 本轮边界 |

## 11. 边界合规

- [x] 未进入 C2 Admin。
- [x] 未进入 C3 Adobe Cloud Integration。
- [x] 未进入 C4 部署发布。
- [x] 未修改 CDR 已通过的核心 Bridge。
- [x] 未修改 Photoshop/Illustrator 宿主对象语义。
- [x] 未重写 M3-A/M3-B 已通过模块。
- [x] D1–D7 未改。
- [x] 0.1.0 ZIP 未改，SHA-256 仍为 `2A6B4F9D721A391CB5385EC8F61CAFF9648D1A670ED9015AA58DD8EF2CFB9C74`。
- [x] Audit/KeyProvider/OfflineGrant 分别实现、分别测试。