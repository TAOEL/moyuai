# CEP 面板重启掉授权修复与验证（2026-11-23）

## 现象

PS / AI 面板重启后授权态回落「待激活」，面板日志首行即 `SESSION_REUSE_DETECTED: Refresh token reuse detected`，必须重新登录并消耗一个新激活码才能恢复。

## 根因

`js/cloud.js` 的 `ensureAccessToken()` 每次续期都现场生成新幂等键（`newIdempotencyKey()`）；而面板启动时 `hello().then(...)` 里同时启动两条路：

- `loadAnnouncements()` → 拉公告前先续期；
- `refreshNow()` → 刷快照前先续期（`view().licenseActive` 为真时）。

access token 过期时两条几乎同时发出，携带同一个旧 refreshToken、但幂等键不同。服务端 `server/src/auth/auth.service.ts`（第 161–170 行）判定「已用令牌 + 新幂等键 = 令牌被窃用」，撤销**整个会话族**并返回 `SESSION_REUSE_DETECTED`；先成功那条拿到的 accessToken 随会话一起作废，面板立即退回未授权。

CDR 侧不受影响：Bridge 命令在单线程 STA 内排队执行，不存在并发续期。

## 修法（只改 `src/DesignStudio.AdobeCep/js/cloud.js`）

1. **单飞**：模块级 `refreshInFlight`，同一时刻只发一次续期，后到的调用 await 同一个 promise；成功失败都清标志。
2. **幂等键由 refreshToken 派生**：`cep-refresh-<sha256(refreshToken) 前 24 位>`。同一旧令牌永远同一键，万一仍并发，服务端按「同键同请求」返回 `CREDENTIAL_REPLAY_REJECTED`，不撤销会话。
3. **令牌合并落盘**：`persistTokens()` 只把 token 字段合并进最新会话再写，避免两个调用方各持旧副本互相覆盖。
4. 收到 `CREDENTIAL_REPLAY_REJECTED` 时读本地已存的新令牌继续，而不是直接要求重登。

服务端复用检测逻辑未改动。

## 验证

为缩短等待，服务端以 `ACCESS_TOKEN_TTL_SECONDS=120` 启动（默认 900），验证完成后已按默认 TTL 重启（pid 9568，`/health` 200）。

环境：PS 2026 `27.9.1.1`，pip 桌面；账号 `local-admin@example.test`；本次激活 `lic_8c0805633b1f454c226d27…`（设备 `dev_908d2bbd73490d8afc9ca2ef`）。

| 轮次 | 动作 | 面板结果 | 库结果 |
|---|---|---|---|
| 基线 | 登录 + 激活后 | 已授权，`refreshCount=2` | 会话 `ses_5da80b32f2606a1ff46da850`，`revokedAt=null`，`reuseAudit=0` |
| 第 1 轮 | access 剩约 36s 时关面板再开 | 仍「已授权」，日志仅 `refresh: gate ok, request snapshot` | `refreshCount=3`（**只 +1**），`revokedAt=null`，`reuseAudit=0` |
| 第 2 轮 | access 剩约 31s 时关面板再开 | 仍「已授权」 | `refreshCount=4`（**只 +1**），`revokedAt=null`，`reuseAudit=0` |

若仍为旧实现，两轮都会出现 `refreshCount` +2 且 `revokedAt` 非空。

## 过程中的设备处置

首次激活报 `DEVICE_LIMIT_REACHED`：活跃设备已 3 台（CDR `dev_8ecdeb…`、旧 PS `dev_1c0c58…`、AI `dev_5da37c…`），本次新注册设备是第 4 台。撤销昨天遗留的旧 PS 设备 `dev_1c0c58cf0101cc0f4b1388d0`（其本地会话已丢、无法再用）后激活成功。CDR 与 AI 设备未触碰。

## 截图

- `docs/archive/m3/evidence/c3a2-cep-refresh-fix-authorised-20261123.png`：重开后面板仍显示「已授权 · lic_8c0805633b1f454c226d27…」与 6 项权益
- `docs/archive/m3/evidence/c3a2-cep-refresh-fix-log-20261123.png`：`[09:44:23] refresh: gate ok, request snapshot`，无 `SESSION_REUSE_DETECTED`

## 包与部署

- `artifacts/releases/DesignStudio-CEP-0.1.0.zip`，sha256 `0275c5b3f15a141e6b11f1691af50d2ed6175617062ac74c651d94a6c23f75e6`，29517 bytes，11 条目
- 静态断言 PASS（无 `CEFCommandLine`、无 diag/dev-tools、`baseUrl` 回环、`appVersion=0.1.0`）
- 已部署到 `%APPDATA%\Adobe\CEP\extensions\com.designstudio.cep`，部署前备份 `%TEMP%\cep-ext-backup-20261123-0935`
