# T4-06 Endpoint 一致性整改报告

- 日期：2026-11-27
- 实施依据：`docs/archive/phase4/T4-06-step3-supplement-readonly-review.md` 的 P1 复核意见，以及技术负责人正式批准的《T4-06 云端身份一致性与取消报告整改指令》
- 范围：Host、Shell、更新下载客户端的 endpoint/productId 统一解析与授权门统一；取消更新报告口径修正；启动/更新原子互斥；补测试与 Debug/Release 回归
- 分支：`feat/user-web-base`
- 开始与结束时 HEAD：`09667d5fb51506c8bca6a50b2efeefbb2a9219c4`
- 总体结论：**PARTIAL**。核心 endpoint 身份整改、构建、单测、HostHarness 与首装冒烟为 PASS；契约校验为 FAIL（两项为既有未提交 keyring/download 契约漂移，不是本整改新增调用）；Git 提交与最终验收未闭合；T4-06 最终验收仍未获批准，T4-07 未启动。

## 0. 验收项总表

| 验收项 | 结论 | 证据与边界 |
| --- | --- | --- |
| 唯一 endpoint/productId 解析入口 | PASS | `CloudEndpointConfig.Resolve` 统一优先级、settings 解析与规范化 |
| Host 使用统一解析与 installRoot | PASS | `CloudRuntime.GetGate` 从 Core 程序集位置推导 installRoot，再调用 `CloudEndpointConfig` |
| App 与模块版本目录回到同一 installRoot | PASS | `ModuleLayout.ResolveInstallRootFromAssemblyPath` 同时识别 `App` 与 `Addons\Moyu.Cdr\modules\<moduleId>\<version>`；单元测试通过 |
| Host 先启动、Shell 后启动复用同一 gate | PASS（单元） / PARTIAL（真实宿主） | 同一测试进程内同一程序集；真实 CorelDRAW 加载边界未验证 |
| Shell 先启动、Host 后启动复用同一 gate | PASS（单元） / PARTIAL（真实宿主） | 同上 |
| gate 首次初始化后身份不可变，后续不一致明确失败 | PASS | `CloudGateRuntime` 保存 `_baseUrl`、`_productId`，抛 `CloudGateIdentityMismatchException` |
| gate 初始化失败 fail-closed 且不重试 | PASS | 返回 null、记录 `_initializationError`，同进程后续调用仍返回 null；测试覆盖 |
| 下载客户端使用同一 gate 的 BaseUrl | PASS（单元） | `CloudGateRuntime.CreateApiClient(gate)`；下载客户端不再独立解析 endpoint |
| endpoint 绝对 URI、HTTP 仅 loopback、生产 HTTPS、拒绝 userinfo/query/fragment、保留 API 路径 | PASS | `CloudEndpointConfig.NormalizeBaseUrl` 与测试覆盖 |
| 携带 Bearer token 的请求关闭自动重定向 | PASS（源码） / PARTIAL（网络验证） | `CloudApiClient.DownloadArtifact` 与 `Execute` 均设 `AllowAutoRedirect = false`；没有真实 3xx 网络测试 |
| 取消更新的报告口径 | PASS（代码/文档） / PARTIAL（真实 UI） | 只有 `MessageBoxResult.Yes` 确认；`No/None/Cancel` 取消；注释与旧报告已区分模块状态和非模块写入 |
| 启动与更新互斥为原子状态协调 | PASS（Shell 单进程） / PARTIAL（跨进程/真实宿主） | `ModuleOperationCoordinator` 同一 lock 内检查+占用；不是只加 `_updateBusy` |
| 15 类测试覆盖 | PASS | 新增 25 个测试，见第 3 节映射 |
| Debug/Release 构建 | PASS | 0 警告 / 0 错误，见第 4 节 |
| Debug/Release 全量单测 | PASS | 383/383，0 失败、0 跳过 |
| HostHarness 六场景 | PASS | Debug/Release 均为 `MODULE_LOAD_SMOKE_SUITE PASSED` |
| 首装冒烟 | PASS | Debug/Release 均 `passed=true` |
| 相关契约校验 | FAIL（既有漂移） | `validate-cdr-cloud` 与实际 18 个调用不一致；`validate-platform-matrix` 34/36；详见第 5 节 |
| 最终 `git diff --check` | PASS | 退出码 0，仅有工作区 CRLF 提示 |
| Git 提交与状态核对 | BLOCKED | 未 commit、未 push；历史未提交改动与本次改动重叠，无法安全按 hunk 拆分，拒绝整文件提交 |

## 1. 实现结果

### 1.1 `CloudEndpointConfig`：唯一解析入口

新增 `clients/cdr/src/Cloud/Modules/CloudEndpointConfig.cs`：

- `CloudEndpoint` 封装规范化后的 `BaseUrl` 与 `ProductId`（第 10-20 行）。
- `CloudEndpointConfig.Resolve(installRoot, cloudConfigBaseUrl, cloudConfigProductId)`（第 44-100 行）是唯一解析入口。
- 优先级：`MOYU_CLOUD_BASE_URL` > `MOYU_CLOUD_URL` > `DESIGNSTUDIO_CLOUD_BASE_URL` > 安装根 `Config\settings.json` 的 `Cloud.BaseUrl` / `Cloud.ProductId` > 仅 settings 文件不存在时的 `cloudConfig` 兼容回退 > 默认 `http://127.0.0.1:3000` / `prod_moyu`。
- settings 文件存在时不再使用 `cloudConfig` 回退；settings 无 `Cloud` 段走默认；settings 有 `Cloud` 段但 `BaseUrl` 为空直接抛错；settings 损坏直接抛错；环境变量非法直接失败。
- `NormalizeBaseUrl`（第 112-155 行）要求绝对 URI、仅 http/https、HTTP 仅 loopback、拒绝 userinfo/query/fragment、保留 API 路径并去尾部斜杠；生产非 loopback HTTP 拒绝。
- `NormalizeProductId`（第 157-165 行）去空白、长度上限 128。

### 1.2 Host 与 installRoot

`clients/cdr/src/Core/Composition/CloudRuntime.cs` 的 `GetGate`（第 16-38 行）：

- 未显式传 `installRoot` 时，从 `typeof(CloudRuntime).Assembly.Location` 经 `ModuleLayout.ResolveInstallRootFromAssemblyPath` 推导安装根。
- 调用 `CloudEndpointConfig.Resolve(installRoot, cloudConfig?.BaseUrl, cloudConfig?.ProductId)`，再把规范化 endpoint 传给 `CloudGateRuntime.GetGate`。
- 不再由 Host 自己读环境变量或猜测 `AppDomain.BaseDirectory`。

`clients/cdr/src/Cloud/Modules/ModuleActivationStore.cs` 的 `ResolveInstallRootFromAssemblyPath`（第 20-42 行）扩展了模块版本目录识别：`installRoot\Addons\Moyu.Cdr\modules\<moduleId>\<version>` 会回到同一 `installRoot`；`App` 目录仍回父目录。这保证 Core 从模块目录加载时和 Shell 从 `App` 加载时解析到同一安装根。

### 1.3 `CloudGateRuntime`：身份锁定与下载客户端

`clients/cdr/src/Cloud/CloudGateRuntime.cs`：

- `GetGate`（第 21-96 行）在锁内首次初始化，保存规范化 `_baseUrl` 与 `_productId`。
- 后续请求 BaseUrl 或 ProductId 不一致时抛 `CloudGateIdentityMismatchException`（第 144-150 行），不会悄悄创建第二个 gate。
- 初始化工厂返回 null、抛异常、或返回的 gate 身份与请求不一致时，置 `_gate = null`、记录 `_initializationError`，之后同进程调用返回 null，不重试（第 66-79 行）。
- `CreateApiClient(ICloudAccessGate gate)`（第 99-106 行）只用 gate 的 `BaseUrl` 构造 `CloudApiClient`，供更新下载路径使用。
- `ICloudAccessGate` 增加只读 `BaseUrl` / `ProductId`（`clients/cdr/src/Cloud/ICloudAccessGate.cs` 第 10-11 行）；`CloudLicenseService` 已有对应属性（第 54-60 行）。

### 1.4 Shell 启动与更新入口

`clients/cdr/src/AddonShell/Addons/AddonEntry.cs`：

- 启动入口（第 136-214 行）在 `_disposed` / `_busy` / `_updateBusy` / `_hostReady` 检查后，使用 `ModuleOperationCoordinator.TryEnter(ModuleOperationKind.Startup)`；`finally` 退出（第 148、209-214 行）。
- 更新入口（第 243-364 行）先检查 `_hostReady`（第 249 行），运行状态未确认时不允许切换 active；再用 `TryEnter(ModuleOperationKind.Update)`（第 260 行）。
- 更新入口用 `CloudEndpointConfig.Resolve(installRoot)`（第 282 行）得到 endpoint，再用 `CloudGateRuntime.GetGate(endpoint.BaseUrl, endpoint.ProductId)`（第 285 行）拿同一 gate；keyring 客户端使用 `license.BaseUrl`（第 314-316 行）。
- 下载客户端改为 `CloudGateRuntime.CreateApiClient(license)`（第 326 行），不再用独立 endpoint 新建 `CloudApiClient`。
- `_busy` / `_updateBusy` 仍保留为 UI 状态，但互斥权威是 `ModuleOperationCoordinator`；测试证明同一进程内只有一个入口能进入。

### 1.5 自动重定向

`clients/cdr/src/Cloud/CloudApiClient.cs`：

- `DownloadArtifact` 的 `HttpWebRequest` 设置 `AllowAutoRedirect = false`（第 581-582 行）。
- 通用 `Execute` 同样设置（第 644-645 行），覆盖所有带 Bearer token 的请求。

本项只做了源码修改和单元级验证，没有构造真实 3xx 响应；不能宣称“已验证重定向泄漏被阻止”。

### 1.6 取消更新口径

- 新增 `clients/cdr/src/AddonShell/Addons/UpdateConfirmationPolicy.cs`：只有 `MessageBoxResult.Yes` 返回 true（第 10-13 行）。
- `ModuleUpdateService.InstallAfterConfirmation` 在 `confirm(candidate)` 为 false 时直接返回 null，不调用 install 回调（`clients/cdr/src/Cloud/Modules/ModuleUpdateService.cs` 第 62-75 行）。
- `AddonEntry` 的取消注释已改为准确口径（第 304-307 行）：取消后不刷新 keyring、不下载/安装制品、不改 active/attempt；确认前已执行的 `ListModules`、日志、session 写入、legacy 清理、设备注册/账户访问不属于“模块状态无变化”的保证范围。
- `docs/archive/phase4/T4-06-final-acceptance-report.md` 的取消段落和 CloudGateRuntime 程序集边界已同步修正；旧报告保留历史 358 项记录，并明确标注不与本轮 383 项混用。

### 1.7 启动/更新原子互斥

新增 `clients/cdr/src/Cloud/Modules/ModuleOperationCoordinator.cs`：

- `ModuleOperationKind.None/Startup/Update`（第 5-10 行）。
- `TryEnter` 在同一个 `lock (Sync)` 内完成“检查当前状态 + 占用”，不是先检查再设置 `_updateBusy`（第 20-35 行）。
- `Exit` 校验当前 operation 后释放；错误 operation 抛异常（第 38-49 行）。
- 测试覆盖：Startup 与 Update 不能同时进入；16 线程并发只有一个赢家；错误 Exit 被拒绝。

边界：这是 Shell 进程内静态状态。Host 的独立宿主入口、真实 CorelDRAW 多进程/多 AppDomain、Host 与 Shell 加载不同 Cloud 程序集副本的情况没有证明；不能把它当作跨进程锁。

## 2. 15 类测试映射

新增 `clients/cdr/tests/Unit/Moyu.Cdr.Tests/EndpointConsistencyTests.cs`，共 25 个测试：

| 类别 | 覆盖测试 | 结果 |
| --- | --- | --- |
| 环境变量 BaseUrl 优先级 | `EnvironmentBaseUrlWinsOverUrlLegacyAndSettings`（第 100 行） | PASS |
| MOYU_CLOUD_URL 优先级 | `MoyuCloudUrlWinsWhenBaseUrlAndLegacyAreAbsent`（第 131 行） | PASS |
| settings 正常读取 | `SettingsAreUsedWhenNoEnvironmentOverrideExists`（第 159 行） | PASS |
| 两个安装根仅靠环境变量一致 | `OnlyMoyuCloudUrlMakesTwoInstallRootsResolveTheSameEndpoint`（第 181 行） | PASS |
| settings 缺失走 cloudConfig 回退 | `MissingSettingsUsesCloudConfigFallback`（第 206 行） | PASS |
| settings 存在但无 Cloud 段走默认且忽略回退 | `ExistingSettingsWithoutCloudSectionUsesDefaultsAndIgnoresCloudConfig`（第 226 行） | PASS |
| settings 损坏 fail-closed | `MalformedSettingsFailsClosedWithoutCloudConfigFallback`（第 248 行） | PASS |
| Cloud 段存在但缺 BaseUrl | `CloudSectionWithoutBaseUrlFailsClosed`（第 268 行） | PASS |
| HTTP loopback 与 HTTPS | `NonLoopbackHttpIsRejectedButLoopbackIsAllowed`、`HttpsApiPathIsPreserved`（第 292、316 行） | PASS |
| userinfo/query/fragment 拒绝 | `UserInfoQueryAndFragmentAreRejected`（第 305 行） | PASS |
| App 与模块版本路径同一 installRoot | `AppAndModuleVersionPathsResolveToTheSameInstallRoot`（第 328 行） | PASS |
| 默认与自定义安装根各自 settings | `DefaultAndCustomInstallRootsUseTheirOwnSettings`（第 355 行） | PASS |
| Host 先 / Shell 先共用 gate | `HostFirstThenShellReturnsSameGate`、`ShellFirstThenHostReturnsSameGate`（第 428、457 行） | PASS（同一程序集） |
| endpoint/productId 不一致拒绝、重复复用 | `SameEndpointAndProductReuseTheSameGate`、`EndpointMismatchIsRejected`、`ProductMismatchIsRejected`（第 486-515 行） | PASS |
| 初始化失败与 16 线程并发 | `InitializationFailureIsFailClosedAndDoesNotRetry`、`ConcurrentFirstInitializationCreatesExactlyOneGate`（第 518、535 行） | PASS |
| 下载客户端 BaseUrl | `DownloadClientUsesGateBaseUrlExactly`（第 557 行） | PASS |
| 启动/更新互斥原子性 | `StartupAndUpdateCannotBothEnter`、`ConcurrentEntryHasExactlyOneWinner`、`ExitWithWrongOperationIsRejected`（第 585-631 行） | PASS |
| MessageBoxResult 映射 | `OnlyYesConfirmsInstallation`（第 639 行） | PASS |

`Moyu.Cdr.Tests.csproj` 增加了 `Moyu.Cdr.AddonShell` 项目引用（第 28 行），使 Shell 策略类可测。

## 3. 回归证据

| 检查 | 结果 | 证据 |
| --- | --- | --- |
| Debug 构建 | 0 警告 / 0 错误 | `artifacts/tmp/t4-06-endpoint-debug-build3.log` |
| Debug 单测 | 383/383，0 失败、0 跳过，约 22 秒 | `artifacts/tmp/t4-06-endpoint-debug-tests.log` |
| Release 构建 | 0 警告 / 0 错误 | `artifacts/tmp/t4-06-endpoint-release-build.log` |
| Release 单测 | 383/383，0 失败、0 跳过，约 21 秒 | `artifacts/tmp/t4-06-endpoint-release-tests.log` |
| HostHarness Debug 六场景 | `MODULE_LOAD_SMOKE_SUITE PASSED` | `artifacts/tmp/t4-06-endpoint-hostharness-debug.log` |
| HostHarness Release 六场景 | `MODULE_LOAD_SMOKE_SUITE PASSED` | `artifacts/tmp/t4-06-endpoint-hostharness-release.log` |
| 首装冒烟 Debug | `passed=true` | `artifacts/tmp/t4-06-endpoint-bootstrap-debug.log`，根 `artifacts/tmp/t4-06-endpoint-bootstrap-debug-20261127`，报告 `report.json` |
| 首装冒烟 Release | `passed=true` | `artifacts/tmp/t4-06-endpoint-bootstrap-release.log`，根 `artifacts/tmp/t4-06-endpoint-bootstrap-release-20261127`，报告 `report.json` |
| `git diff --check` | 退出码 0，无空白错误 | `artifacts/tmp/t4-06-endpoint-git-diff-check.log`（仅 CRLF 换行提示） |

HostHarness 的 `tampered` / `unlisted` 场景输出 `MODULE_LOAD_SMOKE FAILED` 是预期拒绝，最终套件仍为 PASS；不能把它误读成真实宿主验收。

## 4. 契约校验：FAIL（既有漂移）

完整命令 `npm run test:contracts` 在 `node contracts/validate-cdr-cloud.mjs` 处失败：

- 实际活跃 CDR 调用 18 个，期望 17 个；多出 `GET /modules/keyring`。
- `contracts/cloud.v1.json` 已包含 `/modules/keyring`，但 `contracts/validate-cdr-cloud.mjs` 第 85-103 行的 `expectedCalls` 未包含它。
- `contracts/validate-platform-matrix.mjs` 另报 `client cloud operations not fully covered: 2`（34 !== 36）；缺失操作是 `GET /modules/keyring` 和 `GET /modules/download/{ticket}`，因为 `platform-sdk.v1.json` 没有对应 capability。
- 这两个失败来自现有 T4-06 keyring/download 端点与契约矩阵的历史未提交状态，不是本次 endpoint 一致性整改新增的调用；本次没有修改 `contracts/` 下任何文件。
- 其余契约检查通过：`validate-cloud`（37 operations / 34 paths / 62 schemas / 29 error codes / 22 fixtures）、`validate-entitlement-policy`、`generate-entitlement-policy-cs --check`、`validate-web-api`、`validate-admin-api`、`validate-admin-policy`、`validate`、`test-ui-capabilities`、`test-ui-behavior`、`test-adobe-cep`。日志：`artifacts/tmp/t4-06-endpoint-contracts.log`、`artifacts/tmp/t4-06-endpoint-contracts-rest.log`、`artifacts/tmp/t4-06-endpoint-contract-platform-matrix.log`。

因此“相关契约校验”不能报 PASS；如果技术负责人要求本轮同时修复，需另行确认是否把 keyring/download 纳入既有 T4-06 契约范围，本轮不擅自修改契约。

## 5. Git 状态与提交

- 开始时：`git status --short` 63 项，`git status --porcelain=v1 -uall` 66 项；证据 `artifacts/tmp/t4-06-endpoint-before-status.txt`。
- 结束时（含本报告文件）：`git status --short` 72 项，`git status --porcelain=v1 -uall` 75 项；HEAD 仍为 `09667d5fb51506c8bca6a50b2efeefbb2a9219c4`，分支仍为 `feat/user-web-base`。
- `git diff --stat` 为 39 个已跟踪文件、2161 行新增、434 行删除，但其中包含大量历史未提交 T4-06/T4-05 改动，不等于本整改的净变更。
- 证据：`artifacts/tmp/t4-06-endpoint-final-status.txt`、`...final-status-uall.txt`、`...final-diff-stat.txt`。
- 未执行 `commit`、`push`、`reset`、`clean`、`stash`、`rebase`、`merge`；没有删除或移动旧报告。
- 提交状态 BLOCKED：本次修改的 `AddonEntry.cs`、`CloudRuntime.cs`、`CloudApiClient.cs`、`ICloudAccessGate.cs`、`Moyu.Cdr.Tests.csproj` 等文件同时带有历史未提交改动，无法在不带回历史改动的情况下安全按 hunk 拆分；整文件提交会把历史 T4-06/T4-05 工作一起提交，因此停止提交并报告。需要在技术负责人给出拆分/提交边界后再提交。

## 6. 未解决风险与边界

1. **真实 Host/Shell 同程序集未证明**：单元测试只证明同一测试进程、同一 Cloud 程序集内的静态 gate 行为；真实 CorelDRAW 是否把 Host 和 Shell 的 `Moyu.Cdr.Cloud` 加载为同一实例，仍需隔离环境验证。
2. **真实 WPF MessageBox 交互未自动化**：`No/None/Cancel` 映射已测，但点否、关闭窗口、Escape 的系统级交互没有真实 UI 测试；报告只能标 PARTIAL。
3. **重定向防护没有真实 3xx 网络测试**：`AllowAutoRedirect=false` 是源码修改，未构造真实跨 origin 3xx 响应；不能宣称已验证凭据不泄漏。
4. **启动/更新协调器是进程内静态锁**：Host 独立入口、跨 AppDomain/跨进程、不同 Cloud 程序集副本均未证明；当前只证明 Shell 的启动/更新入口互斥。
5. **settings 缺失时的 Host/Shell 回退可能不一致**：Host 可以把 `cloudConfig` 作为 settings 不存在时的兼容回退，Shell 只调用 `CloudEndpointConfig.Resolve(installRoot)`；若 Host 用非默认 `cloudConfig` 初始化 gate，Shell 可能解析默认 endpoint 并触发身份不一致。真实安装是否会出现“settings 缺失 + 自定义 Host cloudConfig”仍需验证。
6. **自定义安装根/非标准布局**：`ModuleLayout` 只识别 `App` 和 `Addons\Moyu.Cdr\modules\<moduleId>\<version>`；其他宿主加载路径仍可能推导出不同根，gate 会 fail-closed，但是否可用未验证。
7. **`ModuleStartupGate` 防御纵深缺口未扩大修复**：`Prepare` 自身仍不 `MarkFailed`；公开 `InstalledModuleLoader.LoadFromTrust`、`ConfirmStartup`、解析器仍不检查 gate。既有生产 Shell 路径成立，但未来入口风险仍在。
8. **生产安全链仍未启用**：`clients/cdr/src/Cloud/Trust/root-keys.json` 仍为 `{}`，生产首装 fail-closed；生产签名未启用；安装包 stage 仍无 `Payload\module`；真实 HTTPS、设备票据、生产部署/迁移均未执行。
9. **下载与 ZIP 治理仍是既有实现**：`CloudApiClient.DownloadArtifact` 仍把下载内容读入内存；ZIP 只限制条目数/总解压大小，无单条目压缩比限制；不是本 endpoint 整改的改动范围。
10. **契约 FAIL 未修**：keyring/download 的 active call 与平台矩阵缺口仍在；本轮没有改契约，不能把完整 `test:contracts` 报成通过。

## 7. 结论与下一步

- 本轮 endpoint 一致性整改的核心实现与回归已完成：统一解析入口、Host/Shell/下载客户端共用 gate、gate 身份锁定、endpoint 规范化、重定向关闭、取消口径修正、Shell 启动/更新原子互斥、25 个新增测试、Debug/Release 383 单测、HostHarness 六场景和首装冒烟均通过。
- 但交付链仍未闭合：完整契约校验 FAIL（既有漂移），Git 提交 BLOCKED，真实 Host/Shell、真实 WPF 取消交互、真实 3xx 未验证，生产签名与真实 CorelDRAW 验收仍未执行。
- 建议技术负责人先决定：
  1. 是否批准把 keyring/download 的契约矩阵缺口作为既有 T4-06 范围另行修复；
  2. 给出历史未提交文件与本次改动的拆分/提交边界；
  3. 在隔离环境补真实 Host/Shell、真实 MessageBox、真实 3xx 与真实 CorelDRAW 验收。
- 本轮**不自行批准 T4-06 最终验收**，**不启动 T4-07**，**不启用生产签名**，**不操作真实 CorelDRAW**，**不 push**。
