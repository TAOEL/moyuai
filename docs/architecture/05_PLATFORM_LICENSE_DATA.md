# 05｜平台、授权与数据模型（API / LICENSE / DATABASE）

> **2026-11-21 更新：离线授权已退役。** 所有 CDR 业务命令必须联网并完成在线 License 校验。本文涉及 OfflineGrant、离线宽限或离线 allowlist 的内容为历史设计记录；当前口径见 `docs/archive/m3/M3_C_ONLINE_ONLY_AUTHORIZATION.md`。
>
> **2026-11-24 更新：账号自动授权与模块权益已落地。** 登录后由 `POST /licenses/ensure` 自动开户，不再要求第二道激活码；Plans/Subscriptions/Orders/ModuleGrant/ModuleRelease/SyncRecord 已建表并接通最小闭环。离线授权仍退役；支付仍为后台人工确认。详见 `docs/product/11_M4_ACCOUNT_SUBSCRIPTION_MODULES.md`。


## Cloud API 模块

Auth、Users、Devices、Products、Plans、Subscriptions、Orders、Licenses、Entitlements、Credits、AI Tasks、Providers、Releases、Announcements、Feedback、Admin、Audit。

采用模块化单体与 PostgreSQL；Redis 仅在队列、缓存或限流确有需求时引入。

## 阶段边界

### P0

- Auth、Users、Devices、Products、Licenses、Entitlements。
- 基础 Admin、Audit、Releases、Announcements、Feedback。
- 可由 Admin / 内部工具人工开通 Entitlement，完成授权试点。
- 不以订单支付、额度账本、AI Gateway、Worker 或自动更新作为阻塞项。

### P1

- Plans、Subscriptions、Orders、PaymentEvent。
- CreditWallet、CreditReservation、CreditLedger。
- AI Tasks、Providers、任务取消与重试。
- 自动更新与版本撤回。

## API 基线

- 首期采用 `/api/v1`、JSON、HTTPS、短期 Access Token。
- 正式实现前生成 OpenAPI 契约；错误模型与 `04_SDK_BRIDGE.md` 保持一致。
- Cloud API 的 P0 错误码集合以 `contracts/cloud.v1.json` 的 28 码为准；Bridge 的命令级错误（如 `COMMAND_NOT_FOUND`）不直接复用到 Cloud API。`INSUFFICIENT_CREDITS` 属 P1 额度模块，M3-A 暂不纳入。
- M3-A 机器可读契约见 `contracts/cloud.v1.json`、`contracts/license-token.v1.json`、`contracts/cloud.v1.ts`；7 项已确认决策与验收证据见 `m3/M3_A_PLATFORM_CONTRACT.md`。
- **M3-A2 已把 `GET /releases`、`GET /announcements`、`POST /feedback` 增补进契约并实现服务端**（2026-11-22，23 operations / 22 paths / 38 schemas / 20 fixtures），说明见 `m3/M3_C_C3_A2_OPS_MODULES.md`；客户端面板入口尚未接入。
- M3-B 服务端实现见 `server/`（NestJS 11 + Prisma 6 + PostgreSQL），实现说明见 `m3/M3_B_SERVER_IMPLEMENTATION.md`，迁移见 `m3/M3_B_MIGRATION.md`。
- 所有写操作定义幂等键、权限、审计字段和并发行为。
- 列表接口统一分页与上限；请求、响应和文件大小设限制。
- 每次请求携带 `correlationId`，日志不得包含密码、完整 Token、Provider Key 或原始设计文件。
- 管理接口与用户接口分离授权，Admin 操作必须审计。

## 核心接口草案

### P0

- `POST /auth/register|login|refresh|logout`
- `POST /auth/verify-email|resend-verification|password-reset/request|password-reset/confirm`
- `GET/PATCH /me`
- `POST /devices/register`
- `GET /devices`
- `DELETE /devices/{id}`
- `POST /licenses/activate|refresh`
- `GET /licenses/status`
- `GET /entitlements`
- `GET /client-config`
- `GET /releases`
- `GET /announcements`
- `POST /feedback`

### P1

- `GET /plans`
- `POST /orders`
- `GET /orders/{id}`
- `GET /credits/balance|ledger`
- `POST /ai/tasks`
- `GET /ai/tasks/{id}`
- `POST /ai/tasks/{id}/cancel`
- 支付回调入口：独立验签、事件去重与乱序处理，不复用普通用户写接口。

## 认证与设备

### Token 生命周期

- Access Token 为 opaque 短期 Token，建议至少 256 bit 熵；服务端只保存 hash，默认 15 分钟，支持主动撤销。
- Refresh Token 支持轮换、撤销和会话族管理；Refresh 与 Access 分离，不允许用 Access Token 延长自身有效期。
- 每次刷新使旧 Refresh Token 失效；旧 Token 配不同幂等键重放时撤销会话族；同幂等键重复请求返回 `CREDENTIAL_REPLAY_REJECTED`，不误判盗用。
- Logout、设备解绑、密码重置与管理员封禁必须明确影响哪些会话和 LicenseToken。
- 注册邮箱必须验证；未验证用户不能兑换或激活正式 License，激活返回 `EMAIL_NOT_VERIFIED`。
- 密码最小 8 位（2026-11-23 由 15 位下调，见 D40），最大至少 64 位（契约 128）；不强制组合规则；Argon2id + 独立 Salt；拒绝常见/泄露密码。
- Access Token 尽量只保存在内存；Refresh Token 与设备私钥的宿主存储要求见 `06_SECURITY_DISTRIBUTION.md`。

### 设备注册

流程：

1. 客户端生成随机安装 ID 与设备密钥对。
2. 服务端保存设备记录和公钥，不保存设备私钥。
3. 激活 / 刷新时客户端证明持有设备私钥，服务端校验用户、产品、设备和授权状态。
4. 服务端签发短期非对称签名 LicenseToken。
5. 客户端使用允许的算法与受信公钥验签，在线刷新或按离线策略降级。

- 不以硬件指纹作为唯一设备识别依据。
- 每用户每产品默认 3 台 active 设备；停用/撤销不占名额；超限返回 `DEVICE_LIMIT_REACHED`。上限由 `client-config` 下发，客户端不得硬编码。
- 重复安装 ID、设备公钥冲突、设备解绑与重新绑定必须有明确处理。
- 设备解绑、授权撤销等敏感操作要求近期认证或管理员权限。

## LicenseToken 与离线授权

LicenseToken 至少包含：

- `iss`、`aud`、`sub`、`jti`。
- `productId`、`deviceId`、授权范围 / Entitlement 快照。
- `iat`、`exp`、`kid`。
- 必要的授权版本或撤销代次。

验签规则：

- 使用固定算法白名单，禁止 `alg:none` 与由 Token 任意指定算法。
- 客户端只接受受信 `kid` 对应公钥；支持密钥轮换与旧密钥有序退出。
- 校验签发者、受众、产品、设备、时间和授权版本。
- 服务端私钥绝不进入客户端；客户端公钥不等于代码签名证书。

离线策略：

- 离线宽限默认 604800 秒（7 天），已确认作为试点；服务端可按产品/套餐/用户调整，上限 30 天。
- `offlineUntil = min(lastOnlineVerifiedAt + offlineGraceSeconds, licenseExpiresAt)`；已过期、封禁、撤销状态不得靠宽限延长。
- 离线使用最后一份有效 LicenseToken 与本地最近可信状态；记录最后在线时间，防止简单改系统时间无限延长。
- 本地时间回拨只能作为风险信号，不能声称完全防绕过；高价值能力可要求在线复核。
- 超过宽限期后进入明确受限状态，不破坏文档、不删除文件；恢复联网后重新验证并激活。

## 数据模型

### Identity

- `User`、`UserProfile`、`Session`、`RefreshToken`、`EmailVerificationToken`、`PasswordResetToken`。
- Session / RefreshToken 保存轮换代次、撤销时间与安全事件关联。
- `User` 保存 `emailVerifiedAt`；验证/重置 Token 只存 hash、一次性消费、有有效期与重发限流。

### Commerce

- `Product`、`Plan`、`Subscription`、`Order`、`PaymentEvent`。
- Order 与 Product / Plan / User 关联；PaymentEvent 保存 Provider 事件 ID、类型、 payload 摘要和处理状态。

### License

- `Device`、`License`、`LicenseActivation`、`LicenseToken`、`Entitlement`。
- LicenseActivation 记录激活、刷新、撤销和设备关系；LicenseToken 只保存必要元数据或摘要，不泄露完整签名 Token 到日志。

### Credits

- `CreditWallet`：归属 User、Product 和明确额度单位；同一范围唯一。
- `CreditReservation`：额度预留及状态。
- `CreditLedger`：不可变流水，关联 Wallet、Reservation、Task、Order 或 Admin 调整。

### AI

- `Provider`、`Model`、`Task`、`TaskEvent`。
- Task 关联 User、Product、Provider / Model、额度预留和必要临时文件引用。

### Release / Ops

- `Release`、`UpdateManifest`、`Announcement`、`Feedback`、`AuditLog`。
- UpdateManifest 保存签名、签名密钥 `kid`、哈希、最低宿主 / 协议版本与撤回状态。

## 关系与约束

- User 1:N Device / Session / Subscription / Order / License / Task。
- Product 1:N Plan / Entitlement / Release。
- CreditWallet 1:N CreditReservation / CreditLedger。
- Task 1:N TaskEvent。
- 所有幂等键在对应业务范围内有数据库唯一约束。
- PaymentEvent 的 Provider + 外部事件 ID 唯一。
- CreditWallet 的 User + Product + 额度单位唯一。
- Ledger 只追加，不允许 UPDATE / DELETE 覆盖历史；更正通过冲正流水完成。
- 余额、预留和任务状态更新必须在事务内完成，并使用条件更新、行锁或乐观锁防止并发双花。

## 状态机

### License

`pending → active → suspended / expired / revoked`

- 只有 active 且在有效离线策略内可提供受限服务。
- suspended 可恢复；revoked 为终止状态，重新授权必须创建新的激活记录。

### Order

`pending → paid → refunded / partially_refunded`

失败分支：`pending → failed / cancelled`。

- 只有 confirmed paid 事件可发放权益。
- 重复或乱序回调不得把 paid 降级为 pending，也不得重复发放。
- 发放权益与订单状态更新需事务一致；异步副作用使用可恢复的事件记录。

### CreditReservation

`reserved → captured`

释放分支：`reserved → released / expired`。

- reserved 减少可用余额但不写成最终消费。
- captured 生成成功扣减流水；released / expired 生成返还或释放流水。
- 每个 Reservation 只允许一个终态，重复 Task 回调不重复扣减或返还。

### AI Task

`queued → running → succeeded / failed / partial`

取消分支：`queued / running → cancel_requested → cancelled`。

- `accepted` 是 API 受理结果，持久化状态使用 `queued`。
- `cancel_requested` 不表示已经停止；不可回滚的副作用进入 `partial`。
- 每个 Task 只有一个终态，终态后的 Provider / Worker 回调不得改写结果。
- 任务失败、取消和 partial 必须映射到明确的额度处理规则。

## 额度账本

所有额度变化记不可变流水：充值 / 赠送、预留、成功扣减、失败返还、过期释放、管理员调整、退款冲正。

- 不得仅改余额而无流水。
- 充值、扣减、返还、调整都有幂等键与来源引用。
- 可用余额、预留余额与流水可对账；定期执行一致性校验。
- 管理员调整要求权限、原因和 AuditLog。

## 图片与任务数据

- 不建设永久图片存储；原始文件默认留本地。
- 必要上传采用短期临时对象、随机键、最小权限、加密传输和自动过期。
- 数据库只存必要元数据、过期时间和临时引用，不把原始图片写入日志或普通任务 payload。
- 删除任务要触发临时对象清理；另有到期清理与失败对账机制。
- 第三方 Provider 的数据使用、训练和保留政策必须逐家核查，并在上传前向用户披露。

## 一致性验收

- OpenAPI 与错误码、幂等字段、权限规则一致。
- LicenseToken 篡改、错误 `kid`、撤销、过期、时钟偏差与密钥轮换均有测试。
- 支付回调重放 / 乱序、额度并发预留、重复扣减 / 返还、Task 终态竞争均有数据库集成测试。
- 管理操作、密钥轮换、授权撤销与人工调账可审计。