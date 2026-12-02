# M3-C C3-A · CDR Cloud 客户端与本地授权链路

> **2026-11-21 更新：离线授权已退役。** 所有 CDR 业务命令必须联网并完成在线 License 校验。本文涉及 OfflineGrant、离线宽限或离线 allowlist 的内容为历史设计记录；当前口径见 `docs/archive/m3/M3_C_ONLINE_ONLY_AUTHORIZATION.md`。


> 版本：1.0
> 日期：2026-11-21
> 状态：**C3-A PARTIAL PASS / LOCAL CLIENT PROBE**
> 范围：C# 客户端 API、DPAPI 会话、设备注册、激活、刷新、OfflineGrant；不包含 WebView UI、命令门禁和真实宿主验收
> 关联：`M3_A_PLATFORM_CONTRACT.md`、`M3_C_C1_8_OFFLINE_TOKEN_TTL_DECISION.md`、`M3_C_C1_10_HOST_ENTITLEMENT.md`、`M3_C_LOCAL_DEPLOY.md`

## 1. 结论

CDR 插件侧已经有可运行的 Cloud 客户端，不再只有离线校验库。2026-11-21 用本机 `http://127.0.0.1:3000` 实际跑通：

- 登录本地已验邮箱账号
- 生成本机设备密钥并注册设备
- 申请 `license.activate` 挑战、用设备私钥签名、用激活码完成激活
- 读取 License 状态与 6 个授权项
- 刷新 LicenseToken（验证 token 已轮换）
- 申请 OfflineGrant，并用现有 `OfflineGrantVerifier` 验签、用 `OfflineLicenseManager` 落盘
- 离线评估 `core.app` 为 Active，`cloud.ai` 被拒绝
- Session 与 OfflineGrant 均以 DPAPI 落盘，文件中不存在明文 token

这证明“服务端契约 + C# 客户端 + 离线库”已经衔接，不证明 CDR 面板已经接入，也不证明业务命令已按授权门禁。

## 2. 代码落点

| 文件 | 职责 |
|---|---|
| `src/DesignStudio.Cdr2024/Cloud/CloudApiClient.cs` | v1 Cloud HTTP 客户端；登录、刷新、设备、挑战、激活、License 刷新、状态、OfflineGrant、登出 |
| `src/DesignStudio.Cdr2024/Cloud/CloudLicenseService.cs` | 客户端状态机；会话、设备注册、签名 canonical、激活、刷新、离线授权、在线状态同步 |
| `src/DesignStudio.Cdr2024/Cloud/CloudSessionStore.cs` | Access/Refresh/LicenseToken 的 DPAPI 会话文件 |
| `src/DesignStudio.Cdr2024/Cloud/CloudModels.cs` | 客户端模型与 `CloudApiException` |
| `src/DesignStudio.Cdr2024/Cloud/CloudJson.cs` | 明确按 lowerCamelCase 键解析的 JSON 助手 |
| `tools/DesignStudio.LicensingProbe/CloudProbe.cs` | 真实本地 API 探针 |
| `tools/DesignStudio.LicensingProbe/Program.cs` | 增加 `--cloud <config>` 入口，保留原离线探针 |
| `tools/DesignStudio.LicensingProbe/DesignStudio.LicensingProbe.csproj` | 链接 Cloud 源码，便于独立构建验证 |

## 3. 客户端流程

```text
POST /auth/login
  -> session(AccessToken, RefreshToken)
POST /devices/register
  -> dev_...（设备公钥取自 DPAPI 设备私钥）
POST /devices/{deviceId}/challenge?operation=license.activate
  -> challengeId + nonce
签名 canonical
  DESIGNSTUDIO-DEVICE-PROOF-V1
  license.activate
  {challengeId}
  {nonce}
  {deviceId}
  {prod_designstudio}
  {SHA-256(activationCode)}
POST /licenses/activate
  -> licenseId + LicenseToken + entitlements
POST /devices/{deviceId}/challenge?operation=license.refresh
  -> challengeId + nonce
POST /licenses/refresh
  -> 新 LicenseToken（旧 token 已轮换）
POST /licenses/offline-grant
  -> OfflineGrant
GET /licenses/status
  -> status + revocationEpoch + entitlements
```

`CloudLicenseService` 在 access token 临近过期时用 refresh token 刷新；网络失败不会把旧 Token 强行写入状态。Token 只落在 DPAPI 文件中，不进入 WebView、异常文本或日志。

## 4. 本地验证

探针命令：

```powershell
dotnet build tools\DesignStudio.LicensingProbe\DesignStudio.LicensingProbe.csproj -c Release
tools\DesignStudio.LicensingProbe\bin\Release\net48\DesignStudio.LicensingProbe.exe `
  --cloud server\.local\c3-probe-config.json
```

结果（完整输出见 `docs/archive/m3/evidence/c3-a-cloud-client-20261121.txt`）：

- device fingerprint、login、register、activate、status、refresh 全部 PASS
- License 6 个权益；OfflineGrant 只含 `core.app`、`host.bridge`、`host.cdr`、`max.objects`
- 离线 `core.app` = Active；`cloud.ai` = EntitlementMissing
- Session 和 OfflineGrant 文件均为 DPAPI，未出现明文 Token
- 原离线库探针仍 21/21 PASS，C1-8 行为未回归

## 5. 配置与密钥

探针配置放在 `server/.local/c3-probe-config.json`（gitignored），包含本地用户名、密码、一次性激活码和离线公钥。生产或真实 CDR 面板不能读取该文件。

客户端当前只信任调用方传入的 offline kid/public key。后续 C3-B 必须把公钥来源变成随包发布的只读配置或构建期嵌入，不能让 UI 任意修改信任集。

## 6. 未完成与边界

- WebView UI 未增加登录/激活/授权卡。
- `BridgeRouter` 未执行 entitlement + capability 双重校验；现有 CDR 命令仍不因无授权而被拒绝。
- 未在真实 CDR 2024 宿主演示登录、激活、离线、撤销路径。
- 未做定时同步、撤销后 UI 收敛、断网/恢复的完整状态机。
- 未验证 LicenseToken 客户端验签（当前依赖服务端校验；C3-B 要补 lib 公钥与 JWT 校验）。
- C3-A 的激活码测试消耗了本地一次性码，不能把本地库当作可重复发布的种子库。

下一步 C3-B：把 `CloudLicenseService` 接到 Bridge/UI，按 `M3_C_C1_10_HOST_ENTITLEMENT.md` 对每条 CDR 命令执行 `core.app + host.bridge + host.cdr` 门禁；再做真实宿主在线/离线/撤销验收。