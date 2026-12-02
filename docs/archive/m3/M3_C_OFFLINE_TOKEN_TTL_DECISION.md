# DESIGN STUDIO · M3-C C1-8 在线 LicenseToken / 离线 OfflineGrant 双凭证决策

> **2026-11-21 更新：离线授权已退役。** 所有 CDR 业务命令必须联网并完成在线 License 校验。本文涉及 OfflineGrant、离线宽限或离线 allowlist 的内容为历史设计记录；当前口径见 `docs/archive/m3/M3_C_ONLINE_ONLY_AUTHORIZATION.md`。


> 版本：2.1（已批准 + 实施回写 + 最终复验）
> 日期：2026-11-20
> 状态：**APPROVED（C1-8 双凭证技术方案）**；服务端、契约与 CDR 离线验证库已实现并通过本地测试；CEP v1 明确不启用 OfflineGrant
> 依据：项目负责人 2026-11-20 十项正式决策、C0 审计、C1-11 设备会话绑定、`contracts/offline-grant.v1.json`、`server/src/licenses`、`src/DesignStudio.Cdr2024/Licensing`
> 明确禁止：把设计批准写成全部端到端实现完成；把 7 天离线宽限描述成即时可撤销；把开发期 RSA 密钥当生产密钥

## 0. 批准与实施结果（2026-11-20）

项目负责人已 APPROVED 本方案的十项决策：

| 决策 | 结论 | 实施状态 |
|---|---|---|
| 1 | 接受最多 604800 秒离线撤销窗口，高风险 Entitlement 必须在线 | 已实现：产品宽限上限、高风险 entitlement 过滤 |
| 2 | OfflineGrant 独立 RS256 私钥、独立 kid 命名空间、独立公钥信任集 | 已实现：`OfflineGrantKeyService` |
| 3 | 新增 `POST /licenses/offline-grant`，现有响应结构不变 | 已实现：独立 201 资源 |
| 4 | Adobe CEP v1 不实现 OfflineGrant | 遵守：未修改 CEP |
| 5 | 老客户端保持 24 小时在线凭证，不自动获得七天宽限 | 服务端遵守：旧端点不签发 OfflineGrant，旧客户端只有 24h LicenseToken；旧客户端本地离线行为仍 UNKNOWN |
| 6 | 移除在线 LicenseToken `ignoreExpiration`，检查 revokedAt/epoch/License/Device/Session | 已实现并有 E2E |
| 7 | 过期 Token 恢复走有效账户 + 设备证明 + existingLicense 激活 | 已实现：`TOKEN_EXPIRED` 401，恢复 201 |
| 8 | Stateless OfflineGrant，不建 OfflineGrantRecord，保留 JTI 与签发审计 | 已实现：无新表，审计含 jti |
| 9 | 离线宽限可按产品缩短，Grant 只含明确允许离线的 Entitlement | 已实现：3600 秒与 allowlist 过滤 E2E |
| 10 | 独立端点保持旧客户端兼容，不修改已有响应结构 | 已实现：20 operations / 19 paths / 34 schemas |

已落地的实现与验证：

- 服务端签发、独立 RS256 验签、设备指纹绑定、产品宽限、entitlement allowlist：`20/20` E2E。
- 独立契约：`node contracts/validate-cloud.mjs` 与 `node contracts/validate-offline-grant.mjs` PASS。
- CDR C# 离线验证库：RS256/SPKI 验签、DPAPI 原子存储、设备私钥持有证明、时钟回拨、在线撤销同步。
- Node 签发 → C# 验签互操作：PASS。
- 尚未完成：CDR 面板到 Cloud 的真实联网同步（属 C3）、CEP OfflineGrant（已决定不做）、生产 KMS/HSM。

**因此 C1-8 的状态是：协议、服务端、契约与 CDR 离线验证库已实现；CDR 运行时云端接线与生产密钥托管仍未完成，不能标记为全链路生产可用。**

## 1. 结论

当前 24 小时 `LicenseToken.exp` 与 7 天离线宽限不能同时用一种 JWT 无歧义表达。已批准并实施的方案是：

1. **在线 LicenseToken 保持**：JWT + RS256，默认 24 小时，在线验证严格执行 `exp`，过期后不能作为在线授权凭证。
2. **独立 OfflineGrant**：服务端签名的独立凭证，最长 604800 秒，只用于本机离线授权；不能作为 Cloud Bearer，不能用于在线 License 刷新。
3. **OfflineGrant 使用独立签名密钥和独立公钥信任集**，`kid` 使用 `offline-YYYY-MM`，与在线 `license-YYYY-MM` 分离。
4. **OfflineGrant 通过独立 opt-in 端点签发**，不改变现有 `licensesActivate` / `licensesRefresh` / `licensesStatus` 的响应形状。
5. `offlineUntil = min(serverVerifiedAt + offlineGraceSeconds, license.validTo)`；OfflineGrant 自身 `exp = offlineUntil`。
6. 客户端离线只验 OfflineGrant；在线只验 LicenseToken。两个验证器不能互相降级。
7. 7 天离线期间服务端发生撤销，设备可以继续离线使用到 grant 到期。**项目负责人已明确接受该风险；高风险 entitlement 强制在线。**


## 2. 当前问题与证据

| 问题 | 当前事实 | 证据 |
|---|---|---|
| 24 小时在线 TTL | `LICENSE_TOKEN_TTL_SECONDS=86400`，`issueToken` 计算 `exp=min(now+TTL,license.validTo)` | `server/src/config.ts`；`server/src/licenses/licenses.service.ts:477-508` |
| 7 天离线宽限 | `OFFLINE_GRACE_SECONDS=604800`，仅作为 claims/响应字段 | `server/src/config.ts`；`license-token.v1.json:61` |
| 契约冲突 | LicenseToken schema 写“never extends beyond exp”，M3-A §7.5 允许 7 天离线 | `contracts/license-token.v1.json:61`；`docs/archive/m3/M3_A_PLATFORM_CONTRACT.md:363-371` |
| 过期 Token 仍可刷新 | `license-key.service.ts` verify 使用 `ignoreExpiration:true` | `server/src/licenses/licenses.service.ts:282`；C0 1 秒 TTL 探针刷新=200 |
| 无离线凭证 | 当前只有 LicenseToken；没有独立 OfflineGrant、没有客户端离线验证器 | C0 审计；当前客户端代码 |
| 旧 Token 记录未拦截 | 刷新未比较旧 Token `revocationEpoch`，也未检查 `LicenseTokenRecord.revokedAt` | `licenses.service.ts:282-342` |

C0 已确认：这不是文档措辞问题，而是在线刷新实际绕过 `exp` 的安全缺陷。C1-11 没有修改该行为，因为本轮明确只做设备会话和 C1-8 设计；该缺陷仍登记为 C1-8 实施阶段阻塞项。

## 3. 候选方案

| 方案 | 机制 | 最大代价 | 失效条件 | 结论 |
|---|---|---|---|---|
| **A. 独立 OfflineGrant + 独立密钥** | 在线 24h JWT；离线独立签名 grant，7d 上限 | 新端点、新 schema、客户端存储/状态机、两套密钥 | 离线撤销窗口；本机存储被攻破 | **推荐** |
| B. 双 JWT `tokenUse=online/offline` | 同一 JWT/RS256 体系，用用途字段隔离 | 共用密钥；用途混淆风险；schema 扩展 | 验签方漏检 `tokenUse/aud` 即越权 | 可选，不作为默认 |
| C. 单 Token `exp=7d` + 24h 在线复核 | 一个 7d Token，客户端每 24h 复核 | 直接改变在线 TTL；旧客户端可能把 7d 当在线授权 | 违反“24h 在线 LicenseToken”决策 | 不推荐 |
| D. 离线忽略 LicenseToken `exp` | 继续 `ignoreExpiration` | 无法区分临时断网与过期；在线刷新越权 | 已被 C0 证伪 | **拒绝** |

A 的决定性优势：在线凭证与离线凭证的信任根、受众、用途和失效条件都能独立闭合；即使 OfflineGrant 被误当 Bearer，服务端也可以因 `aud` 和密钥不同拒绝。

## 4. 双凭证定义

### 4.1 A. Online LicenseToken

保持现有 `license-token.v1.json`：

| 项 | 值 |
|---|---|
| 格式 | compact JWS / JWT |
| 算法 | `RS256` |
| Header | `alg=RS256`, `typ=JWT`, `kid=license-YYYY-MM` |
| 受众 | `designstudio-plugin` |
| 默认 TTL | 86400 秒 |
| Claims | 现有 `iss/aud/sub/jti/productId/deviceId/licenseId/entitlements/iat/nbf/exp/revocationEpoch/offlineGraceSeconds` |
| 在线验证 | 必须校验签名、`iss/aud`、`nbf/exp`、device/product/license 绑定、`revocationEpoch` |
| 离线验证 | **不得**仅凭 LicenseToken 的 `exp` 获得 7 天离线授权 |
| 过期后 | 不得作为在线授权凭证；不得用过期 Token 换取在线 Token；恢复路径见 §9 |

在线刷新：

- 通过有效 AccessToken、有效 Session、绑定 Device、active License/Activation 重新签发。
- 当前 `licensesRefresh` 仍以旧 LicenseToken 作为 proof 输入；实施阶段必须严格验 `exp`，并检查旧 Token `revocationEpoch` 与 `LicenseTokenRecord.revokedAt`。
- 旧 Token 已过期时，不允许“忽略 exp”续签；客户端应走 `licensesActivate(existingLicense)` 的重新激活/重新授权路径，或在有效期前主动刷新。

### 4.2 B. OfflineGrant

OfflineGrant 是**新的独立凭证类型**，不是 LicenseToken 的延长版。

| 项 | 值 |
|---|---|
| 格式 | compact JWS；载荷是 JSON claims |
| 算法 | `RS256` |
| Header | `alg=RS256`, `typ=JWT`, `kid=offline-YYYY-MM` |
| 签发者 | `iss=designstudio-cloud` |
| 受众 | `aud=designstudio-offline-grant` |
| 用途标识 | `tokenUse=offline-grant` |
| 版本 | `grantVersion=1` |
| 默认最长有效期 | 604800 秒 |
| 最长上限 | `min(serverVerifiedAt+offlineGraceSeconds, license.validTo)` |
| 允许用途 | 仅本机离线功能门禁 |
| 禁止用途 | Cloud API Bearer；在线 License 刷新；跨设备；跨产品；转授权 |

#### 4.2.1 必需 Claims

```json
{
  "iss": "designstudio-cloud",
  "aud": "designstudio-offline-grant",
  "sub": "usr_xxx",
  "jti": "og_xxx",
  "tokenUse": "offline-grant",
  "grantVersion": 1,
  "productId": "prod_xxx",
  "licenseId": "lic_xxx",
  "deviceId": "dev_xxx",
  "deviceKeyFingerprint": "sha256-hex",
  "entitlements": [
    { "key": "core.app", "value": true }
  ],
  "serverVerifiedAt": 1760000000,
  "iat": 1760000000,
  "nbf": 1760000000,
  "exp": 1760604800,
  "offlineUntil": 1760604800,
  "licenseExpiresAt": 1791536000,
  "revocationEpoch": 3,
  "offlineGraceSeconds": 604800
}
```

约束：

- `jti` 使用 `og_` 前缀，唯一。
- `serverVerifiedAt` 必须是服务端时间；不得用客户端时间代替。
- `iat=serverVerifiedAt`；`nbf=serverVerifiedAt`；客户端允许 ±60 秒时钟偏差。
- `offlineUntil=exp`；服务端必须计算 `min(serverVerifiedAt+grace, license.validTo)`。
- `licenseExpiresAt` 允许 `null` 表示 License 无固定到期；此时只受 `serverVerifiedAt+grace` 限制。若不为 null，`exp` 绝不能超过它。
- `entitlements` 只包含允许离线使用的授权项，最多 50 项，沿用现有 key/value 闭合结构；需要在线的高价值能力不写入 OfflineGrant，或由客户端 `requiresOnline` 策略拒绝。
- `deviceKeyFingerprint` 必须与现有 `Device.keyFingerprint` 完全一致：当前实现是 SHA-256(normalized SPKI base64 UTF-8) 的十六进制值；不得另造一套指纹算法。客户端还必须校验本地设备私钥/公钥对与指纹一致。
- 不接受 `additionalProperties=true`；新增字段必须走 `grantVersion` 演进。

#### 4.2.2 OfflineGrant 不得承载

- 不包含 AccessToken、RefreshToken、密码、私钥、Provider Key、设计文件内容。
- 不包含可执行代码、脚本或任意命令。
- 不包含 `licenseToken` 本身；两者独立签发。

## 5. 签名与密钥策略

### 5.1 独立密钥

| 项 | 在线 LicenseToken | OfflineGrant |
|---|---|---|
| 签名密钥 | `LICENSE_JWT_PRIVATE_KEY` | 独立 `OFFLINE_GRANT_PRIVATE_KEY` |
| 公钥 | `LICENSE_JWT_PUBLIC_KEY` | 独立 `OFFLINE_GRANT_PUBLIC_KEY` |
| `kid` | `license-YYYY-MM` | `offline-YYYY-MM` |
| 信任集 | `LICENSE_JWT_TRUSTED_KEYS_JSON` | `OFFLINE_GRANT_TRUSTED_KEYS_JSON` |
| 受众 | `designstudio-plugin` | `designstudio-offline-grant` |
| 默认算法 | RS256 | RS256 |
| 生产建议 | RSA 3072 或经安全评审的 2048 | RSA 3072 或经安全评审的 2048 |

不为省事复用同一密钥。独立密钥使：

- 在线 Token 泄露不会直接产生可伪造的 OfflineGrant；
- OfflineGrant 验签器即使被错误接入在线路径，也会因 `aud` 和信任集不同而失败；
- 密钥轮换和吊销可以分开。

### 5.2 `kid` 管理

- `kid` 只使用 `offline-YYYY-MM`，不接受调用方指定算法或任意 key id。
- 客户端信任集来自**安装包或签名 Release Manifest**，不从 `client-config` 动态接受任意公钥。
- `client-config` 可增加 `offlineKeyIds` 作为诊断/轮换提示，但公钥材料仍由签名发布链分发。
- 旧 `kid` 在客户端保留至少 `max(offlineGrant 有效期 7 天 + 时钟偏差 + 发布窗口)`；建议 30 天退出窗口。
- 新 `kid` 至少提前一个发布周期进入信任集，再开始签发。

### 5.3 密钥轮换

1. 发布新公钥到签名 Release Manifest 和客户端信任集。
2. 服务端切换 `OFFLINE_GRANT_KEY_ID` 到新 kid，开始签发新 grant。
3. 旧 grant 继续用旧公钥验证，直到旧 kid 退出窗口结束。
4. 旧私钥停止使用并从服务端密钥存储移除；不得删除客户端仍需验证的旧公钥。
5. 密钥泄露按应急处理：停止签发、缩短新 grant 有效期、在线强制复核、必要时发布新信任集；**不能远程擦除已离线 grant**。

## 6. 签发、续期与失效

### 6.1 签发前置条件

OfflineGrant 只在服务端在线状态满足全部条件时签发：

- AccessToken 有效；
- Session 未撤销；
- `sessionType=plugin` 且 Session 已绑定 Device；
- Device active、属于同一用户；
- License active、未过期、未撤销；
- LicenseActivation active；
- 用户 active；
- 产品策略允许离线；
- `offlineGraceSeconds > 0`。

推荐新增 opt-in operation：

```text
POST /licenses/offline-grant
Authorization: Bearer <AccessToken>
Idempotency-Key: <required>
Body: { productId, deviceId }
201 Response: {
  grant: {
    grantId, offlineGrant, offlineKeyId, offlineUntil,
    licenseExpiresAt, offlineGraceSeconds, revocationEpoch, entitlements
  },
  correlationId
}
```

- 必须经过 AccessTokenGuard + DeviceSessionGuard。
- 必须要求 `Idempotency-Key`；凭证类响应不重放，返回 `CREDENTIAL_REPLAY_REJECTED`。
- 不新增独立错误码；无可用离线授权时使用现有 `LICENSE_INACTIVE`/`LICENSE_REVOKED`/`DEVICE_REVOKED`/`FORBIDDEN`，并在 `details.reason` 说明。
- 不改变现有 activate/refresh/status 响应。

选择独立端点而非在现有响应增加可选字段的原因：

- 旧客户端的真实未知字段行为没有可执行 oracle；不能把“通常忽略”写成兼容；
- 现有 Cloud 契约的 operation/path/schema 计数可保持，直至 C1 正式批准；
- 新客户端明确调用，旧客户端继续 24h 在线模式，不产生额外分支；
- 签发失败不污染在线 LicenseToken/refresh 响应。

代价是每次在线续期多一次 HTTP 往返；这是可接受成本。

### 6.2 续期

- 每次成功在线 refresh/status/activate 后，客户端可调用 offline-grant 获取新 grant。
- 客户端只保留最新 grant；`serverVerifiedAt` 更新的 grant 替换旧 grant。
- 服务端可以设置“同一设备一分钟内最多签发 N 次”的限流；不存储 grant 也能签发。
- 旧 grant 在到期前仍有效；客户端不得同时保留并回退到更旧、更高权限的 grant。

### 6.3 失效条件

客户端必须将 grant 视为失效，当任一成立：

- `exp/offlineUntil` 已过；
- `licenseExpiresAt` 已过；
- `revocationEpoch` 低于客户端已见最大值；
- `deviceKeyFingerprint` 与本地设备不匹配；
- `productId/licenseId/deviceId/sub` 与本地安装不匹配；
- `kid/alg/aud/iss/tokenUse/grantVersion` 不合法；
- 恢复联网后服务端返回 `LICENSE_REVOKED`、`DEVICE_REVOKED`、`LICENSE_INACTIVE` 或 `LICENSE_EXPIRED`；
- 客户端检测到系统时钟回拨超过允许偏差；
- 签名密钥已从信任集移除（按发布清单生效）。

## 7. 客户端离线状态机

### 7.1 CDR（C# / WPF）

```text
Uninitialized
  -> OnlineValid        (LicenseToken 验签+exp+device/license/epoch 通过)
  -> OnlineOnly          (在线可用，但无 OfflineGrant)
  -> OfflineValid        (网络不可达；OfflineGrant 验签+exp+绑定+epoch 通过)
  -> OfflineExpired      (OfflineGrant 到期或许可到期)
  -> Restricted          (明确拒绝；保留文档与本地文件)

OnlineValid --network unreachable--> OfflineValid (有 grant)
OnlineValid --network unreachable--> OnlineOnly   (无 grant；24h 后 Restricted)
OfflineValid --network restored--> OnlineValid   (重新验签/刷新并替换 grant)
OfflineValid --clock rollback----> Restricted     (需重新在线验证)
OfflineValid --exp-------------> OfflineExpired   (受控降级)
```

规则：

- 只有 `CLOUD_UNAVAILABLE`/网络不可达进入离线；`LICENSE_REVOKED`/`DEVICE_REVOKED`/`LICENSE_EXPIRED` 绝不进入宽限。
- 在线 LicenseToken 过期不等于 OfflineGrant 失效；但 LicenseToken 过期后不能用于在线请求。
- OfflineGrant 到期后不自动续期；必须联网重新签发。
- 恢复联网后先做服务端状态校验，再决定是否使用旧 grant；旧 grant 不得覆盖服务端撤销结果。
- 客户端不删除用户文档、不破坏工程文件；只禁用需要授权的操作。

### 7.2 Adobe CEP（v1 决策）

当前 CEP 面板运行在 ExtendScript/JS 环境，没有经过验证的原生安全存储和 RSA 离线验证器。**C1-8 v1 已决定 CEP 不启用 OfflineGrant**：

- CEP 只使用在线 LicenseToken，严格执行 24h `exp`；
- 网络不可用或 Token 过期时进入受限态，提示联网；
- 不把 OfflineGrant 存入 `localStorage` 或明文文件；
- 未来如需离线，必须引入受控原生 Helper 或 C# Bridge，不在 JS 内自行验签/存储。

这是一个已批准的产品范围决定。若要求 CEP 首版离线，需另立任务：原生组件、安装包与真实宿主验证，不能复用本轮 CDR 设计直接实现。

## 8. 设备绑定与授权隔离

### 8.1 绑定

OfflineGrant 至少绑定：

- `sub` 用户；
- `licenseId`；
- `productId`；
- `deviceId`；
- `deviceKeyFingerprint`；
- `revocationEpoch`；
- 本地产品/安装上下文。

客户端验证时必须同时满足：本地设备私钥与 `deviceKeyFingerprint` 对应、设备记录与 `deviceId` 对应、产品与 `productId` 对应、License 与 `licenseId` 对应、用户与本地账户对应。

### 8.2 产品/设备隔离

- 一个产品的 grant 不能解锁另一个产品。
- 一个设备的 grant 不能复制到另一设备；即使复制字符串，缺私钥/指纹不匹配也失败。
- 同一用户多设备各自持有独立 grant；解绑一台不影响另一台。
- 多用户共用一台机器时，grant 按用户隔离存储；不得跨 Windows 用户读取。

## 9. 本地安全存储

### 9.1 CDR

- 使用 Windows DPAPI（`ProtectedData`，CurrentUser scope）加密 OfflineGrant、last-seen 状态和必要元数据。
- 设备私钥不写入明文；若由 Windows 证书/DPAPI 保护，需在安装/激活阶段建立。
- 存储路径：`%LOCALAPPDATA%\DesignStudio\license\`，ACL 仅当前用户。
- 写入采用“临时文件 + 原子替换”（`File.Replace` / rename），失败保留上一份完整状态，不允许半写。
- 存储内容至少：
  ```text
  grant (DPAPI)
  grantId
  serverVerifiedAt
  offlineUntil
  lastSeenEpoch
  lastObservedWallClock
  lastMonotonicMarker
  ```
- 不把 grant 放入日志、崩溃转储、遥测或用户可编辑的普通配置。

### 9.2 CEP

按 §7.2，v1 不落盘 OfflineGrant。只保留在线会话状态；Token 不写入 `localStorage` 长期保存。

## 10. 系统时钟回拨

OfflineGrant 的 `serverVerifiedAt/offlineUntil` 是服务端绝对时间。客户端只能做**尽力检测**，不能承诺防篡改：

1. 若当前 wall clock 早于 `serverVerifiedAt - 60s`：拒绝进入 OfflineValid。
2. 若当前 wall clock 晚于 `offlineUntil + 60s`：拒绝。
3. 持久化 `lastObservedWallClock`；若当前时间比上次记录早超过 60s：标记 `CLOCK_ROLLBACK`，进入 Restricted 或要求在线。
4. 进程内使用单调时钟辅助检测；跨重启的单调时钟不可作为强信任根（`GetTickCount64` 会随重启变化）。
5. 不把客户端时间写入 grant；`serverVerifiedAt` 只能由服务端生成。
6. 高价值能力在线复核可绕过本地时间争议；离线时宁可降级，不越权。

残余风险：

- 本机管理员可以修改系统时间、恢复 DPAPI 旧文件、篡改客户端；
- 没有 TPM/远程证明时，无法做到强防回拨；
- 因此 OfflineGrant 的产品文案必须说明“离线宽限是可用性策略，不是防破解边界”。

## 11. 撤销语义与 7 天风险

### 11.1 在线撤销

- 解绑、封禁、退款、License 撤销递增 `revocationEpoch`。
- 在线 `status/refresh` 返回新 epoch；客户端记录最大值。
- C1-11 已保证：解绑提交后，该设备在线 Session/Access/Refresh 全部失效，License 刷新被拒。
- 在线 LicenseToken 本身不会因解绑即时失效；客户端必须在线验证服务端状态，不能只信本地 Token。

### 11.2 离线撤销窗口（必须明确接受）

如果 License 在设备完全离线期间被服务端撤销：

- 服务端无法远程擦除本机 OfflineGrant；
- 设备可以继续离线使用到 `offlineUntil`，最长 7 天；
- `revocationEpoch` 只有在设备联网并拿到新状态后才有意义；
- 这不是“epoch 能在线同步”可以掩盖的事实。

产品策略已确认：接受最长 7 天撤销窗口；高风险 entitlement 强制在线；产品可缩短宽限；设备解绑提示离线副本风险；企业版可强制在线。对应的开发默认配置与实现已在服务端落地。

## 12. License 到期

- `license.validTo != null` 时：`offlineUntil <= license.validTo`，`exp <= licenseExpiresAt`。
- `license.validTo == null` 时：只受 `serverVerifiedAt + offlineGraceSeconds` 限制；`licenseExpiresAt=null`。
- License 到期后，在线返回 `LICENSE_EXPIRED`；离线进入 `OfflineExpired`，不得用宽限延长。
- 续期必须重新激活/续费；旧 grant 不因“接近到期”自动延长。

## 13. 旧客户端兼容

### 13.1 当前客户端事实

0.1.0 发布包是 CDR 0.1.0 便携包，当前没有 Cloud License 客户端接线；因此“旧客户端”目前主要是契约消费者和未来未升级安装包，不是已运行的生产消费者。真实旧客户端未知字段行为仍标记为 `UNKNOWN`，不能宣称已验证。

### 13.2 兼容策略

- 现有 `licensesActivate`/`licensesRefresh`/`licensesStatus` 响应**不增加必填字段，不改变错误码**。
- OfflineGrant 通过新 operation 提供；旧客户端不调用，继续 24h 在线 Token。
- 旧客户端没有 OfflineGrant：在线 LicenseToken 过期后必须联网；离线超过 24h 进入受限，不自动获得 7 天。
- 新客户端首次上线时：
  1. 验当前 LicenseToken；
  2. 调用 offline-grant；
  3. 成功后写 DPAPI；
  4. 失败保留 OnlineOnly，不影响在线授权。
- 迁移期不强制旧客户端升级；但旧客户端离线体验明确弱于新客户端。
- 若未来选择“在现有响应中增加 optional 字段”，必须先取得真实旧客户端/严格解析器 oracle，并加 feature gate；当前不采用。

## 14. 合约变更清单（已实施）

| 文件 | 变更 | 状态 |
|---|---|---|
| `contracts/cloud.v1.json` | 新增 `licensesOfflineGrant` operation、`OfflineGrantRequest/OfflineGrant/OfflineGrantResponse` schemas；现有响应结构未改 | PASS |
| `contracts/cloud.v1.ts` | 新增 OfflineGrant 类型 | PASS |
| `contracts/cloud.fixtures.json` | 由 16 条增到 19 条 | PASS |
| `contracts/fixtures/cloud/` | 新增 request/response/token 三个 fixture | PASS |
| `contracts/validate-cloud.mjs` | 20 operations / 19 paths / 34 schemas / 19 fixtures；新增字段断言 | PASS |
| `contracts/offline-grant.v1.json` | 新增独立 19-claim 闭合 schema | PASS |
| `contracts/validate-offline-grant.mjs` | 新增独立 Validator | PASS |
| `contracts/license-token.v1.json` | 未修改 | 保持 |
| `docs/archive/m3/M3_A_PLATFORM_CONTRACT.md` | 本轮未改；待 C3 云端集成时统一更新 | 未完成 |

## 15. 服务端修改清单（已实施）

| 文件/新增 | 变更 | 状态 |
|---|---|---|
| `server/src/licensing?` → 实际 `server/src/licenses/offline-grant-key.service.ts` | 独立 RSA 签名、kid 信任集、分发门禁 | PASS |
| `server/src/licenses/licenses.service.ts` | 签发前置、claims、allowlist、严格在线 Token 校验、审计 | PASS |
| `server/src/licenses/licenses.controller.ts` | `POST /licenses/offline-grant`，AccessTokenGuard + DeviceSessionGuard | PASS |
| `server/src/licenses/license-key.service.ts` | 在线 provider；`TokenExpiredError → TOKEN_EXPIRED` | PASS |
| `server/src/licenses/key-id-registry.service.ts` | kid 唯一、active/trusted、不可重映射 | PASS |
| `server/src/licenses/key-rotation.service.ts` | online/offline 运行时轮换 + 审计 | PASS |
| `server/src/common/audit.service.ts` | 全局审计、metadata 白名单清洗、admin 预留 | PASS |
| `server/src/common/rate-limit.service.ts` | PostgreSQL 跨进程原子计数，fail closed | PASS |
| `server/prisma/schema.prisma` + 2 migrations | RateLimitBucket、KeyIdRecord、产品离线字段、activation epoch | PASS |
| `server/prisma/seed.ts` | 产品离线宽限/allowlist 开发种子 | PASS |
| `server/test/app.e2e-spec.ts` | 新增 5 个第二批次用例 | PASS 20/20 |
| `server/test/unit/security.spec.ts` | key provider、审计、限流、重启信任 | PASS 8/8 |

实施顺序已完成：C1-11 → 严格 `exp`/revoked/epoch → 独立 OfflineGrant → CDR 验证库。不再存在 `ignoreExpiration`。

## 16. CDR / CEP 客户端修改清单（CDR 核心已实施，CEP 不实施）

### 16.1 CDR 2024（已实施离线验证库）

| 文件/新增 | 变更 | 状态 |
|---|---|---|
| `src/DesignStudio.Cdr2024/Licensing/OfflineGrantVerifier.cs` | RS256/SPKI 验签、kid/aud/tokenUse、绑定、grace/exp、entitlement 过滤 | PASS |
| `src/DesignStudio.Cdr2024/Licensing/RsaPem.cs` | net48 SPKI DER 读写、指纹 | PASS |
| `src/DesignStudio.Cdr2024/Licensing/DeviceKeyStore.cs` | DPAPI 私钥、指纹、持有证明签名 | PASS |
| `src/DesignStudio.Cdr2024/Licensing/OfflineLicenseStore.cs` | DPAPI 状态、原子替换 | PASS |
| `src/DesignStudio.Cdr2024/Licensing/OfflineLicenseManager.cs` | 安装/评估/时钟回拨/在线撤销同步/安全降级 | PASS |
| `src/DesignStudio.Cdr2024/Licensing/LicensingModels.cs` | claims/state/status 模型 | PASS |
| `src/DesignStudio.Cdr2024/Licensing/AtomicFile.cs` | 临时文件 + File.Replace | PASS |
| `src/DesignStudio.Cdr2024/DesignStudio.Cdr2024.csproj` | 增加 `System.Security` 引用 | PASS |
| `tools/DesignStudio.LicensingProbe/` | C# 探针 21 项 | PASS |
| CDR 面板/Cloud 同步接线 | 联网获取 grant、状态提示 | **未实施（C3 范围）** |

未修改 M2 Bridge 命令、capabilities、fixtures 语义；未修改 Photoshop/Illustrator 宿主对象语义。

### 16.2 Adobe CEP（v1 已决定不实现 OfflineGrant）

v1 **不实现** OfflineGrant：

- `js/app.js`：仅在线 LicenseToken；网络失败显示受限；
- `jsx/DesignStudioBridge.jsx`：不引入 RSA/文件系统/本地存储；
- `index.html/styles.css`：受限提示；
- `README.md`：说明 CEP 首版不离线；
- `contracts/test-adobe-cep.mjs`：保持无 eval/File/Socket 断言，增加“无 OfflineGrant 存储/验签”断言。

CEP 相关代码本轮未修改。若未来要求 CEP 离线，另立任务：需要原生 Helper/C# Bridge、DPAPI、安装包和真实宿主验证，不能把 OfflineGrant 放 JS 明文存储。

## 17. 自动化测试计划

### 17.1 服务端

1. 在线 LicenseToken 仍 RS256/24h；`exp` 过期后 refresh 拒绝。
2. `ignoreExpiration` 移除后，1 秒 TTL 过期 Token 刷新不再是 200。
3. 旧 Token `LicenseTokenRecord.revokedAt` 或 epoch 低于当前时拒绝。
4. offline-grant 需要 AccessToken + Session + 绑定 Device；未绑定 403。
5. 解绑后旧 Access/Refresh 401，offline-grant 不再签发。
6. License revoked/expired/activation inactive 时不签发。
7. 幂等键重放返回 `CREDENTIAL_REPLAY_REJECTED`；不同键可签发新 grant。
8. 签发与解绑并发：解绑提交后不得签发新 grant；解绑前已签发 grant 允许离线有效（预期风险测试）。
9. grant 不能作为 Cloud Bearer：把 grant 放 `Authorization: Bearer` 必须 401。
10. grant 不能用于 `/licenses/refresh`。
11. 独立 key/kid/aud 验证；错误 alg/aud/kid 全部拒绝。
12. 产品/设备隔离、entitlement 过滤、License 到期小于 grace。
13. 密钥轮换：旧 kid 验旧 grant，新 kid 签新 grant。

### 17.2 CDR

1. 在线验 Token、离线验 Grant 的互斥路径。
2. `offlineUntil`、`licenseExpiresAt`、`serverVerifiedAt` 边界。
3. 时钟回拨 ±60s、持久化 lastObserved、重启后行为。
4. DPAPI 加密、原子替换、崩溃残留恢复。
5. 篡改 grant/指纹/product/device/aud/alg -> Restricted。
6. 恢复联网后服务端撤销 -> 删除 grant 并 Restricted。
7. 旧客户端无 grant -> 24h 后 Restricted。
8. 不删除文档、不破坏工程；只禁用授权操作。

### 17.3 CEP

1. 离线/Token 过期显示受限；
2. 不写 localStorage/明文 grant；
3. 无 eval/File/Socket；
4. 在线恢复后重新验 Token。

### 17.4 可证伪性

测试必须能击穿以下错误实现：

- 只延长 LicenseToken `exp` 到 7d；
- 用 `ignoreExpiration` 冒充离线；
- 用同一密钥/同一 `aud` 签 OfflineGrant 并允许当 Bearer；
- 只验签不验 `deviceKeyFingerprint`/product/device；
- 只验 `exp` 不验 `licenseExpiresAt`；
- 客户端把系统时间/本地自填时间当 `serverVerifiedAt`；
- 解绑后仍能签发新 grant；
- 旧客户端无 grant 却自动获得 7 天。

## 18. 回滚与灰度

- 服务端保留 feature flag/路由开关：未批准前不暴露 offline-grant；关闭端点不会影响现有 LicenseToken。
- 客户端先以 OnlineOnly 发布，再启用 grant；失败可退回 OnlineOnly，不需要撤销已发 grant。
- OfflineGrant 无数据库强制依赖时可无迁移回滚；若增加 `OfflineGrantRecord`，保留表并按新迁移前向修复。
- 已写入客户端的 grant 到期自然失效；不回滚用户文件。
- 密钥轮换失败时继续用旧 kid 签发，旧公钥不删除；新公钥发布失败不得切换。
- 灰度按产品/用户/设备百分比；观察签发失败率、离线进入率、撤销窗口告警。

## 19. 已批准决策与未决风险

| ID | 风险/决策 | 结论 | 状态 |
|---|---|---|---|
| D-C1-8-01 | 7 天离线撤销窗口 | 接受，并用高风险 entitlement 在线复核限制 | **APPROVED** |
| D-C1-8-02 | 独立签名密钥/公钥信任集 | 独立密钥、独立 aud/kid | **APPROVED / 已实现** |
| D-C1-8-03 | 签发端点 | 独立 `POST /licenses/offline-grant` | **APPROVED / 已实现** |
| D-C1-8-04 | CEP 首版是否离线 | 不启用，在线-only | **APPROVED / 遵守** |
| D-C1-8-05 | 旧客户端策略 | 24h 在线-only，不自动获得 7d | **APPROVED / 遵守** |
| D-C1-8-06 | 时钟回拨 | DPAPI + lastObserved + 60s 偏差，best-effort | **APPROVED / CDR 已实现** |
| D-C1-8-07 | 在线 refresh 严格 exp | `ignoreExpiration` 已移除 | **APPROVED / 已实现** |
| D-C1-8-08 | 过期 Token 恢复路径 | `existingLicense` 激活路径 | **APPROVED / 已实现** |
| D-C1-8-09 | OfflineGrantRecord | stateless，无新表 | **APPROVED / 已实现** |
| D-C1-8-10 | 每产品宽限 | 默认 7d，可缩短 | **APPROVED / 已实现** |
| D-C1-8-11 | entitlement 过滤 | 只下发 allowlist 且非高风险项 | **APPROVED / 已实现** |
| D-C1-8-12 | 旧客户端未知字段 oracle | 无真实旧 Cloud 客户端，兼容声明仍 UNKNOWN | **未关闭** |
| R-C1-8-01 | 生产私钥最终托管（env/KMS/HSM/文件保险库） | 当前仍是 env；生产无密钥安全失败 | **未完成** |
| R-C1-8-02 | CDR 面板到 Cloud 的真实同步 | 属 C3；当前只有离线库与探针 | **未完成** |
| R-C1-8-03 | 产品正式宽限值/allowlist | 当前是开发种子默认 | **待产品确认** |
| R-C1-8-04 | `licenseExpiresAt=null` 长期授权是否允许 | schema/实现支持，产品策略未确认 | **待确认** |

不可接受的做法：

- 把 7 天宽限直接写进在线 LicenseToken `exp`；
- 继续用 `ignoreExpiration:true` 作为“离线支持”；
- 让 OfflineGrant 复用 `designstudio-plugin` audience 或在线私钥；
- 宣称解绑可以立即撤销已离线保存的凭证；
- 把 C1-8 设计完成标记为协议实现完成。

## 20. 验收判断（当前）

| 条件 | 结果 |
|---|---|
| 在线 24h 与离线 7d 是两个凭证 | PASS（实现 + E2E） |
| OfflineGrant claims/签名/kid/用途闭合 | PASS（实现 + 契约 + 探针） |
| 线上 `ignoreExpiration` 移除 | PASS（过期 401 TOKEN_EXPIRED） |
| 过期恢复走 existingLicense | PASS（201） |
| 服务端签发/限流/审计/独立密钥 | PASS（20/20 E2E，8/8 unit） |
| 跨进程限流共享 | PASS（双实例 429 + 同一 bucket） |
| 密钥轮换与旧 Token 验签 | PASS（E2E + restart unit） |
| CDR 离线验证/DPAPI/回拨/撤销同步 | PASS（C# 探针 21 项） |
| Node → C# 互操作 | PASS |
| CDR 面板真实联网同步 | **未实施（C3）** |
| CEP OfflineGrant | **不实施（已批准）** |
| 生产 KMS/HSM 与演示 | **未完成** |

C1-8 可标记为 **协议/服务端/契约/CDR 离线库已实现**，但 **不能**标记为“CDR 全链路云集成完成”或“生产可用”。M3-C 总体仍为 PARTIAL / BLOCKED。