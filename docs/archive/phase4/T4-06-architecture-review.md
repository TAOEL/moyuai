# T4-06 方案审查：模块真实签名与验签

- 审查日期：2026-11-26（最终批准：2026-11-27）
- 审查性质：**只读调查 + 技术方案设计 + 审批后文档修订 + T4-06 分阶段实施依据**；本轮仅修改本报告，未修改代码、契约、数据库、Prisma Schema 或已有文档，未生成正式生产私钥，未提交测试私钥，未创建 Git 提交，未启动 T4-06 实施或 T4-07。
- 仓库：`C:\Users\Administrator\Desktop\DEo\doubao\刀`
- 分支：`feat/user-web-base`
- 当前 HEAD：`6506124925f63110f6287653b644771654f2b0d1`（T4-05 报告提交）
- T4-05 状态：技术负责人已正式验收通过。
- T4-06 审批状态：**技术负责人已于 2026-11-27 正式批准技术方案，允许按第 11 节阶段 0～6 实施；D-04/D-05 生产基础设施未确认前仍不得生成生产密钥或启用生产签名。**
- 审查结论：**当前系统没有可信的模块签名、验签和安装前拒绝链路；现有 `signature` / `signatureKeyId` / `sha256` 只是发布台账字段，不能当作已验签能力。** 本报告是后续实施的唯一技术依据；任何算法、canonical 或信任模型变更都必须重新审批。

> 结论先行：RSA-PSS + SHA-256 在当前 .NET Framework 4.8 与 Node 运行时可以互通；但现有许可令牌使用的 `RSACryptoServiceProvider` 不支持 PSS，不能直接复用。模块签名必须建立独立于 License 的密钥体系和独立验签器。

## 0. 结论总表

| 审查项 | 结论 | 依据摘要 |
| :--- | :--- | :--- |
| 现有 ModuleRelease 数据 | **部分存在，但不可信** | 有 `sha256/sizeBytes/downloadUrl/signature/signatureKeyId`，没有 Manifest、算法、验签状态和密钥环。 |
| 服务端发布验签 | **不存在** | `publish` 只做正则格式校验和数据库 upsert，不验签、不核对制品字节。 |
| 客户端下载与验签 | **不存在** | `CloudApiClient` 只解析 `latestRelease`；没有下载、解包、哈希或签名验证。 |
| 安装前拒绝 | **不存在** | `AddonShell` 直接 `Assembly.LoadFrom` 本地宿主 DLL，没有验签门禁。 |
| 公钥/keyId/轮换/吊销 | **不存在** | 没有根信任、密钥环、状态机、吊销列表或客户端缓存。 |
| RSA-PSS/SHA-256 兼容性 | **PASS（本机探针）** | .NET Framework 4.8 `RSACng` 与 Node 22 双向互验通过；`RSACryptoServiceProvider` PSS 明确失败。 |
| 第三方密码学库 | **无需引入** | 两侧均可用内置密码学 API；避免新增供应链和许可证风险。 |
| 现有历史发布记录 | **不能沿用为可信发布** | 现有签名没有可验证的签名语义，必须标记为 legacy/unverified 并重新发布。 |
| 离线时钟回拨边界 | **已补充，待实施验证** | 6.7.1 明确本地时间不可单独作为可信证明；明显回拨或无法判断新鲜度时 fail-closed，7/30 天上限不变。 |
| P0 权益先于元信息 | **已补充，必须保留** | 7.3/7.4/7.5/8.3 明确服务端先验权益再返回 release/Manifest/keyId/票据；失败统一 404 `LICENSE_NOT_FOUND`。 |
| 是否可进入实施 | **已批准（2026-11-27）** | 允许按第 11 节阶段 0～6 实施；D-04/D-05 生产基础设施未确认前不得生成生产密钥或启用生产签名。 |

## 1. 当前实现现状

### 1.1 已有能力的真实边界

| 能力 | 当前实现 | 是否可信 | 说明 |
| :--- | :--- | :--- | :--- |
| 模块发布台账 | `ModuleRelease` 模型 | 仅元数据 | 字段齐全，但没有签名格式版本、Manifest、验签状态和密钥状态。 |
| 发布接口 | `ModuleCatalogService.publish` | **否** | 只校验 semver、SHA-256 格式、大小、https URL、signature 字符集和 keyId 字符集；没有密码学验证。 |
| 最新版本查询 | `latestRelease` | 访问控制可信，内容完整性不可信 | 设备、用户、权益、模块、host、published/stable 检查存在；返回的 `signature` 未被服务端验证过。 |
| 公开市场 | `MarketController` / `MarketService` | 不返回签名和下载地址 | 公开市场刻意不返回 commands/download/signature，避免游客获取发布制品信息。 |
| 客户端模型 | `CloudModuleRelease` | 仅解析 | 有 `Sha256/SizeBytes/DownloadUrl/Signature/SignatureKeyId`，没有 Manifest 或算法字段。 |
| 客户端下载器 | 未实现 | **否** | `CloudApiClient` 只有 JSON 请求，没有 `DownloadFile`、流式下载、解包或安装逻辑。 |
| 客户端加载门禁 | 未实现 | **否** | `AddonShell` 由本地路径加载宿主 DLL，没有签名校验。 |
| 密钥环/公钥分发 | 未实现 | **否** | 没有根公钥、keyId 到公钥的受信映射、轮换或吊销。 |
| 现有 License RSA | 仅 License 使用 | 不能复用 | 使用 RSA PKCS#1 v1.5（RS256）思路，与模块 RSA-PSS 不是同一套算法和密钥。 |

### 1.2 服务端证据

- 数据模型：`server/prisma/schema.prisma:503-526`。字段为 `moduleKey/host/channel/version/minHostVersion/minBridgeVersion/sha256/sizeBytes/downloadUrl/signature/signatureKeyId/notes/status/publishedAt/createdAt/updatedAt`。
- 发布服务：`server/src/catalog/module-catalog.service.ts:134-261`。
  - `:164` 只检查 SHA-256 是否为 64 位小写十六进制。
  - `:168-177` 只检查 `downloadUrl` 是否为 https 且不超过 2048 字符。
  - `:178-181` 只检查 `signature` 和 `signatureKeyId` 的字符格式。
  - 代码注释声称“签名和哈希必须由发布流水线生成”，但服务方法本身没有验证签名，也没有重新计算制品哈希。
- 最新版本接口：`server/src/catalog/module-catalog.service.ts:71-127`。先校验设备 active、设备归属、模块权益、模块 active、host 匹配、release 为 published/stable；任何失败统一返回 `LICENSE_NOT_FOUND`，这是现有 P0 防枚举封锁，不能被新方案削弱。
- Admin 发布入口：`server/src/admin/admin-catalog.controller.ts:27-56`，要求 `product.write` 和 step-up；`POST admin/modules/releases` 直接接收原始 body 并调用 `catalog.publish`。
- Admin 撤回入口：`server/src/admin/admin-catalog.controller.ts:58-73`，同样要求 `product.write` 和 step-up。
- 服务端没有对象存储上传、制品字节读取、哈希复算或验签依赖；`server/package.json:24-35` 的依赖中没有对象存储 SDK，也没有新的密码学库。
- `server/src/catalog/module-catalog.service.ts:341-379` 的 `releaseView` 只是把数据库字段原样返回，没有验签状态。

### 1.3 客户端证据

- 客户端模型：`clients/cdr/src/Cloud/CloudModels.cs:98-108`。`CloudModuleRelease` 字段为 `Version/MinHostVersion/MinBridgeVersion/Sha256/SizeBytes/DownloadUrl/Signature/SignatureKeyId`。
- 解析逻辑：`clients/cdr/src/Cloud/CloudApiClient.cs:433-447` 只从 `latestRelease` 解析 JSON 字段；`467-497` 解析发布列表；没有下载、流式读取或哈希计算。
- AddonShell 当前只有两个源码文件：`clients/cdr/src/AddonShell/Moyu.Cdr.AddonShell.csproj` 和 `clients/cdr/src/AddonShell/Addons/AddonEntry.cs`。
- `clients/cdr/src/AddonShell/Addons/AddonEntry.cs:131-140` 从本地 `Addons/Moyu.Cdr/Host/Moyu.Cdr.Host.dll` 路径调用 `Assembly.LoadFrom`；`:194-200` 的 `AssemblyResolve` 还会从宿主目录加载同名 DLL。当前没有任何签名校验点。
- 所有 CDR 项目目标框架为 `net48`：`AddonShell/Bridge/Cloud/Core/Host/Infrastructure/Shared` 的 csproj 均使用 `<TargetFramework>net48</TargetFramework>`；测试项目 `clients/cdr/tests/Unit/Moyu.Cdr.Tests/Moyu.Cdr.Tests.csproj:3` 同样是 `net48`。
- `docs/architecture/06_SECURITY_DISTRIBUTION.md:12` 已明确记录“模块分发例外（尚未实现下载器）”：ModuleRelease 只是数据结构与后台发布元数据，客户端没有下载器/加载器/验签实现，因此不构成既成事实。这与本轮调查一致。

### 1.4 契约证据与不一致

- 云端契约：`contracts/cloud.v1.json:1362-1419` 为 `GET /modules/release`；`:3513-3560` 的 `ModuleReleaseInfo` 要求 `version/sha256/sizeBytes/downloadUrl/signature/signatureKeyId`。
- 云端 `signatureKeyId` 约束为 `^release-[0-9]{4}-[0-9]{2}$`（`:3557`）。
- Admin 契约：`contracts/admin-api.v1.json:7289-7376` 的 `AdminModuleReleasePublishRequest` 要求 `moduleKey/host/version/minHostVersion/minBridgeVersion/sha256/sizeBytes/downloadUrl/signature/signatureKeyId/reason`。
- Admin `signatureKeyId` 约束却是 `^[A-Za-z0-9._-]{3,64}$`（`:7361`）；服务端 `KEY_ID_PATTERN` 同样是宽泛的 `^[A-Za-z0-9._-]{3,64}$`（`module-catalog.service.ts:11`、`:179`）。
- **结论**：同一字段在云端契约、Admin 契约和服务端校验中存在不一致；当前也没有“这个 keyId 对应哪把公钥”的数据结构。新方案必须统一 keyId 语义，不能继续保留三套宽松程度不同的正则。

### 1.5 现有 RSA 的真实用途

- 设备密钥：`clients/cdr/src/Cloud/Licensing/DeviceKeyStore.cs:98-124` 使用 `RSACryptoServiceProvider.SignData(..., "SHA256")` 和 `VerifyData(..., "SHA256")`。这是传统 PKCS#1 v1.5 路径，不是 RSA-PSS。
- 许可令牌：`clients/cdr/src/Cloud/LicenseTokenVerifier.cs:151-181` 使用 `RSACryptoServiceProvider` 和 `CryptoConfig.MapNameToOID("SHA256")` 验证 `RS256` JWT；这同样是 PKCS#1 v1.5。
- 服务端许可：`server/src/licenses/license-key.service.ts:91-97` 在非生产环境可生成临时 RSA 密钥；`:173-176` 用 `jsonwebtoken` 的 RS256 签名；`:185-214` 验证 RS256。
- **不能复用这些实现做模块 PSS 验签**：算法不同；密钥用途不同；许可密钥轮换状态也不能直接代替模块签名密钥状态。

## 2. 推荐密码学算法及兼容性证据

### 2.1 推荐参数

| 项目 | 推荐值 | 理由 |
| :--- | :--- | :--- |
| 签名算法 | `RSASSA-PSS` | 用户指定优先评估；现代 RSA 签名方案；与 PKCS#1 v1.5 明确区分。 |
| 摘要算法 | SHA-256 | 兼容性最好；跨语言实现成熟；满足模块制品完整性需要。 |
| MGF | MGF1-SHA-256 | PSS 标准组合；Node 与 .NET 均支持。 |
| salt 长度 | 32 字节 | 与 SHA-256 输出长度一致；Node 显式设置 `saltLength: 32`；.NET `RSASignaturePadding.Pss` 实测可通过。 |
| 发布签名密钥 | RSA 3072 位 | 3072 位在 .NET CNG 与 Node 均实测可用；签名 384 字节。 |
| 根签名密钥 | RSA 4096 位 | 根密钥离线、寿命长、只签密钥环，使用更高强度。 |
| 签名编码 | base64url，无填充 | 适合 JSON、URL、跨语言传输；固定编码，不接受 base64 标准变体混用。 |
| 哈希编码 | 小写十六进制 64 位 | 与现有 `sha256` 契约一致；避免大小写歧义。 |

**固定算法字符串**：`RSA-PSS-SHA256`。Manifest 的 `algorithm` 字段必须精确等于该字符串；客户端和服务端均不接受 `RS256`、`PS256`、`RSA-PSS-SHA1`、`RSA-PSS-SHA512` 或“算法为空时默认使用某算法”。

### 2.2 本轮真实探针结果

探针环境：

- Windows PowerShell 5.1.26100.10068。
- .NET Framework 4.8.10009.0（`PSVersionTable.CLRVersion` 为 4.0.30319.42000）。
- Node `v22.23.2`，OpenSSL `3.5.7`。
- 探针只在临时目录生成临时测试密钥和测试数据；未写入仓库、未提交 Git、不是生产密钥。

| 探针 | 操作 | 结果 |
| :--- | :--- | :--- |
| .NET 2048 位 PSS 自签自验 | `RSACng` + `SHA256` + `RSASignaturePadding.Pss` | `True`，签名 256 字节 |
| .NET 3072 位 PSS 自签自验 | `RSACng` + `SHA256` + `RSASignaturePadding.Pss` | `True`，签名 384 字节 |
| .NET 现有 CSP 做 PSS | `RSACryptoServiceProvider.SignData(..., Pss)` | **失败**：`Specified padding mode is not valid for this algorithm.` |
| Node 验证 .NET PSS | Node `crypto.verify`，`RSA_PKCS1_PSS_PADDING`，`saltLength: 32` | `True` |
| .NET 验证 Node PSS | `RSACng.VerifyData`，`SHA256`，`Pss` | `True` |
| Node 生成 PSS 签名 | Node `crypto.sign`，`RSA_PKCS1_PSS_PADDING`，`saltLength: 32` | 签名 256 字节（2048 位测试密钥） |

**结论**：RSA-PSS + SHA-256 在当前目标 .NET Framework 4.8 和 Node 运行时没有发现兼容性阻塞；跨语言双向验证已实际通过。

### 2.3 证据边界与必须补做的验证

以下内容不能由本轮探针替代：

1. 探针运行在 PowerShell 宿主的 .NET Framework 4.8，不是真实 CorelDRAW 进程内。虽然运行时相同，仍必须在 CDR Addon/测试宿主中执行一次同样的 PSS 验签，确认没有程序集加载、权限或宿主策略差异。
2. 尚未测试目标客户机器上所有 Windows 版本的 CNG 提供程序差异；应在发布前用目标 Windows 10/11 + CDR 版本矩阵复跑。
3. 尚未测试 HSM/非导出密钥在签名端的 PSS 支持；生产签名设备必须单独做 PSS 能力验证。
4. PSS 是随机化签名，同一数据每次签名字节不同；测试只能验证“验签通过/失败”，不能比较签名字节是否相等。

### 2.4 备选方案与决策边界

本报告**不建议自行改用备选算法**。如果后续在真实 CDR 宿主或目标 Windows 环境发现 `RSACng` PSS 不可用，必须停下来向技术负责人提交证据，再决定：

| 备选 | 优点 | 缺点 | 适用条件 |
| :--- | :--- | :--- | :--- |
| RSA-PSS + SHA-256（推荐） | 跨语言实测通过；标准 PSS；无第三方库 | 必须使用 `RSACng`，不能复用 CSP 代码 | 当前目标环境成立 |
| RSA PKCS#1 v1.5 + SHA-256 | 现有 `RSACryptoServiceProvider` 代码可复用 | 不是用户指定的 PSS；签名方案较旧；容易与现有许可代码混淆 | 仅在 PSS 被证实不可用且技术负责人批准时 |
| ECDSA P-256 + SHA-256 | 签名短、性能好 | .NET Framework 与 Node 的曲线/编码细节更多；跨语言测试成本更高 | 仅在 RSA 方案被否决时重新评估 |

## 3. 第三方库选型和许可证

### 3.1 结论

**本方案不引入新的第三方密码学库。** Node 使用内置 `node:crypto`；C# 使用 .NET Framework 自带的 `System.Security.Cryptography.RSACng`；Manifest/keyring 的 JSON 解析沿用现有 `Newtonsoft.Json`（客户端已存在）或服务端内置 JSON，不新增依赖。

### 3.2 采用与不采用

| 方案/库 | 用途 | 许可证/维护 | 兼容性 | 结论 |
| :--- | :--- | :--- | :--- | :--- |
| Node `node:crypto` | Node 端 PSS 签名/验签 | Node.js 项目 MIT；随 Node LTS 安全更新 | Node 22.23.2 实测可用 | **采用** |
| .NET `RSACng` | C# 端 PSS 签名/验签 | .NET Framework 平台组件；随 Windows/.NET 安全更新 | net48 实测可用 | **采用** |
| `Newtonsoft.Json` 13.0.3 | Manifest/keyring JSON 解析 | MIT；项目已在使用 | 现有客户端依赖 | **沿用，不新增** |
| OpenSSL 3.x | 可选的构建/测试命令行工具 | Apache-2.0；需跟随系统安全更新 | Node 已内置 3.5.7；不作为运行时依赖 | **可选，不引入运行时依赖** |
| `jose` | JOSE/JWK 封装 | MIT（npm 当前 6.2.18）；维护活跃 | 功能超出本方案需要 | **不采用** |
| BouncyCastle | 通用密码学库 | MIT（以官方仓库为准）；维护活跃 | 体积和供应链成本高，PSS 非必需 | **不采用** |
| `node-forge` | 纯 JS 密码学实现 | `(BSD-3-Clause OR GPL-2.0)`（npm 当前 1.4.4）；维护与安全审计需单独评估 | 不必要，Node 内置已足够 | **不采用** |

> 说明：上表“许可证/维护”用于选型判断；正式引入任何第三方库前仍应以官方仓库的最新 LICENSE 和安全公告复核。本方案因不引入新库，不产生新的许可证义务。

安全更新评估：

- Node 内置 `crypto` 随 Node LTS 安全补丁更新，项目已锁定 Node 22.23.2；升级前需重跑跨语言验签。
- .NET `RSACng`/CNG 随 Windows 和 .NET Framework 安全更新；目标机需要保持系统补丁，不能把旧系统补丁状态当作已支持。
- `Newtonsoft.Json` 13.0.3 是现有依赖，需继续跟随 NuGet 安全公告；本方案不新增其用途。
- `jose`、BouncyCastle、`node-forge` 均不进入运行时；若未来改用，必须接入依赖漏洞扫描（SCA）、订阅安全公告并重新做许可证复核。

### 3.3 为什么不用 JWT/JOSE 作为模块签名格式

- 模块签名需要签的是 **Manifest 的规范化字节**，不是 JWT claim；引入 JOSE 会增加算法混淆、`alg` 头欺骗和库行为差异的攻击面。
- 现有 License 已经使用 JWT/RS256；模块签名如果复用 JWT，容易把“许可令牌”和“模块制品”两类信任混在一起。
- 使用固定 canonical bytes + 固定 `RSA-PSS-SHA256`，两端实现更小、更可审计。

## 4. Manifest 与签名格式

### 4.1 Manifest v1 字段

Manifest 是发布制品的**元数据声明**，不是下载 URL 的包装。字段如下：

| 字段 | 类型 | 是否进入签名 | 约束 |
| :--- | :--- | :---: | :--- |
| `schema` | string | 是 | 固定 `moyu.module.manifest.v1` |
| `moduleId` | string | 是 | `^[a-z][a-z0-9_.-]{2,63}$`，必须与 Module.key 一致 |
| `version` | string | 是 | semver，必须与发布版本和客户端请求版本一致 |
| `hostCompatibility.host` | string | 是 | `cdr/ps/ai`，必须与发布 host 一致 |
| `hostCompatibility.minHostVersion` | string | 是 | semver |
| `hostCompatibility.minBridgeVersion` | string | 是 | semver，可带 prerelease/build 后缀 |
| `hostCompatibility.platform` | string | 是 | v1 固定 `windows` |
| `hostCompatibility.arch` | string | 是 | v1 固定 `x64`；未来扩展必须新 schema |
| `packageFormat` | string | 是 | v1 固定 `zip` |
| `packageHash` | string | 是 | 制品字节 SHA-256，64 位小写十六进制 |
| `packageSize` | integer | 是 | 制品字节数，1..536870912 |
| `signedAt` | string | 是 | UTC ISO-8601，精确到秒，例如 `2026-11-26T10:00:00Z` |
| `algorithm` | string | 是 | 固定 `RSA-PSS-SHA256` |
| `keyId` | string | 是 | 发布签名密钥 ID；必须能在受信密钥环中找到 |
| `signature` | string | **否** | base64url 无填充；对 canonical bytes 的 PSS 签名 |

示例：

```json
{
  "schema": "moyu.module.manifest.v1",
  "moduleId": "module.ai.translate",
  "version": "2.0.0",
  "hostCompatibility": {
    "host": "cdr",
    "minHostVersion": "1.0.0",
    "minBridgeVersion": "0.4.0",
    "platform": "windows",
    "arch": "x64"
  },
  "packageFormat": "zip",
  "packageHash": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
  "packageSize": 123456,
  "signedAt": "2026-11-26T10:00:00Z",
  "algorithm": "RSA-PSS-SHA256",
  "keyId": "release-2026-11",
  "signature": "base64url-signature-without-padding"
}
```

### 4.2 规范化序列化：固定字段行格式

不使用“直接对 JSON 文本签名”，也不依赖 JSON key 顺序、缩进或转义差异。客户端/服务端从通过严格校验的字段重建固定 canonical bytes：

```text
MOYU-MODULE-MANIFEST-V1\n
schema=moyu.module.manifest.v1\n
moduleId=module.ai.translate\n
version=2.0.0\n
host=cdr\n
minHostVersion=1.0.0\n
minBridgeVersion=0.4.0\n
platform=windows\n
arch=x64\n
packageFormat=zip\n
packageHash=0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef\n
packageSize=123456\n
signedAt=2026-11-26T10:00:00Z\n
algorithm=RSA-PSS-SHA256\n
keyId=release-2026-11\n
```

规则（v1 的精确 canonicalization 规范）：

1. **编码**：canonical bytes 固定 UTF-8，无 BOM；只允许 ASCII 可打印字符（`0x20`–`0x7E`）作为字段值；不得出现 `\r`、`\n`、制表符或其他控制字符。
2. **换行**：字段之间固定单个 LF（`0x0A`）；最后一行必须以且仅以一个 LF 结尾；不得出现空行、连续 LF、行尾空格或 CR。
3. **字段顺序**：严格按 4.1 canonical 示例的顺序，字段名与 `=` 不得有空格；不得改变顺序，不得省略字段，不得增加字段。
4. **值字符集**：字段值不得包含 `=`、换行、控制字符或首尾空格；`moduleId/version/host/算法/keyId` 等按下列长度和正则校验。
5. **长度和格式限制**：

| 字段 | 长度/格式 |
| :--- | :--- |
| `schema` | 固定 23 字符 `moyu.module.manifest.v1` |
| `moduleId` | 3..64 字符，`^[a-z][a-z0-9_.-]{2,63}$` |
| `version` | 1..64 字符，semver `^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$` |
| `host` | 只能是 `cdr`、`ps`、`ai` |
| `minHostVersion` | 1..40 字符，必须是 semver |
| `minBridgeVersion` | 1..40 字符，必须是 semver，可带 prerelease/build |
| `platform` | v1 固定 `windows` |
| `arch` | v1 固定 `x64` |
| `packageFormat` | v1 固定 `zip` |
| `packageHash` | 正好 64 字符，小写十六进制 `^[a-f0-9]{64}$` |
| `packageSize` | JSON 整数，1..536870912；十进制无前导零；禁止字符串形式 |
| `signedAt` | 正好 20 字符，`YYYY-MM-DDTHH:MM:SSZ`；只允许 UTC `Z`，不允许毫秒、时区偏移或小写 `z` |
| `algorithm` | 固定 14 字符 `RSA-PSS-SHA256` |
| `keyId` | 3..64 字符，`^release-[0-9]{4}-[0-9]{2}$` |
| `signature` | base64url 无填充；解码后长度必须等于当前公钥模长对应的签名长度；不接受 `=` 或标准 base64 的 `+`/`/` |

6. **空值和类型**：所有字段必须有值；`null`、空字符串、缺失字段、错误 JSON 类型（字符串当成整数、整数当成字符串、数组代替对象）一律拒绝；`hostCompatibility` 必须正好包含 `host/minHostVersion/minBridgeVersion/platform/arch` 五个字段。
7. **CR/LF 和原始 JSON 输入**：解析前先拒绝包含 `\r` 的原始 Manifest/keyring 字节；字符串值中出现 `\n`（包括 JSON 的 `\u000A` 解码结果）也拒绝。JSON 结构之外的 LF 空白可以被解析器接受，但绝不参与 canonical bytes；canonical 只使用固定 LF。
8. **重复属性、未知字段和尾随内容**：顶层和 `hostCompatibility` 内均不得有重复属性名；必须检测重复 key 并拒绝，不能依赖解析器“保留最后一个”。未知字段拒绝；`additionalProperties=false`；对象结束后出现第二个顶层 JSON 值或尾随非空内容拒绝。
9. **规范化来源**：canonical bytes 必须由通过上述校验的强类型字段重建；禁止对原始 JSON 文本做 trim、拼接、排序或“原样签名”。JSON 属性顺序、缩进、空格、转义写法都不影响 canonical 结果，但任何影响字段值的差异都必须导致签名失败。
10. **`signature` 的处理**：`signature` 不进入 canonical bytes；它是对 canonical bytes 的 base64url 编码签名。验签时先解码 `signature`，再对 canonical bytes 执行 RSA-PSS/SHA-256 验证；签名长度/编码错误直接拒绝。

### 4.2.1 Canonical 字节精确示例

```text
MOYU-MODULE-MANIFEST-V1\n
schema=moyu.module.manifest.v1\n
moduleId=module.ai.translate\n
version=2.0.0\n
host=cdr\n
minHostVersion=1.0.0\n
minBridgeVersion=0.4.0\n
platform=windows\n
arch=x64\n
packageFormat=zip\n
packageHash=0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef\n
packageSize=123456\n
signedAt=2026-11-26T10:00:00Z\n
algorithm=RSA-PSS-SHA256\n
keyId=release-2026-11\n
```

上面的 `\n` 表示真实 LF 字节；实际字节流不包含字面反斜杠和 `n`。最后一行 `keyId=...` 后面必须有一个 LF。

### 4.2.2 Node/C# 共用固定测试向量

实施阶段建立一份**不含私钥**的固定测试向量（本轮不创建该文件）：

- 建议路径：`tests/fixtures/module-signature-v1.json`（具体位置在实施时由技术负责人确认）。
- 内容：Manifest JSON、keyring JSON、公钥 SPKI、期望 canonical UTF-8 十六进制、期望 keyring canonical UTF-8 十六进制、期望公钥指纹。
- 测试要求：Node 与 C# 分别从同一份 JSON 生成 canonical bytes，逐字节比较十六进制结果；任何字段顺序、换行、编码差异都必须失败。
- 双向签名：测试运行时生成临时私钥或从 CI Secret 读取测试私钥；Node 签 -> C# 验、C# 签 -> Node 验都必须通过；测试私钥不得提交 Git。
- 固定测试向量只用于 canonical/格式一致性，不把同一固定签名值当作“唯一正确答案”，因为 PSS 是随机化签名。

### 4.3 为什么签名不覆盖下载 URL

`downloadUrl` 是**传输位置**，可以随 CDN、临时票据、域名迁移而变化，不能作为身份。方案明确：

- Manifest 不包含 `downloadUrl`，签名也不覆盖 URL。
- 服务端另行返回短期下载票据/对象键；URL 只负责传输。
- 即使攻击者替换 URL，客户端仍会用 Manifest 的 `packageHash` 和签名拒绝错误制品；即使攻击者替换 Manifest，签名也会失败。
- 这直接满足“不得只签署一个可被替换的下载 URL”的要求。

### 4.4 完整性验证的两层结构

1. **Manifest 签名**：证明 `moduleId/version/hostCompatibility/packageHash/packageSize/algorithm/keyId/signedAt` 没有被替换。
2. **packageHash**：证明实际下载字节与 Manifest 中声明的制品一致。
3. **packageSize**：拒绝截断、追加和超大文件；下载阶段还要有流式大小上限。
4. **版本/Host/发布状态**：客户端和 API 在签名之外继续检查，不能因为签名通过就跳过。

签名覆盖 `packageHash` 而不是直接覆盖任意大包的字节，避免签名端和客户端对 ZIP 重新压缩/解包顺序产生歧义；`packageHash` 必须对**原始 ZIP 字节**计算，而不是对解包后的文件列表计算。

### 4.5 字段替换与签名歧义防线

| 攻击/歧义 | 防线 |
| :--- | :--- |
| 替换下载 URL | URL 不进入签名；身份由 Manifest + hash 决定。 |
| 替换 `moduleId` 或 `version` | 字段进入 canonical；并且与 Module/Release/请求版本做相等校验。 |
| 替换 `host`/最低版本 | 字段进入 canonical；客户端还检查当前 host 与版本。 |
| 替换 `packageHash`/`packageSize` | 字段进入 canonical；下载后重新计算并比对。 |
| 替换 `keyId` 指向另一把公钥 | `keyId` 进入 canonical；只能使用受信密钥环中的 keyId；未知/吊销拒绝。 |
| 替换 `algorithm` 为较弱算法 | 固定白名单精确匹配；不接受缺省算法或算法协商。 |
| JSON 重复键/未知键 | 严格 schema；重复键检测；未知键拒绝。 |
| 只替换签名值 | 验签失败；PSS 不能伪造。 |
| 替换整个 Manifest + 重新签名 | 需要私钥；私钥不在客户端/服务端；泄露密钥走吊销流程。 |

## 5. 私钥托管架构

### 5.1 分层密钥

| 层级 | 用途 | 候选载体（具体设备/供应商未定） | 是否在业务服务器 | 生命周期 |
| :--- | :--- | :--- | :---: | :--- |
| 根密钥 `root-YYYY` | 只签模块密钥环，建立公钥信任 | 离线保管，双人控制；候选为独立 HSM 或隔离签名设备，具体设备/备份/演练待基础设施核实 | **否** | 2–3 年，保留旧根验证旧密钥环 |
| 发布签名密钥 `release-YYYY-MM` | 签 Manifest | 优先独立 HSM 或隔离签名设备；非导出；具体设备待核实 | **否** | 按月/按季度轮换；旧钥 retired |
| 开发密钥 `dev-release-...` | 本地开发 | 开发者本机临时密钥库 | 否 | 随时重建，不进入生产信任 |
| 测试密钥 `test-release-...` | CI/自动化测试 | CI 临时生成或 CI Secret；不入 Git | 否 | 每次测试/每轮 CI |
| 服务端验签密钥 | 只保存公钥/密钥环 | 服务器只读文件/配置 | **是，仅公钥** | 随密钥环更新 |

### 5.2 推荐签名路径：离线/隔离签名，服务端只验签

推荐流程：

1. CI 构建出确定性的 ZIP 制品，计算 `packageHash` 和 `packageSize`。
2. 构建任务生成 Manifest 草稿，但**不签**。
3. 发布操作员在隔离签名机或 HSM 上执行签名；签名服务只接受已批准的构建任务/Manifest，不允许任意文本签名。
4. 签名后的 Manifest、制品和签名结果进入受控制品库。
5. NestJS 发布接口读取制品字节，重新计算 hash/size，使用公钥验签，验证通过后才写库。

这样即使 NestJS 服务器、宝塔面板或数据库被攻破，攻击者也只能改公开元数据，不能生成新的合法签名。

### 5.3 如果确实需要“服务端签名服务”

只有在业务上无法离线签名时才考虑，且必须满足：

- 签名服务部署在**独立签名主机**，不与 NestJS、数据库、宝塔面板同机；不暴露公网入站。
- 私钥存放在支持 RSA-PSS 的 HSM/非导出密钥容器；签名服务通过受控 API 调用，私钥不可导出。
- 调用方使用 mTLS + 短期工作负载身份；每个请求绑定 `moduleId/version/packageHash`，签名服务二次校验 Manifest 和制品哈希。
- 生产签名需要人工审批/双人复核；签名服务记录 keyId、请求者、manifest hash、时间，不记录私钥。
- 限速、幂等、审计和紧急停签开关必须具备。
- **宝塔面板不能作为签名服务宿主**：宝塔的文件管理/计划任务/插件权限通常足以读取同机密钥；不能假设宝塔提供 KMS。

### 5.4 开发/测试/生产隔离

| 环境 | keyId 前缀 | 信任根 | 客户端默认信任 | 私钥位置 |
| :--- | :--- | :--- | :---: | :--- |
| 开发 | `dev-release-...` | dev 根 | 否 | 开发者本机临时密钥 |
| 测试 | `test-release-...` | test 根 | 否 | CI Secret/临时生成 |
| 生产 | `release-YYYY-MM` | prod 根 | 是 | 离线 HSM/隔离签名机 |

- 生产客户端只内置生产根公钥和生产密钥环；开发构建通过显式编译开关注入 dev/test 信任，不得在运行时由服务端下发“切到测试根”。
- 生产服务端启动时只加载生产密钥环；发现 dev/test keyId 或私钥环境变量时 fail-closed。
- 测试密钥不提交 Git；自动化测试在运行时生成临时密钥，或从 CI Secret 注入；测试结束后销毁临时密钥。

### 5.5 防止私钥进入 Git、数据库、日志和客户端

- Git：`.gitignore` 排除 `*.pem`、`*.pfx`、`*.p12`、`*.key`、`module-keyring-private*`；提交前 secret scan；代码仓库只允许公钥和公钥指纹。
- 数据库：`ModuleRelease` 只存公钥/签名/Manifest，不存私钥；`signature` 是公开值，不是秘密。
- 日志：只记录 keyId、公钥指纹、manifest hash、验签结果；不记录私钥、PEM、HSM 句柄、签名请求原文中的敏感字段。
- 客户端：只带根公钥、发布公钥和 keyring；不带任何私钥；客户端二进制中也不允许出现私钥字符串。
- 服务端环境变量：只允许 `MODULE_TRUST_KEYRING_PATH` / 公钥相关配置；如果出现 `MODULE_SIGNING_PRIVATE_KEY`，生产启动直接失败。
- 宝塔：不把私钥放在 `/www`、`/root`、网站目录、面板备份、计划任务脚本、数据库导入文件或 `.env`。宝塔的备份也可能复制私钥，必须假定面板和底层主机是同一边界。

### 5.6 已批准原则与未决基础设施事项

技术负责人已批准以下**原则**：

- 根私钥离线保管，双人控制。
- 生产发布私钥优先采用独立 HSM 或隔离签名设备。
- NestJS 仅保存公钥和已签名 keyring，不保存模块发布私钥。
- 宝塔、业务服务器、数据库、Git、客户端均不得保存生产私钥。
- 开发、测试、生产密钥彻底隔离。

以下事项**尚未确认，列为实施前基础设施核实项**，本报告不假设任何厂商、产品或服务已落地：

- 底层云厂商和服务器提供商尚未确认；不得据此指定云 KMS/HSM 产品或服务商。
- 具体 HSM/隔离签名设备的型号、能力（尤其 RSA-PSS/SHA-256、非导出密钥、审计日志）、部署位置和网络隔离方案。
- 签名操作流程、双人控制的具体实现、签名值班与紧急停签流程。
- 私钥备份/恢复、密钥托管、密钥销毁和灾难恢复方案；备份不得以明文私钥形式进入普通存储。
- 生产环境 keyring 发布、根密钥轮换、吊销演练和离线介质管理流程。
- 监控、审计日志保留、告警和事故响应责任人。

在这些事项确认前，只允许做方案和测试设计，不得把“已选 HSM/KMS/供应商”写成既成事实，也不得开始生产密钥生成。

## 6. keyId、公钥分发、轮换与吊销设计

### 6.1 信任根和密钥环

客户端只内置**根公钥**（可多个，支持根轮换）和一份**启动密钥环**；不信任服务端直接下发的任意公钥。

建议密钥环文档：

```json
{
  "schema": "moyu.module.keyring.v1",
  "version": 3,
  "generatedAt": "2026-11-26T00:00:00Z",
  "rootKeyId": "root-2026",
  "keys": [
    {
      "keyId": "release-2026-11",
      "algorithm": "RSA-PSS-SHA256",
      "publicKeySpki": "base64url-spki-der",
      "fingerprint": "base64url-sha256-of-spki",
      "status": "active",
      "validFrom": "2026-11-01T00:00:00Z",
      "validTo": "2027-01-01T00:00:00Z",
      "revokedAt": null,
      "revokedReason": null
    }
  ],
  "rootSignature": {
    "keyId": "root-2026",
    "algorithm": "RSA-PSS-SHA256",
    "value": "base64url-root-signature"
  }
}
```

- `rootSignature` 覆盖**除 `rootSignature` 对象自身以外**的全部 keyring canonical bytes：从 `MOYU-MODULE-KEYRING-V1` 头行开始，到按 keyId 排序的最后一条 key 行为止；不包括 `rootSignature.keyId`、`rootSignature.algorithm`、`rootSignature.value`，也不包括 JSON 缩进/空白。
- keyring canonical bytes 的完整字段顺序和排序规则见 6.1.1；不得直接对 keyring JSON 文本签名。
- 客户端用内置根公钥验证 `rootSignature`；验证失败、根 keyId 未知、`rootSignature.algorithm` 不是 `RSA-PSS-SHA256`，则整份 keyring 不可用。
- `rootKeyId` 必须对应内置根公钥；根轮换通过客户端版本更新引入新根，不能让 keyring 自己引入新根。
- 发布公钥使用 SPKI DER；`fingerprint = base64url(SHA-256(SPKI DER))`，用于审计和防止同 keyId 不同公钥。
- 密钥环 `version` 单调递增；客户端持久化最高版本，拒绝回滚到更低版本。**该本地版本检查只是尽力而为，不能宣称强防回滚**：缓存删除、旧数据恢复、整机还原都可能把 `highestSeenVersion` 回退；在线时必须优先使用服务端当前 keyring 版本做对账，TPM/硬件单调计数器仅作为后续可选增强，不能假设所有客户机具备。

### 6.1.1 Keyring canonical bytes 的精确规则

keyring 同样采用固定行格式，不使用 JSON canonicalization：

```text
MOYU-MODULE-KEYRING-V1\n
schema=moyu.module.keyring.v1\n
version=3\n
generatedAt=2026-11-26T00:00:00Z\n
rootKeyId=root-2026\n
key=release-2026-11|RSA-PSS-SHA256|<publicKeySpki>|<fingerprint>|active|2026-11-01T00:00:00Z|2027-01-01T00:00:00Z|-|-\n
```

规则：

1. 头行固定 `MOYU-MODULE-KEYRING-V1`；随后固定字段顺序：`schema`、`version`、`generatedAt`、`rootKeyId`、所有 `key` 行。
2. **编码和换行**：canonical bytes 固定 UTF-8 无 BOM，只允许 ASCII 可打印字符；每行以单个 LF（`0x0A`）结束，最后一行必须以且仅以一个 LF 结尾；不得出现 CR、空行、连续 LF、行尾空格或尾随非空内容。`keys[]` 按 `keyId` 的字节序（ASCII 升序）排序；同一 keyId 重复、keyId 顺序变化或 key 行顺序变化都会导致 canonical 不同。
3. 每个 key 行的字段顺序固定为：`keyId | algorithm | publicKeySpki | fingerprint | status | validFrom | validTo | revokedAt | revokedReason`。
4. 字段值不得包含 `|`、CR、LF、控制字符或首尾空格；`publicKeySpki` 是 base64url 无填充的 SPKI DER；`fingerprint` 是 base64url 无填充的 SHA-256(SPKI DER)；`algorithm` 固定 `RSA-PSS-SHA256`。
5. `status` 只能是 `active|retired|revoked`；`validFrom/validTo/revokedAt` 固定 20 字符 UTC `YYYY-MM-DDTHH:MM:SSZ`；未吊销时 `revokedAt` 用 `-` 占位，不写空字符串；`revokedReason` 使用 `-` 或 `[A-Za-z0-9._:-]{1,80}`。
6. **字段长度和格式**：

| 字段 | 长度/格式 |
| :--- | :--- |
| 头行 | 固定 `MOYU-MODULE-KEYRING-V1` |
| `schema` | 固定 22 字符 `moyu.module.keyring.v1` |
| `version` | JSON 整数，1..2147483647；十进制无前导零 |
| `generatedAt` | 正好 20 字符 `YYYY-MM-DDTHH:MM:SSZ`；只允许 UTC `Z` |
| `rootKeyId` | 正好 9 字符，`^root-[0-9]{4}$` |
| `keyId` | 正好 15 字符，`^release-[0-9]{4}-[0-9]{2}$` |
| `algorithm` | 固定 `RSA-PSS-SHA256` |
| `publicKeySpki` | base64url 无填充，长度 100..2048；解码后必须是非空 RSA SPKI DER，且模长与算法/密钥用途一致 |
| `fingerprint` | 正好 43 字符，base64url 无填充的 SHA-256(SPKI DER) |
| `status` | `active`、`retired`、`revoked` 之一 |
| `validFrom` / `validTo` | 正好 20 字符 UTC `YYYY-MM-DDTHH:MM:SSZ` |
| `revokedAt` | 20 字符 UTC 时间，或 `-` |
| `revokedReason` | `-` 或 1..80 字符 `^[A-Za-z0-9._:-]{1,80}$` |

以上字段长度只计算值本身，不包含字段名和分隔符；`key` 行恰好 8 个 `|` 分隔符、9 个字段，不允许空字段或额外字段。

字段一致性硬规则：`status=active` 或 `retired` 时，`revokedAt` 和 `revokedReason` 必须都是 `-`；`status=revoked` 时两者都必须是非 `-` 的实值，且 `revokedReason` 不能为空。`validFrom` 必须早于或等于 `validTo`；同一 keyring 内 `keyId` 必须唯一；任一一致性检查失败即拒绝整份 keyring。
7. 空字段、`null`、缺失字段、未知字段、重复 JSON 属性、错误类型、原始字节中的 CR、字符串中的 LF 一律拒绝；`keys` 必须是非空数组；`rootSignature` 不是 canonical 的一部分。
8. `rootSignature` 覆盖范围固定为上述 canonical bytes；`rootSignature` 的 `keyId` 只用于选择内置根公钥，`algorithm` 必须精确为 `RSA-PSS-SHA256`，`value` 是 base64url 无填充签名。签名解码长度必须等于根公钥模长对应的长度。
9. Node/C# 必须从同一份 keyring JSON 生成完全相同的 canonical UTF-8 字节，并用固定测试向量逐字节比较；具体向量见 4.2.2 的测试向量方案。

### 6.2 keyId 规则

建议统一为：`release-YYYY-MM`。

- 云端契约当前已经是 `^release-[0-9]{4}-[0-9]{2}$`；沿用它兼容现有 `ModuleRelease` 字段语义。
- Admin 契约和服务端当前过宽，必须收紧到同一正则。
- 紧急轮换/同月多钥是否允许后缀（如 `release-2026-11-02`）需要技术负责人决策；若批准，必须同步修改云端契约、Admin 契约、服务端校验和 keyring schema，不能三处不一致。
- keyId 必须进入 Manifest canonical，不能只在 API 外层作为提示字段。

### 6.3 公钥分发

| 渠道 | 设计 |
| :--- | :--- |
| 客户端内置 | 根公钥 + 启动 keyring，随安装包发布；只读，不被 UI 修改。 |
| 服务端接口 | 新增只读 `GET /public/module-keyring`（或鉴权后的 `/modules/keyring`，二选一需审批）；返回 root-signed keyring，带 `ETag`/`Cache-Control`。 |
| 离线缓存 | 客户端保存在受保护的应用数据目录；每次使用前验证 root signature 和 version；DPAPI/ACL 只降低普通用户篡改风险，不构成强防回滚；在线时必须与服务端版本对账。 |
| 管理后台 | **不提供**任意上传公钥/修改 keyring 的入口；轮换是受控部署操作，不是普通 Admin 表单。 |
| 服务端启动 | 从只读文件加载 keyring，启动时验证 root signature；失败则拒绝启动发布/验签相关路由（或整个服务 fail-closed）。 |

新公钥不能只由“某份无法验证来源的 Manifest”自行引入；Manifest 只能引用 keyring 中已有的 keyId。

### 6.4 多钥并存与旧模块

客户端必须支持一个 keyring 中同时存在多把发布公钥：

- 旧模块的 Manifest keyId 指向 `retired` 密钥：允许验签和运行已安装版本。
- 新模块发布只能使用 `active` 密钥。
- `retired` 密钥不再接受新发布；服务端发布校验必须拒绝 retired keyId。
- 旧模块如果签名时 `signedAt` 在 `validFrom/validTo` 内，且当前 keyring 标记为 `retired` 而非 `revoked`，在 keyring 新鲜度规则（新安装 7 天/已安装 30 天）内允许继续运行；这是旧版本兼容性的核心。
- 超过 keyring 新鲜度上限且无法刷新时，即使 key 是 `retired`，已安装模块也必须拒绝执行；不得只警告后继续。
- 如果同一 keyId 出现在 keyring 两次但公钥指纹不同，整份 keyring 拒绝。

### 6.5 轮换流程

1. 生成新发布密钥，导出 SPKI 公钥和指纹；私钥留在 HSM/隔离机。
2. 用根密钥签一份新 keyring：新 key `active`，旧 key 改为 `retired`（或保留 active 过渡）。
3. 将 keyring 发布到客户端分发端点和安装包；客户端刷新并缓存。
4. 新版本 Manifest 使用新 keyId；旧版本仍可用旧 keyId 验证。
5. 观察期结束，旧 key 从 `retired` 改为 `revoked` 或仅保留历史；具体保留策略由技术负责人决定。
6. 服务端发布校验使用当前 keyring；发布 API 不允许使用非 active 密钥。

### 6.6 吊销

| 状态 | 新发布 | 已安装旧模块 | 客户端行为 |
| :--- | :---: | :---: | :--- |
| `active` | 允许 | 允许 | 正常验签 |
| `retired` | 拒绝 | 允许 | 验签通过后允许旧版本；新安装拒绝 |
| `revoked` | 拒绝 | **拒绝** | 无论签名是否数学有效，必须拒绝加载/执行 |
| `expired`（由 validTo 推导） | 拒绝 | 按 `signedAt` 判断 | `signedAt` 超出有效期则拒绝 |

紧急吊销：

- 根密钥签一份新 keyring，把泄漏 key 标为 `revoked`，记录 `revokedAt/revokedReason`。
- 已知 `revoked` key：无论新安装还是已安装模块，立即拒绝加载/执行，不等待下次重启。
- 服务端立即拒绝该 keyId 的新发布，并从可下载 release 中排除。
- 客户端在线时先刷新 keyring 再判断；离线时使用缓存中的吊销状态。
- 离线且缓存没有最新吊销记录时，受 7 天（新安装）/30 天（已安装）新鲜度上限约束；超过上限且无法刷新，已安装模块也必须拒绝执行，不得只警告后继续。
- 根密钥泄漏无法通过 keyring 自证安全，必须走客户端版本更新/重新信任流程；这是最高级别事故。

### 6.7 离线信任与吊销策略（已按技术负责人决策修订）

**在线优先刷新**：客户端每次检查模块是否允许执行时，如果网络可用，先刷新 keyring（带超时、重试上限和 ETag），刷新成功后用新 keyring 做版本对账和状态判断，再决定模块是否允许执行；不得先执行再补刷新。

**新鲜度定义**：keyring 新鲜度同时看两个时间：

- `generatedAt`：keyring 内容的生成时间；内容本身不能无限期使用。
- `lastSuccessfulKeyringRefreshAt`：本机最近一次成功获取并验证 root-signed keyring 的时间；本地时间可被删除/回滚，不能视为强证据。

**最终规则**：

| 场景 | 新鲜度上限 | 超过上限且无法刷新 | 已知 revoked |
| :--- | :---: | :--- | :--- |
| 新安装模块 | **7 天** | **拒绝安装/执行**，不得只警告后继续 | 立即拒绝安装，已安装也拒绝加载/执行 |
| 已安装模块 | **30 天** | **拒绝执行**，不得只警告后继续 | 立即拒绝加载/执行 |

补充规则：

1. 在线时优先刷新 keyring；刷新成功且版本不低于本地记录、root signature 通过后，才允许继续判断。
2. 离线时使用缓存 keyring，但 `generatedAt` 和 `lastSuccessfulKeyringRefreshAt` 都必须在上表对应新鲜度上限内；超过期限且无法刷新时 **fail-closed**，拒绝执行，不能只弹警告。
3. 已知 `revoked` key：无论是新安装还是已安装模块，立即拒绝加载和执行；不因数学签名有效而放行。
4. 如果缓存中没有最新吊销记录（离线未知），按上表的新鲜度限制降低风险；超过 30 天仍无法刷新时，已安装模块也必须拒绝执行。这是“离线可用性”让位于“吊销安全”的明确取舍。
5. 本地 `highestSeenVersion` 只能做**尽力而为**的回滚检测：缓存删除、旧数据恢复、系统还原都可能把它回退，**不能描述为强防回滚**。在线时必须优先使用服务端当前 keyring 版本/发布版本做对账；TPM 或硬件单调计数器仅作为后续可选增强，不得假设所有客户机具备。
6. 客户端内置启动 keyring 仅用于首次启动/缓存缺失，且仍受 7/30 天规则约束；它不能覆盖更新的、版本更高的缓存，也不能绕过在线版本对账。
7. 服务端收到客户端的 keyring 版本时可记录/审计；客户端不能把服务端返回的较低版本当作降级许可，在线对账发现服务端版本低于本地记录时按 fail-closed 处理并告警。
8. 以上规则需要覆盖安全审计日志：记录 keyring 版本、generatedAt、lastSuccessfulKeyringRefreshAt、判断结果和拒绝原因；不记录私钥或密钥材料。

#### 6.7.1 系统时钟回拨边界

1. `generatedAt` 和 `lastSuccessfulKeyringRefreshAt` 都依赖客户端本地时间判断，**不能单独构成可信时间证明**；系统时钟、时区设置、手动改时间、虚拟机和宿主机时间同步都可能影响判断。
2. 两个时间戳一律按 UTC 记录和比较。每次判断时，如果检测到当前系统时间**明显早于**本地记录的 `lastSuccessfulKeyringRefreshAt`（超过 5 分钟容差），必须 **fail-closed**，拒绝安装/执行；不得通过回拨时钟把新鲜度窗口重新拉长，也不得以回拨后的当前时间重新计算 7 天/30 天期限。
3. 即使回拨幅度在 5 分钟容差内，也不能把“当前时间”当作新的可信锚点；新鲜度必须以已记录的最近成功刷新时间为基准，当前时间不得使期限延长。
4. 本地时间戳、普通文件持久化和本地 `highestSeenVersion` 均不能提供强防回滚保证：文件删除、旧备份恢复、整机还原、虚拟机快照都可能把状态回退。它们只能作为尽力而为的检测信号，不能描述为硬件级防回滚。
5. 新安装 7 天、已安装 30 天的上限**保持不变**，并且必须明确：这是**离线风险控制策略**，不是可信硬件时钟级别的强安全保证；不得以“时钟不可信”为由放宽上限，也不得把超期放行写成可接受风险。
6. TPM、可信时间源或硬件单调计数器只作为后续可选增强；不得假设所有客户机都具备，也不得把方案的安全性建立在“客户机一定有 TPM”之上。
7. 如果 `generatedAt`/`lastSuccessfulKeyringRefreshAt` 缺失、损坏、格式非法、明显位于未来（超过 5 分钟容差）、顺序不一致，或无法可靠判断信任新鲜度，一律 **fail-closed**，拒绝安装/执行，不得只警告后继续。
8. 安全审计日志必须记录：keyring 版本、两个时间戳、检测到的时钟偏差/异常类型、判断结果和拒绝原因；不记录私钥或密钥材料。

### 6.8 旧版本客户端兼容性

- 当前 CDR 客户端没有下载器，因此“旧客户端”首先意味着**不会安装新模块**；新方案不应影响现有插件启动和 License 流程。
- API 采用增量字段：保留 `sha256/sizeBytes/downloadUrl/signature/signatureKeyId` 供旧读取路径使用，同时新增 `manifest` / `signatureAlgorithm` / `manifestVersion`。旧客户端忽略新字段，不因 JSON 增量字段崩溃。
- 新客户端必须要求 Manifest；只有旧字段而没有 Manifest 的发布，视为 `legacy-unverified`，不得进入新安装器。
- 未来旧版验签客户端：keyring 中保留旧 key 为 `retired`，旧模块可继续验证；新版本发布使用新 key，旧客户端若无法更新 keyring，则只能继续运行旧模块，不能安装新模块。是否需要对过渡期新版本做双签名，需技术负责人决策。

## 7. 服务端和客户端验证流程

### 7.1 发布链路

```text
构建制品
  -> 计算 packageHash / packageSize
  -> 生成 Manifest（不含 signature）
  -> 隔离签名机/HSM 对 canonical bytes 做 RSA-PSS-SHA256
  -> 上传制品到受控对象存储
  -> Admin 发布请求（moduleKey + version + artifactRef + manifest + reason）
  -> 服务端读取制品字节，重算 hash/size
  -> 服务端校验 Manifest、keyring、key 状态、PSS 签名
  -> 写 ModuleRelease（verificationStatus=verified）
```

**服务端不信任** Admin 请求里的 `sha256`、`sizeBytes`、`signature` 或 `downloadUrl` 作为事实；这些必须从制品和 Manifest 重新得出或验证。

### 7.2 服务端发布校验

发布接口必须按以下顺序执行，任一步失败即拒绝：

1. 校验 Admin 身份、`product.write`、step-up、`reason` 长度；保留现有权限和审计。
2. 校验 `moduleKey` 存在、`Module.status=active`、`host` 与 Module 一致。
3. 校验 `version/minHostVersion/minBridgeVersion` semver；`channel` 合法。
4. 从受控制品库读取 `artifactRef`，拒绝任意外部 URL 直读，避免 SSRF；设置大小上限、超时和内容类型检查。
5. 计算实际字节的 SHA-256 和大小；必须等于 Manifest 的 `packageHash`/`packageSize`。
6. 解析 Manifest：严格 schema、无未知字段、无重复键；`moduleId`、`version`、`host`、最低版本与请求/Module 一致。
7. 校验 `algorithm` 精确为 `RSA-PSS-SHA256`；`keyId` 在 keyring 中存在。
8. 校验 key 状态为 `active`（新发布不允许 retired/revoked）；`signedAt` 在 key 的 `validFrom/validTo` 内，且不晚于服务端当前时间 + 5 分钟。
9. 重建 canonical bytes，使用 keyring 公钥做 PSS 验签；失败返回签名错误，不写库。
10. 通过后写 `manifestJson`、`manifestHash`、`signature`、`signatureAlgorithm`、`keyringVersion`、`verificationStatus=verified`、`verifiedAt`、`verifiedBy`、`artifactKey`；审计。
11. 可选的恶意扫描/结构检查只作为附加门禁，不能代替密码学验签。

### 7.3 目录、发布和下载接口

- `GET /modules/release` 和 `GET /modules/catalog` 保留并**先执行**现有设备/权益/P0 防枚举检查：当前用户身份、设备归属、设备 `active`、模块有效权益、Module/host/发布状态全部通过后，才允许查询和组装发布数据。
- 上述任一检查失败（未授权、无权益、设备无效、资源不存在、已撤回）统一返回 404 `LICENSE_NOT_FOUND`；**不得在权益通过前返回** `manifest`、`keyId`、`signature`、制品信息、`downloadTicket` 或任何能推断资源是否存在的字段/状态。
- 返回内容新增：`manifest`、`manifestVersion`、`signatureAlgorithm`、`keyId`、`manifestHash`、`downloadTicket`（或短期 URL）、`downloadTicketExpiresAt`；只在权益校验通过后填充。
- 保留 `sha256`、`sizeBytes`、`signature`、`signatureKeyId` 作为兼容字段；`sha256/sizeBytes` 语义固定为 package hash/size。
- `downloadUrl` 改为**短期票据/对象键**；不再由 Admin 直接输入永久 URL；永久 URL 只作为 legacy 字段只读。
- 下载票据签发前必须再次执行用户、设备归属、设备 active、模块权益和发布状态校验；实际下载访问也必须再次执行同样校验，不能只凭 URL 匿名访问。
- 撤回/吊销后，新票据不再签发；已签发票据设置短 TTL（建议 ≤ 5 分钟），且实际下载时仍要复核权益和发布状态。

### 7.4 客户端安装前验证门禁

客户端按以下顺序执行，**全部成功前不得执行或加载模块代码**：

1. 先执行客户端本地可完成的用户/设备/模块权益检查（复用现有 License/设备校验）；本地检查不通过时直接拒绝，不得先请求或展示 release 元信息。
2. 向服务端请求 release；服务端必须在返回任何元信息前再次校验当前用户、设备归属、设备 `active`、模块有效权益和发布状态，未通过统一 404 `LICENSE_NOT_FOUND`。客户端本地权益检查不能替代服务端校验。
3. 仅在服务端权益校验通过并返回后，读取 release：校验 `moduleKey/version/host`、`release status=published`、`verificationStatus=verified`；服务端状态只作为筛选条件，不能代替本地验签。
4. 校验 Manifest schema、字段、版本、`hostCompatibility` 与当前 CDR host/版本/架构；不兼容则拒绝。
5. 加载 keyring：验证根签名；确认 `keyId` 存在、状态允许、`signedAt` 在有效期内；未知/吊销/过期拒绝。
6. 下载到临时文件：HTTPS、超时、最大大小、流式读取；写入前不执行任何内容。
7. 计算下载字节 SHA-256 和大小；与 Manifest `packageHash/packageSize` 精确比对。
8. 重建 canonical bytes，使用 keyring 公钥做 PSS 验签；失败删除临时文件并拒绝。
9. 解包到隔离 staging：拒绝 ZIP Slip、绝对路径、`..`、符号链接、重复条目、超限解压；按 allowlist 校验入口 DLL/资源。
10. 校验包内入口与 Manifest moduleId/version 一致；不做 `Assembly.LoadFrom`。
11. 用户确认后原子安装：写入临时目录 -> flush -> 原子替换；保留上一版本用于回滚；宿主加载中的 DLL 不覆盖，提示重启 CDR。
12. 记录安装 Manifest、packageHash、keyId、签名、安装时间；下次启动时再次校验 key 状态和记录完整性。
13. 任一步失败：不执行、不加载、不留下半安装状态；保留旧版本。

**边界说明**：签名有效不能替代用户/设备/模块权益检查；服务端不得采用“先返回 release 信息、再由客户端检查权益”的顺序。客户端仍须独立检查权益，但该检查不能成为服务端跳过权益校验的理由。

### 7.5 服务端/客户端职责边界

| 检查 | 服务端 | 客户端 | 说明 |
| :--- | :---: | :---: | :--- |
| 制品字节 hash/size | 是（发布时） | 是（下载后） | 两端都做，防止服务端存储/传输或客户端下载被替换。 |
| Manifest 签名 | 是（发布时） | 是（安装前） | 服务端保证台账；客户端独立验证，不依赖服务端“已验”标记。 |
| keyId/公钥可信 | 是（keyring） | 是（内置根/keyring） | 客户端不信任服务端下发的未签名公钥。 |
| 版本/host 兼容 | 是（发布/返回） | 是（安装前） | 服务端防错误发布；客户端防当前环境不兼容。 |
| 设备/用户/模块权益 | 是，且必须先于任何 release 元信息返回 | 是（现有 License 门禁，独立检查） | 签名不能替代权益；服务端不得等客户端检查后再放行。 |
| 元信息返回顺序 | 先校验权益，只有通过才组装/返回 release 元信息 | 先本地权益检查，再请求 release | 禁止“先返回 release 信息、再由客户端检查权益”的流程。 |
| 下载票据 | 签发前再次校验；实际下载时再次校验 | 使用短期票据，不把票据当永久授权 | 不能只凭 URL 匿名下载；撤回/吊销后停止签发并复核。 |
| 发布状态/撤回 | 是 | 是（读取返回状态） | 撤回后服务端不再签发票据；客户端仍拒绝已撤回版本。 |
| 是否允许执行 | 不直接控制客户端 | 是（安装/加载门禁） | 客户端最终拒绝执行/加载。 |

### 7.6 当前 `AddonShell` 的特殊风险

`AddonShell` 是 CDR 插件入口/宿主加载器，不是模块安装器。当前 `Assembly.LoadFrom(hostPath)` 与 `AssemblyResolve` 从本地目录加载 DLL，意味着：

- 如果该目录可被低权限进程写入，存在 DLL 侧加载风险；这不是“模块签名”能单独解决的，但模块安装器绝不能复用这条无门禁路径。
- 新方案要求所有从可变目录加载的模块 DLL 先经过 Manifest/PSS 门禁；`AddonShell` 只允许加载已安装并记录在案的宿主/模块，不得加载下载缓存中的原始文件。
- 宿主 DLL 的 Authenticode 代码签名是另一个独立层次，不应与模块 Manifest 签名混为一个字段；是否纳入后续范围需单独决策。

## 8. 数据库和 API 契约变化

### 8.1 数据库变更（建议，不在本轮执行）

`ModuleRelease` 采用**增量字段**，不删除现有字段，避免破坏历史读取：

| 字段 | 类型 | 语义 |
| :--- | :--- | :--- |
| `manifestJson` | `String @db.Text` | 完整 Manifest JSON（含 signature）；用于审计/重建 canonical。 |
| `manifestHash` | `String` | canonical bytes 的 SHA-256（可选，用于审计和去重）。 |
| `signatureAlgorithm` | `String` | 固定 `RSA-PSS-SHA256`，不允许空。 |
| `verificationStatus` | `String` | `verified / legacy-unverified / failed`；新发布只允许 verified。 |
| `verifiedAt` | `DateTime?` | 服务端验签完成时间。 |
| `verifiedBy` | `String?` | 触发验证的管理员/服务账号 ID。 |
| `keyringVersion` | `Int?` | 验签时使用的 keyring 版本。 |
| `artifactKey` | `String?` | 受控对象存储的对象键；不存永久外部 URL。 |
| `artifactContentType` | `String?` | 建议固定 `application/zip`。 |
| `signedAt` | `DateTime?` | 从 Manifest 解析的签名时间（UTC）。 |

字段语义约束：

- `sha256` 继续表示 **packageHash**，不新增第二套哈希字段；避免同一含义两个字段。
- `sizeBytes` 继续表示 **packageSize**。
- `signature` 继续存 base64url 签名值；`signatureKeyId` 继续存 keyId，但必须统一为 `release-YYYY-MM`。
- `downloadUrl` 保留为 legacy/只读；新发布不再写入永久 URL，改为 `artifactKey` + 短期票据。
- 对已有行：迁移时置 `verificationStatus='legacy-unverified'`，不得自动标记 verified；新安装器拒绝 legacy 行，运营必须重新走签名发布。历史只读查询仍可显示，但页面要标注“未验签历史记录”。

### 8.2 Admin API 变更

`POST /admin/modules/releases` 建议改为：

```json
{
  "moduleKey": "module.ai.translate",
  "host": "cdr",
  "channel": "stable",
  "version": "2.0.0",
  "minHostVersion": "1.0.0",
  "minBridgeVersion": "0.4.0",
  "artifactRef": "artifact-token-or-object-key",
  "manifest": { "...": "Manifest v1，含 signature" },
  "notes": "可选",
  "reason": "发布原因"
}
```

- 服务端从 `manifest` 解析 `packageHash/packageSize/signature/keyId/algorithm`；不再信任调用方单独传的 `sha256/signature/signatureKeyId`。
- 过渡期可保留旧字段作为只读/兼容输入，但必须与 Manifest 一致，否则 400；生产环境应关闭“无 Manifest 发布”。
- `downloadUrl` 不再由 Admin 输入；若必须兼容旧表单，明确标为 legacy，不参与签名和新安装。
- Admin 列表/详情增加 `verificationStatus/verifiedAt/keyringVersion/manifestVersion`。

建议新增制品上传接口：

- `POST /admin/modules/artifacts`（multipart 或受控上传令牌）返回 `artifactRef`；服务端限制大小、类型、病毒/结构扫描；不允许任意 URL 拉取。
- 或由发布流水线直接写入对象存储，Admin 只提交对象键；具体路径由技术负责人批准。

### 8.3 云端 API 变更

| 接口/模型 | 变更 |
| :--- | :--- |
| `GET /modules/release` | 增加 `manifest`、`manifestVersion`、`signatureAlgorithm`、`keyId`、`manifestHash`、`downloadTicket`、`downloadTicketExpiresAt`；必须先通过用户/设备/权益/P0 检查后才组装返回，失败统一 404 `LICENSE_NOT_FOUND`；保留 legacy 字段。 |
| `GET /modules/catalog` | `ModuleReleaseInfo` 同样增加 `manifest` 等字段；仅对 `canExecute` 模块返回；未通过权益检查不返回任何发布元信息。 |
| 新 keyring 接口 | `GET /public/module-keyring` 或鉴权后的 `/modules/keyring`，返回 root-signed keyring；二选一需审批；keyring 接口不得携带 release 元信息。 |
| 新下载票据 | 建议 `POST /modules/releases/:releaseId/download-ticket`，要求 bearer + device session + 权益；**先校验再签发**；返回短 TTL URL/对象键；实际下载再次校验。 |
| 错误码 | 新增 `MANIFEST_INVALID`、`SIGNATURE_INVALID`、`SIGNATURE_KEY_UNKNOWN`、`SIGNATURE_KEY_REVOKED`、`SIGNATURE_KEY_RETIRED`、`PACKAGE_HASH_MISMATCH`、`PACKAGE_SIZE_MISMATCH`、`HOST_INCOMPATIBLE`、`MODULE_VERSION_MISMATCH`；这些具体错误只能在用户/设备/权益检查通过后返回。 |
| P0 防枚举 | 对未授权/无权益/设备无效/不存在/撤回仍统一 404 `LICENSE_NOT_FOUND`；**不得先返回 release、Manifest、keyId、签名、制品信息或票据**，也不得通过新接口暴露资源是否存在或发布状态。 |
| keyId 契约 | `cloud.v1` 的 `^release-[0-9]{4}-[0-9]{2}$` 作为唯一规则；Admin/服务端同步收紧。 |

### 8.4 契约兼容策略

- **云端 API**：采用增量字段；旧客户端忽略未知字段；`sha256/sizeBytes/signature/signatureKeyId` 保留。
- **Admin API**：Admin Web 与服务端同版本部署，可以接受发布请求结构变更；但建议先加 `manifest` 可选字段和验证状态，再在一个明确版本中要求 `manifest`，避免运营页面突然不可用。
- **数据库**：只加列/索引，不删列、不改既有字段类型；先迁移后启用严格发布。
- **历史记录**：`legacy-unverified` 不回填为 verified；需要重新发布并提供真实制品和 Manifest。
- **回滚**：数据库字段可保留；服务端功能开关 `MODULE_SIGNATURE_ENFORCEMENT` 可分环境开启；客户端安装器开关 `moduleInstallerV1` 可分灰度；关闭时不得退回“无验签安装”，只能停止新安装。

### 8.5 发布顺序建议

```text
1. 数据库增量迁移（保持旧读写可用）
2. 服务端 keyring 加载 + Manifest 解析/验签器 + 单测
3. 发布接口改为验签后写库；历史行标 legacy-unverified
4. 云端 release/catalog 增加 manifest/ticket 字段
5. 客户端 verifier + downloader + installer + 门禁；灰度
6. 轮换/吊销演练
7. 全量回归与验收
```

## 9. 测试方案

### 9.1 测试分层

| 层 | 目标 | 工具/入口 |
| :--- | :--- | :--- |
| 密码学单元 | PSS 签名/验签、canonical bytes、base64url、密钥长度、salt 行为 | Node `node:test`；C# MSTest `Moyu.Cdr.Tests`（net48） |
| 跨语言 | Node 签 -> .NET 验；.NET 签 -> Node 验；固定测试向量 | Node 脚本 + C# 测试/临时控制台；CI 双运行时 |
| 服务端单元 | Manifest/schema/keyring/状态机/错误码 | Jest `server` 单测 |
| 服务端 E2E | Admin 发布、step-up、制品 hash、PSS、撤回、P0 防枚举 | `server/test/admin.e2e-spec.ts` 等 |
| 客户端单元 | 安装器、ZIP 校验、临时文件、原子替换、失败清理 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests` |
| 客户端集成 | 下载 -> 验签 -> 解包 -> 拒绝/安装；不加载未验签 DLL | HostHarness/虚拟窗口；不操作桌面主窗口/CorelDRAW |
| 契约 | OpenAPI schema、错误码、keyId 正则、字段兼容 | `npm run test:contracts` |

### 9.2 必测矩阵

| 编号 | 场景 | 预期 |
| :--- | :--- | :--- |
| SIG-01 | 正常 Manifest + 正确制品 + 正确 key | 服务端验签通过；客户端安装成功。 |
| SIG-02 | 制品字节被篡改（1 字节） | packageHash/size 不匹配；拒绝安装。 |
| SIG-03 | Manifest 的 moduleId/version/host/minHost/packageHash/packageSize/signedAt/algorithm/keyId 任一被改 | 签名失败；拒绝。 |
| SIG-04 | 错误 keyId（不存在于 keyring） | `SIGNATURE_KEY_UNKNOWN`；拒绝。 |
| SIG-05 | 未知公钥 / keyring 中同 keyId 不同公钥 | 整份 keyring 拒绝；拒绝安装。 |
| SIG-06 | 已吊销 key 的数学有效签名 | `SIGNATURE_KEY_REVOKED`；拒绝安装/加载。 |
| SIG-07 | retired key 的旧模块 | 允许旧版本验签/运行；新发布拒绝。 |
| SIG-08 | 错误算法（RS256/PKCS1、SHA1、PSS-SHA512、空算法） | 拒绝；不得回退到默认算法。 |
| SIG-09 | 错误版本（Manifest 与 release/已安装版本不一致） | 拒绝；不得降级覆盖。 |
| SIG-10 | Node 签 -> .NET 验 | 通过；签名长度符合密钥长度。 |
| SIG-11 | .NET 签 -> Node 验 | 通过；saltLength 32 明确设置。 |
| SIG-12 | 旧 key 轮换后旧模块 | keyring 中 retired；旧模块通过；新发布用 active 新 key。 |
| SIG-13 | 客户端验证失败 | 不执行/不加载、不留下半安装目录、保留旧版本。 |
| SIG-14 | ZIP Slip/绝对路径/`..`/符号链接/重复条目 | 解包拒绝；删除 staging。 |
| SIG-15 | 超大制品/压缩炸弹/尺寸不一致 | 流式上限拒绝；不占满磁盘。 |
| SIG-16 | 下载 URL 被替换/过期/非 HTTPS | 传输失败或 hash/签名失败；不得把 URL 当身份。 |
| SIG-17 | 撤回版本/未发布版本 | 服务端不签发票据；客户端拒绝。 |
| SIG-18 | 无权益/设备 inactive/设备不属于用户 | 统一 404 `LICENSE_NOT_FOUND`；不得泄漏签名/发布信息。 |
| SIG-19 | 签名通过但无权益 | 仍然拒绝执行；签名不能替代权益校验。 |
| SIG-20 | keyring 被回滚/根签名错误/版本降低 | 在线时与服务端当前版本对账；本地 `highestSeenVersion` 只做尽力而为的回滚检测；根签名错误或版本不可信时 fail-closed；不宣称本地持久化可强防回滚。 |
| SIG-21 | 离线超过新鲜度阈值 | 新安装超过 7 天：拒绝安装/执行；已安装超过 30 天：拒绝执行；不得只警告后继续。 |
| SIG-22 | 已知 revoked key | 立即拒绝安装/加载/执行；已安装模块也不得因签名数学有效而放行。 |
| SIG-23 | Admin 发布无 step-up/无 product.write/非法 Manifest | 403/400；不写库；审计记录失败。 |
| SIG-24 | 服务端收到外部 URL/SSRF 目标 | 拒绝拉取；只接受受控 artifactRef。 |
| SIG-25 | 旧客户端只读 legacy 字段 | 不崩溃；不安装新模块；现有启动/License 不受影响。 |
| SIG-26 | 系统时钟回拨超过 5 分钟 | 当前时间明显早于 `lastSuccessfulKeyringRefreshAt` 时 fail-closed；不得通过回拨重新获得 7/30 天宽限期。 |
| SIG-27 | 刷新时间记录缺失/损坏/非法/未来/顺序不一致 | 无法可靠判断新鲜度时 fail-closed；拒绝安装/执行，不得只警告。 |
| SIG-28 | 缓存恢复旧状态/本地版本回退/文件被还原 | 本地 `highestSeenVersion` 只作尽力而为；在线以服务端版本对账；若无法证明仍在 7/30 天内或无法可靠判断新鲜度，必须 fail-closed；不宣称强防回滚。 |
| SIG-29 | 未授权/无权益请求 release 或 catalog | 统一 404 `LICENSE_NOT_FOUND`；不得返回 Manifest、keyId、签名、制品信息、票据或任何发布状态字段。 |
| SIG-30 | 票据签发后权益被撤回/设备失效/发布被撤回 | 新票据不再签发；实际下载再次校验失败并拒绝；不能只凭已签发 URL 下载。 |

### 9.3 真实证据与本轮未执行项

本轮已实际执行：

- .NET Framework 4.8 `RSACng` 2048/3072 PSS 自签自验：通过。
- .NET `RSACryptoServiceProvider` PSS：明确失败。
- Node 22.23.2 验证 .NET PSS：通过。
- .NET 验证 Node PSS：通过。

本轮**未执行**：

- 真实 CDR 宿主进程内的 PSS 验签（只做了 .NET Framework 探针）。
- 服务端 Jest/E2E 新用例。
- 客户端安装器/解包/回滚测试。
- 时钟回拨、刷新时间异常、缓存恢复旧状态测试。
- P0 权益先于元信息返回、下载票据二次校验测试。
- 生产 HSM/密钥轮换/吊销演练。
- 全量阶段四回归。

上述未执行项必须在实施阶段补测，不能用本报告的探针结果替代。

### 9.4 建议测试命令

在仓库根目录（VS Code PowerShell 终端）执行：

```powershell
# 契约
npm run test:contracts

# 服务端单测
npm run test:server

# 服务端 E2E（需要测试数据库/测试账号环境）
npm run test:server:e2e

# CDR 单元测试（net48）
dotnet test clients\cdr\tests\Unit\Moyu.Cdr.Tests\Moyu.Cdr.Tests.csproj

# 阶段四总体回归；本轮不执行
pwsh -NoProfile -File scripts/test/Run-MoyuPhase4Regression.ps1
```

测试密钥政策：测试只使用运行时临时生成的密钥或 CI Secret；不把测试私钥提交 Git；测试完成后清理临时目录中的私钥文件。

## 10. 风险清单

| 风险 | 等级 | 影响 | 缓解 |
| :--- | :---: | :--- | :--- |
| 现有签名只是格式校验 | **高** | 运营可能误以为包已被验证；任意 Admin 可写假签名/假哈希。 | 本报告明确“不可信”；实施时先加验签，再允许新安装；Admin 页面加显式警示。 |
| 服务端没有制品存储/复算 | **高** | 无法证明 `sha256` 与制品一致；外部 URL 可能 SSRF。 | 受控对象存储 + 服务端读取字节重算；禁用任意 URL。 |
| 客户端没有下载器/安装器 | **高** | 无法在安装前验签；当前只有元数据。 | 新增独立下载器/安装器；不把 AddonShell 当模块安装器。 |
| `AddonShell` 直接 `Assembly.LoadFrom` | **高** | 本地可写目录的 DLL 可能被侧加载；无签名门禁。 | 所有可变目录加载先验 Manifest；宿主 DLL 另做 Authenticode/发布校验；限制目录 ACL。 |
| 私钥放宝塔/业务服务器 | **高** | 面板或主机被攻破即等于签名密钥泄漏。 | 私钥离线/HSM；服务端仅公钥；宝塔不存私钥；生产启动断言无私钥环境变量。 |
| 密钥环/吊销离线不新鲜 | **中高** | 离线客户端可能继续信任已吊销 key，或 keyring 过度陈旧。 | 在线优先刷新；新安装 7 天/已安装 30 天上限，超期无法刷新即拒绝执行；known revoked 立即拒绝；本地 `highestSeenVersion` 只做尽力而为，在线以服务端版本为准，TPM 仅后续可选。 |
| 系统时钟回拨/刷新时间异常 | **中高** | 回拨时钟或恢复旧时间记录可能重新获得离线宽限期，或让陈旧 keyring 被误判为新鲜。 | 按 6.7.1 fail-closed；回拨超过 5 分钟立即拒绝；时间戳缺失/损坏/未来/顺序异常拒绝；普通文件和高版本号不宣称强防回滚；SIG-26～28。 |
| 先返回 release 元信息再查权益 | **高** | 未授权客户端可枚举模块、发布状态、keyId 或票据，削弱 P0 防枚举。 | 服务端必须先完成用户/设备/权益检查再组装返回；失败统一 404 `LICENSE_NOT_FOUND`；票据签发和下载再次校验；SIG-29/30。 |
| Manifest canonical 实现分歧 | **中高** | Node/C# 对 JSON/换行/编码理解不同，导致签名验证失败或绕过。 | 固定行格式、严格字段校验、跨语言测试向量；禁止直接签 JSON 原文。 |
| 现有 CSP 被误用于 PSS | **中高** | `RSACryptoServiceProvider` PSS 直接抛异常，或开发者误用 PKCS1 兼容路径。 | 单独 `ModuleSignatureVerifier` 使用 `RSACng`；代码审查禁止复用 License 验签器；单测覆盖 CSP 失败。 |
| 历史发布记录假签名 | **中高** | 迁移后误把旧记录当已验签。 | `legacy-unverified` 标记；不回填；重新发布才可安装。 |
| keyId 契约三处不一致 | **中** | Admin 可写入云端契约不接受的 keyId；客户端解析失败。 | 统一 `release-YYYY-MM`；契约测试覆盖三处。 |
| 旧客户端兼容 | **中** | 新字段导致旧客户端 JSON 解析异常，或旧客户端误装未验签包。 | 增量字段；旧客户端忽略新字段；新安装器要求 Manifest；旧客户端不提供安装入口。 |
| ZIP 解包攻击 | **中高** | 路径穿越、符号链接、压缩炸弹、覆盖文件。 | staging + 路径 allowlist + 大小/条目上限 + 拒绝符号链接 + 原子替换。 |
| 进程内加载不可卸载 | **中** | 更新已加载 DLL 失败或回滚困难。 | 不在宿主加载时覆盖；退出/重启安装；保留旧版本；失败不破坏现有安装。 |
| 签名服务可用性 | **中** | 发布流程被签名机阻塞。 | 签名机高可用/备份；发布队列；离线签名批处理；但不降低验签门槛。 |
| 根密钥泄漏 | **高** | 可伪造整个 keyring，吊销机制失效。 | 根密钥离线、双人控制、审计；根轮换需客户端更新；事故预案。 |
| 时间/时钟偏差 | **中** | `signedAt`/validFrom/validTo 误判。 | UTC、±5 分钟时钟容差；服务端和客户端都校验；记录时间来源。 |
| 第三方库供应链 | **低（本方案）** | 不引入新库，风险低；现有 Newtonsoft 仍需版本治理。 | 不新增密码学依赖；依赖锁定和安全更新。 |

## 11. 分步实施计划

> 本报告已于 2026-11-27 经技术负责人批准，作为 T4-06 实施依据；以下阶段必须按顺序独立实施、测试和提交，每个阶段未通过不得进入下一阶段。T4-07 不在本次批准范围内。

### 阶段 0：决策与基础设施核实（审批后）

- 确认算法参数、keyId 规则、Manifest/keyring canonical 规范、客户端离线 7/30 天策略。
- 完成 D-04/D-05 的实施前基础设施核实：云厂商/服务器提供商、具体 HSM 或隔离签名设备、备份/恢复/销毁、签名操作/双人控制、灾难恢复、制品存储供应商；在确认前不生成生产密钥。
- 生成跨语言测试向量（临时密钥，不入 Git）；确定 CDR 宿主验证方式。
- 验收：技术负责人最终批准；基础设施事项有书面结论；没有未决的算法/托管/契约阻塞。

### 阶段 1：信任基础

- 新增 Manifest v1 schema/canonicalizer（Node + C# 各一份，测试共享向量）。
- 新增 keyring schema/root 验证、key 状态机、指纹校验。
- 新增 `ModuleSignatureVerifier`（C#，`RSACng`）和 Node `module-signature` 工具。
- 测试：SIG-01/03/04/05/06/08/10/11/20。
- 验收：跨语言双向通过；无第三方库。

### 阶段 2：服务端发布验签

- 新增受控制品上传/对象存储；`ModuleRelease` 增量字段；`publish` 改为读制品、重算 hash/size、验签、写 `verificationStatus`。
- keyring 从只读文件加载；启动验证根签名；生产禁止私钥环境变量。
- Admin 发布页/接口增加 Manifest/artifactRef；历史行标 legacy-unverified。
- 测试：SIG-01/02/03/04/06/08/09/17/18/22/23；服务端单测 + E2E。
- 验收：未验签请求不能写 verified；P0 防枚举不回退。

### 阶段 3：云端发布/密钥环/下载票据 API

- `GET /modules/release`/`catalog` 返回 Manifest 和短期票据；保留旧字段。
- 新 keyring 接口；下载票据二次校验权益。
- 契约更新、错误码、keyId 正则统一。
- 测试：SIG-16/17/18/19/24/29/30；契约测试。
- 验收：旧客户端字段兼容；未授权请求不返回任何 release 元信息；下载票据二次校验生效；新字段不影响现有 user-web/admin。

### 阶段 4：CDR 客户端验签与安装器

- `CloudModuleManifest`/`ModuleTrustStore`/`ModuleDownloader`/`ModuleInstaller`。
- 下载 -> hash/size -> PSS 验签 -> 解包 staging -> 原子安装；失败不加载。
- `AddonShell`/加载入口增加门禁；只加载已安装且已验证的模块；不加载缓存原始文件。
- 测试：SIG-01/02/03/05/06/07/12/13/14/15/16/19；CDR 单元 + HostHarness。
- 验收：验证失败零执行；旧版本保留；宿主文件锁处理正确。

### 阶段 5：轮换、吊销、离线

- keyring 分发/缓存/root 签名；retired/revoked 状态；新安装 7 天、已安装 30 天新鲜度；在线优先刷新。
- 本地 `highestSeenVersion` 仅做尽力而为；在线以服务端当前版本对账；时钟回拨超过 5 分钟、刷新时间异常或无法可靠判断时 fail-closed；TPM/可信时间源/硬件单调计数器仅后续可选，不预设所有客户机具备。
- 演练：新 key 发布、旧 key retired、revoked、离线陈旧超过 7/30 天、系统时钟回拨、刷新时间记录异常、缓存恢复旧状态、根轮换。
- 测试：SIG-06/07/12/20/21/22/26/27/28。
- 验收：已知 revoked 立即拒绝；超期且无法刷新拒绝执行；时钟回拨不能延长 7/30 天窗口；无法可靠判断新鲜度时拒绝执行；吊销 key 的数学有效签名仍被拒绝。

### 阶段 6：全量回归与验收

- 执行 `npm run test:contracts`、服务端单测/E2E、CDR 单测、阶段四回归。
- 更新 `docs/architecture/06_SECURITY_DISTRIBUTION.md`、Admin 页面提示、验收清单。
- 验收：T4-06 方案审批后另开实施任务；本轮不宣布 PASS。

## 12. 审批决策状态（D-01～D-15）

技术负责人结论：**技术方案已于 2026-11-27 正式批准，允许按阶段 0～6 实施；实施暂不批准的旧状态已失效。** 下表保留各决策项的审批口径；“通过”不等于相关基础设施或生产密钥已经落地。

| 编号 | 决策项 | 推荐 | 审批状态 |
| :---: | :--- | :--- | :--- |
| D-01 | 算法与参数 | RSA-PSS + SHA-256，MGF1-SHA256，salt 32；发布 3072，根 4096 | **通过**（按技术负责人意见） |
| D-02 | Manifest canonical 格式 | 固定字段行格式（本报告 4.2/4.2.1） | **通过**（按技术负责人意见） |
| D-03 | keyId 规则 | 统一 `release-YYYY-MM` | **通过**（按技术负责人意见；同月后缀等扩展另议） |
| D-04 | 私钥托管 | 根密钥离线、双人控制；发布密钥优先独立 HSM/隔离签名设备；NestJS 只验签；宝塔/服务器/数据库/Git/客户端不存私钥 | **托管原则通过；具体生产托管设施待基础设施核实** |
| D-05 | 制品存储 | 受控对象存储 + 服务端读取字节复算 | **受控制品存储原则通过；具体供应商待确认** |
| D-06 | 发布 API 形态 | 新 `manifest + artifactRef`；旧字段过渡只读 | **通过**（按技术负责人意见） |
| D-07 | 历史发布记录 | 标记 `legacy-unverified`，重新发布才可安装 | **通过**（按技术负责人意见） |
| D-08 | 客户端安装策略 | 全部检查通过才安装；安装后仍记录/复核 key 状态 | **通过**（按技术负责人意见） |
| D-09 | 吊销后的已安装模块 | `revoked` 立即拒绝加载/执行；`retired` 允许旧模块 | **通过**（按技术负责人意见） |
| D-10 | 离线 keyring 新鲜度 | 新安装最长 7 天；已安装最长 30 天；超期且无法刷新拒绝执行 | **按新鲜度 7 天/30 天策略修订；原则通过，待最终方案批准** |
| D-11 | 过渡期双签名 | 暂不引入，keyring 多钥并存即可 | **通过**（按技术负责人意见） |
| D-12 | 根密钥轮换 | 客户端版本内置新根；不通过 keyring 自引入 | **通过**（按技术负责人意见） |
| D-13 | 测试密钥政策 | 运行时临时生成/CI Secret；测试私钥不入 Git | **通过**（按技术负责人意见） |
| D-14 | 宿主 DLL Authenticode | 作为独立范围评估，不与模块 Manifest 混用 | **通过**（按技术负责人意见） |
| D-15 | 是否引入第三方库 | 不引入；内置 Node crypto + .NET RSACng | **通过**（按技术负责人意见） |

**实施状态**：T4-06 已批准按阶段 0～6 实施；D-04 的具体托管设施、D-05 的具体制品存储供应商仍待基础设施核实/确认，在确认前不得生成生产密钥或启用生产签名；D-10 按本报告 6.7 的 7/30 天规则执行。

## 13. 本轮完成情况与停止点

- 已完成：只读调查现有 ModuleRelease、Admin 发布、云端契约、客户端模型、AddonShell、License RSA；实际执行 .NET Framework 4.8 / Node 的 RSA-PSS 兼容性探针。
- 本次审批后修订：按技术负责人意见补充离线信任 7 天/30 天策略、revoked 立即拒绝、在线优先刷新、本地版本检查的局限；补充 Manifest/keyring 精确 canonicalization 和固定测试向量要求；补充已批准托管原则与未决基础设施事项；把 D-01～D-15 审批状态写入第 12 节。
- 本轮最终澄清：第 6.7.1 节补充系统时钟回拨边界和刷新时间异常/缓存恢复旧状态的 fail-closed 规则，保留 7/30 天上限并明确其非硬件可信时钟保证；第 7.3/7.4/7.5/8.3 节补充 P0 权益检查先于任何发布元信息返回、下载票据签发和实际下载二次校验；第 9.2 节补充 SIG-26～SIG-30 测试场景。
- 未完成/未执行：服务端验签实现、数据库迁移、API 契约修改、客户端下载器/安装器、密钥托管、轮换/吊销演练、真实 CDR 宿主验证。
- 未修改：代码、测试、数据库、Prisma Schema、API 契约、其他文档；仅修改 `docs/archive/phase4/T4-06-architecture-review.md`。未生成正式生产私钥；未提交测试私钥；未 push/merge/rebase/reset/clean/stash；未启动 T4-06 实施或 T4-07；未操作用户桌面主窗口和 CorelDRAW。
- Git 状态（本次修订前）：HEAD `6506124925f63110f6287653b644771654f2b0d1`；`?? docs/archive/phase4/T4-06-architecture-review.md`，同时存在此前保留的 3 个未跟踪 T4-05 报告。
- Git 状态（本次修订后）：HEAD 不变；仍为 `?? docs/archive/phase4/T4-06-architecture-review.md`；本轮未创建 Git 提交，未改变其他文件状态。
- 停止点：**技术负责人已于 2026-11-27 最终批准，按第 11 节阶段 0～6 实施。** 本轮之后进入实施阶段；每阶段完成测试和独立提交后再进入下一阶段，不得 push，且 D-04/D-05 生产基础设施未确认前不得生成生产密钥或启用生产签名。
