# T4-06 第 3 步补充改动只读复核报告

- 复核日期：2026-11-27
- 复核性质：源码、调用链、已有证据的只读复核；未修改代码、测试、配置、数据库、契约或既有文档，未创建 Git 提交。
- 当前分支：`feat/user-web-base`
- 当前 HEAD：`09667d5fb51506c8bca6a50b2efeefbb2a9219c4`
- 工作区：复核开始时 62 项未提交改动/未跟踪文件；新增本复核报告后为 63 项；三个历史 T4-05 未跟踪报告仍在。
- 总体结论：**PARTIAL**。启动失败锁定的主体行为成立；云授权复用存在端点/产品身份不一致风险；取消场景的“模块状态零变化”成立，但报告中的“任何文件写入都没有”与源码不符。

## 1. 本轮实际改动文件清单

### 1.1 本轮第 3 步补充直接相关

| 文件 | 状态 | 本轮相关点 |
| --- | --- | --- |
| `clients/cdr/src/Cloud/Modules/ModuleStartupGate.cs` | 新增 | 进程级启动失败闩锁 |
| `clients/cdr/src/Cloud/Modules/ModuleBootstrapper.cs` | 未跟踪的新文件（本轮改锁定/恢复逻辑） | `Prepare` 闩锁检查；`RecordStartupFailure` 标记闩锁；旧版先验签再回退 |
| `clients/cdr/src/Cloud/CloudGateRuntime.cs` | 新增 | 共享 `ICloudAccessGate` 提供者 |
| `clients/cdr/src/Core/Composition/CloudRuntime.cs` | 修改 | 改为委托 `CloudGateRuntime` |
| `clients/cdr/src/Cloud/Moyu.Cdr.Cloud.csproj` | 修改 | `InternalsVisibleTo Moyu.Cdr.Core` |
| `clients/cdr/src/Cloud/Modules/ModuleUpdateService.cs` | 未跟踪的新文件（本轮改取消分支） | `InstallAfterConfirmation` 取消分支 |
| `clients/cdr/src/AddonShell/Addons/AddonEntry.cs` | 修改 | 启动闩锁、共享云门、更新确认协调 |
| `clients/cdr/src/Shared/ErrorCodes.cs` | 修改 | `MODULE_STARTUP_LOCKED_UNTIL_RESTART` |
| `clients/cdr/src/Shared/RuntimeStateMapper.cs` | 修改 | 启动锁定中文提示 |
| `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleBootstrapTests.cs` | 未跟踪的新测试文件 | 闩锁、锁定时 `Prepare`、模拟重启 |
| `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleUpdateServiceTests.cs` | 未跟踪的新测试文件 | 取消零 install、active 字节不变 |
| `docs/archive/phase4/T4-06-final-acceptance-report.md` | 修改 | 补充三项实现、358 项测试与证据路径 |

工作区另有前序 T4-06 和 T4-05 的未提交改动，不能把这些未提交项全部算作本轮新增；本节只列与本轮三个补充点直接相关的文件。

## 2. ModuleStartupGate 源码复核

### 2.1 关键源码位置

- `clients/cdr/src/Cloud/Modules/ModuleStartupGate.cs`
  - `MarkFailed`：第 12-20 行。首次写入 `_reason`，非空即锁定。
  - `IsLocked`：第 23-31 行。读取 `_reason`，有值即锁定。
  - `Reason`：第 34-42 行。保留首个失败原因。
  - `ResetForTests`：第 45-48 行。`internal`，只清空 `_reason`。
- `clients/cdr/src/Cloud/Modules/ModuleBootstrapper.cs`
  - `Prepare` 入口闩锁：第 82-90 行，锁定后直接抛 `MODULE_STARTUP_LOCKED_UNTIL_RESTART`。
  - `RecordStartupFailure`：第 209-217 行，先 `ModuleStartupGate.MarkFailed(reason)`；`result == null` 也先锁定再返回。
  - 旧版恢复：第 319-361 行，`RefreshKeyring`、`ModuleLoadGate.VerifyInstalledAssemblyWithTrust` 在写 `startup-failure.json`、切 active、清 attempt 之前执行。
- `clients/cdr/src/AddonShell/Addons/AddonEntry.cs`
  - 点击入口闩锁：第 136-147 行；锁定时写 `shell-startup-locked:<reason>` 后返回。
  - `try`/`catch`/`finally`：第 152-208 行；`catch` 先 `MarkFailed`，再按 `prepared` 和 `bootstrapper` 非空调用 `RecordStartupFailure`。
  - `Dispose`：第 64-77 行，只调用 `ModuleRuntimeGuard.ClearRunning()`，不触碰启动闩锁。

### 2.2 调用链

```text
CorelDRAW 加载 AddonShell
  -> OnEntryButtonClick
     -> ModuleStartupGate.IsLocked?  (AddonEntry.cs:142)
         -> 是：写 marker 后 return，不 CreateBootstrapper
         -> 否：CreateBootstrapper -> ModuleBootstrapper.Prepare
              -> ModuleStartupGate.IsLocked  (ModuleBootstrapper.cs:84)
              -> 首装 InstallFirst 或已有 active 验证
              -> 失败抛出
     -> catch
        -> ModuleStartupGate.MarkFailed  (AddonEntry.cs:197)
        -> prepared/bootstrapper 非空时 RecordStartupFailure
           -> MarkFailed + 写 startup-failure + ClearRunning
           -> attempt 保留
下一次点击
  -> ModuleStartupGate.IsLocked=true
  -> 直接 return，不读 attempt、不加载、不回退
CorelDRAW 进程重启
  -> 静态 _reason 随 AppDomain 重建清空
  -> Prepare 读取 attempt -> RecoverPrevious
     -> 先验证旧版目录和主程序集
     -> 验证通过后才写 failure、切 active、清 attempt
```

### 2.3 实际成立的部分

1. **进程生命周期内锁定成立**：`_reason` 是 `ModuleStartupGate` 的静态字段，`MarkFailed` 和 `IsLocked` 都经 `lock`。同一进程内再次点击时，`AddonEntry` 第 142 行和 `Prepare` 第 84 行都会拦住。
2. **`ClearRunning`、`Dispose` 不解锁成立**：`Dispose` 第 75 行只清运行态；`ModuleRuntimeGuard.ClearRunning()` 也没有调用 `ModuleStartupGate.ResetForTests()`。搜索生产源码，`ResetForTests` 只出现在测试和 HostHarness 中。
3. **锁定后不读 attempt、不加载、不回退成立**：`Prepare` 的闩锁判断在 `installRoot` 解析、`ReadAttempt` 和 `RecoverPrevious` 之前；`AddonEntry` 的闩锁判断也在创建 bootstrapper 之前。
4. **首装/已安装失败会锁定成立**：Shell 的 `try` 覆盖 `GetInstallRoot`、`CreateBootstrapper`、`Prepare`、`LoadFromTrust`、`ShowFromExternal`、等待 Ready 和 `ConfirmStartup`；这些路径抛出后都会进入第 195 行的 `catch`。
5. **`RecordStartupFailure(null, ...)` 会锁定成立**：第 211 行在判空之前执行，避免“没有 prepared 对象就没有闩锁”的漏洞。

### 2.4 发现的问题

**P2：闩锁不是 `Prepare` 内部自证，仍依赖调用方补记。**
`ModuleBootstrapper.Prepare` 第 82-91 行在内部失败时只抛出异常，本身不执行 `MarkFailed`；真正锁定当前进程的是 `AddonEntry` 的 `catch` 或调用方显式调用 `RecordStartupFailure`。当前生产代码只有 Shell 一个 `Prepare` 调用点，所以现行路径成立；但 `ModuleBootstrapper` 是公开类，未来新增任何调用方时，只要忘记 catch 后 MarkFailed，就会绕过锁定。这是防御纵深缺口，不是当前 Shell 路径的现网漏洞。

**P2：`ConfirmStartup`、`InstalledModuleLoader.LoadFromTrust` 和解析器回调没有闩锁检查。**
`ConfirmStartup` 不检查 `ModuleStartupGate.IsLocked`；`InstalledModuleLoader.LoadFromTrust` 是公开静态方法，解析器回调也会在 `AssemblyResolve` 时直接加载。当前生产调用链由 Shell 在闩锁前拦住，没有发现第二个生产 `Prepare`/加载入口；但这些公开入口自身不拒绝锁定状态，属于“当前无入口、未来可绕过”的边界。

**P2：静态字段只在同一 AppDomain 内保证“进程生命周期”。**
代码无法区分“同一进程内重新加载 AppDomain”和“真正的进程重启”。如果 CorelDRAW 以新的 AppDomain 重新加载 AddonShell，静态 `_reason` 会清空，而不需要重启整个进程。当前没有真实 CorelDRAW 加载模型证据，报告中“只有进程重启才解除”应写成“按当前同一 AppDomain 加载模型成立，真实宿主未验证”。

## 3. CloudGateRuntime 源码复核

### 3.1 关键源码位置

- `clients/cdr/src/Cloud/CloudGateRuntime.cs`
  - 静态 `_gate`、`_initialized`、`Sync`：第 12-14 行。
  - `GetGate`：第 16-58 行；只在 `_initialized == false` 时构造一次 `CloudLicenseService`，之后直接返回 `_gate`。
  - 构造异常：第 51-56 行，`_gate=null`，`_initialized` 已为 true，后续调用不会重试。
  - `ResetForTests`：第 62-68 行，`internal`。
- `clients/cdr/src/Core/Composition/CloudRuntime.cs`
  - `GetGate` 解析 `MOYU_CLOUD_BASE_URL`/`DESIGNSTUDIO_CLOUD_BASE_URL`/`cloudConfig.BaseUrl`，再委托 `CloudGateRuntime.GetGate`：第 15-38 行。
- `clients/cdr/src/Cloud/Modules/ModuleKeyringRefreshService.cs`
  - `CloudEndpointConfig.Resolve`：第 38-64 行；还支持 `MOYU_CLOUD_URL` 和安装根 `Config\settings.json`。
- `clients/cdr/src/AddonShell/Addons/AddonEntry.cs`
  - 更新入口取共享门：第 259-267 行。
  - 更新下载使用独立的 `new CloudApiClient(endpoint)`：第 300-302 行。

### 3.2 调用链

```text
宿主 Host
  -> PluginLifecycleManager.Start  (第 97 行)
     -> CloudRuntime.GetGate(logger, _config.Cloud)
        -> CloudGateRuntime.GetGate(baseUrl, productId, ...)
           -> 首次：new CloudLicenseService
           -> 后续：返回同一个 _gate

Shell 检查更新
  -> OnCheckUpdateMenuClick
     -> CloudGateRuntime.GetGate(endpoint)  (第 262 行)
        -> 同一静态 _gate
     -> license.ListModules()              (第 268 行)
     -> FindUpdate
     -> MessageBox
     -> InstallAfterConfirmation
        -> 确认后才 refresh keyring、new CloudApiClient、DownloadAndInstall
```

### 3.3 实际成立的部分

1. **单一静态实例的代码结构成立**：同一已加载的 `Moyu.Cdr.Cloud` 程序集内，`GetGate` 只在 `_initialized == false` 时调用 `new CloudLicenseService`，并用 `lock` 串行化首次初始化；不会因为并发调用构造两个实例。
2. **生产源码没有第二个 `new CloudLicenseService`**：源码搜索只命中 `CloudGateRuntime.cs:45`；Shell 已不再自行创建授权服务。
3. **初始化失败明确拒绝更新成立**：Shell 在 `license == null` 时抛出“云授权入口未初始化”，进入更新错误分支；不会绕过授权门继续下载。
4. **同进程内的 Host 与 Shell 使用同一静态字段成立（前提是同一个 Cloud 程序集实例）**：`CloudRuntime` 已委托，`AddonShell` 已直接调用 `CloudGateRuntime`。

### 3.4 发现的问题

**P1：端点/产品身份没有一致性校验，首个调用者决定全部后续调用。**
`CloudGateRuntime.GetGate` 第 25-58 行首次成功后，后续传入的 `baseUrl`、`productId` 全部被忽略，也不校验“请求的端点/产品是否与已有 `_gate` 一致”。同时：

- `CloudRuntime` 第 17-26 行只读 `MOYU_CLOUD_BASE_URL`/旧变量/配置，不读 `MOYU_CLOUD_URL`；
- `CloudEndpointConfig` 第 40-45 行却支持 `MOYU_CLOUD_URL`；
- Shell 第 302 行又用自己解析的 `endpoint` 新建 `CloudApiClient`，而不是使用已有 gate 的 `BaseUrl`。

因此只设置 `MOYU_CLOUD_URL`，或 Host/Shell 读到不同 `Config\settings.json` 时，可能出现“会话/设备来自 A 端点，下载客户端指向 B 端点”的情况。极端情况下会把 A 端点的 bearer token 发给 B 端点，至少会导致更新鉴权失败或查错租户。报告中的“同一 gate、同一会话、同一设备”只对 gate 本身成立，不包含 Shell 下载客户端的端点一致性。

**P1/P2：产品 ID 也可能被首个调用者固定。**
Shell 第 262 行调用 `GetGate(endpoint)` 没有传产品 ID，`CloudGateRuntime` 使用默认 `prod_moyu`；Host 第 97 行会传 `cloudConfig.ProductId`。如果 Shell 先初始化，Host 后续配置中的产品 ID 会被忽略；如果产品 ID 不是 `prod_moyu`，两个入口的授权身份就不一致。当前默认配置大概率相同，但源码没有检查和测试。

**P2：同一 Assembly 实例是隐含前提，未验证。**
`CloudGateRuntime` 的静态字段属于 `Moyu.Cdr.Cloud` 程序集。Shell 从 `App\Moyu.Cdr.Cloud.dll` 加载，Host 从模块版本目录加载；如果 Host 从模块目录解析到另一份同身份/不同版本的 `Moyu.Cdr.Cloud.dll`，就会有两个静态字段和两个 gate，重复创建会话/设备。现有临时安装没有加载 Host，HostHarness 也不是真实 CorelDRAW 的模块加载模型；没有测试断言 Shell 与 Host 拿到同一个 gate 实例。

**P2：首次初始化异常后本进程不再重试。**
第 25-27 行先把 `_initialized` 设为 true，第 51-55 行构造失败后 `_gate=null`；之后调用直接返回 null，直到重启。对更新入口是明确拒绝，不是绕过；但如果失败是临时的文件/会话读取问题，用户只能重启，错误恢复能力有限。

**P2：没有针对 `CloudGateRuntime` 的单测。**
测试目录中没有对 `CloudRuntime.GetGate` 与 `CloudGateRuntime.GetGate` 返回同一实例的断言，也没有端点/产品不一致、首次初始化失败、并发初始化测试。报告只能证明“源码设计上委托”，不能证明跨 Host/Shell 实际共享。

### 3.5 尚未通过真实 HTTPS、设备票据验证的部分

- 没有建立真实云端会话，没有验证真实 HTTPS。
- 没有验证设备票据、设备注册、吊销状态在两个入口之间共享。
- 没有验证 CorelDRAW 重启后的会话恢复。
- 没有验证 Host 与 Shell 的 `Moyu.Cdr.Cloud.dll` 是否为同一个程序集实例。

## 4. 更新取消零副作用复核

### 4.1 关键源码位置

- `clients/cdr/src/Cloud/Modules/ModuleUpdateService.cs`
  - `InstallAfterConfirmation`：第 60-76 行；`confirm(candidate)` 为 false 时第 71 行直接返回 `null`，第 72 行之后才检查/调用 `install`。
- `clients/cdr/src/AddonShell/Addons/AddonEntry.cs`
  - 确认框：第 283-288 行，只有 `MessageBoxResult.Yes` 才令 `confirmed=true`。
  - 确认后构造 refresh/cache/accessToken：第 289-293 行；`Refresh` 只在第 300 行 install 回调内执行。
  - `new CloudApiClient(endpoint)` 和 `DownloadAndInstall`：第 301-308 行，只在 install 回调内执行。
  - 取消返回：第 310-313 行，写 `shell-update-cancelled:<version>` 后返回。
- `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleUpdateServiceTests.cs`
  - `CancelConfirmationDoesNotDownloadOrChangeModuleState`：第 52-103 行。

### 4.2 分阶段区分

| 阶段 | 取消前是否发生 | 证据 / 说明 |
| --- | --- | --- |
| 查询云端模块列表 | **是** | Shell 第 268 行 `license.ListModules()`；这是确认前的网络请求。`CloudLicenseService.ListModules` 第 323-336 行会 `RequireSession`、`EnsureFreshAccessToken`，无 License 时 `EnsureAccountAccess`，并可能 `_sessionStore.Save(_state)` 第 334 行。 |
| 初始化共享 gate | **是（首次调用时）** | `CloudGateRuntime.GetGate` 第 45 行构造 `CloudLicenseService`；构造函数第 51 行 `ClearLegacyOfflineData()`，第 542-564 行可能删除旧 `offline-grant.dat`。 |
| 刷新 keyring | **否** | `refresh` 对象第 289-291 行只构造；真正 `refresh.Refresh` 在第 300 行 install 回调。 |
| 创建下载客户端 | **否** | `new CloudApiClient(endpoint)` 第 301 行在 install 回调内。 |
| 下载制品 | **否** | `DownloadAndInstall` 第 303 行在 install 回调内；取消时第 71 行已返回。 |
| 安装制品 / 写 active / 写 attempt | **否** | 同一 install 回调未执行；`ModuleUpdateServiceTests` 断言 install 调用 0 次、active 字节不变、无新版本目录、无 attempt。 |
| 写 Shell 日志 | **是** | `OnCheckUpdateMenuClick` 第 244 行 `shell-update-check`、第 312 行 `shell-update-cancelled`；`WriteMarker` 第 397-416 行会写 `%LOCALAPPDATA%\Moyu.Cdr\Logs\coreldraw-addon-shell.log`。 |

### 4.3 实际成立的部分

1. **确认框关闭/点“否”/Escape 不会进入安装成立**：只有 `MessageBoxResult.Yes` 映射为 true；关闭或取消返回非 Yes。
2. **取消时零 keyring 刷新、零制品下载、零安装成立**：这三项都在 install 回调内，`InstallAfterConfirmation` 第 71 行在回调之前返回 null。
3. **模块状态保持原样成立（服务层证据）**：取消测试第 96-102 行断言 install 回调 0 次、`active.json` 字节完全一致、active 版本仍为 1.0.0、无 attempt、无 1.1.0 版本目录。
4. **确认回调重复触发风险当前路径成立**：Shell 只弹一次 MessageBox，闭包捕获常量 `confirmed`；服务层只调用一次 `confirm`。`_updateBusy` 在 `OnCheckUpdateMenuClick` 开头拦截重复右键。

### 4.4 发现的问题

**P1（报告表述）：不能写“取消前后没有任何文件写入”。**
报告第 142 行写“用户取消时……不产生 keyring 刷新、下载或任何文件写入”。这与源码不符：

- 第 244 行 `shell-update-check` 和第 312 行 `shell-update-cancelled` 都会写 Shell 日志；
- `ListModules` 在确认前已经执行，且 `_sessionStore.Save` 可能写 session；
- 首次 `CloudGateRuntime` 初始化可能删除 legacy offline 文件；
- 如果无 License，`ListModules` 还可能触发 `EnsureAccountAccess`，产生设备注册/会话文件变化。

正确表述应是：**取消后不会刷新 keyring、不会下载/安装模块制品、不会改变模块 active/attempt；但确认前已经发生模块列表查询，且可能有会话/日志等非模块文件变化。**

**P2：取消测试只覆盖服务协调层，不覆盖 UI 确认框、关闭窗口、Escape、`ListModules` 前置网络/会话写入。**
`CancelConfirmationDoesNotDownloadOrChangeModuleState` 直接调用 `InstallAfterConfirmation`；没有驱动 WPF `MessageBox`，也没有断言取消前后的 session/log 文件。它不能证明 UI 关闭路径和“非模块文件零变化”。

**P2：更新与启动并发没有被 UI 状态机完全隔离。**
`OnEntryButtonClick` 只检查 `_disposed`、`_busy`、`_hostReady`，不检查 `_updateBusy`；`OnCheckUpdateMenuClick` 检查 `_busy`/`_updateBusy`。在“已有 active 但本次 Host 尚未 Ready”的窗口里，右键更新和左键启动可以并发，二者都可能读写 active/attempt。当前没有发现会造成越权加载，但存在状态竞态，未被测试覆盖。

## 5. 测试证据与实际覆盖范围

### 5.1 证据存在性

| 证据 | 核对结果 |
| --- | --- |
| Debug 构建 0 警告 / 0 错误 | 日志 `artifacts/tmp/t4-06-step3-supplement3-debug-build.log` 尾部为“0 个警告 / 0 个错误”。 |
| Debug 单测 358 | 日志 `...supplement3-debug-tests.log` 为 358/358 通过；时间 2026-11-27 18:54:29。 |
| Release 构建 0 警告 / 0 错误 | 日志 `...supplement3-release-build.log` 尾部为“0 个警告 / 0 个错误”。 |
| Release 单测 358 | 日志 `...supplement3-release-tests.log` 为 358/358 通过；时间 18:55:05。 |
| HostHarness 六场景 | Debug/Release 日志均以 `MODULE_LOAD_SMOKE_SUITE PASSED` 结束。 |
| 首装冒烟 | Debug/Release `report.json` 均为 `passed:true`。 |
| 取消测试 | `ModuleUpdateServiceTests.cs:52-103` 存在；断言 install 0 次、active 字节不变、无新版本目录、无 attempt。 |
| 安装布局 | `install-manifest.json` 的 `AddonsDirectory`、`ModuleDirectory`、`TrustDirectory`、`ShellAssembly` 均指向 `App` 外布局。 |
| Git 状态 | HEAD `09667d5`；复核开始时工作区 62 项，新增本报告后 63 项；`git diff --check` 无空白错误，仅有 CRLF 提示。 |

### 5.2 覆盖缺口

- **没有独立重跑**：本轮是只读复核，358 项单测和 HostHarness 结果来自已有日志，不是我在当前会话重新执行；日志内容与源码时间顺序相符，但不能等同于独立复现。报告中“358 全部通过”应标注为**报告声明 + 日志证据，未独立重跑**。
- **没有真实 CorelDRAW**：没有真实右键点击、MessageBox、CorelDRAW 重启、真实 Host 面板可见性验证。
- **没有真实 HTTPS/设备票据**：没有真实云端会话、设备注册、票据和跨进程身份恢复。
- **没有 CloudGateRuntime 单元测试**：没有 Host/Shell 同实例、端点/产品一致性、首次初始化失败测试。
- **没有启动失败到闩锁的完整集成测试**：`ModuleBootstrapTests` 是手工 `MarkFailed` 后验证 `Prepare`，没有驱动 Shell 的 catch 路径或 Host 未 Ready 路径。
- **没有取消 UI 测试**：只有 `InstallAfterConfirmation` 服务层测试，没有 WPF 关闭/ Escape / `ListModules` 前置网络测试。

## 6. 报告与源码不一致 / 表述过宽

1. **报告“取消不产生任何文件写入”不成立**：见 4.4；日志和 session 写入存在，模块 active/attempt 未变。
2. **报告“进程级唯一”缺少程序集边界**：静态字段只在同一个已加载 `Moyu.Cdr.Cloud` 程序集内唯一；Host 从模块目录加载时是否复用 Shell 的 Cloud 程序集，没有证据。
3. **报告“所有启动失败路径都会锁定”应加限定**：Shell 现行 catch 路径成立；`ModuleBootstrapper.Prepare` 自身不会 MarkFailed，其他公开加载入口也不检查闩锁。
4. **报告“只有进程重启才解除”应加 AppDomain 限定**：当前代码只能保证同一 AppDomain 内；真实 CorelDRAW 是否在同一 AppDomain 重新加载未验证。
5. **报告“同一 gate、同一会话、同一设备”不覆盖下载客户端端点**：Shell 第 302 行仍使用独立解析的 `endpoint` 新建 `CloudApiClient`，没有校验其等于 gate 的 `BaseUrl`。
6. **报告 358 项测试有日志，但未独立重跑**：应标注证据来源，不应把已有日志说成本轮独立复现。

## 7. 报告已披露风险的逐项确认

| 风险 | 当前是否存在 | 证据 |
| --- | --- | --- |
| AddonShell/Cloud 在模块门禁前加载，安装目录默认可写，无 Authenticode/安装器签名保护 | **仍存在** | Shell 从 `App\Moyu.Cdr.AddonShell.dll` 加载，`Install-Moyu.Cdr.ps1` 默认 `%LOCALAPPDATA%\Moyu.Cdr`；未见 Authenticode 校验。 |
| 生产根公钥为空，生产首装 fail-closed | **仍存在** | `clients/cdr/src/Cloud/Trust/root-keys.json` 内容为 `{}`。 |
| 下载器内存下载，无流式写入/有界资源 | **仍存在** | `ModuleDownloader.Download` 调用 `CloudApiClient.DownloadArtifact` 返回 `byte[]`；安装器再用 `MemoryStream` 读 zip。 |
| ZIP 无单条目压缩比限制 | **仍存在** | `ModuleInstaller.ValidateZip` 第 149-176 行只校验条目数、路径和总解压大小，未校验单条目压缩比。 |
| 随包 Manifest 旧 key 无法自动换发新清单 | **仍存在** | `ModuleBootstrapper.InstallFirst` 只读取 bootstrap manifest，未重新签发；旧 key 不在 keyring 时直接验签失败。 |
| 下载验签错误对外口径未统一 | **仍存在** | `ModuleDownloader` 抛 `ModuleTrustException`，未见统一 404 映射修改。 |
| 真实 CorelDRAW 点击、确认框、重启交互未验证 | **仍存在** | 本轮未操作 PID 38352；HostHarness 不是 CorelDRAW，也没有真实 WPF MessageBox 测试。 |

补充发现（不改变上述风险口径）：最终临时安装目录 `Addons\Moyu.Cdr` 没有首装载荷；`Install-Moyu.Cdr.ps1` 第 316-321 行在缺少 `Payload\module` 时会静默跳过复制。当前包只能证明布局和 Shell 根，不证明从安装包完成首装；该点属于报告已披露的“首装载荷签名打包未落地”范围。

## 8. 问题分级

### P0

- 未发现需要立即阻断的 P0；生产签名未启用，生产根为空，默认 fail-closed。

### P1

1. **Cloud 端点/产品身份可能不一致**：`CloudGateRuntime` 首个调用者固定 gate 的 `baseUrl/productId`，Shell 下载客户端另行解析 endpoint；`MOYU_CLOUD_URL` 只在 `CloudEndpointConfig` 支持。可能把 token 发往不同端点或使用错误产品。
2. **取消报告过度声明**：取消后模块状态不变成立，但取消前已执行 `ListModules`，且取消路径会写 Shell 日志、可能写 session/删除 legacy 文件；“任何文件写入都没有”不成立。

### P2

1. 启动闩锁依赖 Shell catch 或调用方 `RecordStartupFailure`，`Prepare` 自身不 MarkFailed；公开加载入口不检查闩锁。
2. 静态闩锁/静态 gate 只在同一 AppDomain/同一 Cloud 程序集实例内成立；未验证真实 CorelDRAW 模块加载模型。
3. `CloudGateRuntime` 没有端点/产品一致性测试、同实例测试、首次初始化失败/并发测试。
4. 取消测试只覆盖服务协调层，不覆盖 UI 关闭、Escape、`ListModules` 前置网络/session 写入。
5. 更新与启动之间没有完全的 UI 状态互斥；已有 active 但 Host 未 Ready 时可能并发读写 active/attempt。
6. 首次 `CloudGateRuntime` 初始化失败后本进程不重试，只能重启；这是拒绝服务式恢复，不是绕过。
7. 最终安装包未包含首装载荷，安装器在缺 `Payload\module` 时静默跳过；不能把临时安装验收当成首装闭环。

## 9. 结论与建议

### 9.1 对三项补充的结论

| 补充项 | 结论 | 理由 |
| --- | --- | --- |
| 启动失败锁定 | **PASS（带 P2 防御纵深缺口）** | 当前 Shell 生产路径的失败都会进入 catch 并 MarkFailed；锁定/清除运行/重启模拟测试成立；`Prepare` 自身不 MarkFailed、公开加载入口不检查闩锁，属于未来入口风险。 |
| 检查更新复用云授权入口 | **PARTIAL** | 同一 Cloud 程序集内的静态 gate 结构成立，Host/Shell 都委托；但端点/产品可能首个调用者固定，Shell 下载客户端另行解析 endpoint，缺少同实例和身份一致性测试。 |
| 取消零下载/模块状态不变 | **PASS（功能）/ PARTIAL（证据与报告）** | 服务层确证零 keyring 刷新、零下载、零安装，active 字节不变、无新版本目录/attempt；但取消前有 `ListModules` 网络请求和日志/session 写入，报告“任何文件写入都没有”不成立。 |

**本轮补充整体：PARTIAL。**

### 9.2 对 T4-06 整体验收的建议

- 不建议在本轮复核后批准 T4-06 最终验收，也不建议批准 T4-07。
- 复验前至少处理：
  1. 统一 `CloudGateRuntime` 与 `CloudEndpointConfig` 的端点和产品解析，并在已有 gate 上校验请求的 baseUrl/product；Shell 下载客户端复用 gate 的 `BaseUrl`；
  2. 修正验收报告“取消无任何文件写入”的表述，明确“模块制品/active/attempt 零变化”与“确认前 ListModules、日志/session 可能变化”的边界；
  3. 补充 Host/Shell 同 gate 实例、端点/产品一致性、首次初始化失败测试；
  4. 补充真实 CorelDRAW 或隔离宿主的启动失败闩锁、取消 MessageBox 关闭/Escape 测试。
- 即使上述完成，真实 HTTPS、设备票据、真实 CorelDRAW 点击/重启交互仍需另行授权的隔离验收；当前只能维持“整改第 1、2、3 步完成、整体验收未通过”。
