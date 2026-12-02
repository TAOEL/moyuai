# M3-A｜P0 云端账号、设备与授权契约

> **2026-11-21 更新：离线授权已退役。** 所有 CDR 业务命令必须联网并完成在线 License 校验。本文涉及 OfflineGrant、离线宽限或离线 allowlist 的内容为历史设计记录；当前口径见 `docs/archive/m3/M3_C_ONLINE_ONLY_AUTHORIZATION.md`。


状态：**CONTRACT BASELINE v1.2（7 项决策 + C1-8 双凭证修订；VALIDATED）**  
基线日期：2026-11-20  
适用阶段：M3-B 服务端实现的输入  
机器契约：`contracts/cloud.v1.json`、`contracts/license-token.v1.json`、`contracts/offline-grant.v1.json`、`contracts/cloud.v1.ts`

> C1-8 修订说明：在线 LicenseToken 的 `exp` 已改为短期并使用严格过期校验；离线授权改为独立 `POST /licenses/offline-grant` 签发的 OfflineGrant。§7.5 中“离线只使用最后一份 LicenseToken”的旧表述已被 C1-8 取代，详见 `M3_C_OFFLINE_TOKEN_TTL_DECISION.md`。

---

## 1. 结论

本轮把 Auth、Users、Devices、Products、Licenses、Entitlements、ClientConfig 收敛为可机器校验的 Cloud API v1 契约，并已按 7 项正式决策更新：

- **20 operations**
- **19 paths**
- **34 schemas**
- **28 error codes**
- **19 cloud fixtures**
- **LicenseToken v1 decoded JSON Schema**，固定 `RS256` / `JWT` / 受信 `kid`
- **OfflineGrant v1 JSON Schema**，独立 `aud` / `tokenUse` / 19 claims / 3 离线权益
- `node contracts/validate-cloud.mjs`：`PASS`
- `node contracts/validate-offline-grant.mjs`：`PASS`
- `node --experimental-strip-types --check contracts/cloud.v1.ts`：`PASS`

M3-A 只冻结契约；NestJS + Prisma 服务端实现属于 M3-B，必须按本契约与 §11 的已确认决策执行。

---

## 2. 范围

### 2.1 纳入 M3-A

- 账号注册、登录、刷新、登出、当前用户资料。
- 设备注册、设备列表、设备解绑、设备持有证明挑战。
- 产品维度的 License 激活、刷新、状态查询。
- Entitlement 快照与查询。
- 客户端配置：维护开关、最低版本、离线宽限、受信 License key id。
- 统一错误模型、幂等键、限流、`correlationId`。
- LicenseToken 的结构、签名算法白名单、验签顺序、离线降级边界。

### 2.2 不纳入本轮

| 项目 | 原因 | 去向 |
|---|---|---|
| 订单、支付回调、订阅、退款 | 不阻塞授权试点 | M3-C / P1 |
| 额度钱包、预留、流水 | AI 计费尚未接入 | M3-D / P1 |
| AI Gateway、Provider、Worker | 与账号授权解耦 | 后续 |
| 自动更新、版本撤回 | 需要独立签名清单与发布流程 | M3-C |
| `/releases`、`/announcements`、`/feedback` | 属 P0 平台能力，但不属于本轮账号授权核心 | M3-A2 |
| Admin / Audit 管理界面 | 仅保留后端审计事件模型 | M3-C |
| CDR / Adobe 客户端接线 | 先冻结契约，再实现客户端 | M3-B 之后 |
| 多产品套餐、试用、优惠码 | 商业规则未定 | P1 |

`Products` 在本轮只作为 License 的维度存在，不提供面向客户端的 `/products` 列表接口；产品目录由服务端种子数据或内部管理工具维护。

---

## 3. 契约资产

| 文件 | 作用 | 当前状态 |
|---|---|---|
| `contracts/cloud.v1.json` | OpenAPI 3.1.0 Cloud API v1 | C1-8 后 20 operations / 19 paths / 34 schemas / 28 error codes；结构校验 PASS |
| `contracts/license-token.v1.json` | LicenseToken v1 decoded JSON Schema | header / claims 强约束；`RS256`；在线短期 `exp`；无 `alg:none`、无任何私钥字段 |
| `contracts/offline-grant.v1.json` | OfflineGrant v1 decoded JSON Schema | 独立 `aud=designstudio-offline-grant`、`tokenUse=offline-grant`、19 claims、3 离线权益 |
| `contracts/cloud.v1.ts` | 请求、响应、错误码、LicenseToken TypeScript 类型 | Node strip-types 语法检查 PASS；`tsc --noEmit` 仍 BLOCKED |
| `contracts/validate-cloud.mjs` | 操作集、schema、错误码、幂等、限流、fixture、安全字段、决策约束校验 | PASS |
| `contracts/fixtures/cloud/` | 19 个请求/响应/Token/Grant 样例 | 全部 JSON 可解析；关键字段已校验 |
| `contracts/cloud.fixtures.json` | fixture 清单：文件、operationId、kind、schema | 覆盖精确 19 文件集合；operationId / schema 已校验 |

校验命令：

```powershell
node contracts/validate-cloud.mjs
node --experimental-strip-types --check contracts/cloud.v1.ts
```

---

## 4. API 外形

- Base URL：`https://api.designstudio.example/api/v1`
- 内容类型：`application/json`
- 认证：`Authorization: Bearer <OpaqueAccessToken>`
- 关联 ID：`X-Correlation-Id`，可选；服务端必须回填或生成，响应错误体必须包含 `correlationId`
- 幂等：`Idempotency-Key`，8–80 字符；仅标记为 `x-idempotency: required` 的写操作必须携带

### 4.1 操作清单

| 方法 | 路径 | operationId | 认证 | 幂等 | 限流 | 成功 | 成功响应 |
|---|---|---|---|---|---|---|---|
| POST | `/auth/register` | `authRegister` | public | required | 3/hour/IP | 201 | `AuthResponse` |
| POST | `/auth/login` | `authLogin` | public | none | 5/15min/account+IP | 200 | `AuthResponse` |
| POST | `/auth/refresh` | `authRefresh` | public | required | 10/min/session | 200 | `AuthResponse` |
| POST | `/auth/logout` | `authLogout` | Bearer | none | 10/min/session | 204 | 无 |
| POST | `/auth/verify-email` | `authVerifyEmail` | public | none | 10/min/IP | 204 | 无 |
| POST | `/auth/resend-verification` | `authResendVerification` | public | none | 3/hour/email+IP | 202 | 无 |
| POST | `/auth/password-reset/request` | `authPasswordResetRequest` | public | none | 3/hour/email+IP | 202 | 无 |
| POST | `/auth/password-reset/confirm` | `authPasswordResetConfirm` | public | none | 10/min/IP | 204 | 无 |
| GET | `/me` | `getMe` | Bearer | none | — | 200 | `ProfileResponse` |
| PATCH | `/me` | `patchMe` | Bearer | none | 10/min/user | 200 | `ProfileResponse` |
| POST | `/devices/register` | `devicesRegister` | Bearer | required | 5/hour/user | 201 | `DeviceRegisterResponse` |
| GET | `/devices` | `devicesList` | Bearer | none | 30/min/user | 200 | `DeviceListResponse` |
| DELETE | `/devices/{deviceId}` | `devicesUnbind` | Bearer | none | 5/hour/user | 204 | 无 |
| POST | `/devices/{deviceId}/challenge` | `devicesChallenge` | Bearer | none | 10/min/device | 200 | `ChallengeResponse` |
| POST | `/licenses/activate` | `licensesActivate` | Bearer | required | 5/min/device | 201 | `LicenseResultResponse` |
| POST | `/licenses/refresh` | `licensesRefresh` | Bearer | required | 10/min/device | 200 | `LicenseResultResponse` |
| GET | `/licenses/status` | `licensesStatus` | Bearer | none | 30/min/user | 200 | `LicenseStatusResponse` |
| GET | `/entitlements` | `entitlementsList` | Bearer | none | 30/min/user | 200 | `EntitlementsResponse` |
| GET | `/client-config` | `clientConfigGet` | Bearer | none | 30/min/user | 200 | `ClientConfigResponse` |

### 4.2 通用参数与响应

- `DeviceId`：路径参数，pattern `^dev_[A-Za-z0-9_-]{8,64}$`。
- `DeviceIdQuery` / `ProductIdQuery`：用于 `/licenses/status`。
- `HostQuery`：`cdr|photoshop|illustrator`；`HostVersionQuery`、`AppVersionQuery` 用于 `/client-config`。
- `Limit`：1–100，默认 20；`Cursor`：不透明游标。
- 通用错误响应：`BadRequest`、`Unauthorized`、`Forbidden`、`NotFound`、`Conflict`、`Gone`、`RateLimited`、`InternalError`，均返回 `ErrorResponse`。
- 所有操作声明 `500`；受保护操作声明 `401`；写操作按需声明 `400/403/404/409/410/429`。
- `DeviceListResponse.nextCursor` 采用 OpenAPI 3.1 的 `["string", "null"]`，不使用已废弃语义的 `nullable: true`。

---

## 5. 账号与会话

### 5.1 注册与登录

- 注册请求包含 `email`、`password`、`displayName`；服务端对邮箱做规范化（小写、去首尾空白）后唯一约束。
- 密码最低 8 字符（2026-11-23 由 15 位下调，见 D40），最大 128；不强制大小写/数字/特殊符号组合；使用 Argon2id + 独立 Salt，拒绝常见密码与泄露库密码。
- 登录成功创建**会话族**（session family），返回 `accessToken`、`refreshToken`、`expiresIn`、`refreshExpiresIn`、`tokenType` 与 `user`。
- `AuthTokens.accessToken` 为 opaque 字符串，建议至少 256 bit 熵；服务端只保存 Token Hash，不保存明文，不解析内部结构。
- `user.emailVerified` 必须由服务端返回；注册后为 `false`，验证成功后为 `true`。
- 登录失败统一返回 `INVALID_CREDENTIALS`；账号锁定时返回 `ACCOUNT_LOCKED`，不得在错误体泄露邮箱是否存在以外的账号细节。

### 5.2 邮箱验证与密码重置

- 注册后发送一次性邮箱验证凭证；凭证有有效期、一次性消费、重发频率限制，服务端只保存 hash。
- `POST /auth/verify-email` 消费验证凭证；成功后 204，并将 `emailVerified=true`。
- `POST /auth/resend-verification` 始终返回 202，避免邮箱枚举；内部按 `email+IP` 限流 3/hour。
- `POST /auth/password-reset/request` 始终返回 202；`POST /auth/password-reset/confirm` 使用一次性 token + 新密码完成重置。
- 未验证用户可登录、查看资料，但 `POST /licenses/activate` 必须返回 `EMAIL_NOT_VERIFIED`；不能兑换或激活正式 License。
- 密码重置成功后撤销该用户全部会话族；安全敏感操作要求近期认证或重新验证。
- `VERIFICATION_INVALID` 覆盖验证/重置 token 无效、过期或已消费；不得在错误体中区分“token 不存在”和“token 已使用”。

### 5.3 Refresh Token 轮换

1. 客户端提交当前 `refreshToken`。
2. 服务端校验 hash、会话族、代次、过期时间、撤销状态。
3. 旧 Refresh Token 原子标记为已使用，并写入 `replaced_by`。
4. 生成新 Refresh Token；同一会话族的代次递增。
5. 检测到已使用 Token 重放时，撤销整个会话族，返回 `SESSION_REUSE_DETECTED`，并写 AuditEvent。
6. 同一幂等键 + 同一请求重复到达：识别为已知重复，不再次轮换、不重放 Token，返回 `CREDENTIAL_REPLAY_REJECTED`；不得误判为凭证盗用。
7. 旧 Refresh Token 配不同幂等键再次请求：按轮换重放检测处理，撤销会话族并返回 `SESSION_REUSE_DETECTED`。
8. Logout、设备解绑、密码重置、管理员封禁必须明确撤销会话族与 License 激活。

### 5.4 已确认默认值

| 项目 | 契约默认/夹具 | 允许范围 | 状态 |
|---|---|---|---|
| Access Token TTL | 900 秒 | 60–3600 秒 | 已确认：15 分钟建议值 |
| Refresh Token TTL | 2592000 秒（30 天） | 3600–2592000 秒 | 建议值，M3-B 可配置 |
| Access Token 形态 | opaque bearer | — | 已确认：不采用 JWT Access Token |
| Refresh Token 存储 | 仅服务端 hash | — | 已确认安全约束 |
| 客户端 Access Token 存储 | 尽量只存内存 | — | 已确认安全约束 |

### 5.5 客户端存储

- CDR：Refresh Token 与设备私钥使用 Windows CNG/DPAPI `CurrentUser` 保护；不得写明文文件。
- CEP（Photoshop / Illustrator）：P0 若无安全 OS 存储，Refresh Token 与设备私钥只允许内存保存；不得写入 `localStorage`、`sessionStorage`、Cookie 或明文临时文件。
- Access Token 不写入日志、不进入 URL、不进入崩溃报告。

---

## 6. 设备与持有证明

### 6.1 注册

`DeviceRegisterRequest`：

| 字段 | 规则 |
|---|---|
| `installId` | 8–64 字符；客户端随机生成；不是硬件指纹 |
| `deviceName` | 1–80 字符；用户可读名称 |
| `platform` | P0 仅 `windows` |
| `host` | `cdr` / `photoshop` / `illustrator` |
| `appVersion` | 1–32 字符 |
| `keyAlgorithm` | P0 仅 `RS256` |
| `publicKey` | Base64 DER SubjectPublicKeyInfo；服务端只保存公钥 |

建议设备唯一约束：`(userId, installId, host)`。同一台机器上的 CDR 与 Photoshop 可以是不同 Device，因为宿主能力、密钥生命周期和卸载行为不同。

**设备上限（已确认）**：`maxActiveDevicesPerUserPerProduct = 3`。只统计 `active` 设备；停用/撤销设备不占名额。达到上限时拒绝新增激活并返回 `DEVICE_LIMIT_REACHED`。该值由 `ClientConfig.maxActiveDevicesPerProduct` 返回，客户端不得硬编码。

服务端保存：

- `publicKey` 原文或标准化 DER。
- `keyFingerprint = SHA-256(DER SPKI)`，用于冲突检测和审计。
- **不保存设备私钥。**

### 6.2 挑战

`POST /devices/{deviceId}/challenge` 返回：

```json
{
  "challenge": {
    "challengeId": "chl_example0001",
    "nonce": "64 位以上随机串",
    "operation": "license.activate",
    "expiresAt": "2026-11-20T07:02:00Z"
  },
  "correlationId": "corr-example"
}
```

约束：

- `operation` 作为 `POST /devices/{deviceId}/challenge` 的必填 query 参数提交，服务端不得猜测。
- `operation` 仅 `license.activate` / `license.refresh`。
- `nonce` 32–128 字符，服务端使用 CSPRNG 生成。
- 建议 TTL 60 秒；一次性消费；绑定 `userId + deviceId + operation`。
- 挑战记录不包含明文私钥、Token 或激活码。
- 同一 `challengeId` 只能成功使用一次；失败尝试计数并限流。

### 6.3 Canonical 签名串

设备私钥使用 **RSASSA-PKCS1-v1_5 + SHA-256** 对以下 UTF-8 字符串签名，输出标准 Base64：

激活：

```text
DESIGNSTUDIO-DEVICE-PROOF-V1
license.activate
{challengeId}
{nonce}
{deviceId}
{productId}
{activationCodeHash}
```

刷新：

```text
DESIGNSTUDIO-DEVICE-PROOF-V1
license.refresh
{challengeId}
{nonce}
{deviceId}
{productId}
{licenseTokenJti}
```

规则：

- 行分隔符固定为 `\n`；UTF-8 无 BOM；末尾不加额外换行。
- `activationCodeHash` 为 `SHA-256(UTF-8(activationCode))` 的小写十六进制；没有激活码时使用单个 `-`。
- `licenseTokenJti` 从客户端提交的 LicenseToken 解码取得；服务端必须先验签再使用该值。
- `challengeId` / `nonce` 由服务端挑战响应提供，客户端不得自行编造。
- 服务端用注册设备公钥验签；签名不匹配返回 `SIGNATURE_INVALID`。

### 6.4 激活流程

1. 客户端注册设备，取得 `deviceId`。
2. 客户端请求 `license.activate` 挑战。
3. 客户端选择 `authorizationSource`：`activationCode` 或 `existingLicense`，构造 canonical 串并签名。
4. 提交 `LicenseActivateRequest`：`productId`、`authorizationSource`、必要时 `activationCode`、`deviceId`、`challengeId`、`signature`。
5. 服务端校验邮箱已验证（否则 `EMAIL_NOT_VERIFIED`）、挑战、签名、用户、产品、设备、License 状态与设备上限（3 台 active）。
6. `authorizationSource=activationCode` 时，原子消费激活码并绑定/创建 License；`existingLicense` 时，必须已有属于当前用户且产品/状态/有效期有效的 License。
7. 同一请求同时出现激活码与“使用已有 License”的语义，或 `existingLicense` 仍提交 `activationCode`：拒绝，返回 `INVALID_ARGUMENT`；服务端不得猜测优先级。
8. 创建 LicenseActivation，签发 LicenseToken，返回 `LicenseResultResponse`。
9. 客户端验签后保存 Token 与必要元数据；不得保存服务端私钥。

### 6.5 刷新流程

1. 客户端持有有效或即将过期的 LicenseToken。
2. 请求 `license.refresh` 挑战。
3. 使用 `licenseTokenJti` 构造 canonical 串并签名。
4. 提交 `LicenseRefreshRequest`：`productId`、`deviceId`、`challengeId`、`signature`、`licenseToken`。
5. 服务端验签旧 Token、校验设备与授权状态、检查撤销代次。
6. 同一幂等键 + 同一请求重复到达：不再次签发、不执行副作用，返回 `CREDENTIAL_REPLAY_REJECTED`；不得把已知重试误判为盗用。
7. 旧 Token 配不同幂等键再次刷新：按凭证重放处理，返回 `CREDENTIAL_REPLAY_REJECTED`，并要求重新认证或重新激活；不得保存明文 Token 来解决响应恢复。
8. 首期客户端若未收到轮换结果，允许要求重新认证；服务端不通过幂等记录重放原始 Token。
9. 签发新 LicenseToken；旧 Token 可按 `jti` 记录为已轮换，但不得把完整 Token 写日志。
10. 返回新的 `LicenseResultResponse`。

### 6.6 解绑

`DELETE /devices/{deviceId}`：

- 要求近期认证或管理员权限；P0 可用“最近 15 分钟内登录/刷新”作为近期认证的简化判定。
- 撤销该设备绑定的会话族。
- 将该设备的 LicenseActivation 置为 revoked。
- 递增相关 License 的 `revocationEpoch`。
- 返回 204；重复解绑按 `DEVICE_NOT_REGISTERED` 或幂等 204 处理，M3-B 需固定语义。

---

## 7. License、Entitlement 与 LicenseToken

### 7.1 模型关系

- `License`：用户 + 产品的授权记录，持有状态、有效期、撤销代次。
- `LicenseActivation`：License 与 Device 的绑定记录，记录激活、刷新、撤销。
- `LicenseToken`：短期签名凭证；服务端只保存 `jti`、hash、时间与撤销元数据。
- `Entitlement`：License 的能力快照；`key` 为小写点分命名，`value` 为 boolean/string/number。

### 7.2 License 状态机

```text
pending → active → suspended / expired / revoked
```

- `active` 且在离线策略内：可提供受限服务。
- `suspended`：可恢复；客户端应进入受限状态并提示。
- `expired`：有效期结束；重新授权需新激活或续期。
- `revoked`：终止状态；重新授权必须创建新的激活记录。
- 任何状态都不得导致客户端删除或破坏用户文档。

### 7.3 LicenseToken 结构

Header：

| 字段 | 约束 |
|---|---|
| `alg` | const `RS256` |
| `typ` | const `JWT` |
| `kid` | pattern `^license-[0-9]{4}-[0-9]{2}$` |

Claims：

| 字段 | 类型/约束 | 说明 |
|---|---|---|
| `iss` | const `designstudio-cloud` | 签发者 |
| `aud` | const `designstudio-plugin` | 受众 |
| `sub` | pattern `^usr_` | 用户 |
| `jti` | pattern `^lt_` | Token 唯一 ID |
| `productId` | pattern `^prod_` | 产品 |
| `deviceId` | pattern `^dev_` | 设备 |
| `licenseId` | pattern `^lic_` | 授权 |
| `entitlements` | 最多 50 项 | 能力快照 |
| `iat` | Unix seconds | 签发时间 |
| `nbf` | Unix seconds | 生效时间 |
| `exp` | Unix seconds | 过期时间 |
| `revocationEpoch` | >= 0 | 撤销代次 |
| `offlineGraceSeconds` | 0–2592000 | 离线宽限 |

约束：

- `header.additionalProperties = false`；`claims.additionalProperties = false`。
- `entitlements` 每项只允许 `key` / `value`，闭合对象。
- `nbf <= exp` 由服务端签发时保证；客户端仍需校验。
- 不包含服务端私钥、设备私钥、Refresh Token、密码或 Provider Key。

### 7.4 客户端验签顺序

1. 解析 header；不接受调用方指定算法。
2. 只接受受信 `kid`；未知 `kid` 直接拒绝。
3. 强制 `alg == RS256`；拒绝 `none`、`HS256`、`RS512` 及任何未登记算法。
4. 使用 `kid` 对应公钥验签。
5. 校验 `iss`、`aud`。
6. 校验 `nbf`、`exp`，允许有限时钟偏差（建议 ±60 秒）。
7. 校验 `productId`、`deviceId`、`licenseId` 与本地安装状态。
8. 比较 `revocationEpoch` 与本地已见最大值；低于本地已见值拒绝。
9. 校验 Entitlement key 是否在允许列表内；未知 key 忽略而非执行。
10. 验签失败、kid 未知、算法不符、时间无效均进入受限状态，不破坏文档。

### 7.5 离线策略

> **C1-8 取代声明（重要）：** 本节旧表述“离线只使用最后一份有效 LicenseToken”已作废。自 C1-8 起：
>
> - 在线 LicenseToken 短期有效并严格校验 `exp`，不再承担 7 天离线宽限。
> - 离线授权使用独立 `POST /licenses/offline-grant` 签发的 OfflineGrant；`aud=designstudio-offline-grant`、`tokenUse=offline-grant`、`exp=offlineUntil`。
> - 当前只有 CDR 可离线；Photoshop/Illustrator CEP v1 不签发 OfflineGrant。
> - `offlineUntil = min(serverVerifiedAt + effectiveOfflineGraceSeconds, licenseExpiresAt)`；最大 604800 秒。
> - 高风险在线权益永不进入 OfflineGrant；`admin` 不属于客户端 License。
> - 完整决策见 `M3_C_OFFLINE_TOKEN_TTL_DECISION.md`；映射见 `M3_C_C1_10_HOST_ENTITLEMENT.md`。
>
> 以下条目保留为历史设计背景；与上述冲突时以上述为准。

- 离线宽限默认 **7 天（604800 秒）**，已确认作为试点策略；上限 30 天，服务端可按产品/套餐/用户调整。
- 离线只使用最后一份有效 LicenseToken 与本地最近可信状态。
- 离线截止时间：`offlineUntil = min(lastOnlineVerifiedAt + offlineGraceSeconds, licenseExpiresAt)`；已过期、封禁、撤销状态不能靠宽限延长。
- 记录最后在线时间；系统时间回拨只作为风险信号，不能声称完全防绕过。
- 超过宽限期进入明确受限状态：保留文档、保留本地文件、禁用需要授权的操作。
- 恢复联网后重新验证并刷新；若 License 已撤销，服务端返回 `LICENSE_REVOKED`，客户端进入受限状态。
- 高价值能力可要求在线复核，M3-B 需在 Entitlement 中标记 `requiresOnline` 的扩展点。

### 7.6 撤销与密钥轮换

- 解绑、封禁、退款、管理员撤销均递增 `revocationEpoch`。
- 在线客户端通过 `/licenses/status` 或刷新拿到新代次。
- 离线客户端无法即时感知撤销；这是离线授权的已知边界，必须在产品文案中说明。
- License 签名密钥按 `kid` 轮换；旧公钥在客户端受信清单中保留一段退出窗口。
- 服务端私钥绝不进入客户端；客户端公钥不等于代码签名证书。

---

## 8. ClientConfig

`GET /client-config` 返回：

| 字段 | 规则 |
|---|---|
| `productId` | `prod_` 前缀 |
| `flags.maintenance` | 维护模式 |
| `flags.cloudAi` | 云端 AI 开关 |
| `flags.autoUpdate` | 自动更新开关 |
| `minVersions` | host -> 最低版本字符串映射 |
| `offlineGraceSeconds` | 0–2592000；默认 604800 |
| `maxActiveDevicesPerProduct` | 1–100；默认 3；客户端不得硬编码 |
| `licenseKeyIds` | 最多 8 个受信 key id，pattern `license-YYYY-MM` |

约束：

- **不返回可执行代码、脚本、命令或任意可加载模块。**
- 不返回公钥材料；客户端只接受 `licenseKeyIds` 中登记且已在签名发布清单中出现的 key。
- 公钥材料应由安装包或签名 Release Manifest 分发；`client-config` 不是信任根。
- `flags` 为闭合对象，防止未来字段被误执行。
- M3-B 可增加 `ETag` / `Cache-Control`，但不得改变 JSON 外形。

---

## 9. 错误模型

`ErrorResponse`：

```json
{
  "error": {
    "code": "RATE_LIMITED",
    "category": "protocol",
    "message": "Too many requests. Retry after the indicated delay.",
    "retryable": true,
    "details": { "retryAfterSeconds": 60 },
    "correlationId": "corr-example-rate-limited"
  }
}
```

- `code`：28 个枚举之一。
- `category`：`protocol` 或 `cloud`。
- `message`：1–200 字符；面向用户/日志的可读摘要，不含秘密。
- `retryable`：客户端是否可安全重试。
- `details`：仅脱敏结构化信息；不得包含 Token、密码、私钥、激活码、Provider Key。
- `correlationId`：8–80 字符；服务端日志、审计、客户端报错共用。

`CloudError` 是 Cloud API 的独立错误集合，不直接镜像 Bridge 的命令级错误。`bridge.v1.json` 中的 `COMMAND_NOT_FOUND`、`MESSAGE_TOO_LARGE`、`PROTOCOL_VERSION_MISMATCH` 仍由 Bridge 契约管理；`INSUFFICIENT_CREDITS` 属 P1 额度模块，M3-A 不纳入枚举。P0 客户端必须把未知 `code` 作为非重试错误处理，不得猜测其语义。

### 9.1 错误码分组

| 分组 | 错误码 |
|---|---|
| 协议/参数 | `INVALID_ARGUMENT`、`MALFORMED_MESSAGE`、`RATE_LIMITED` |
| 账号/会话 | `EMAIL_TAKEN`、`INVALID_CREDENTIALS`、`ACCOUNT_LOCKED`、`EMAIL_NOT_VERIFIED`、`VERIFICATION_INVALID`、`UNAUTHORIZED`、`FORBIDDEN`、`TOKEN_EXPIRED`、`TOKEN_REVOKED`、`SESSION_REUSE_DETECTED` |
| 设备/挑战 | `DEVICE_NOT_REGISTERED`、`DEVICE_REVOKED`、`DEVICE_LIMIT_REACHED`、`DEVICE_KEY_CONFLICT`、`CHALLENGE_EXPIRED`、`SIGNATURE_INVALID` |
| 授权/权益 | `LICENSE_NOT_FOUND`、`LICENSE_INACTIVE`、`LICENSE_EXPIRED`、`LICENSE_REVOKED`、`ENTITLEMENT_REQUIRED` |
| 幂等/凭证/云端 | `IDEMPOTENCY_CONFLICT`、`CREDENTIAL_REPLAY_REJECTED`、`CLOUD_UNAVAILABLE`、`INTERNAL_ERROR` |

### 9.2 建议 HTTP 映射

| HTTP | 典型错误码 |
|---|---|
| 400 | `INVALID_ARGUMENT`、`MALFORMED_MESSAGE`、`CHALLENGE_EXPIRED`、`SIGNATURE_INVALID`、`VERIFICATION_INVALID` |
| 401 | `UNAUTHORIZED`、`INVALID_CREDENTIALS`、`TOKEN_EXPIRED`、`TOKEN_REVOKED`、`SESSION_REUSE_DETECTED` |
| 403 | `FORBIDDEN`、`ENTITLEMENT_REQUIRED`、`DEVICE_REVOKED`、`LICENSE_INACTIVE`、`EMAIL_NOT_VERIFIED` |
| 404 | `DEVICE_NOT_REGISTERED`、`LICENSE_NOT_FOUND` |
| 409 | `EMAIL_TAKEN`、`DEVICE_KEY_CONFLICT`、`DEVICE_LIMIT_REACHED`、`IDEMPOTENCY_CONFLICT`、`CREDENTIAL_REPLAY_REJECTED` |
| 410 | `LICENSE_EXPIRED`、`LICENSE_REVOKED` |
| 429 | `RATE_LIMITED`、`ACCOUNT_LOCKED` |
| 503 | `CLOUD_UNAVAILABLE` |
| 500 | `INTERNAL_ERROR` |

映射在 M3-B 的 exception filter 中固化；契约只保证错误码集合和响应外形，不把 HTTP 状态写死到业务逻辑之外。

---

## 10. 数据模型建议（M3-B 建表输入）

### 10.1 实体与约束

| 表 | 关键字段 | 约束/说明 |
|---|---|---|
| `users` | `id`、`email`、`password_hash`、`email_verified_at`、`status`、`created_at` | `email` 规范化后唯一；永不返回 hash |
| `user_profiles` | `user_id`、`display_name` | `user_id` 主键/唯一 |
| `sessions` | `id`、`user_id`、`device_id`、`family_id`、`revoked_at`、`last_seen_at` | 一个会话族可含多次轮换 |
| `refresh_tokens` | `id`、`session_id`、`token_hash`、`generation`、`expires_at`、`used_at`、`revoked_at`、`replaced_by` | 只存 hash；`token_hash` 唯一 |
| `email_verification_tokens` | `id`、`user_id`、`token_hash`、`expires_at`、`consumed_at` | 一次性；重发受频率限制；只存 hash |
| `password_reset_tokens` | `id`、`user_id`、`token_hash`、`expires_at`、`consumed_at` | 一次性；只存 hash |
| `devices` | `id`、`user_id`、`install_id`、`public_key`、`key_fingerprint`、`platform`、`host`、`app_version`、`status` | 唯一 `(user_id, install_id, host)`；唯一 `(user_id, key_fingerprint)` |
| `device_challenges` | `id`、`device_id`、`nonce`、`operation`、`expires_at`、`consumed_at` | `nonce` 唯一；一次性；TTL 清理 |
| `products` | `id`、`code`、`name`、`status` | `code` 唯一 |
| `licenses` | `id`、`user_id`、`product_id`、`status`、`valid_from`、`valid_to`、`revocation_epoch` | License 维度；状态机见 §7.2 |
| `license_activations` | `id`、`license_id`、`device_id`、`status`、`activated_at`、`last_refresh_at`、`revoked_at` | 活跃绑定唯一 `(license_id, device_id)` |
| `license_tokens` | `jti`、`license_id`、`activation_id`、`token_hash`、`issued_at`、`expires_at`、`revoked_at` | `jti` 唯一；只存 hash/元数据，不存完整 Token |
| `entitlements` | `id`、`license_id`、`key`、`value_json`、`valid_from`、`valid_to` | 唯一 `(license_id, key)` |
| `idempotency_records` | `id`、`user_id`、`endpoint`、`key`、`request_hash`、`status`、`result_ref`、`expires_at` | 唯一 `(user_id, endpoint, key)`；不存响应秘密 |
| `audit_events` | `id`、`actor_id`、`action`、`target_type`、`target_id`、`correlation_id`、`metadata_redacted`、`created_at` | 追加型；敏感字段脱敏 |

### 10.2 幂等语义

- `Idempotency-Key` 作用域：`userId + endpoint`；TTL 建议 24 小时。
- 同 key + 不同请求体：`409 IDEMPOTENCY_CONFLICT`。
- 普通业务写操作，同 key + 同请求体：不重复执行副作用，可以返回原业务响应。
- **凭证类接口**（注册/登录返回 Token、Refresh Token 轮换、LicenseToken 签发）：不持久化完整响应体，不重放原始 Token；同 key + 同请求体返回 `409 CREDENTIAL_REPLAY_REJECTED`，`details.replay=true`、`details.resourceId` 指向已完成资源。
- Refresh Token 同 key 重复请求不得触发 `SESSION_REUSE_DETECTED`；旧 Refresh Token 配不同 key 才按重放检测处理。
- 首期客户端未收到 Token 轮换结果时，允许要求重新认证；不以保存明文 Token 解决响应恢复。

### 10.3 审计

必须记录：

- 注册、登录失败、刷新重放、登出全部会话。
- 设备注册、解绑、密钥冲突。
- License 激活、刷新、撤销、状态变更。
- Entitlement 人工开通/收回。
- 管理员操作与密钥轮换。

审计元数据不得包含密码、完整 Token、设备私钥、Provider Key、原始设计文件或完整文件路径。

---

## 11. 已确认决策（M3-B 正式约束）

以下 7 项已由用户确认，M3-B 不得自行改变：

| # | 决策 | 已确认内容 | 契约落点 |
|---|---|---|---|
| D1 | Access Token 形态 | **Opaque Access Token，不采用 JWT Access Token**；至少 256 bit 熵；服务端只存 hash；默认 15 分钟；支持主动撤销；Refresh 与 Access 分离 | `AuthTokens`、`bearerAuth`、`expiresIn.default=900` |
| D2 | LicenseToken 算法 | **固定 JWT + RS256**；不接受客户端指定算法；严格校验 `alg/kid/iss/aud/exp`；私钥只在服务端；保留 `kid` 轮换；禁止 `alg:none` 与降级 | `license-token.v1.json`、`LicenseTokenResult` |
| D3 | 离线宽限 | **默认 604800 秒（7 天）**；按最近在线验证时间计算；`offlineUntil=min(lastOnlineVerifiedAt+offlineGraceSeconds, licenseExpiresAt)`；不延长已过期/封禁/撤销状态 | `ClientConfig`、`LicenseTokenResult`、`LicenseStatus`、Token claims |
| D4 | 设备上限 | **每用户每产品 3 台 active 设备**；停用/撤销不占名额；超限返回 `DEVICE_LIMIT_REACHED`；上限可按产品/套餐配置 | `ClientConfig.maxActiveDevicesPerProduct`、`licensesActivate` |
| D5 | `activationCode` 语义 | **请求级互斥**：`authorizationSource=activationCode` 或 `existingLicense`；激活码原子消费；同一请求不得同时使用两种来源；服务端不得猜测优先级 | `LicenseActivateRequest.authorizationSource` 与 `allOf` 条件 |
| D6 | 邮箱验证与密码 | 激活 License 前必须 `emailVerified=true`；新增验证/重发/重置接口；密码最小 8、最大至少 64（契约 128）；不强制组合规则；Argon2id + Salt；拒绝常见/泄露密码 | `UserProfile.emailVerified`、`RegisterRequest`、4 个认证接口 |
| D7 | 幂等重放 | 普通业务响应可重放；凭证类响应不重放原 Token；同 key + 同请求返回 `CREDENTIAL_REPLAY_REJECTED`；同 key + 不同请求返回 `IDEMPOTENCY_CONFLICT`；Refresh 同 key 不得误判为盗用 | `x-credential-response`、`CREDENTIAL_REPLAY_REJECTED` |

### 11.1 仍保留的非阻塞决策

| 项目 | 当前值/建议 | 说明 |
|---|---|---|
| License Token TTL | 24 小时 | fixture 事实；M3-B 可配置，建议高价值能力缩短 |
| `client-config` 公钥材料 | 只返回 `licenseKeyIds` | 公钥放签名 Release Manifest/安装包 |
| 多产品绑定 | 一产品一 License | 跨产品权益用 Entitlement 组合 |
| Admin / Audit | 仅后端审计事件 | M3-C 再做管理接口 |
| `/releases`、`/announcements`、`/feedback` | 不在本轮 OpenAPI | M3-A2 增补 |
| AI 选区 `PARTIAL` | 不在本轮 | 不阻塞云端契约 |

**M3-B 阻塞项已全部关闭。** 上述非阻塞项可先采用默认值，但不得改变 D1–D7。

---

## 12. 安全不变量

1. 服务端不保存设备私钥；客户端不保存服务端私钥。
2. LicenseToken 算法固定白名单；拒绝 `alg:none`、`HS256`、未知算法和未知 `kid`。
3. `activationCode` 为 `writeOnly`；永不写日志、审计、错误详情；兑换必须原子消费。
4. Refresh Token 只存 hash；Access Token 不落盘、不进 URL；密码只存 Argon2id + Salt。
5. 幂等表不存完整 Token 响应；凭证重复到达返回 `CREDENTIAL_REPLAY_REJECTED`，不重放原始 Token。
6. 设备挑战一次性、短 TTL、绑定设备与操作；设备上限按 active 设备计数。
7. 设备解绑、授权撤销要求近期认证或管理员权限。
8. 所有请求带 `correlationId`；日志脱敏。
9. TLS 终止后仍校验 `Host` / CORS allowlist；不允许通配符跨域携带凭据。
10. `client-config` 不返回可执行代码；`flags` 闭合；设备上限与离线宽限从服务端读取。
11. 请求体大小、数组长度、分页上限、字符串长度均在契约中受限。
12. 离线宽限不是防篡改的绝对保证；高价值能力可要求在线复核。
13. 邮箱验证 token 与密码重置 token 一次性、只存 hash、有有效期和重发限流。

---

## 13. 验收证据

本轮已执行：

```text
node contracts/validate-cloud.mjs
PASS 20 operations, 19 paths, 34 schemas, 28 error codes, 19 fixtures

node contracts/validate-offline-grant.mjs
PASS OfflineGrant v1: 19 claims, 3 offline entitlements

node --experimental-strip-types --check contracts/cloud.v1.ts
TS syntax PASS
```

验收口径：

| 检查 | 结果 |
|---|---|
| OpenAPI 3.1.0、HTTPS server、`info.version=1.0.0` | PASS |
| 19 paths / 20 operationId 集合与唯一性 | PASS |
| 20 个操作均有 `x-idempotency`、成功响应、500 响应 | PASS |
| 公开操作 `security: []`；受保护操作 `bearerAuth` | PASS |
| 5 个必带幂等键的写操作均声明 `Idempotency-Key` | PASS |
| 5 个凭证类操作声明 `x-credential-response: true` | PASS |
| 34 schemas 集合、无悬空 `$ref`、无 `nullable` 3.1 误用 | PASS |
| 28 个错误码与分组、`CloudError` required 字段 | PASS |
| Access Token 默认 900 秒、opaque 语义 | PASS |
| 注册密码最小 8 位（2026-11-23 由 15 位下调，见 D40）、`emailVerified` required | PASS |
| `authorizationSource` 枚举与激活来源互斥条件 | PASS |
| 离线宽限默认 604800、设备上限默认 3 | PASS |
| 禁止属性扫描（`privateKey` / `passwordHash` 等） | PASS |
| LicenseToken header/claims 闭合、`RS256`/`JWT`/`kid`；在线 `exp` 短期 | PASS |
| OfflineGrant header/claims 闭合、独立 `aud` / `tokenUse` / 19 claims | PASS |
| 19 个 cloud fixtures JSON 可解析、关键字段齐全 | PASS |
| fixture manifest 覆盖精确 19 文件集合、operationId / schema 可解析 | PASS |
| TypeScript 语法 | PASS（`node --experimental-strip-types`） |
| `tsc --noEmit` | BLOCKED：本机无 `tsc`，不属于本轮契约失败 |

证据文件：`docs/archive/m3/evidence/cloud-contract-validation-20261120.txt`。

---

## 14. 下一步（M3-B）

1. §11 的 7 项决策已关闭；实现阶段不得改变。
2. 建立 NestJS 模块骨架：`AuthModule`、`UsersModule`、`DevicesModule`、`LicensesModule`、`EntitlementsModule`、`ClientConfigModule`、`HealthModule`。
3. 按 §10 建 Prisma schema 与首个 migration；先做单体 PostgreSQL，不引入 Redis 作为硬依赖。
4. 实现统一异常过滤器、`correlationId` 中间件、幂等拦截器、限流 guard、Argon2id 密码哈希与邮箱验证/重置流程。
5. 实现设备挑战、canonical 签名校验、3 台设备上限、LicenseToken 签发/轮换/撤销与 `kid` 轮换。
6. 用本契约 fixture 做 DTO 与 e2e 测试；再补激活码并发消费、设备超限、Refresh 同 key/不同 key、Token 篡改、错误 `kid`、过期、撤销、时钟偏差用例。
7. 通过后再接 CDR / CEP 客户端，不把服务端行为带到宿主层。

---

## 15. 变更记录

| 日期 | 变更 |
|---|---|
| 2026-11-20 | 创建 Cloud API v1 契约、LicenseToken v1 schema、TypeScript 类型、12 个 fixtures、校验脚本与本文件 |
| 2026-11-20 | 7 项决策确认后更新为 19/18/31/28、16 fixtures；`devicesChallenge` 增加必填 `operation` query；`licensesActivate`/`licensesRefresh` 增加 `x-signature-canonical`；M3-B 已按本基线实现 |
| 2026-11-20 | C1-8 双凭证修订：新增 `POST /licenses/offline-grant` 与 OfflineGrant v1；当前 20/19/34/28、19 fixtures；在线 Token 严格短期 `exp`；§7.5 旧“LicenseToken 离线 7 天”表述由 C1-8 取代 |