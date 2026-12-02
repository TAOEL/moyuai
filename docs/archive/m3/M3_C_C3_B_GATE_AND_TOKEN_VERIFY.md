# DESIGN STUDIO・C3-B 双重门禁与 LicenseToken 客户端验签

> 日期：2026-11-21
> 状态：
>
> **VERIFIED**
>
>  —— 代码、自动化回归与真实 CorelDRAW 2024 宿主在线 / 断网 / 撤销验收全部通过
> 交付包：
>
> `artifacts/releases/DesignStudio-0.1.2-c3b-portable.zip`
>
> ，SHA-256 
>
> `4c5cad211624c26fd16c6711ba4f7a77dd527dbc847751c400d96cb7942cc396`
>
> （2026-11-21 晚重打包：修复包内 Install.ps1 漏拷 `license-keys.json`；旧哈希 `47d1ea60…8928e3` 作废）
> 证据：
>
> `docs/archive/m3/evidence/c3b-gate-verify-20261121.txt`
>
>  与 
>
> `docs/archive/m3/evidence/host-c3b-*-20261121.png`

## 1. 范围

C3-B 三件事，全部完成：



1. 客户端每条 CDR 业务命令执行 entitlement + capability 双重门禁，规则唯一来源为 `contracts/entitlement-policy.v1.json`。

2. LicenseToken RS256 客户端验签；公钥信任集随包分发、只读，UI 无修改入口。

3. 真实 CorelDRAW 2024 宿主完成在线激活、断网拒绝、授权中撤销三段 UI 验收。

## 2. 契约与只读镜像



* `entitlement-policy.v1.json` 为 `text.list` / `text.replaceFont` / `text.fitSize` / `text.setFillColor` 补 `objectLimitEntitlement: "max.objects"`，与 C1-10 §4.1 的文字口径一致；validator 通过。

* `contracts/generate-entitlement-policy-cs.mjs` 从契约生成 `src/DesignStudio.Cdr2024/Cloud/EntitlementPolicy.g.cs`，支持 `--check` 漂移检查（本轮 PASS）。客户端不手写第二份规则。

* 镜像语义：CDR 宿主绑定 `host.cdr`；10 条业务命令 `requires = core.app + host.bridge + host.cdr`；5 条命令受 `max.objects` 约束（4 条 text.\* 加 `host.modifySelection`）；硬上限 200。

* 判定细节：权益值必须为布尔 `true` 才算授权；未知命令返回 `COMMAND_NOT_ALLOWED` 标记；`max.objects` 缺失或 ≤0 时有效上限为 0。

## 3. Bridge 双重门禁



* `BridgeRouter.HandleMessage` 顺序：`ValidateEnvelope` → `RequireCapability` → `ApplyEntitlementGate`。capability 先于 entitlement，被降级的命令不消耗网络请求。

* 豁免：`bridge.hello`、`host.ping`、`cloud.*`。未知命令放行到 switch default，仍得 `COMMAND_NOT_ALLOWED`。

* 未配置 Cloud 客户端 → `ONLINE_REQUIRED`；`EnsureOnlineAccess` 抛出的 `CloudApiException` 中 `ENTITLEMENT_REQUIRED` 透传，其余映射为 `ONLINE_REQUIRED`（message 携带内层 code，如 `CLOUD_UNAVAILABLE`、`LICENSE_INACTIVE`）。Bridge 契约错误码集合不变。

* 缺权益 → `ENTITLEMENT_REQUIRED`「缺少权益：…」。

* 对象上限钳制：有效上限 ≤0 直接 `ENTITLEMENT_REQUIRED`；`host.modifySelection` 单对象不改 payload；其余 text.\* 命令 `Payload["maxItems"] = min(显式值 ?? 默认值, 有效上限)`，默认值 fitSize=100、其余 200；再与硬上限 200 取 min。

## 4. LicenseToken RS256 客户端验签



* `Cloud/LicenseTokenVerifier.cs`：构造注入 kid→PEM 信任集；kid 必须匹配 `^license-\d{4}-\d{2}$`；PEM 加载即解析，损坏 fail-fast。

* `TryLoadDefault()` 读 DLL 旁 `license-keys.json`（`{"keys":[{"kid","publicKeyPem"}]}`）；文件缺失返回 null（服务层以 `LICENSE_TRUST_MISSING` 拒绝），内容损坏抛 `LICENSE_TRUST_INVALID`。

* `Verify(token, productId, deviceId, revocationEpoch)` 校验：三段 JWT、`alg=RS256`、`typ=JWT`、kid 在信任集、RSA-SHA256 签名、`iss=designstudio-cloud`、`aud=designstudio-plugin`、productId、deviceId、jti 非空、exp 必需、nbf 可选（60s 偏移）、revocationEpoch 相等。任一失败抛 `LICENSE_TOKEN_INVALID`。

* 收口位置：`EnsureOnlineAccess` 在线判定通过后验签；`ApplyLicense` 在保存前验签（激活即验签）。验签失败清权益、清在线校验时间、写 LastError、保存并抛错，不留半授权状态。

* 信任集来源：`server/scripts/export-license-keys.mjs` 从服务端 `.env` 仅导出公钥（本轮 kid `license-2026-11`）；`Build-PortablePackage.ps1` 与 `Install-Cdr2024Poc.ps1` 均把 `license-keys.json` 列为必需 payload，缺失即失败。私钥不出服务端。

## 5. UI 门禁与收敛



* `app.js` 维护 `licenseActive` 与业务按钮集合；`setBusy`、`applyCapabilities`、`applyCloudStatus` 三处统一重算 `disabled = 不支持 || 未授权 ||  busy`，未授权时 title 提示「需要在线授权：请先登录并激活。」

* 业务命令失败且错误码为 `ONLINE_REQUIRED` / `ENTITLEMENT_REQUIRED` 时自动 `loadCloudStatus()`，把 pill 与按钮状态收敛到服务端口径。

* 本轮实测确认的两条产品行为（非缺陷）：`cloud.login` 成功会重置本地 license 绑定，重新登录后必须用新激活码激活；激活码一次性消耗。

## 6. 自动化验证



* 回归 harness `scripts/Test-Cdr2024ManagedLoad.ps1`：21 PASS；验收结束后复跑一次仍全 PASS。必须用 Windows PowerShell 5.1 运行（pwsh 7 下 `JavaScriptSerializer` 类型加载失败），脚本为 UTF-8 BOM。

* 回归桩 `tools/DesignStudio.BridgeTestStub`（net48，`StubCloudGate` 可设权益与 FailCode），替代无法在 pwsh 7 内联编译的 stub 方案。

* `DesignStudio.LicensingProbe`：30 PASS，含真实签发 token 验签、篡改 payload 拒绝、epoch+1 拒绝、deviceId 错拒绝、策略镜像合成权益 8 项、trust-missing 拒绝并清状态。

* 服务端：`npm run build` PASS；单测 4 suites / 16 tests；e2e 3 suites / 37 tests。

* 4 个契约 validator 与 entitlement 漂移 `--check` 全 PASS。

## 7. 真实宿主验收（CorelDRAW 2024 25.0.0.230）

在 pip 虚拟桌面启动独立 CDR 2024 实例，新建 600×400mm 文档；用户自己的 CDR 2026 全程未触碰。



1. **在线**：登录 → 待激活；`ACT-HOST-20261121` 激活 → 在线已授权（`lic_e1c0af7698efb03647563fae`）；刷新快照正常；创建并选中矩形 50.8×25.4mm、SelectionCount 1（13:41:48）。

2. **断网**：杀本地服务端进程后点创建 → 日志 `ONLINE_REQUIRED: 在线授权校验失败（CLOUD_UNAVAILABLE）；离线使用已禁用。`；pill 收敛待激活 + 最近错误 NETWORK\_ERROR；业务按钮变暗；无对象创建。随后重启服务端。

3. **撤销**：为取「授权中被撤销」证据，先恢复旧 license 为 active，面板重新登录（绑定重置）后用新码 `ACT-HOST-20261121B` 激活（13:48:46，`lic_9c0f45203e0aaf5c26e29e3e`）；SQL 将该 license 置 revoked/epoch+1；面板仍显示在线已授权时点创建 → 13:50:10 `ONLINE_REQUIRED: 在线授权校验失败（LICENSE_INACTIVE）；离线使用已禁用。`；无新对象；pill 自动收敛待激活；业务按钮禁用。

* 禁用态用像素采样证实：按钮填充 (29,107,108) 等于禁用合成色（0.45×#2dd4bf 叠 #121c2e ≈ (30,111,111)），启用态应为 (45,212,191)。禁用主按钮视觉上接近启用次按钮 #0f766e，不能凭肉眼判断。

* 撤销后 hint 仍显示 LicenseId 属预期：`SyncStatus` 回写服务端返回的 LicenseId，仅清权益；HTTP 成功时 LastError 置 null，`LicenseActive` 因权益为空而为 false。

验收后 DB 终态：probe license `lic_6f40feaa7347ef273f16758a` active/epoch0（留作探针复用）；两条宿主 license 均 revoked/epoch1。13:56 关闭 pip CDR 2024 实例，测试文档不保存。

证据截图：



| 段落          | 文件                                                 |
| ----------- | -------------------------------------------------- |
| 在线已授权       | `evidence/host-c3b-online-authorized-20261121.png` |
| 在线创建矩形      | `evidence/host-c3b-online-create-20261121.png`     |
| 断网 pill 收敛  | `evidence/host-c3b-offline-pill-20261121.png`      |
| 断网拒绝日志      | `evidence/host-c3b-offline-log-20261121.png`       |
| 撤销后 pill 收敛 | `evidence/host-c3b-revoked-pill-20261121.png`      |
| 撤销拒绝日志      | `evidence/host-c3b-revoked-log-20261121.png`       |
| 撤销后按钮禁用态    | `evidence/host-c3b-revoked-buttons-20261121.png`   |

## 8. 包与安装



* `DesignStudio-0.1.2-c3b-portable.zip`：13 个 payload（含 `license-keys.json`），SHA-256 见文首；同名 `.sha256` 文件随附。

* **安装脚本缺陷修复（2026-11-21 晚）**：首版包内 `Install.ps1` 的拷贝清单漏列 `license-keys.json`，用户自行安装后客户端无信任集，激活在服务端成功但客户端验签处丢弃授权，pill 停留待激活。已修复 `scripts/portable/Install.ps1` 模板并重打包（新哈希见文首）；仓库侧 `scripts/Install-Cdr2024Poc.ps1` 原本就要求该文件，不受影响。

* 已安装到 `C:\Program Files\Corel\CorelDRAW Graphics Suite\25\Programs64\Addons\DesignStudioPoc`，含 install-manifest；真实宿主验收即运行该安装副本。

* 已知外观问题：docker 竖排标签与面板头部仍显示 0.1.0（Deploy XSLT 与 UI 标题版本未 bump），不影响门禁与包版本标识。

## 9. 已知边界



* 撤销收敛目前是「失败后刷新状态」的轻量收敛：未纳入 C3-A 讨论过的定时同步 / 撤销收敛状态机；授权中被撤销时，UI 要到下一次业务命令或手动刷新才收敛（服务端门禁即时生效，不存在安全窗口）。

* 登录重置绑定、激活码一次性为既定产品口径。

* 本轮全部改动未 git commit（用户未要求）。

* Admin UI、KMS/HSM、生产多实例压测仍 DEFERRED，口径不变。