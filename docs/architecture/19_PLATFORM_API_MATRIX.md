# 平台 API 契约与能力矩阵（T-SDK-01）

- 版本：`platform-sdk-matrix/v1`，SDK 版本 `1.0.0`
- 生成源：`contracts/cloud.v1.json`（Cloud API v1）+ `contracts/web-api.v1.json`（网页只读积分）
- 结构化清单：`contracts/platform-sdk.v1.json`（唯一能力清单，文档与 C# SDK 都以此为准）
- 校验脚本：`node contracts/validate-platform-matrix.mjs`

本文给插件与 C# SDK 一份唯一的接口/能力清单，避免 Auth、Device、License、Entitlement、Commerce 各自漂移。**Task、Asset 未实现，不提供 SDK；Credit 只有网页只读，不进插件 SDK v1。**

## 一、状态说明

| 状态 | 含义 |
| :--- | :--- |
| `implemented` | Cloud API 已实现，契约路径与方法均在 `contracts/cloud.v1.json` |
| `deferred` | 能力已存在但不属于 SDK v1 范围，当前只记录网页侧接口 |
| `not-planned` | 未实现且不提供 SDK，不在 Cloud API 契约中 |

## 二、能力矩阵

### Auth

| 能力 ID | 方法与路径 | 代码位置 | SDK v1 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| auth.register | `POST /auth/register` | `server/src/auth/auth.controller.ts` | 否 | 网页/客户端注册入口 |
| auth.login | `POST /auth/login` | `server/src/auth/auth.controller.ts` | `auth.login` | 插件登录，返回 access/refresh token |
| auth.refresh | `POST /auth/refresh` | `server/src/auth/auth.controller.ts` | `auth.refresh` | 刷新令牌，旧 refresh 轮换 |
| auth.logout | `POST /auth/logout` | `server/src/auth/auth.controller.ts` | `auth.logout` | 退出当前会话 |
| auth.verify-email | `POST /auth/verify-email` | `server/src/auth/auth.controller.ts` | 否 | 邮件落地页使用，SDK 不处理邮件令牌 |
| auth.resend-verification | `POST /auth/resend-verification` | `server/src/auth/auth.controller.ts` | 否 | 重发验证邮件 |
| auth.password-reset.request | `POST /auth/password-reset/request` | `server/src/auth/auth.controller.ts` | 否 | 密码重置申请 |
| auth.password-reset.confirm | `POST /auth/password-reset/confirm` | `server/src/auth/auth.controller.ts` | 否 | 密码重置确认 |
| me.get | `GET /me` | `server/src/auth/auth.controller.ts` | `me.get` | 读取当前用户资料 |
| me.patch | `PATCH /me` | `server/src/auth/auth.controller.ts` | 否 | 修改昵称等资料 |

### Device

| 能力 ID | 方法与路径 | 代码位置 | SDK v1 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| devices.register | `POST /devices/register` | `server/src/devices/devices.controller.ts` | `devices.register` | 设备注册并上报公钥 |
| devices.list | `GET /devices` | `server/src/devices/devices.controller.ts` | `devices.list` | 列出当前用户设备 |
| devices.unbind | `DELETE /devices/{deviceId}` | `server/src/devices/devices.controller.ts` | `devices.unbind` | 解绑设备 |
| devices.challenge | `POST /devices/{deviceId}/challenge` | `server/src/devices/devices.controller.ts` | `devices.challenge` | 申请设备持有证明挑战 |

### License

| 能力 ID | 方法与路径 | 代码位置 | SDK v1 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| licenses.activate | `POST /licenses/activate` | `server/src/licenses/licenses.controller.ts` | `licenses.activate` | 插件会话激活授权 |
| licenses.refresh | `POST /licenses/refresh` | `server/src/licenses/licenses.controller.ts` | `licenses.refresh` | 设备会话刷新授权 |
| licenses.status | `GET /licenses/status` | `server/src/licenses/licenses.controller.ts` | `licenses.status` | 查询授权状态 |
| licenses.offline-grant | `POST /licenses/offline-grant` | `server/src/licenses/licenses.controller.ts` | `licenses.offlineGrant` | 申请离线授权包 |
| licenses.ensure | `POST /licenses/ensure` | `server/src/licenses/licenses.controller.ts` | `licenses.ensure` | 确保用户有可用授权（自动开户） |

### Entitlement

| 能力 ID | 方法与路径 | 代码位置 | SDK v1 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| entitlements.list | `GET /entitlements` | `server/src/licenses/licenses.controller.ts` | `entitlements.list` | 读取模块与能力权益 |

### Commerce

| 能力 ID | 方法与路径 | 代码位置 | SDK v1 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| commerce.plans | `GET /commerce/plans` | `server/src/commerce/commerce.controller.ts` | `commerce.plans` | 读取在售套餐 |
| commerce.orders.list | `GET /commerce/orders` | `server/src/commerce/commerce.controller.ts` | `commerce.orders.list` | 读取本人订单 |
| commerce.orders.create | `POST /commerce/orders` | `server/src/commerce/commerce.controller.ts` | 否 | 创建订单；SDK 只读 |

### API / 宿主能力

| 能力 ID | 方法与路径 | 代码位置 | SDK v1 | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| client-config.get | `GET /client-config` | `server/src/licenses/licenses.controller.ts` | 否 | 客户端配置，由宿主注入 |
| releases.list | `GET /releases` | `server/src/ops/ops.controller.ts` | 否 | 产品发布清单 |
| announcements.list | `GET /announcements` | `server/src/ops/ops.controller.ts` | 否 | 公告读取 |
| feedback.create | `POST /feedback` | `server/src/ops/ops.controller.ts` | 否 | 反馈提交 |
| modules.catalog | `GET /modules/catalog` | `server/src/catalog/module-catalog.controller.ts` | `modules.catalog` | 模块目录与权益状态，SDK 用于查看可执行模块与最新发布 |
| modules.release | `GET /modules/release` | `server/src/catalog/module-catalog.controller.ts` | 否 | 单模块发布详情，插件宿主使用 |
| modules.keyring | `GET /modules/keyring` | `server/src/catalog/module-catalog.controller.ts` | 否 | 模块签名公钥环，安装前验签使用 |
| modules.download | `GET /modules/download/{ticket}` | `server/src/catalog/module-catalog.controller.ts` | 否 | 按短票据下载模块制品，服务端二次鉴权 |
| sync.pull | `GET /sync` | `server/src/sync/sync.controller.ts` | 否 | 同步拉取，协议内部使用 |
| sync.push | `POST /sync` | `server/src/sync/sync.controller.ts` | 否 | 同步推送，协议内部使用 |
| public.modules.list | `GET /public/modules` | `server/src/market/market.controller.ts` | 否 | 市场公开列表，游客使用 |
| public.modules.detail | `GET /public/modules/{moduleKey}` | `server/src/market/market.controller.ts` | 否 | 市场公开详情，游客使用 |
| public.module-categories | `GET /public/module-categories` | `server/src/market/market.controller.ts` | 否 | 市场公开分类，游客使用 |

### Credit / Task / Asset

| 能力 ID | 状态 | 方法与路径 | 代码位置 | SDK v1 | 说明 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| credit.balance | deferred | `GET /web/credits/balance` | `server/src/web/web-account.controller.ts` | 否 | 网页只读余额已上线，插件/SDK 不开放 |
| credit.ledger | deferred | `GET /web/credits/ledger` | `server/src/web/web-account.controller.ts` | 否 | 网页只读流水已上线，插件/SDK 不开放 |
| task | not-planned | 无 | 无 | 否 | 任务未实现，不提供 SDK |
| asset | not-planned | 无 | 无 | 否 | 素材/资产未实现，不提供 SDK |

## 三、错误码表

错误响应统一为：

```json
{
  "error": {
    "code": "INVALID_ARGUMENT",
    "category": "protocol",
    "message": "human readable",
    "retryable": false,
    "correlationId": "corr-...",
    "details": {}
  }
}
```

| 错误码 | HTTP | 可重试 | 含义 |
| :--- | ---: | :--- | :--- |
| INVALID_ARGUMENT | 400 | 否 | 参数缺失、格式错误或业务前置条件不满足 |
| MALFORMED_MESSAGE | 400 | 否 | 请求体/协议消息无法解析 |
| RATE_LIMITED | 429 | 是 | 触发限流，退避后重试 |
| EMAIL_TAKEN | 409 | 否 | 邮箱已注册 |
| INVALID_CREDENTIALS | 401 | 否 | 账号或密码错误 |
| ACCOUNT_LOCKED | 429 | 否 | 账号因失败次数被临时锁定 |
| UNAUTHORIZED | 401 | 否 | 缺少/无效 Bearer Token 或会话 |
| FORBIDDEN | 403 | 否 | 无权限执行该操作 |
| TOKEN_EXPIRED | 401 | 否 | Access Token 过期，应先 refresh |
| TOKEN_REVOKED | 401 | 否 | Token 已被吊销 |
| SESSION_REUSE_DETECTED | 401 | 否 | Refresh Token 重放，整会话失效 |
| DEVICE_NOT_REGISTERED | 404 | 否 | 设备未注册 |
| DEVICE_REVOKED | 403 | 否 | 设备已解绑/吊销 |
| DEVICE_LIMIT_REACHED | 409 | 否 | 设备数达到套餐上限 |
| DEVICE_KEY_CONFLICT | 409 | 否 | 设备公钥与已有记录冲突 |
| CHALLENGE_EXPIRED | 400 | 否 | 设备挑战过期 |
| SIGNATURE_INVALID | 400 | 否 | 设备签名验证失败 |
| LICENSE_NOT_FOUND | 404 | 否 | 授权不存在 |
| LICENSE_INACTIVE | 403 | 否 | 授权未激活 |
| LICENSE_EXPIRED | 410 | 否 | 授权已到期 |
| LICENSE_REVOKED | 410 | 否 | 授权已吊销 |
| ENTITLEMENT_REQUIRED | 403 | 否 | 缺少所需模块/能力权益 |
| IDEMPOTENCY_CONFLICT | 409 | 否 | 同一幂等键携带了不同请求 |
| CLOUD_UNAVAILABLE | 503 | 是 | 服务暂时不可用 |
| INTERNAL_ERROR | 500 | 是 | 未预期服务端错误 |
| EMAIL_NOT_VERIFIED | 403 | 否 | 邮箱未验证，不能执行该操作 |
| VERIFICATION_INVALID | 400 | 否 | 验证/重置令牌无效或过期 |
| CREDENTIAL_REPLAY_REJECTED | 409 | 否 | 凭据重放被拒 |
| OFFLINE_DISABLED | 410 | 否 | 离线授权功能未启用 |

未知错误码按 `INTERNAL_ERROR` 处理并保留 `correlationId`，不要直接展示原始 message 给终端用户。

## 四、版本策略

- Cloud API 契约版本为 `v1`，文件固定为 `contracts/cloud.v1.json`；当前服务端路由不带 `/v1` 前缀。
- 同一 v1 内只做向后兼容的增量：新增可选字段、新增错误码、新增端点；不得修改既有字段语义、删除字段或收紧必填。
- 破坏性变更必须新建 `v2` 契约与迁移说明，不静默改 v1；SDK 对应升 major。
- SDK 版本独立于服务端发布：`Moyu.Platform.Sdk 1.x` 只承诺本文 `sdkIncluded=true` 的能力；新增 SDK 能力按 minor 发布。
- SDK 遇到未知错误码、未知 JSON 字段必须忽略而不是崩溃；超时与重试策略由 T-SDK-02 落地。
- 客户端必须传 `x-correlation-id`（或接受服务端生成），错误日志保留该值，便于服务端审计排查。

## 五、SDK v1 边界

- 只覆盖 Auth、Device、License、Entitlement、Commerce 读取和 Module Catalog。
- 不封装 Task、Asset、Credit；不封装网页 BFF、Admin、支付回调。
- 不替调用方保存密码、refresh token、私钥或设备密钥；只接收调用方传入的 token 与签名回调。
- 不改变现有 CDR 插件行为；T-SDK-02 已交付独立类库、示例与测试，不一次性替换所有客户端。

## 六、校验

```powershell
node contracts/validate-platform-matrix.mjs
```

校验内容：结构化清单唯一 ID、状态合法、代码文件存在、所有 implemented 契约路径与方法存在、Cloud API 36 个操作全部覆盖、Task/Asset 不在 Cloud 契约且 SDK 不包含、文档关键能力与错误码齐全。
