# Moyu.Platform.Sdk

墨鱼平台 C# 最小 SDK（`1.0.0`），面向 CDR/PS/AI 宿主与后续桌面客户端。目标不是替代现有插件，而是把 Auth、Device、License、Entitlement、Commerce 读取和模块目录收敛成一套可测试的 HTTP 客户端。

## 目录

```text
packages/platform-sdk/
├── Moyu.Platform.Sdk.sln
├── Moyu.Platform.Sdk/          # 类库，net8.0
├── Moyu.Platform.Sdk.Tests/    # xUnit 单测
└── Moyu.Platform.Sdk.Sample/   # 真实 3000 集成示例
```

## 快速开始

```csharp
using System.Security.Cryptography;
using System.Text;
using Moyu.Platform.Sdk;

using var rsa = RSA.Create(2048);
using var client = new MoyuClient(new MoyuClientOptions
{
    BaseAddress = new Uri("https://api.example.com"),
    Timeout = TimeSpan.FromSeconds(15),
    MaxRetries = 2,
});

var login = await client.Auth.LoginAsync(email, password);
var device = await client.Devices.RegisterAsync(new DeviceRegisterRequest
{
    InstallId = installId,
    DeviceName = "CDR 插件",
    Host = "cdr",
    AppVersion = "1.0.0",
    PublicKey = Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo()),
});

string Sign(string canonical) => Convert.ToBase64String(
    rsa.SignData(Encoding.UTF8.GetBytes(canonical), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));

var license = await client.Licenses.EnsureAsync("prod_moyu", device.Device.DeviceId, Sign);
var catalog = await client.Catalog.GetAsync("prod_moyu", "cdr");
var plans = await client.Commerce.GetPlansAsync();
```

## 边界

- **只做 HTTP 契约**：不读本地配置文件、不落盘 token、不保存密码或私钥。
- **签名回调**：`LicenseClient` 的 activate/refresh/ensure 只生成 canonical 字符串，调用 `Func<string,string> signer` 完成签名。SDK 不接触私钥。
- **内存会话**：`LoginAsync`/`RefreshAsync` 把 access/refresh token 放在 `MoyuClient` 内存；也可以 `SetSession(...)` 注入外部管理的 token。退出登录调用 `Auth.LogoutAsync` 会清空内存 token。
- **重试**：GET 默认重试 2 次（408/429/5xx/网络错误）；POST 仅在带幂等键时重试。register/activate/refresh 未传幂等键时由 SDK 生成；login/refresh token 轮换失败不自动重放，避免“响应丢失后重放旧 token”。
- **错误**：非 2xx 统一抛 `MoyuApiException`，保留 `Code`、`StatusCode`、`Retryable`、`Category`、`CorrelationId`、`Details`。未知错误码不丢弃。
- **不包含**：Task、Asset、Credit 写入、网页 BFF、Admin、支付回调、离线授权。`RequestOfflineGrantAsync` 仅保留契约方法，当前服务端固定返回 `OFFLINE_DISABLED`（410）。

## 已覆盖操作

| 客户端 | 操作 |
| --- | --- |
| `Auth` | `auth.login`、`auth.refresh`、`auth.logout`、`me.get` |
| `Devices` | `devices.register`、`devices.list`、`devices.unbind`、`devices.challenge` |
| `Licenses` | `licenses.activate`、`licenses.refresh`、`licenses.status`、`licenses.offlineGrant`、`licenses.ensure` |
| `Entitlements` | `entitlements.list` |
| `Catalog` | `modules.catalog` |
| `Commerce` | `commerce.plans`、`commerce.orders.list` |

共 17 个 SDK 操作，和 `contracts/platform-sdk.v1.json` 的 `sdkIncluded=true` 一一对应；Task/Asset 仍为 `not-planned`，Credit 为 `deferred`。

## 真实集成

先启动本地 3000 服务，然后：

```powershell
cd packages/platform-sdk
$env:MOYU_BASE_URL="http://127.0.0.1:3000"
$env:MOYU_EMAIL="acct-check-bff@example.com"
$env:MOYU_PASSWORD="<本地测试密码>"
$env:MOYU_PRODUCT_ID="prod_moyu"
$env:MOYU_HOST="cdr"
dotnet run --project Moyu.Platform.Sdk.Sample
```

示例会依次执行 login → device.register → license.ensure → me → license.status → license.refresh → entitlements → catalog → commerce.plans → commerce.orders，最后解绑本次临时设备。设置 `MOYU_KEEP_DEVICE=1` 可保留设备用于排查。

## 验证

```powershell
dotnet build packages/platform-sdk/Moyu.Platform.Sdk.sln
dotnet test packages/platform-sdk/Moyu.Platform.Sdk.sln
node contracts/validate-platform-matrix.mjs
node contracts/validate-cloud.mjs
```

目标框架为 `net8.0`（LTS），本机使用 .NET SDK 9 构建与测试均通过。
