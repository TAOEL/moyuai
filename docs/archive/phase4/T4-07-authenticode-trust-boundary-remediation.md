# 墨鱼 AI｜T4-07 Authenticode 信任边界 P0 整改与复验报告

## 结论

**TRUST BOUNDARY REMEDIATION PARTIAL — 源码整改完成，受控证书与真实安装包重签仍受阻**

本轮已经把以下 P0 问题修到源码层面并可复验：

- `release-sign-authenticode.ts` 不再接受调用者传入 `status`、`thumbprint`、`subject`、`timestamped`、`checkedAt`，改为自己调用真实 Windows Authenticode 验证并生成事实字段；
- 测试密钥目录和每个密钥文件改为“禁用继承、仅当前执行身份 FullControl”的显式 ACL，并在写入后回读校验；
- 配置层拒绝 `NODE_ENV=production` 与 `RELEASE_TRUST_MODE=test` 的组合；
- 补充签证明细 key 冒充 evidence key、参数注入、未签名、篡改、白名单不匹配、生产+测试、生成证据后替换文件等负向测试；
- 真实 installer 的旧证据、manifest、staging 目录和包哈希由 `release-verify.ts` 复验通过，篡改包被拒绝。

但本轮没有把“受控测试根证书/测试 publisher 的正向 Authenticode 证明”和“真实 installer 重签并生成新 evidence”做成完整闭环。原因是向 `CurrentUser\Root` 添加测试根证书会触发交互式“安全警告”，在当前主桌面和 `pip` 隔离桌面都被阻塞；按用户要求，不能占用主窗口继续点击确认。因此不能把本轮判为完整 PASS，也不能用模拟 `status=valid` 冒充真实正向结果。

本报告只覆盖 T4-07，没有启动 T4-08，没有连接生产、没有修改 LocalMachine 证书存储、没有 push/merge/rebase/reset/clean/stash/cherry-pick，也没有切换或新建 Git 分支。

## 一、开工基线与保护边界

- 当前分支：`feat/t4-07-update-supply-chain`
- HEAD：`5c9c8a067d0513183f604edd699c0e739ad39551`
- 暂存区开工时为空。
- 四份历史文档 SHA-256 与任务书一致，且本轮未改、未提交：
  - `T4-07-historical-workspace-commit-plan.md`：`b5d5e1faf5c05f30a02fc393078745494e76c59ac8a000747a85656a99c50cf2`
  - `T4-07-historical-workspace-commit-result.md`：`606063bdd2f504df0d31196879f3635719eaa40a14dd4df740d9b567a0806858`
  - `T4-07-workspace-freeze-manifest.md`：`320795fb27c374d139713d3dbb17a9a225c6a30495a982b43f1a11f565d9e82c`
  - `T4-07-workspace-freeze-verification.md`：`e0da8f2fdc031a085b89950e8f83320228e9851176d93e29f64ed65b1bdcd004`
- 上一轮审计报告仍为未跟踪文件：`docs/phase4/T4-07-authenticode-trust-boundary-review.md`，SHA-256 `f9ae58f99599e4c4348273dc06c32addf4b0c1f3465146529a9fb84f68ea8d2b`。

## 二、源码整改

### 1. 签署脚本自行执行真实 Windows Authenticode

`server/scripts/release-sign-authenticode.ts`

- 只允许参数：`package`、`private-key`、`public-key`、`key-id`、`output`。
- 任何 `--status`、`--thumbprint`、`--subject`、`--timestamped`、`--checked-at`、`--trusted-thumbprints` 都会被拒绝。
- 自己读取安装包字节并计算 SHA-256/大小；读取前后大小不一致即失败。
- 自己调用 `pwsh.exe`（缺失时回退 `powershell.exe`）执行 `Get-AuthenticodeSignature`，解析 `Status`、`SignerCertificate.Thumbprint`、`SignerCertificate.Subject`、`TimeStamperCertificate`。
- 要求 `Status=Valid`、存在 signer、thumbprint 为 40 位十六进制、subject 单行非空；否则不签发。
- 信任模式必须来自 `RELEASE_TRUST_MODE`；白名单来自 `RELEASE_AUTHENTICODE_TEST_THUMBPRINTS` 或 `RELEASE_AUTHENTICODE_PROD_THUMBPRINTS`，调用者不能传白名单。
- 全部通过后才用 evidence 私钥签证明；`status` 固定为验证结果，`timestamped` 由 `TimeStamperCertificate` 实际生成，`checkedAt` 由脚本当前时间生成。

> 说明：Windows PowerShell 5.1 在受限子进程中存在无法加载 `Microsoft.PowerShell.Security` 模块的问题，导致 `Get-AuthenticodeSignature` 不可用；已改为优先使用项目本来就依赖的 `pwsh.exe`，并保留 `powershell.exe` 回退。

### 2. 测试密钥 ACL 加固

新增：`server/scripts/windows-key-acl.ts`
修改：`server/scripts/release-keygen.ts`

- `release-keygen.ts` 在全部密钥和 keyring 文件写完后调用 `hardenWindowsReleaseKeyDirectory(out)`；失败即中止。
- 加固逻辑使用 .NET `DirectoryInfo.SetAccessControl` / `FileInfo.SetAccessControl`：
  - 禁用 ACL 继承；
  - 目录和每个文件只保留一条 `Allow FullControl` 规则；
  - 身份为当前 `WindowsIdentity`；
  - 设置后立即回读，要求 `AreAccessRulesProtected=True`、规则数恰好 1、身份匹配、规则为 Allow。
- `chmod(0o600)` 注释已修正为“Windows 上不能替代 ACL”。

真实测试密钥目录复核结果：

- `C:\Users\Administrator\AppData\Local\Temp\t4-07-real-keys`
  - `Protected=True`
  - `Rules=1`
  - 唯一身份 `YP01\Administrator`
- 同目录 `authenticode-private.pem`
  - `Protected=True`
  - `Rules=1`
  - 唯一身份 `YP01\Administrator`
- 新生成的测试密钥目录同样由 `release-keygen` 自动加固，测试脚本回读为 `Protected=True`、`Rules=1`、`YP01\Administrator`。

### 3. 配置层拒绝 production + test

新增：`server/src/releases/release-trust-config.ts`
修改：`server/src/releases/release-trust.service.ts`、`server/src/releases/release-authenticode.ts`

- 新增 `assertReleaseTrustMode(mode, nodeEnv)`：
  - `NODE_ENV=production` 且 `RELEASE_TRUST_MODE=test` → `RELEASE_TRUST_MODE_FORBIDDEN`；
  - 缺失或非法值 → `RELEASE_TRUST_NOT_CONFIGURED`；
  - 合法组合返回 `test` 或 `prod`。
- `ReleaseTrustService.requiredEnvironment()` 和 `AuthenticodePolicy.fromEnvironment()` 都改为调用统一守卫，不再依赖本地存储驱动来做生产+测试拒绝。

### 4. 发布流程与测试脚本

修改：`tools/release/New-ReleaseBundle.ps1`

- 外层保留一次 `Get-AuthenticodeSignature` 预检查，便于尽早失败；
- 调用证据脚本时不再传 `thumbprint`、`subject`、`timestamped`；
- 调用前临时设置 `RELEASE_TRUST_MODE=test` 和测试白名单，结束后恢复原环境变量；
- 新增脚本 `server/scripts/release-assert-authenticode-binding.ts`，只用于验证“生成 evidence 后替换文件内容”会失败。

新增：`tools/release/Test-AuthenticodeEvidenceSigning.ps1`

- 无窗口、无需向证书存储写根证书；
- 正向使用 Windows 自带的有效签名文件 `C:\Windows\System32\notepad.exe`，验证真实 `Status=Valid`、thumbprint、subject、timestamped、包哈希/大小；
- 负向覆盖未签名探针、追加字节后的文件、白名单不匹配、`--status=valid` 注入、`--thumbprint` 注入、`NODE_ENV=production + test`、生成证据后替换文件；
- 不修改系统证书存储，不触碰主窗口。

## 三、实际验证结果

### 1. 编译与单测

| 命令 | 结果 |
| --- | --- |
| `server: npm run build` | PASS |
| `server: npm test -- release-trust-config.spec.ts release-trust.service.spec.ts --runInBand` | PASS，2 suites / 12 tests |
| `server: npm test` | PASS，20 suites / 109 tests |
| `server: npm run test:e2e` | PASS，14 suites / 140 tests |
| `server: npx prisma validate` | PASS，schema valid |
| `clients/cdr: dotnet build Moyu.Cdr.sln --configuration Release` | PASS，0 warning / 0 error |
| `clients/cdr: dotnet test ... --configuration Release --no-build` | PASS，389 tests |
| 发布/测试 PowerShell 脚本解析 | PASS，`New-ReleaseBundle.ps1`、`Test-AuthenticodeEvidenceSigning.ps1` 均无语法错误 |

新增/修改单测覆盖：

- `release-trust-config.spec.ts`：production+test 拒绝、production+prod 通过、非 production+test 保持、缺失/非法 fail-closed；
- `release-trust.service.spec.ts`：用 metadata 私钥签 evidence、keyId 改成 metadataKeyId，服务端因 purpose 不匹配拒绝。

### 2. 无窗口真实 Authenticode 测试

工作目录：`C:\Users\Administrator\AppData\Local\Temp\t4-07-real-auth-nogui-20261128-1248`

结果 JSON 摘要：

- `unsigned`：exitCode=1，未生成证据；
- `corrupt`：exitCode=1，Windows 状态 `NotSigned`，未生成证据；
- `wrongCertificate`：白名单写 `0000...`，exitCode=1，未生成证据；
- `forgedStatusArgument`：`--status=valid` 被拒绝，exitCode=1；
- `forgedThumbprintArgument`：`--thumbprint=...` 被拒绝，exitCode=1；
- `productionTestMode`：`NODE_ENV=production` + `RELEASE_TRUST_MODE=test`，exitCode=1；
- `valid`：exitCode=0，生成证据；evidence `status=valid`，thumbprint=`667BBA1E1F478221AA65DE4F75187A751B03A453`，subject=`CN=Microsoft Windows, O=Microsoft Corporation, L=Redmond, S=Washington, C=US`，`timestamped=true`；
- `replacedFile`：生成证据后向文件追加字节，bindingExitCode=1；
- `keyDirectory`：`directoryProtected=true`、`directoryRuleCount=1`、`privateKeyProtected=true`、`privateKeyRuleCount=1`、`privateKeyIdentity=YP01\Administrator`。

脚本最终输出 `AUTHENTICODE_REAL_TESTS_OK`，退出码 0。

> 该测试证明“签署脚本自身会拒绝非 Valid、错误白名单、参数注入和生产+测试组合”，并证明“合法系统签名文件可以生成真实 evidence”。但它使用的正向 publisher 是 Microsoft Windows 系统签名，不是本轮新建的受控测试 publisher；受控 publisher 的正向证明仍被 Root 证书安装阻塞。

### 3. 真实 installer 与 release-verify

- installer：`C:\Users\Administrator\AppData\Local\Temp\t4-07-real-nsis\Moyu.Cdr-Setup-v0.1.0-20261128-120100.exe`
- SHA-256：`bf3f949851ff3d648099275bd1d2bf73edf1dfaabaed6dedde7e405817526155`
- 当前 Authenticode：`UnknownError`，signer thumbprint `9157419F729E8A61C4E83639FE435A08C4FF43F7`，subject `CN=Moyu T4-07 Test Publisher 20261128`，`timestamped=false`（旧测试根已清理，所以当前不再被信任）。
- 用新签署脚本对真实 installer 重签：失败，报错 `Authenticode status is not Valid: UnknownError`。这证明新脚本不会接受旧测试证书已失效的包，但也说明本轮没有生成新的真实 installer evidence。
- 用仓库内旧 evidence 和旧 metadata/manifest 执行 `release-verify.ts`：PASS，输出 `verified product=prod_moyu channel=stable version=0.1.0 sequence=1 files=169 keyring=1`。这只能证明旧 evidence 的签名、绑定、manifest、169 文件 staging 和包哈希仍然一致；不能冒充本轮重新签名后的 Windows 状态。
- 将 installer 追加 1 字节后再执行 `release-verify.ts`：失败，报错 `package size does not match metadata`，证明包篡改会被拒绝。

### 4. 阶段 4 全量回归

`npm run test:phase4` 结果：**PASS=19，FAIL=2，TOTAL=21**

失败项均与本次改动无关，且本轮没有修改契约文件：

1. `contract:cdr-cloud`：活动 CDR 调用集漂移。实际包含 `GET /modules/keyring`，共 18 个；期望为 17 个。
2. `contract:platform-matrix`：`client cloud operations not fully covered: 2`（实际 34，期望 36）。

这两项是 HEAD 基线已有的契约漂移；任务明确禁止修改旧契约预期，因此本轮未改契约。它们仍是 T4-07 收口前必须单独处理的遗留项。

其余通过的步骤包括：cloud/entitlement/web/admin 契约、server unit、server E2E、user-web test/build、admin-web test/build、CDR restore/build/test。

## 四、阻塞项与未完成项

### 1. 受控测试证书正向证明被“安全警告”阻塞

已实际尝试：

- `certutil -addstore -f -user Root`：进程被“安全警告”阻塞；
- .NET `X509Store("Root","CurrentUser").Add()`：同样阻塞；
- 在 `pip` 隔离桌面启动 PowerShell ISE 重跑：仍然阻塞在 Root 证书写入，没有出现可自动确认的窗口；
- 仅把自签名代码证书放入 `CurrentUser\TrustedPublisher`：`signtool sign` 成功，但 `signtool verify /pa /v` 和 `Get-AuthenticodeSignature` 仍不可信，证明 TrustedPublisher 不能绕过 Root 信任。

按用户最新要求，所有带窗口的测试必须使用自带测试环境，不能占用主窗口。当前没有可用的、能接受交互确认且不打扰主桌面的 Windows 测试环境，因此：

- 本轮没有完成“新建测试根 + 两个测试 publisher”的正向/负向闭环；
- 本轮用的是系统签名文件做正向真实验证，不是受控测试 publisher；
- 不能把该部分判为 PASS。

已清理测试残留：

- 本轮尝试生成的 `Moyu T4-07 Remediation*` 证书已从 `CurrentUser\My` 清理；
- 当前 `CurrentUser\My`、`Root`、`TrustedPublisher` 中没有该类测试证书残留；
- 测试进程已停止，未占用主窗口。

### 2. 真实 installer 新 evidence 未生成

由于旧测试根已清理，真实 installer 当前 `UnknownError`；新签署脚本按设计拒绝。要完成“真实 installer 重签 + 新 evidence + release-verify”闭环，需要在隔离 Windows 测试机上先把受控测试根装入该测试身份的 `CurrentUser\Root`，再重签 installer、重算 metadata、生成新 evidence、重跑 release-verify；本轮没有这个可用环境，所以没有生成新哈希/新证据。

### 3. 契约矩阵遗留

`contract:cdr-cloud` 和 `contract:platform-matrix` 的漂移不属于本轮源码改动，但会让全量回归保持 2 项 FAIL。任务禁止修改旧契约预期，本轮没有擅自改；需要技术负责人决定是补契约预期还是回退 `GET /modules/keyring` 相关调用。

### 4. 生产边界仍未验收

生产 HSM/离线签名机、生产根密钥、生产 Authenticode 证书、可信时间戳、对象存储/CDN、证书吊销检查均未配置；本轮没有连接生产环境，也没有做生产部署。

## 五、判定与转 PASS 条件

当前判定：**PARTIAL**。

源码层面的 P0 信任边界整改已经落地并通过构建、单测、E2E 和无窗口真实 Windows 验证；但任务要求的“受控测试证书正向证明”和“真实 installer 重签 + 新 evidence”没有完成，且全量回归仍有 2 项基线契约漂移。

转 PASS 至少需要：

1. 在隔离 Windows 测试环境中，使用独立的测试身份把受控测试根证书加入 `CurrentUser\Root`，完成测试 publisher 正向/负向闭环；
2. 在同一隔离环境重签真实 installer，生成新 metadata/evidence，重跑 `release-verify.ts` 并记录新 SHA-256；
3. 处理 `contract:cdr-cloud` 与 `contract:platform-matrix` 的契约漂移，或由技术负责人明确接受该遗留；
4. 生产 HSM/证书/时间戳/存储完成实际验收。

## 六、Git 收口

本轮只对以下文件做精确暂存和本地提交，不包含四份历史文档、不包含上一轮审计报告：

- 源码/工具：`server/scripts/release-sign-authenticode.ts`、`server/scripts/windows-key-acl.ts`、`server/scripts/release-keygen.ts`、`server/scripts/release-assert-authenticode-binding.ts`、`server/src/releases/release-trust-config.ts`、`server/src/releases/release-trust.service.ts`、`server/src/releases/release-authenticode.ts`、`tools/release/New-ReleaseBundle.ps1`、`tools/release/Test-AuthenticodeEvidenceSigning.ps1`
- 测试：`server/test/unit/release-trust-config.spec.ts`、`server/test/unit/release-trust.service.spec.ts`
- 文档：本报告

提交按类型拆分，均为本地提交，不 push。
