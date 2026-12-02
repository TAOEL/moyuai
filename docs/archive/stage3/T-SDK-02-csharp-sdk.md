# T-SDK-02 C# 最小 SDK

## 交付

新增独立 .NET 解决方案 `src/Moyu.Platform.Sdk/`：

```text
src/Moyu.Platform.Sdk/
├── Moyu.Platform.Sdk.sln
├── README.md
├── Moyu.Platform.Sdk/              # 类库，net8.0
│   ├── MoyuClient.cs
│   ├── MoyuClientOptions.cs（在 MoyuClient.cs 内）
│   ├── MoyuApiException.cs
│   ├── AuthClient.cs
│   ├── DeviceClient.cs
│   ├── DeviceProof.cs
│   ├── LicenseClient.cs
│   ├── Clients.cs                  # Entitlement / Catalog / Commerce
│   └── Models.cs
├── Moyu.Platform.Sdk.Tests/        # xUnit，7 个测试
└── Moyu.Platform.Sdk.Sample/       # 真实 3000 集成示例
```

`MoyuClient` 暴露 `Auth`、`Devices`、`Licenses`、`Entitlements`、`Catalog`、`Commerce` 六个子客户端；Token 只存内存，支持 `SetSession` 注入外部会话；`signer` 回调只接收 canonical 字符串，SDK 不接触私钥。

## 覆盖操作

17 个 SDK v1 操作：

- Auth：`auth.login`、`auth.refresh`、`auth.logout`、`me.get`
- Devices：`devices.register`、`devices.list`、`devices.unbind`、`devices.challenge`
- Licenses：`licenses.activate`、`licenses.refresh`、`licenses.status`、`licenses.offlineGrant`、`licenses.ensure`
- Entitlements：`entitlements.list`
- Catalog：`modules.catalog`
- Commerce：`commerce.plans`、`commerce.orders.list`

`contracts/platform-sdk.v1.json` 将 `modules.catalog` 从“不开放”调整为 `sdkIncluded=true / sdkOperation=modules.catalog`，矩阵校验为 `38 capabilities, 34 implemented, 2 deferred, 2 not-planned, 17 SDK operations, 34 cloud operations covered`。

## 关键行为

- **错误映射**：非 2xx 抛 `MoyuApiException`，保留 `Code`、`StatusCode`、`Retryable`、`Category`、`CorrelationId`、`Details`；未知 code 不丢弃。
- **设备证明 canonical**：按服务端 `DeviceSignatureService` 生成：
  - ensure：`MOYU-DEVICE-PROOF-V1\nlicense.ensure\n<challengeId>\n<nonce>\n<deviceId>\n<productId>`
  - activate：追加 activationCode 的 SHA-256（无 code 为 `-`）
  - refresh：追加 license token 的 JWT `jti`
- **幂等键**：register/activate/refresh/offline-grant 契约要求 `Idempotency-Key`；未传时 SDK 生成 `sdk-<guid>`。同一次调用内的瞬时重试复用该键。
- **重试**：GET 默认重试 2 次（408/429/5xx/网络错误/超时）；POST 仅在带幂等键时重试；login 和 refresh 不自动重放，避免 token 轮换响应丢失后重放旧 refresh token。
- **超时**：每次请求独立 `CancellationTokenSource`，默认 15s；超时/网络失败映射 `CLOUD_UNAVAILABLE`，`Retryable=true`。
- **离线授权**：`RequestOfflineGrantAsync` 保留契约方法，服务端当前固定返回 `OFFLINE_DISABLED`（410）。

## 契约校准

T-SDK-02 接入时发现并修正两处 cloud 契约与真实服务端不一致：

1. `/devices/{deviceId}/challenge` 和 `Challenge.operation` 的 enum 只有 `license.activate/license.refresh`，但服务端 `DeviceChallengeQueryDto` 与 `licenses.service.ts` 已支持 `license.ensure`。补为三项，属向后兼容增量。
2. `CommercePlan.periodDays` 标为必填 integer，但免费套餐 `plan_free` 实际返回 `null`。改为 `["integer","null"]`，SDK 模型同步 `int? PeriodDays`，避免真实 `/commerce/plans` 反序列化失败。

## 验证

### 构建与单测

```powershell
cd src/Moyu.Platform.Sdk
dotnet build Moyu.Platform.Sdk.sln
dotnet test Moyu.Platform.Sdk.sln
```

结果：`build` PASS，`0 warning / 0 error`；`7/7` 测试 PASS，覆盖登录后 token 注入、错误码映射、GET 瞬时重试、ensure canonical 与请求体、canonical 字符串/jti、非法 challenge 操作、免费套餐空周期。

### 真实 3000 集成

使用本地 `acct-check-bff@example.com`，新生成 RSA 2048 密钥注册临时设备，结果：

```text
PASS login user=usr_f8b8f9142ffe1361b9e515e2
PASS device.register device=dev_01827442e21d8c3d6fdee38c
PASS license.ensure activation=act_be05236b64d3abc5c48ec228 status=active modules=7
PASS me user=usr_f8b8f9142ffe1361b9e515e2 emailVerified=True
PASS license.status status=active
PASS license.refresh activation=act_be05236b64d3abc5c48ec228 status=active
PASS entitlements items=12 modules=7
PASS catalog host=cdr modules=7 executable=6
PASS commerce.plans plans=4
PASS commerce.orders orders=2
PASS device.unbind cleanup=true
```

覆盖验收要求的 login/device/ensure/catalog/commerce，并额外验证 refresh、me、status、entitlements 与设备解绑清理。

### 契约校验

```powershell
node contracts/validate-platform-matrix.mjs
node contracts/validate-cloud.mjs
```

结果：矩阵 PASS（17 SDK operations，34 cloud operations covered）；cloud 契约 PASS（34 operations / 31 paths / 58 schemas / 29 error codes / 20 fixtures）。

## 已知边界

- 不自动在 401 时刷新 token；调用方捕获 `UNAUTHORIZED` 后调用 `Auth.RefreshAsync`。
- 不实现 Task、Asset、Credit 写入、网页 BFF、Admin、支付回调。
- 不复用现有 CDR 插件代码，未修改任何插件行为；后续宿主可按需替换 HTTP 调用。
- `RequestOfflineGrantAsync` 只暴露 410，不具备离线授权能力。
- 真实集成依赖本地 `3000` 与测试账号；`moyu_local` 中临时设备已在示例结束时解绑，不会持续占用设备上限。
