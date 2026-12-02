# T4-06 最终验收报告：模块真实签名与验签

- 日期：2026-11-27
- 实施依据：`docs/archive/phase4/T4-06-architecture-review.md`（2026-11-27 最终批准版）
- 结论：**技术负责人复核未通过，T4-06 进入整改；当前已完成整改第 1、2、3 步及第 3 步的启动闩锁、云授权复用、取消零下载三项补充，358 项单测与 Debug/Release 隔离冒烟全部通过，状态“已交付、待复验”；生产签名仍禁用，不批准 T4-07。**

> 2026-11-27 endpoint 一致性整改另行执行了 383 项全量单测、HostHarness 与首装冒烟，见 `docs/archive/phase4/T4-06-endpoint-consistency-remediation-report.md`；本文第 3 步“验证结果”保留 358 项历史记录，不与新回归混用。

## 1. 阶段与提交

| 阶段 | 内容 | 提交 |
| --- | --- | --- |
| 0 | 基础设施核实、共享测试向量、报告审批状态 | `eda60ce` |
| 1 | Manifest/keyring canonicalizer、跨语言验签 | `abd908d` |
| 2 | 服务端发布验签、制品 hash/大小复算 | `e0f0cd0` |
| 3 | 发布元信息、keyring、下载票据与二次鉴权 | `49b12b8` |
| 4 | CDR 下载/验签/受控安装/加载门禁 | `0f36dbe` |
| 5 | 离线新鲜度、时钟回拨、吊销、缓存门禁 | `5672d19` |
| 6 | 全量回归与最终验收 | 本报告随最终提交 |

分支：`feat/user-web-base`；未 push、未 merge/rebase/reset/clean/stash；3 个未跟踪 T4-05 报告原样保留。
本轮第 3 步补充改动仍未提交，HEAD 为 `09667d5`；`git diff --check` 无空白错误（仅有工作区 CRLF 换行提示），工作区共 62 项改动/新增。

## 2. 强制安全门禁核对

| 门禁 | 状态 | 证据 |
| --- | --- | --- |
| 生产私钥不进 Git/DB/宝塔/业务服务器/客户端/普通 env | 通过 | 仓库只有公钥 fixture；私钥仅测试运行时生成，未落盘 |
| D-04/D-05 未确认前不生成生产密钥 | 通过 | 未生成、未启用；部署 env 未接入 |
| 开发/测试仅临时密钥或 CI Secret | 通过 | 测试每次生成临时 RSA 密钥 |
| Node/C# 共享固定向量，逐字节 canonical，双向验签 | 通过 | `tests/fixtures/module-signature-v1.json`；Manifest 368 bytes、keyring 812 bytes |
| SIG-26～SIG-28 时钟回拨/缓存异常 | 通过 | C# 缓存测试：回拨 10 分钟、损坏缓存、7/30 天边界 |
| SIG-29～SIG-30 权益防枚举/下载二次鉴权 | 通过 | 服务端 P0 测试、票据测试、下载重校验测试 |
| 下载票据不退化为匿名永久地址 | 通过 | HS256 120 秒票据，绑定 user/device/module/host/version/release/hash/size；下载再校验 |
| 可变目录模块必须过安装前验证门禁 | 通过（第 2 步整改） | `ModuleLoadGate` 从已验签 `package.zip` 重建文件索引；主 DLL、同目录所有 DLL 和 `AssemblyResolve` 候选均先核对 |
| 生产根公钥不来自模块可写目录 | 通过（第 2 步整改，生产 fail-closed） | `ModuleRootTrust` 只读 `Moyu.Cdr.Cloud` 内置资源；Release 生产程序集不含任意 root 文件入口，测试临时 root 只在 `tests/Support`；内置根当前为空，缺根明确拒绝 |
| `install-record.json` 不作为 DLL 信任源 | 通过（第 2 步整改） | 门禁只核对安装状态（module/version/文件清单）；DLL 预期 hash 与大小只来自 package 索引 |
| CDR COM/VGCore 宿主线程约束 | 未触发 | 本阶段未启动 CorelDRAW；沿用既有宿主线程模型 |
| 不假设 `Assembly.LoadFrom` 可卸载 | 通过 | 运行中模块切换返回 `MODULE_INSTALL_REQUIRES_HOST_RESTART`，安排宿主重启 |

## 3. 阶段 6 当时全量结果（整改前快照）

```powershell
npm --prefix server run build
npm --prefix server test -- --runInBand
node contracts\validate-cloud.mjs
node contracts\validate-admin-api.mjs
dotnet build clients\cdr\Moyu.Cdr.sln -v:minimal
dotnet test clients\cdr\tests\Unit\Moyu.Cdr.Tests\Moyu.Cdr.Tests.csproj -v:minimal
```

- 服务端构建：通过。
- 服务端单测：13 套件 / 67 用例全部通过。
- `cloud.v1` 契约：37 operations、34 paths、62 schemas 通过。
- `admin-api.v1` 契约：51 paths、58 operations、54 protected 通过。
- CDR 解决方案构建：0 警告 / 0 错误。
- C# 单测：330 / 330 通过。
- 未执行真实 PostgreSQL 迁移、真实 HTTPS 下载、真实 CorelDRAW 宿主验证；均无生产/桌面主窗口操作。

## 4. 整改第 1 步：后台发布（2026-11-27）

- Admin 发布表单、`AdminModuleReleaseInput`、页面提示和 E2E 已统一为 `artifactRef + manifestJson`。
- Admin 响应契约补齐 `manifestJson/manifestHash/signatureAlgorithm/verificationStatus/verifiedAt/verifiedBy/keyringVersion/artifactKey/artifactContentType/signedAt`，并允许 `downloadUrl` 为 `null`。
- Admin E2E 用发布成功响应逐项核对契约；同时直接查 `ModuleRelease` 和 published 列表，确认被拒的 2.1.0 没有留下记录。
- 修复 `ModuleArtifactStore` 未注册到 Nest 模块的运行时依赖缺陷。
- 仅在 `moyu_test` 应用 `20261127093000_t4_06_module_release_verification` 迁移，未连接生产库。
- 验证：Admin 页面 27/27、Admin E2E 31/31、服务端单测 67/67、服务端构建、Admin 构建、两套契约校验全部通过。
- 未提交、未推送；生产签名仍禁用。

## 5. 整改第 2 步：CDR 加载检查（2026-11-27）

- 新增 `ModulePackageIndex`：从已验签 `package.zip` 重新解析每个文件的相对路径、SHA-256 和大小，拒绝重复路径、`..`、绝对路径、盘符、空段、歧义 `./`、条目/总量超限。
- `ModuleLoadGate` 改为从 `package.zip` 取每个 DLL 的预期校验值，不再使用 `install-record.json` 里的 hash；`install-record.json` 只核对 module/version 和文件清单是否属于签名包。
- 主 DLL 加载前，门禁先核对主 DLL 同目录下的所有 DLL。这样 `.NET` 正常查找自动探测到的依赖也已在签名包内；`AssemblyResolve` 的每个候选同样先过门禁，并在拒绝时返回 `null`。
- `ModuleInstaller` 解压时逐文件与 package 索引交叉核对，写入安装记录的文件清单和 hash 只作为运维核对材料；加载时仍重新从 `package.zip` 计算。
- 新增 `ModuleRootTrust`，生产根公钥只从 `Moyu.Cdr.Cloud` 的嵌入资源 `Moyu.Cdr.Cloud.Trust.root-keys.json` 读取；空根或缺失根抛 `MODULE_ROOT_KEYS_UNAVAILABLE`。内置资源当前为 `{}`，在 D-04/D-05 审批前生产构建会明确 fail-closed。
- `ModuleTrustStore` 只保留生产入口 `LoadFromProductionRoots`；Release 生产程序集不再包含 `LoadFromFiles`、`rootKeysPath` 或 `ForTesting` 这类临时根入口。测试和 HostHarness 需要的临时信任在 `tests/Support/ModuleTestSupport.cs` 中独立实现：先用临时根验证 keyring 根签名，再通过测试程序集内的私有构造器取得真实 `ModuleTrustStore`；该文件不参与 Cloud 生产项目编译。
- `ModuleKeyringCache` 只保留使用内置根的生产重载；Release 不再有“传入 root 文件路径”的重载。缓存新鲜度/回拨测试通过测试专用 support 反射调用同一私有核心方法，不把临时根入口带回生产程序集。
- `AddonEntry` 生产调用改为无 root 文件参数的重载，`AssemblyResolve` 改为过同一 package 门禁；不再向门禁传 `Trust\root-keys.json`。
- 新增 `InstalledModuleLoader`，把“门禁核对 -> `Assembly.LoadFrom`”和 `AssemblyResolve` 注册逻辑收成共享实现；`AddonEntry` 用生产缓存 trust，HostHarness 用测试 trust，但进入同一段门禁和加载代码。
- `HostHarness` 的 `--module-load-smoke` 不再仅 Debug 编译，Debug/Release 都可运行；新增 `--prepare-module-smoke`，用真实 RSA-PSS、真实 ZIP 和真实 `ModuleInstaller` 生成测试包。
- 新增两个真实程序集 fixture：`Moyu.Cdr.Smoke.Main` 和 `Moyu.Cdr.Smoke.Ancillary`。主 DLL 的 `RunNormal` 直接调用附属 DLL；`RunByLoad` 只按程序集名 `Assembly.Load`，由 CLR 触发 `AssemblyResolve`。两种模式均在独立 HostHarness 进程中由主 DLL 自己触发附属 DLL，而不是测试代码分别显式加载。
- `Moyu.Cdr.Tests.csproj` 不再在非 Debug 配置排除 `ModuleInstallerGateTests.cs`；Release 恢复运行全部 337 个单测，生产程序集仍不含临时根入口。
- 新增 `clients/cdr/tests/HostHarness/run-module-load-smoke.ps1`，固定生成并验证六种场景：正常查找合法、解析器合法、正常查找篡改、解析器篡改、解析器未签、正常查找未签。

### 验证结果

```powershell
dotnet build clients\cdr\Moyu.Cdr.sln -c Debug
dotnet build clients\cdr\Moyu.Cdr.sln -c Release
dotnet test clients\cdr\tests\Unit\Moyu.Cdr.Tests\Moyu.Cdr.Tests.csproj -c Debug --no-build
dotnet test clients\cdr\tests\Unit\Moyu.Cdr.Tests\Moyu.Cdr.Tests.csproj -c Release --no-build
.\clients\cdr\tests\HostHarness\run-module-load-smoke.ps1 -Configuration Debug
.\clients\cdr\tests\HostHarness\run-module-load-smoke.ps1 -Configuration Release
```

- CDR Debug 解决方案构建：0 警告 / 0 错误。
- CDR Release 解决方案构建：0 警告 / 0 错误（生产项目、HostHarness、两个 fixture、测试工程均参与）。
- Debug 单测：337 / 337 通过。
- Release 单测：337 / 337 通过；不再排除 `ModuleInstallerGateTests.cs`，Release 回归覆盖与 Debug 一致。
- 生产 Cloud 源码扫描：`LoadFromFiles`、`rootKeysPath`、`ForTesting`、Cloud 项目内的 `#if DEBUG` 均为 0 处；临时信任只存在于 `tests/Support` 和测试 HostHarness。
- HostHarness 六场景脚本 Debug：全部 PASS。
- HostHarness 六场景脚本 Release：全部 PASS。
- 正常查找合法：主 DLL 位于安装根目录，不注册解析器；主 DLL 的 `RunNormal` 直接调用附属 DLL，`MainResult: ancillary-ok|<安装目录>\Moyu.Cdr.Smoke.Ancillary.dll`，退出码 0。
- 解析器合法：主 DLL 位于 `bin/`、附属 DLL 位于安装根目录；主 DLL 的 `RunByLoad` 只按程序集名加载，输出 `ResolverEvents: 1`，`MainResult: ancillary-ok|<安装目录>\Moyu.Cdr.Smoke.Ancillary.dll`，退出码 0。
- 正常查找篡改：同目录附属 DLL 追加字节后，主 DLL 加载前目录预检输出 `installed assembly size does not match signed package`，非 0 退出。
- 解析器篡改：主 DLL 加载通过后，解析器回调被触发 1 次，门禁拒绝篡改 DLL，最终 `Assembly.Load` 失败，非 0 退出。
- 解析器未签：签名包只含主 DLL，主 DLL 加载后才放入未签附属 DLL，解析器回调被触发 1 次并拒绝，非 0 退出。
- 正常查找未签：主 DLL 目录加入 `Moyu.Cdr.Evil.dll` 后，主 DLL 加载前预检输出 `assembly is not listed in the signed package: Moyu.Cdr.Evil.dll`，非 0 退出。
- HostHarness 使用临时测试根，不代表生产内置根已获批；生产 `ModuleRootTrust` 仍为空 `{}` 并 fail-closed。

### 验签前保护边界（重要）

- `Moyu.Cdr.AddonShell.dll` 由 CorelDRAW 的 AddIn 挂载直接加载，发生在模块门禁之前；`Moyu.Cdr.Cloud.dll` 是 AddonShell 的依赖，也在验签前由 CLR 加载。
- 当前代码没有对这两个 DLL 做 Authenticode、安装清单 hash 或自校验；安装脚本默认安装到 `%LOCALAPPDATA%\Moyu.Cdr\App`，该目录属于当前用户可写。
- 因此，验签前**没有密码学保护**：能写该安装目录的攻击者可以替换 AddonShell 或 Cloud，从而绕过后续模块门禁。该项不是第 2 步引入的问题，但属于未闭合风险；生产必须将产品程序集放到受保护安装目录并强制 Authenticode/安装器签名校验，或由 Corel 侧受信任加载器启动。D-04/D-05 审批时需一并确认部署位置和签名方案。

### 隔离宿主验证边界

- HostHarness 在独立进程中验证“共享加载逻辑 -> 门禁 -> CLR 加载 -> 主 DLL 自己调用附属 DLL”；正常查找和 `AssemblyResolve` 分别用不同包布局和调用方法验证，并打印真实附属 DLL 路径与解析器回调次数。
- HostHarness 不是 CorelDRAW，没有注入 `AddonEntry` 点击路径，也没有证明 AddonShell/Cloud 在验签前加载这一段的密码学保护。
- 真实 CorelDRAW 进程 PID 38352 正在打开用户文档，未操作；真实点击验证留到隔离 CorelDRAW 环境。
- 未提交、未推送；生产签名仍禁用；未启动 T4-07。

## 5.1 整改第 3 步：首装、启动确认、密钥有效期与运行中吊销（2026-11-27）

### 实现

- 新增 `ModuleBootstrapper`，把首装、active 选择、启动 attempt、失败回退和旧版重验收成一个入口。首装严格按“刷新/加载 keyring -> 验 manifest/package hash/大小/PSS -> 验兼容性 -> `ModuleInstaller.Install` 解包 -> `ModuleLoadGate` 复核落盘文件 -> 确认 keyring 缓存存在 -> 先写 `activation-attempt.json` -> 最后写 `active.json`”执行，坏签名或 hash 不匹配时不会创建版本目录，也不会写 active。
- `ModuleInstaller` 取消同版本“先移到 `.backup` 再覆盖”的旧逻辑：目标版本目录已存在时返回 `MODULE_VERSION_ALREADY_INSTALLED`，由 `ModuleBootstrapper` 走“收养”路径；新增 `activeVersion` 可选参数，若新版本更低直接返回 `MODULE_VERSION_ROLLBACK`，不写文件。
- 新增 `ModuleLayout`、`ModuleActivationStore`、`ModuleVersionStateStore`：安装布局固定为 `installRoot\Addons\Moyu.Cdr`、`installRoot\Addons\Moyu.Cdr\modules`、`installRoot\Trust`。`active.json`、`activation-attempt.json`、`startup-failure.json` 与模块版本分开，安装器 `-Force` 只替换 `App` 时不会删除已装版本或 keyring 缓存。
- 新增 `ModuleLayout.ResolveInstallRoot` 和 `ResolveInstallRootFromAssemblyPath`：CorelDRAW 作为 AddIn 宿主时 `AppDomain.BaseDirectory` 是 CorelDRAW 进程目录，不能用来定位安装包；AddonShell 改为按 `typeof(AddonEntry).Assembly.Location` 找到 `App\Moyu.Cdr.AddonShell.dll`，再对明确的 `App` 目录上溯到安装根；其他目录保持原样。Shell 点击和 `CreateBootstrapper` 都使用该结果。
- 新增 `ModuleCompatibilityChecker`，在解包前校验 host/platform/arch/minHostVersion/minBridgeVersion；当前 Host/Bridge 常量均为 `0.1.0`。
- AddonShell `AddonEntry` 改为异步：后台执行 `Prepare`（网络、文件、验签），UI 线程再 `LoadFromTrust`、调用 Host `ShowFromExternal`，并轮询 Host 生命周期。Host `AddonEntry` 新增 `IsReadyForStartupConfirmation()` 和 `GetStartupSnapshotText()`；成功标准为 `PluginState.Ready && HasDockPanel && IsPanelVisible`，不再把 `ShowFromExternal` 返回当作成功。
- 只有达到 Ready 且面板可见，`ConfirmStartup` 才写版本级 `firstReadyAt` 并清除 attempt；进程中途退出时 attempt 保留，下一次干净启动由 `Prepare` 读取并按 `PreviousVersion` 回退。回退顺序已修正为：**先用当前可信 keyring 验旧包和落盘文件，验签通过后才写 `startup-failure.json`、切 active、清 attempt**；验签失败时 active 和 attempt 都保持原样，不会把坏旧包切为可用版本。
- 首装失败且无旧版可退时，记录失败现场但允许下一次干净启动重试同版本，不会把失败版本静默当成 Ready。
- 新增 `ModuleVerificationPurpose`：
  - `NewInstall`：密钥必须为 `active`，且 `now` 与 `manifest.signedAt` 都在 `validFrom/validTo` 内；`retired`、`expired`、`revoked` 均拒绝。
  - `Installed`：按清单实际签名时间 `signedAt` 判断密钥有效期；`retired`/`expired` 密钥仍可验证在有效期内签出的旧包；`revoked` 一律拒绝。
  - `ModuleDownloader` 使用 `NewInstall`，`ModuleLoadGate` 使用 `Installed`；无参 `Verify` 默认 `Installed`，保持既有测试兼容。
- 新增 `ModuleRuntimeGuard`：记录当前实际运行版本、keyId 和 trust；keyring 刷新后 `ObserveTrust` 若发现当前 key 为 `revoked` 或已从 keyring 消失，立即置 blocked。`BridgeDispatcher` 在业务命令进入云授权门前检查；被阻断时返回 `MODULE_SIGNING_KEY_REVOKED`。`cloud.*`、状态/诊断等免费命令仍放行。
- 运行中刷新入口：`ConfirmStartup` 把 `ModuleBootstrapper` 的 keyring provider 注册给 `ModuleRuntimeGuard`；`cloud.modules`（用户主动查看模块/检查更新）先调用 `RefreshTrust()`，收到吊销后只设置 blocked，下一条业务命令被拦，`cloud.modules` 自身仍会返回模块列表。网络刷新失败只记录警告，不把已安装版本一概卡死。
- 新增 `ModuleUpdateService`，把“用户确认后的云端更新”收成独立落地层：`FindUpdate` 只选择同模块更高版本；`DownloadAndInstall` 先下载/`NewInstall` 验签，再验兼容性、安装新版本、用 `ModuleLoadGate` 复核新目录、确认 keyring 缓存存在。所有校验通过后才最后写 `active.json`，`PreviousVersion` 指向当前版本，但**不写 `activation-attempt.json`、不把当前运行版本切到新版本**；返回 `RequiresRestart=true`。如果新版本目录已存在（上次更新在写 active 前中断），先验签后收养，不覆盖。
- Shell 图标右键菜单新增“检查更新”。流程为：读取当前 active -> 通过宿主同一 `CloudGateRuntime` 授权的 `CloudLicenseService.ListModules()` 查云端新版本 -> 用 `MessageBox` 让用户选择“是/否” -> 结果交给 `ModuleUpdateService.InstallAfterConfirmation`；只有“是”才刷新 keyring、创建下载客户端、下载验签和安装。用户取消时 `InstallAfterConfirmation` 直接返回 `null`，不调用 install 回调，因此**取消后不会刷新 keyring、不会下载或安装模块制品，不会改变 `active.json`、attempt 状态或创建新版本模块目录**；但确认前已经执行 `ListModules`，过程中可能刷新/保存 session、写 Shell 日志，首次 `CloudGateRuntime` 初始化还可能清理 legacy 文件，必要时可能发生设备注册或账户访问。不得把这部分说成“任何文件均未写入”或“完全零副作用”。安装成功只提示“重启 CorelDRAW 后生效”，当前进程继续使用旧版本；启动失败仍由 `ModuleBootstrapper` 的 attempt/回退链处理。
- 新增 `ModuleStartupGate` 进程级启动闩锁：只要当前进程出现过启动失败（Host 未 Ready、加载异常或 `RecordStartupFailure`），`MarkFailed` 立即锁定；`ClearRunning`、`Dispose` 不会解锁，只有 CorelDRAW 进程重启（测试中用 `ResetForTests` 模拟）才清除。`ModuleBootstrapper.Prepare` 在锁定后抛 `MODULE_STARTUP_LOCKED_UNTIL_RESTART`，不读取 attempt、不加载、不回退；AddonShell 点击入口在锁定后写 `shell-startup-locked:<reason>` 并直接返回，避免同进程反复加载坏版本。
- 新增 `CloudGateRuntime` 作为 Cloud 项目内**同一已加载 Cloud 程序集实例**的静态 `ICloudAccessGate` 提供者；`Core/Composition/CloudRuntime` 改为委托同一入口，Shell 的“检查更新”不再 `new CloudLicenseService(...)`。首次初始化保存规范化 endpoint/productId，后续不一致明确拒绝；宿主业务入口和更新入口共享同一个 gate、同一会话和同一设备注册，不会在两处各注册一次设备；初始化失败只回调错误并返回 `null`，由调用方明确拒绝更新，不拖垮宿主。该静态单例不能单独证明真实 CorelDRAW Host 与 Shell 一定加载同一程序集实例，真实宿主加载边界仍需隔离验证。
- `ModuleUpdateService` 新增 `InstallAfterConfirmation(candidate, confirm, install)`：确认回调返回 `false` 时返回 `null`，不调用 install；只有确认通过才执行既有 `DownloadAndInstall`（下载/验签/安装落地）。取消场景单测断言 install 回调 0 次、`active.json` 字节和版本不变、无新版本目录、无 `activation-attempt.json`；这是服务层协调测试，**不是真实 WPF MessageBox UI 测试**，确认框点否/关闭/Escape 的系统交互另行覆盖。
- 新增 `CloudTransportErrorClassifier`：只有 `NameResolutionFailure`/`ConnectFailure`/`ProxyNameResolutionFailure` 归类 `NETWORK_UNAVAILABLE`，`Timeout` 归类 `NETWORK_TIMEOUT`；证书/TLS/未知错误不允许缓存回退。`CloudApiClient` 的无 HTTP 响应异常改用该分类器。
- `ModuleKeyringCache` 改为同时检查 `fetchedAt` 和 keyring 实际 `generatedAt` 年龄（新装 7 天、已安装 30 天）；保存时比较版本和 canonical fingerprint，同版本内容变化抛 `MODULE_KEYRING_VERSION_REUSED`，版本倒退抛 `MODULE_KEYRING_ROLLBACK`，`generatedAt` 倒退抛 `MODULE_KEYRING_GENERATED_AT_ROLLBACK`；写入使用 `File.Replace` 原子替换。
- 新增 `ModuleKeyringRefreshService`：在线成功保存并返回；只有 `NETWORK_UNAVAILABLE`/`NETWORK_TIMEOUT` 才回退合格缓存；证书、签名、版本、时钟问题直接抛出。`CloudKeyringOnlineSource` 和统一 `CloudEndpointConfig` 负责从 `MOYU_CLOUD_BASE_URL`/`MOYU_CLOUD_URL`/旧 `DESIGNSTUDIO_CLOUD_BASE_URL`、安装根 `Config\settings.json` 的 `Cloud.BaseUrl`/`Cloud.ProductId` 或明确默认值解析云端身份；环境变量非法、settings 损坏或 Cloud 段缺 BaseUrl 时 fail-closed，不回退到另一套配置。
- 安装器布局：`Install-Moyu.Cdr.ps1` 新增 `Addons`、`Trust`、`Addons\Moyu.Cdr`；要求 `Moyu.Cdr.AddonShell.dll`，预览/注册 `AssemblyPath` 改为 `App\Moyu.Cdr.AddonShell.dll`；从安装包父目录或源目录复制 `Trust`，只在目标缓存文件不存在时落盘，避免升级覆盖已安装缓存；从 `Payload\module` 复制首装载荷到 `Addons\Moyu.Cdr\bootstrap\module`。`install-manifest.json` 增加 `AddonsDirectory`、`ModuleDirectory`、`TrustDirectory`、`ShellAssembly`。
- `Invoke-MoyuPackage.ps1` 加入 AddonShell 输出并复制进 `App`；`Test-MoyuInstallPrerequisites.ps1` 增加 `-ShellSourcePath` 和 Shell 校验；注册预览、注册计划、包测试、发布安装测试的默认/必需路径改为 `Moyu.Cdr.AddonShell.dll`。

### 验证结果

> 本节保留 T4-06 第 3 步补充整改的历史回归记录，测试数为当时的 358；2026-11-27 endpoint 一致性整改重新跑出的结果（383 项）及日志见 `docs/archive/phase4/T4-06-endpoint-consistency-remediation-report.md`，不得把两轮日志混为同一轮。

```powershell
dotnet build clients\cdr\Moyu.Cdr.sln -c Debug
dotnet test clients\cdr\tests\Unit\Moyu.Cdr.Tests\Moyu.Cdr.Tests.csproj -c Debug --no-build
dotnet build clients\cdr\Moyu.Cdr.sln -c Release
dotnet test clients\cdr\tests\Unit\Moyu.Cdr.Tests\Moyu.Cdr.Tests.csproj -c Release --no-build
.\clients\cdr\tests\HostHarness\run-module-load-smoke.ps1 -Configuration Debug
.\clients\cdr\tests\HostHarness\run-module-load-smoke.ps1 -Configuration Release
.\clients\cdr\tests\HostHarness\run-module-bootstrap-smoke.ps1 -Configuration Debug
.\clients\cdr\tests\HostHarness\run-module-bootstrap-smoke.ps1 -Configuration Release
```

- CDR Debug 解决方案构建：**0 警告 / 0 错误**（日志 `artifacts/tmp/t4-06-step3-supplement3-debug-build.log`）。
- Debug 单测：**358 / 358 通过**（日志 `artifacts/tmp/t4-06-step3-supplement3-debug-tests.log`）。
- CDR Release 解决方案构建：**0 警告 / 0 错误**（日志 `artifacts/tmp/t4-06-step3-supplement3-release-build.log`）。
- Release 单测：**358 / 358 通过**，未跳过、未排除测试（日志 `artifacts/tmp/t4-06-step3-supplement3-release-tests.log`）。
- HostHarness 六场景 Debug：全部 PASS（日志 `artifacts/tmp/t4-06-step3-supplement3-hostharness-debug.log`）。
- HostHarness 六场景 Release：全部 PASS（日志 `artifacts/tmp/t4-06-step3-supplement3-hostharness-release.log`）。
- HostHarness 首装冒烟 Debug：`passed=true`，临时根 `artifacts/tmp/t4-06-bootstrap3-debug-20261127-215500`（日志 `artifacts/tmp/t4-06-step3-supplement3-bootstrap-debug.log`）。实际验证首装写入 `install-record.json`、`active.json`、`Trust\keyring-cache.json`，Host 达到 Ready 后面板可见，`ConfirmStartup` 写入版本 `version-state.json` 并清除 attempt；随后用测试 keyring 中的 revoked key 触发运行中拦截，`ModuleRuntimeGuard.IsBlocked=true`。
- HostHarness 首装冒烟 Release：`passed=true`，临时根 `artifacts/tmp/t4-06-bootstrap3-release-20261127-215510`（日志 `artifacts/tmp/t4-06-step3-supplement3-bootstrap-release.log`）。
- 安装器临时目录验收：`artifacts/tmp/t4-06-step3-supplement3-install`。首次安装生成 `App`、`Config`、`Logs`、`Addons`、`Trust`；`App\Moyu.Cdr.AddonShell.dll` 与 `App\Moyu.Cdr.Host.dll` 均存在；`Addons`/`Trust` 在 `App` 外；`install-manifest.json` 的 `AddonsDirectory/ModuleDirectory/TrustDirectory/ShellAssembly` 指向 `App` 外布局与 Shell 入口。
- Shell 安装根真实反射验证：从临时安装的 `App\Moyu.Cdr.AddonShell.dll` 加载程序集并调用私有 `AddonEntry.GetInstallRoot()`，返回 `artifacts/tmp/t4-06-step3-supplement3-install`，不是 CorelDRAW 进程目录；日志 `artifacts/tmp/t4-06-step3-supplement3-shell-root.log`。
- 更新流程单测全部使用 `Path.GetTempPath()\moyu-update-*\...` 独立临时根；回退顺序测试使用 `Path.GetTempPath()\moyu-update-bad-old-*\...`，不触碰真实 `%LOCALAPPDATA%\Moyu.Cdr` 安装目录。
- 打包使用临时目录 `artifacts/tmp/t4-06-step3-supplement3-package`（最终包 `moyu-cdr-v0.1.0-20261127-221000`），未写生产安装目录；注册表未写；日志 `artifacts/tmp/t4-06-step3-supplement3-package.log`。
- 新增单元测试覆盖：
  - `FirstInstallWritesRecordAndActiveAndAdoptsAfterMissingActive`：首装写记录/active；删除 active 后按已有文件和记录收养，不重复解包。
  - `BadManifestSignatureIsRejectedBeforeAnyModuleOrActiveWrite`：坏签名在版本目录和 active 写入前拒绝。
  - `FailedNewVersionRecoversPreviousWithOldVersionWindow`：新版本失败后切回旧版，旧版按 30 天窗口重验；补充回退顺序测试后，旧包验签失败时 active 仍保持失败的新版本。
  - `CrashAfterActivationBeforeReadyLeavesAttemptForNextCleanStart`：激活后未 Ready 留 attempt，下一次干净启动读取并重试/恢复。
  - `ConfirmedUpdateSwitchesActiveLastAndWaitsForRestart`：用户确认后的更新只写 active/PreviousVersion，不写 attempt、不把 running 切到新版本；下一次启动加载新版本，新版本启动失败后下一次干净启动再验旧包并回退。
  - `FailedOldPackageVerificationDoesNotSwitchActiveOrClearAttempt`：篡改旧版主程序集后，回退路径抛错，active 仍指向失败的新版本，attempt 未清除，failure 文件未写。
  - `FindUpdateOnlyReturnsHigherVersion`：只对同模块更高版本返回候选，同版本和其他模块不更新。
  - `RetiredKeyCanVerifyOldPackageBySignedAtButCannotBeUsedForNewInstall`：密钥现已过期/退役，但旧包 `signedAt` 在有效期内时允许已安装加载，新安装拒绝。
  - `CacheRejectsSameVersionWithDifferentContentAndStaleGeneratedAt`、`SameVersionContentRefreshUpdatesFetchedAtWithoutChangingGeneratedAt`、`InstallerRejectsVersionRollbackBeforeWritingFiles`。
  - `ExplicitOfflineUsesQualifiedCache`、`CertificateFailureDoesNotFallBackToCache`。
  - `OnlineRefreshReplacesStaleCacheAndReturnsFreshFetchedAt`：随包缓存 `fetchedAt` 过期时，在线刷新成功并写入新的 `fetchedAt`，不使用旧缓存回退。
  - `AppBaseDirectoryResolvesToInstallRootWhileOtherDirectoriesStayUnchanged`：`ModuleLayout` 对 `App` 目录和 `App\Moyu.Cdr.AddonShell.dll` 程序集位置都解析到安装根，其他目录不误上溯；临时安装中的 Shell 反射验证返回真实安装根。
  - `RuntimeRevocationDeniesNextBusinessCommand`：通过 `ModuleRuntimeGuard.RefreshTrust()` 模拟运行中收到吊销 keyring，下一条业务命令返回 `MODULE_SIGNING_KEY_REVOKED`，且命令未执行。
  - `StartupFailureLocksProcessUntilRestartAndClearRunningDoesNotUnlock`：启动失败后 `ModuleStartupGate` 锁定；`ModuleRuntimeGuard.ClearRunning()` 不解锁；只有模拟重启的 `ResetForTests` 才清除。
  - `PrepareIsBlockedAfterStartupFailureUntilRestart`：锁定时 `ModuleBootstrapper.Prepare` 直接抛 `MODULE_STARTUP_LOCKED_UNTIL_RESTART`，不创建 `modules` 目录、不写 `activation-attempt.json`；重启后才允许下一次尝试。
  - `CancelConfirmationDoesNotDownloadOrChangeModuleState`：确认回调返回 `false` 时 install 回调 0 次；`active.json` 字节和版本保持原样；无新版本目录、无 `activation-attempt.json`。

### 需要明确的边界

- **首装是两阶段**：安装器只落 `App`、`Trust`、`Addons\Moyu.Cdr\bootstrap\module` 和目录结构，不生成模块 `install-record.json`；`install-record.json`、`active.json` 和 `version-state.json` 由首次点击 `ModuleBootstrapper` 生成。
- **随包清单刷新**：`ModuleBootstrapper` 的 keyring provider 已接到 `ModuleKeyringRefreshService`；随包 keyring 缓存过期/不可用时，在线成功会重新保存并返回。若随包 `module.manifest.json` 本身由已不在 keyring 的 key 签发，当前不会自动换发新清单，只会在验签阶段明确拒绝；生产需要由安装入口重新取发布元信息和制品后再走一次首装。该项仍属于 D-04/D-05 的发布链路范围。
- **运行中吊销边界**：只拦截非免费 Bridge 业务命令；`cloud.*`、状态/诊断等免费命令放行，保证客户端仍能查询吊销状态和版本信息。
- **同进程启动失败锁定边界**：当前进程一旦启动失败即锁死，卸载、清理运行状态或再次点击都不会解锁；用户必须重启 CorelDRAW。锁定期间不会读取 attempt、不会自动回退，避免在同一坏进程里反复加载/切换模块。
- **更新取消边界**：`InstallAfterConfirmation` 已在服务层证明取消时零下载、active 和 attempt 不变；真实 WPF `MessageBox` 的点击/关闭体验、以及取消后 UI 线程是否立即恢复，仍需在隔离 CorelDRAW 环境人工确认。
- **云授权入口复用边界**：Shell 更新和宿主业务现在共享 `CloudGateRuntime` 的同一 gate/会话/设备注册，单测和临时安装未建立真实云端会话；真实 HTTPS、设备票据、跨进程（CorelDRAW 重启后）会话恢复仍未验证。
- **更新入口只做了 Shell 右键菜单**：当前入口是 32×26 Shell 图标右键“检查更新” + WPF `MessageBox` 二次确认；WebUI 仍是 retired 页面，没有更新入口。真实 CorelDRAW 中的右键点击/弹窗手感未验证，生产更新入口仍需单独授权。
- **更新安装与当前运行分离**：更新成功后 `active.json` 指向新版本，但当前进程仍运行旧版本，必须重启 CorelDRAW 才加载新版本；没有自动重启/强制关闭文档。更新失败只提示错误，不修改当前 active。
- **更新下载仅到内存**：`ModuleDownloader` 仍是内存下载后验签，大包内存占用风险未消除；真实 HTTPS、登录态、设备票据端到端未验证。
- **主程序集名固定**：`ModuleBootstrapper.MainAssemblyRelativePath` 当前固定为 `Moyu.Cdr.Host.dll`，尚未支持不同模块主程序集名。
- **生产根仍为空**：生产根资源 `clients/cdr/src/Cloud/Trust/root-keys.json` 仍为 `{}`，生产首装/启动验收继续 fail-closed；本步所有首装/启动和更新验收只使用测试装配临时根。
- 未操作真实 CorelDRAW PID 38352；未启用生产签名；未执行 commit/push；未启动 T4-07。

## 6. 数据库、API 契约与历史数据

- Prisma schema 与迁移文件已提交；整改第 1 步只在本地 `moyu_test` 执行迁移，**生产库和远程库仍未执行**。
- API 契约已更新：`/modules/keyring` 公共、`/modules/catalog` 与 `/modules/release` 需 bearer+device、`/modules/download/{ticket}` 二次鉴权；Admin 发布请求改为 `artifactRef + manifestJson`，响应允许 `downloadUrl=null`。
- 历史 `ModuleRelease` 行默认 `legacy-unverified`，不会被 catalog/release 返回；无历史数据改写。
- Admin E2E 已迁移到新发布请求，并校验成功响应契约和“被拒版本无记录”。

## 7. 生产密钥与基础设施状态

- **未生成任何生产根密钥/发布密钥，未启用生产签名。**
- D-04 生产私钥托管设施、D-05 制品存储供应商仍未确认。
- 生产所需 env 尚未接入部署：`MODULE_KEYRING_PATH`、`MODULE_ROOT_KEYS_PATH`、`MODULE_ARTIFACT_ROOT`、`MODULE_DOWNLOAD_TICKET_SECRET`。
- 当前发布路径依赖只读 keyring/制品目录，缺失时 fail-closed。

## 8. 未通过项与剩余风险

1. **真实 CorelDRAW 点击路径未验证**：HostHarness 已在独立进程验证 PSS 门禁、正常查找和 `AssemblyResolve` 两条加载路径，但未在真实 CorelDRAW 中点击 AddonShell 图标；需在隔离 CorelDRAW 环境复验。
2. **真实 HTTPS 下载未端到端**：`ModuleDownloader` 只用内存/本地构造验证；未流式写盘，大文件内存风险仍在。
3. **keyring 在线刷新已接入，但生产端点未定**：`ModuleKeyringRefreshService` 已支持在线刷新和有限离线回退，`CloudEndpointConfig` 默认 `http://127.0.0.1:3000`；生产 HTTPS/鉴权端点仍待 D-04 确认。
4. **keyring 防回滚有限**：版本单调和 root 签名可防伪造，但本地删除/回滚缓存无法强防；TPM 仍为可选，未实施。
5. **首装载荷签名打包未落地**：安装器布局已把 `Trust`、`Addons` 移出 `App`，但生产用 `Payload\module` 的签名打包、正式根材料和 Host 安装包签名流程仍未落地；测试用 `ModuleTestBootstrapPackage` 生成临时载荷。
6. **zip 压缩比上限缺失**：仅有单包总量 1GB 与条目 5000 上限，未限制单条目压缩比。
7. **下载验签错误口径未统一**：Manifest 验签失败仍按内部错误返回，未统一包装 404，需按 P0 口径确认。
8. **生产库迁移未演练**：本地 `moyu_test` 已应用迁移，真实 PostgreSQL/生产库及 rollback 仍未验证。
9. **未做生产密钥轮换演练**：双 key 发布、旧 key 吊销、客户端刷新全链路未演练。
10. **验签前产品程序集无密码学保护**：`Moyu.Cdr.AddonShell.dll` 和 `Moyu.Cdr.Cloud.dll` 在模块门禁前由 CLR 加载；当前只依赖安装位置，默认 `%LOCALAPPDATA%` 可写，需在生产部署阶段用受保护目录 + Authenticode/安装器签名校验闭合。

## 9. 验收建议

- 当前只能按“整改第 1、2、3 步完成、整体验收未通过”记录；不要写成 T4-06 全部通过。
- 第 3 步已用临时根/临时安装目录完成 Debug、Release 和隔离冒烟复验；真实 CorelDRAW 点击、正式安装、生产根启用仍需单独授权。
- 继续第 4 步前，先确认“随包 manifest 过期后由安装入口换发新清单”的发布链路，以及更新确认 UI 的责任边界。
- 生产启用需另行批准 D-04/D-05；本次不批准 T4-07。
