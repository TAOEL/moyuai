# T4-06 更新架构调整影响审计与实施规划

- 文档类型：只读技术审计与架构规划
- 审计日期：2026-11-27
- 仓库：`C:\Users\Administrator\Desktop\DEo\doubao\刀`
- 分支：`feat/user-web-base`
- HEAD：`09667d5fb51506c8bca6a50b2efeefbb2a9219c4`
- 审计对象：正常插件加载机制、旧运行时模块热更新机制、安装包/发布/签名/下载体系、T4-06～T4-09 边界
- 审计结论：**AUDIT COMPLETE — IMPLEMENTATION NOT STARTED**
- 审批状态：等待技术负责人审核批准；未批准前不得启动 T4-07、不得修改代码、不得提交 Git、不得启用生产签名

> 本报告是审计与实施规划，不是实施结果，也不是 T4-06 最终验收通过声明。报告中的代码位置是本次工作区快照（HEAD `09667d5` 加 75 项未提交改动）的行号，后续提交或格式化后需重新核对。

---

## 1. 结论先行

### 1.1 五个控制性结论

1. **正常插件加载可以保留，但不能原样保留当前的“版本目录 + active.json + attempt + 首装载荷”启动链。**
   当前正常启动确实依赖 `ModuleBootstrapper`、`ModuleActivationStore`、`ModuleLoadGate` 和版本目录；但这套依赖是旧模块热更新架构带入启动链的结果，不是“Shell 懒加载 Host”本身的要求。安装包已经把 `Moyu.Cdr.Host.dll` 复制到 `App`，因此可以把 Host 收敛为安装包内的固定版本，由 Shell 在包完整性门禁通过后直接加载。

2. **运行时模块热更新应正式退出产品，不应继续以“检查更新”入口存在。**
   `ModuleUpdateService`、模块 ZIP 下载/解包、版本切换、attempt 回退、模块 keyring/manifest、模块下载票据应停止作为产品更新路径。旧代码不能立即删除：它们目前仍被正常启动链调用，必须先完成启动链迁移，再证明零生产调用，才能归档或移除。

3. **新的更新单位必须是“插件外壳 + 完整安装包”，不是模块 DLL。**
   自动下载和手动下载必须指向同一版本、同一 SHA-256、同一兼容性规则；下载完成后先验 SHA-256/大小/可信签名，再由用户第二次明确确认启动安装程序；安装程序负责检测并提示关闭 CorelDRAW；更新通过重启 CorelDRAW 生效。

4. **当前仓库不具备可发布的全量更新条件。**
   最直接的四项阻塞是：生产安装包缺少首装模块载荷且安装器静默跳过；安装器在未可靠检测 CorelDRAW 的情况下覆盖 `App`；安装器和更新元数据没有 Authenticode/独立签名；安装目录默认为用户可写的 `%LOCALAPPDATA%`，Shell/Cloud 在任何模块门禁之前已被 CLR 加载。

5. **旧客户端无法被新机制自动强制迁移。**
   当前 Shell 的更新入口只能更新模块，不能替换 `App` 中的 Shell；旧客户端也没有可见的公告 UI。旧用户第一次迁移到完整安装包，必须依赖官网/下载页/外部通知，或经技术负责人单独批准的一次性过渡方案。不能用“新客户端支持强制更新”推导“旧客户端可被强制更新”。

### 1.2 推荐目标架构（一句话）

**CorelDRAW 加载 Program Files 中受 ACL 保护的 `Moyu.Cdr.AddonShell.dll`；Shell 先验证已签名的 `package-manifest`，再从固定 `App\Moyu.Cdr.Host.dll` 懒加载 Host；Shell 内的独立更新器读取服务端根签名的版本元数据，下载完整安装包，校验 SHA-256 + Authenticode + 签名元数据后，由用户再次确认启动安装程序；安装程序等待 CorelDRAW 关闭后替换 App，重启后生效。**

```text
CorelDRAW
  -> App\Moyu.Cdr.AddonShell.dll（受保护安装目录）
      -> 验证 package-manifest 签名 + App DLL 文件哈希
      -> Assembly.LoadFrom(App\Moyu.Cdr.Host.dll)
          -> Host Lifecycle / Bridge / 业务命令

更新路径（与 Host 启动解耦）
  Shell 更新器
    -> GET /releases/latest（根签名元数据，公开、无 Bearer）
    -> 自动下载到用户临时目录（进度/取消/断点清理）
    -> SHA-256 + 大小 + Authenticode + 签名元数据校验
    -> 用户第二次确认“启动安装程序”
    -> 安装程序检测并等待 CorelDRAW 关闭
    -> 备份旧 App，换入新 App，失败自动回滚
    -> 用户重启 CorelDRAW
```

---

## 2. 审计边界与执行声明

### 2.1 本次实际做了什么

| 项目 | 结果 |
| --- | --- |
| 源码只读检查 | 已检查 AddonShell、Host、Cloud、Core、Bridge、Installer、NSIS、构建脚本、服务端 catalog/admin/release |
| Git 只读检查 | 已记录分支、HEAD、status、diff stat；未 commit/push/merge/rebase/reset/clean/stash/checkout |
| 文档检查 | 已读取 T4-06 最终验收、endpoint 整改、架构审查、阶段四相关文档 |
| 契约检查 | 只读复跑 `validate-cdr-cloud.mjs`、`validate-platform-matrix.mjs`，确认既有 FAIL；未修契约 |
| 构建/单测 | 本轮未重新执行；不沿用历史 383 项结果作为新架构验收 |
| 真实 CorelDRAW/WPF/3xx | 未操作、未验证 |
| 文件写入 | 仅新增本报告；未修改任何源码、契约、安装脚本、数据库或已有文档 |
| Git 提交 | 未提交、未推送 |

### 2.2 明确禁止且本轮未做

- 未实施代码、未删除/归档旧代码、未重命名旧文件、未批量格式化。
- 未修改 endpoint、契约、Server 发布逻辑、旧 `ModuleUpdateService`。
- 未修改生产签名配置、未生成/启用生产私钥、未连接生产数据库。
- 未操作真实 CorelDRAW、未修改用户桌面环境。
- 未启动 T4-07。

### 2.3 证据分级

| 级别 | 含义 | 本报告用法 |
| --- | --- | --- |
| 已证实 | 直接读到源码/脚本/契约/Git 现场 | 可作为处置依据 |
| 高置信推断 | 由多个直接事实推出，但未运行验证 | 必须标注“需 T4-08/T4-09 验证” |
| 未验证/未知 | 没有代码、环境或生产证据 | 不得写成已完成或已安全 |

---

## 3. Git 与工作区现场

### 3.1 审计开始现场

| 项目 | 值 |
| --- | --- |
| 分支 | `feat/user-web-base` |
| HEAD | `09667d5fb51506c8bca6a50b2efeefbb2a9219c4`（短 `09667d5`） |
| `git status --short` | 72 项 |
| `git status --porcelain=v1 -uall` | 75 项 |
| staged | 0 |
| modified | 39 |
| untracked | 36 |
| `git diff --stat` | 39 files changed, 2161 insertions(+), 434 deletions(-) |
| 目标报告路径 | `docs\archive\phase4\T4-06-update-architecture-impact-audit.md` |
| 审计开始时报告是否存在 | `False`（未被占用） |

本报告生成后只新增这一份未跟踪文件；已有 75 项工作区改动不变。完整清单见附录 A。

### 3.2 审计结束时现场

| 项目 | 值 |
| --- | --- |
| `git status --short` | 73 项 |
| `git status --porcelain=v1 -uall` | 76 项 |
| staged | 0 |
| modified | 39 |
| untracked | 37 |
| 本报告状态 | `?? docs/archive/phase4/T4-06-update-architecture-impact-audit.md` |
| 其他文件 | 未新增、未修改、未删除 |

`git diff --stat` 仍为 39 个已跟踪文件、2161 行新增、434 行删除；报告是未跟踪文件，不计入该 diff。

### 3.3 对 T4-06/T4-07 的影响

- 上一轮 endpoint 整改报告结论是 **PARTIAL**，不是 PASS；契约两项 FAIL、Git 提交 BLOCKED、真实宿主未验证。
- 当前 75 项未提交改动同时包含 T4-05/T4-06 历史和 endpoint 整改，无法安全按 hunk 拆分。技术负责人未给出提交边界前，T4-07 不应在未提交的混合工作区上直接叠加实现。
- 本报告不提出“现在提交”；只把“干净基线/隔离分支/提交边界”列为 T4-07 的入口条件，由技术负责人裁决。

### 3.4 与已有报告的关系

| 已有文档 | 历史结论 | 本报告如何对待 |
| --- | --- | --- |
| `T4-06-endpoint-consistency-remediation-report.md` | PARTIAL：Debug/Release 383/383、HostHarness 六场景、首装冒烟通过；完整契约失败、Git 提交阻塞、真实 Corel/WPF/3xx 未验证 | 保留为 endpoint 整改历史证据；不把 383 项结果转成新更新架构验收；不继续旧整改 |
| `T4-06-final-acceptance-report.md` | 记录旧模块签名、首装、启动确认、运行中吊销；生产签名未启用、真实 Corel 未验证；整体验收未通过 | 保留为旧模块链历史证据；其结论不因本报告改变 |
| `T4-06-architecture-review.md` | 旧模块签名方案审查；部分“当前实现”描述已被后续代码改动覆盖 | 不作为现状直接引用；现状以本报告第 4/8 节源码为准 |
| `T4-06-step3-supplement-readonly-review.md` | 只读复核意见 | 作为审计输入，不当作已实施结论 |

**结论：** 旧报告、旧测试、旧文档不能替代当前源码与真实环境证据；本报告的所有处置建议以当前工作区快照为准，未验证项明确保留在附录 C。

---

## 4. 当前正常插件加载链

### 4.1 已证实的调用链

| 步骤 | 证据 | 事实 |
| --- | --- | --- |
| CorelDRAW 加载 AddIn | `clients/cdr/src/AddonShell/Addons/AddonEntry.cs`；安装注册写入 `AssemblyPath = App\Moyu.Cdr.AddonShell.dll` | 注册入口是 Shell，不是 Host |
| Shell 点击 | `AddonEntry.cs:136-215` | 先检查 `ModuleStartupGate`，再 `ModuleOperationCoordinator.TryEnter(Startup)` |
| 启动准备 | `AddonEntry.cs:161-165` | `GetInstallRoot()` 后调用 `ModuleBootstrapper.Prepare` |
| 版本选择/首装/回退 | `ModuleBootstrapper.cs:82-192` | 读 `active.json`/`activation-attempt.json`，有 attempt 先回退，无 active 走 `InstallFirst` |
| 加载门禁 | `AddonEntry.cs:169-176` | `InstalledModuleLoader.EnsureAssemblyResolverWithTrust` + `LoadFromTrust` |
| 加载 Host | `InstalledModuleLoader.cs:36-47` | 过 `ModuleLoadGate` 后 `Assembly.LoadFrom` |
| 调起 Host | `AddonEntry.cs:177-187` | 反射调用 `Moyu.Cdr.Host.Addons.AddonEntry.ShowFromExternal` |
| 启动确认 | `AddonEntry.cs:189-198` | 等 Host `Ready && HasDockPanel && IsPanelVisible`，再 `ConfirmStartup` |
| Host 生命周期 | `clients/cdr/src/Host/Startup/MoyuCdrAddIn.cs:10-14`；`PluginLifecycleManager.cs:80-100` | `OnConnection` 调 `PluginLifecycleManager.Start`，初始化 `CloudRuntime.GetGate`、`CoreServiceFactory`、`BridgeDispatcher`、WebView2/Dock |

### 4.2 当前正常启动确实耦合旧状态机

- `ModuleBootstrapper.MainAssemblyRelativePath` 固定为 `Moyu.Cdr.Host.dll`（`ModuleBootstrapper.cs:72`）。
- 没有 active 时必须走 `InstallFirst`；`InstallFirst` 需要 `Addons\Moyu.Cdr\bootstrap\module` 下的 manifest/package，并要求 keyring cache 存在（`ModuleBootstrapper.cs:219-315`）。
- 每个版本目录写 `version-state.json`，决定 keyring 7/30 天离线窗口（`ModuleVersionStateStore.cs:10-35`）。
- `active.json`、`activation-attempt.json`、`startup-failure.json` 是版本激活/回退状态，不是 CorelDRAW 正常启动的通用前提，但当前 Shell 把它们当成前提。

**判断：** 当前“正常启动”与“热更新状态机”是同一套代码路径。不能因为保留模块化就原样保留全部旧类；也不能因为旧类参与启动就拒绝任何迁移。正确做法是**拆分正常加载所需的懒加载/完整性门禁，与热更新所需的版本激活/回退/下载解包分离**。

### 4.3 关键事实：当前只有一个物理 Host 模块

- `ModuleBootstrapper` 只认 `Moyu.Cdr.Host.dll`，没有接收“模块主程序集名”的参数。
- 服务端 `MODULE_SEED` 的 `module.*` 是权益/命令分组（`server/src/catalog/module-catalog.ts:17-85`），不是多个可独立下载的程序集。
- `CoreServiceFactory` 在 Host 内创建全部命令，`BridgeDispatcher` 负责命令与授权门禁；没有发现“按模块目录加载多个不同主 DLL”的实现。
- 因此当前“模块化”主要是**功能权益与命令分组**；真正的物理分发单位仍是完整 Host/安装包。`ModuleBootstrapper` 实质是 Host 版本激活器，不是通用多模块框架。

### 4.4 已存在的启动门禁缺口

- `ModuleStartupGate` 是进程内静态闩锁，`Prepare` 只检查 `IsLocked`，自身失败不 `MarkFailed`；只有外层 `RecordStartupFailure` 才标记（`ModuleStartupGate.cs:12-23`；`AddonEntry.cs:200-207`）。
- 真实 CorelDRAW 重新加载 AppDomain 是否能清空静态状态未验证。
- `InstalledModuleLoader` 的公开加载入口、`ConfirmStartup` 和解析器并不各自检查 gate；当前只靠 Shell 入口纪律，未来新增入口有绕过风险。
- 这条缺口属于既有防御纵深问题，不应在新更新器中复制；新 Shell 更新器需要自己的单次失败/重启语义。

---

## 5. 旧运行时热更新边界

### 5.1 哪些是“正常加载”的必需能力

以下能力保留，但需要迁移到安装包内固定 App 的加载方式：

| 能力 | 当前实现 | 保留理由 | 迁移要求 |
| --- | --- | --- | --- |
| CorelDRAW AddIn 入口 | `Moyu.Cdr.AddonShell.dll` | 产品必须由 CorelDRAW 加载 | 注册路径指 App Shell |
| Shell 懒加载 Host | 反射 `ShowFromExternal` | 避免 CorelDRAW 启动即加载全部 UI | 仍保留，改为固定 App 路径 |
| Host 生命周期/COM/WPF | `PluginLifecycleManager`、`ComDispatcher`、Dock | 正常业务必需 | 不改业务生命周期 |
| 依赖解析 | `AssemblyResolve` | Corel 的 `BaseDirectory` 不是 App，必须显式解析 | 改为固定 App 目录 + 包清单校验 |
| 命令/权益/Bridge | `CoreServiceFactory`、`BridgeDispatcher` | 正常业务必需 | 不改授权语义 |
| 启动失败单次闩锁 | `ModuleStartupGate` 概念 | 避免坏进程反复加载 | 重写为 Shell 级 `StartupAttemptGuard` |
| 加载前文件完整性门禁 | `ModuleLoadGate`、`ModulePackageIndex` | 防止被替换的 DLL 加载 | 改为安装包清单门禁，不依赖模块 ZIP/active |

### 5.2 哪些是热更新专属，产品不再采用

| 机制 | 当前实现 | 为什么不再采用 |
| --- | --- | --- |
| 运行时模块下载 | `ModuleDownloader`（`ModuleInstaller.cs:21-56`） | 更新单位改为完整安装包；不再下载模块 ZIP |
| 模块 ZIP 解包/安装 | `ModuleInstaller` | 完整安装包由 NSIS/安装器负责，不在运行进程内解包 DLL |
| 版本目录切换 | `ModuleActivationStore`、`ModuleBootstrapper` | 统一 App 固定版本，靠安装器换 App |
| 启动 attempt/失败回退 | `activation-attempt.json`、`startup-failure.json`、`ModuleStartupGate` | 由安装器失败回滚替代；运行时不再切版本 |
| 版本级 keyring 窗口 | `ModuleVersionStateStore` | 不再用模块 keyring 作为正常加载信任源 |
| 模块签名/manifest/keyring | `ModuleTrust`、`ModuleTrustStore`、`ModuleRootTrust`、`ModuleKeyringCache` | 安装包用独立更新元数据 + Authenticode；模块 ZIP 签名体系不再作为产品更新信任根 |
| 运行中模块 key 吊销 | `ModuleRuntimeGuard` | 改为安装包签名者/更新密钥的吊销策略；不在业务命令链上挂模块 key 逻辑 |
| 模块下载票据/制品 API | 服务端 `/modules/release`、`/modules/download/{ticket}`、`ModuleDownloadTicketService` | 安装包走公开/签名的版本元数据与不可覆盖制品；不再发 120 秒模块票据 |
| 旧“检查更新”菜单 | `AddonEntry.cs:243-362` | 替换为安装包更新器；旧入口必须停用 |

### 5.3 不能直接删除的证据

- `AddonEntry` 正常点击路径仍调用 `ModuleBootstrapper`/`InstalledModuleLoader`。
- `BridgeDispatcher` 仍调用 `ModuleRuntimeGuard.EnsureAllowed`（`clients/cdr/src/Core/Bridge/BridgeDispatcher.cs`），虽然只在业务命令。
- `CloudRuntime.GetGate` 仍从 `ModuleLayout` 解析安装根。
- `ModuleBootstrapper` 仍引用 `ModuleKeyringRefreshService`、`ModuleKeyringCache`、`ModuleVersionStateStore`。
- 这些调用在 T4-08 迁移完成前必须保留；删除必须以“生产代码零调用 + 测试/文档同步”为前置证据。

---

## 6. 组件处置表

处置分类：**保留** = 正常业务直接保留；**迁移** = 概念/代码改造后继续用；**归档** = 从产品路径退出，代码暂留；**待验证** = 需要技术负责人或真实环境裁决；**可移除** = 仅在证明零调用后才允许删除。本报告不执行任何删除/归档动作。

| 组件/文件 | 当前职责与调用证据 | 处置 | 说明与前置 |
| --- | --- | --- | --- |
| `Host/Startup/MoyuCdrAddIn.cs` | Corel `OnConnection` -> `PluginLifecycleManager.Start` | 保留 | 正常宿主入口 |
| `Host/Lifecycle/PluginLifecycleManager.cs` | Cloud gate、服务、Bridge、WebView2、Dock | 保留 | 不因更新改造业务生命周期 |
| `Host/Addons/AddonEntry.cs` | Host 静态 `ShowFromExternal`、Ready/面板可见 | 保留 | Shell 反射入口 |
| `Core/Composition/CoreServiceFactory.cs` | 创建全部命令 | 保留 | 模块权益分组不是物理模块 |
| `Core/Bridge/BridgeDispatcher.cs` | 命令分发、授权、`ModuleRuntimeGuard` | 保留/迁移 | 去掉模块 key 运行时吊销挂点后保留业务门禁 |
| `AddonShell/Addons/AddonEntry.cs` | 启动 + 旧模块更新 | 迁移 | 拆成“启动入口”和“安装包更新入口”；旧更新段停用 |
| `Cloud/Modules/ModuleBootstrapper.cs` | 首装、active、attempt、回退 | 归档候选 | 当前正常启动仍调用；T4-08 固定 App 加载后才能退出 |
| `Cloud/Modules/ModuleActivationStore.cs` | `active.json`/attempt/failure，含 `ModuleLayout` | 迁移/归档 | `ModuleLayout` 的安装根判断可迁移；激活状态归档 |
| `Cloud/Modules/ModuleVersionStateStore.cs` | 版本级 `version-state.json`、keyring 7/30 天 | 归档候选 | 新包不再需要模块 keyring 窗口 |
| `Cloud/Modules/ModuleLoadGate.cs` | manifest/package.zip/install-record/磁盘 DLL 校验 | 迁移 | 改为 `PackageIntegrityGate`（包清单 + 文件哈希） |
| `Cloud/Modules/InstalledModuleLoader.cs` | 门禁 -> `Assembly.LoadFrom`；`AssemblyResolve` | 迁移 | 改为固定 App 加载器；解析器仍保留 |
| `Cloud/Modules/ModulePackageIndex.cs` | 从 ZIP 读文件清单/hash | 迁移 | 改为从已签名 `package-manifest` 读文件清单 |
| `Cloud/Modules/ModuleStartupGate.cs` | 进程内失败闩锁 | 迁移 | 重写为 Shell 启动尝试闩锁，不绑定模块版本 |
| `Cloud/Modules/ModuleOperationCoordinator.cs` | 启动/更新互斥 | 迁移 | 新流程仍有“启动/检查/下载/启动安装器”互斥；枚举需重设 |
| `Cloud/Modules/ModuleRuntimeGuard.cs` | 模块 key 吊销阻断业务命令 | 迁移/归档 | 如无模块签名，改为安装包签名者状态；不直接保留模块 key 语义 |
| `Cloud/Modules/ModuleUpdateService.cs` | 模块选版本/下载/安装/active 切换 | 归档 | 产品更新路径不再调用 |
| `ModuleInstaller.cs` 内 `ModuleDownloader` | 票据 -> 内存下载 -> 模块验签 | 归档 | 新下载器必须流式写盘、进度、取消 |
| `ModuleInstaller.cs` | 模块 ZIP staging、版本目录、回退 | 归档 | 安装包由安装器负责 |
| `AddonShell/Addons/UpdateConfirmationPolicy.cs` | 仅 `MessageBoxResult.Yes` 确认 | 迁移 | 只保留“非明确确认即不安装”的语义，UI 改为显式动作 |
| `Cloud/Modules/ModuleTrust.cs` | PSS/canonical/manifest/keyring | 迁移代码/归档 schema | 可复用 RSA-PSS/canonical 工具；不复用模块 manifest/keyring 类型 |
| `Cloud/Modules/ModuleTrustStore.cs` | 验 keyring/manifest/artifact | 迁移 | 改造为更新元数据/包清单验签器；不复用模块 keyring 信任根 |
| `Cloud/Modules/ModuleRootTrust.cs` | 生产内置模块根、fail-closed | 迁移 | 新 `UpdateRootTrust` 独立资源、独立密钥；不要用空模块根冒充更新根 |
| `Cloud/Modules/ModuleKeyringCache.cs` | 7/30 天缓存、版本/回拨检查 | 归档/可选迁移 | v1 推荐双内置根、不做 keyring；如需在线吊销再单独设计 |
| `Cloud/Modules/ModuleKeyringRefreshService.cs` | 在线刷新、有限离线回退 | 归档/可选迁移 | 与 keyring 决策绑定 |
| `Cloud/Modules/CloudEndpointConfig.cs` | 唯一 BaseUrl/productId 解析 | 保留 | 更新器复用；生产必须 HTTPS |
| `Core/Composition/CloudRuntime.cs` | Host 初始化 gate | 保留 | 更新器不应依赖 Host 已初始化 |
| `Cloud/CloudGateRuntime.cs` | 授权门单例、创建 API client | 保留（业务）/不用于更新信任 | gate 是授权会话，不是安装包签名信任根 |
| `Cloud/CloudApiClient.cs` | 通用 HTTP、`/releases`、模块下载 | 保留/迁移 | `DownloadArtifact` 的内存下载不可用于安装包；新增加流式更新客户端 |
| 服务端 `ModuleCatalogService` / `ModuleRelease` / keyring / ticket | 模块权益/模块发布 | 归档候选 | 权益 catalog 可保留；模块 release/download/keyring 停止新发布 |
| 服务端 `Release` 模型 + `/releases` | 现有产品发布台账 | 迁移/重建发布服务 | 表可复用，但当前发布逻辑不验签、不可信，不能直接作为更新源 |
| `Invoke-MoyuPackage.ps1` | 构建 stage、清单、ZIP | 迁移 | 增加签名包清单、版本单一来源、无绝对路径、无 Payload 依赖 |
| `Invoke-MoyuNsisInstaller.ps1` | 7z + NSIS | 迁移 | 必须 Authenticode 签名安装器，签名失败即构建失败 |
| `Moyu.Cdr.nsi` | 安装 UI、解压、调 Install | 迁移 | 需进程检测、分阶段替换、回滚、注册入口 |
| `Install-Moyu.Cdr.ps1` | 复制 App/Trust/Payload、注册 | 迁移 | 当前 `-Force` 删除 App、静默缺 Payload、无通用进程保护，必须重写 |
| `UpdateConfirmationPolicy` 以外的旧更新测试/文档 | 历史验收 | 归档/更新 | 旧 383 项、HostHarness 结果不得当作新架构验收 |

---

## 7. 新安装包更新架构

### 7.1 产品规则映射

| 客户规则 | 设计落点 |
| --- | --- |
| 以插件外壳 + 完整安装包为更新单位 | 安装器整体替换 `App`，不替换运行中的模块 DLL |
| 自动/手动同一版本、同一 SHA-256、同一兼容性 | 服务端一条产品 `Release` 记录产生两种入口，共用 `artifactSha256/sizeBytes` 和同一兼容性字段 |
| 自动下载有进度、可取消 | 流式 `UpdateDownloader` + `CancellationToken` + 临时 `.partial` |
| 下载后验完整性和可信签名 | SHA-256/大小 + 更新元数据根签名 + 安装器 Authenticode + 包清单 |
| 验证后用户再次明确确认 | 下载完成进入第二确认页；只有显式“安装”动作才 `Process.Start` |
| 安装程序检测/提示关闭 CorelDRAW | 安装器 preflight 枚举所有 `CorelDRW.exe`，等待用户关闭；不静默杀进程 |
| 更新后重启生效 | 安装器替换 App 后退出；不尝试替换运行中 DLL；用户重启 CorelDRAW |
| 强制更新/最低外壳/兼容性由服务端控制 | 根签名 `UpdateManifestV1` 中的 `mandatory/minShellVersion/compatibility` |
| UI 三选择 | “立即更新 / 手动下载 / 稍后提醒”；强制更新时隐藏“稍后提醒” |

### 7.2 推荐安装位置与安全边界

当前安装器 `RequestExecutionLevel user`、默认 `$LOCALAPPDATA\Moyu.Cdr`（`Moyu.Cdr.nsi:3,29,72`），Shell 与 Cloud 在模块门禁前已被 CorelDRAW/CLR 加载；`%LOCALAPPDATA%` 属当前用户可写。仅靠后续 DLL 哈希门禁无法保护 Shell/Cloud 自身。

| 方案 | 优点 | 缺点 | 适用 |
| --- | --- | --- | --- |
| A. `%ProgramFiles%` 每机器安装，Admin | 标准用户不能改二进制；预加载 Shell/Cloud 受 ACL 保护；最符合“可信签名” | 每次安装/更新需要 UAC；配置/日志需迁出安装根；多用户配置要分离 | **推荐** |
| B. `%LOCALAPPDATA%` 每用户安装 | 无需 UAC，沿用当前布局 | 同一用户/恶意进程可替换 Shell/Cloud；无法证明验签前完整性 | 仅开发/受控环境 |
| C. Program Files 二进制 + LocalAppData 用户数据 | 二进制受 ACL；每用户配置/日志/下载独立 | 安装器/路径拆分更复杂；UAC | **推荐的生产形态** |

**建议：采用 C。** 安装根只放只读二进制和已签名包清单；`Config/Logs/UpdateState/下载临时文件` 放 `%LOCALAPPDATA%\Moyu.Cdr`，由安装器/客户端创建。若产品坚持 B，必须在报告中明确“无法保护 Shell/Cloud 预加载阶段”，不能宣称完整代码签名防护。

### 7.3 信任链

推荐三层、互相独立的校验：

1. **更新元数据签名（根信任）**
   - Shell 内置 2 个更新根公钥（当前 + 备用/下一代），编译进 `Moyu.Cdr.Cloud` 或 Shell 资源；不得从安装目录/env 读取。
   - 私钥离线/HSM 保管，服务端与 Admin 不持有；发布流程用根密钥对 canonical `UpdateManifestV1` 做 RSA-PSS-SHA256（salt 32）。
   - 元数据覆盖版本、强制标记、最低 Shell、兼容性、安装包 SHA-256/大小、自动/手动 URL、包清单 hash、签名者指纹。
2. **安装器 Authenticode（发布者身份）**
   - Shell 内置允许的代码签名证书 SPKI/SHA-256 指纹（当前 + 下一张）。
   - 下载后必须 `WinVerifyTrust` 通过：证书链、Code Signing EKU、时间戳、吊销状态、签名者指纹匹配；不能只看文件属性/发布者字符串。
3. **安装包内文件清单（安装后完整性）**
   - 构建生成 `package-manifest.json`（无绝对路径、仅相对路径/hash/大小）并用更新根签名。
   - 安装器在复制前按清单验证；Shell 在加载 Host 前验证 `App` 内 DLL/依赖；`AssemblyResolve` 每个候选继续按清单校验。
   - 这直接替代旧 `ModuleLoadGate` 的“从 package.zip 重建文件索引”部分，但不再依赖模块 active/attempt。

**不建议**把旧模块 RSA-PSS + keyring + package.zip + manifest 直接当作安装包信任根：模块 manifest 的 `packageFormat=zip`、`packageHash/packageSize`、`keyring` 语义都面向模块制品；安装器是 `.exe`，必须独立 Authenticode。可复用 canonical/PSS 代码与密钥轮换思路，但必须使用新 domain separation、独立密钥、独立 schema。

**v1 建议不做 update keyring。** 两个内置根 + 固定 Authenticode 指纹已能覆盖核心风险；keyring 会增加在线吊销/缓存/回拨复杂度。若产品要求高频轮换或在线吊销，再单独立项，不要复用模块 keyring。

### 7.4 建议的 `UpdateManifestV1` 字段

以下为设计建议，不是已实现契约。字段名可在 T4-07 评审时调整。

| 字段 | 说明 |
| --- | --- |
| `schema` | `moyu.cdr.update-manifest.v1` |
| `productId` / `channel` | `prod_moyu` / `stable|beta` |
| `releaseId` / `sequence` | 不可重复；`sequence` 单调递增，防旧元数据回放 |
| `version` | 安装包版本（semver） |
| `publishedAt` / `signedAt` | UTC；`signedAt` 用于签名有效期 |
| `mandatory` | 是否强制更新；客户端只提供立即/手动，不提供稍后 |
| `minShellVersion` | 能安全执行自动更新的最低 Shell 版本；低于此值只能手动下载 |
| `compatibility` | `host=cdr`、`platform=windows`、`arch=x64`、CorelDRAW 版本范围/允许列表 |
| `installer.sha256` / `installer.sizeBytes` | 安装器唯一摘要与大小 |
| `installer.autoDownloadUrl` | 自动下载直链，HTTPS、不可覆盖 |
| `installer.manualPageUrl` / `manualDownloadUrl` | 手动下载页与同一制品的直链 |
| `installer.authenticodeSignerSha256` | 期望签名者证书 SPKI/SHA-256；必须与 Shell 内置允许指纹匹配 |
| `packageManifestHash` | 安装包内 `package-manifest.json` 的 canonical hash，绑定安装后文件清单 |
| `notes` | 发布说明，仅文本，长度受限 |
| `algorithm` / `keyId` / `signature` | `RSA-PSS-SHA256`；签名只覆盖 canonical 字段，不覆盖原始 JSON 文本 |

规范要求：严格 JSON（拒绝重复 key、未知字段、类型混淆）、固定 canonicalization、签名 base64url、哈希小写十六进制、URL 仅 HTTPS。现有 `ModuleManifestCodec` 的严格解析/canonical 思路可复用，但不能直接套用 `moyu.module.manifest.v1`。

### 7.5 服务端发布链

**建议复用 `Release` 的产品级语义，重建发布/验证服务；不复用当前 `AdminOpsService.publishRelease` 的“管理员直接提交 sha256/downloadUrl”模式。** 当前该服务只把入参写入 `Release`，不读制品、不复算 hash、不验签（`server/src/admin/admin-ops.service.ts:31-60`）。

推荐流程：

1. CI 构建完整安装包，生成无绝对路径的 `package-manifest.json`，用更新根签名；生成 `package-manifest.sig` 或内嵌签名。
2. CI 用代码签名证书对 NSIS 安装器做 Authenticode（SHA-256 + RFC3161 时间戳），在 Windows 签名机上验证 `Get-AuthenticodeSignature` 为 Valid。
3. 发布签名作业计算安装器 SHA-256/大小，生成 `UpdateManifestV1` canonical bytes，用离线根密钥签名；私钥不出 HSM/签名机。
4. Admin 上传/登记 **artifactRef + 签名元数据 + 签名验证证据**；服务端用只读更新根公钥验签，复算 artifact hash/大小，检查版本单调/不可覆盖/通道/兼容性。
5. 制品写入内容寻址存储：`/artifacts/cdr/<sha256>/Moyu.Cdr-Setup-v<version>.exe`；同一路径永不覆盖，已存在不同 hash 直接拒绝。
6. 自动 URL 与手动 URL 从**同一条 release 记录/同一个 artifact object** 生成；手动页只读该记录，展示相同 SHA-256/大小/签名者。
7. `/releases/latest` 公开只读，返回已签名的 `manifestJson`（按字节或 canonical 可重建）、`manifestHash`、`releaseId/sequence`；不带 Bearer、不返回用户/设备信息、限流。
8. 撤回只停止“latest”返回；已签名制品不能被远程删除/改写。若需紧急阻止某版本，另立“撤销清单/根轮换”设计，不能假装撤回能回收已下载文件。

**为什么公开元数据/安装器：** 更新是产品维护，不应因未登录、订阅过期、Host 启动失败而无法更新；安装包受签名保护，不靠保密。若业务坚持鉴权，必须接受“未登录/授权异常用户无法更新”的产品后果，并重新设计手动页一致性。

**与现有 `/modules/*` 的关系：**
- `/modules/catalog` 仍可用于权益/功能列表；不要把它当安装包更新 API。
- `ModuleRelease`、`/modules/release`、`/modules/keyring`、`/modules/download/{ticket}` 作为旧热更新链保留只读/停止新发布；迁移完成后再归档。当前 keyring 无 Bearer 守卫、ticket secret 多实例共享未证明，不能作为新安装包信任根。
- `ModuleArtifactStore` 的只读目录/路径限制思路可参考，但新 release 制品需要内容寻址、不可覆盖和更大的安装包上限。

### 7.6 客户端更新器职责

建议新增/迁移以下职责，不直接把旧 `ModuleUpdateService` 扩展成“万能更新器”：

| 组件 | 职责 | 复用判断 |
| --- | --- | --- |
| `UpdateChecker` | 解析 endpoint、拉取签名元数据、版本/兼容性/强制判断 | 复用 `CloudEndpointConfig`；不依赖 `CloudGateRuntime` 授权会话 |
| `UpdateDialog` | 三选择、强制态、手动页、第二确认 | 新 WPF；`UpdateConfirmationPolicy` 只迁移“非明确确认不安装” |
| `UpdateDownloader` | 流式下载、进度、取消、重试、临时文件、大小上限 | 新实现；不复用 `CloudApiClient.DownloadArtifact` 内存下载 |
| `IntegrityVerifier` | SHA-256/大小、根签名元数据、包清单、Authenticode | 复用 PSS/canonical 工具；新 domain |
| `InstallLauncher` | 确认后启动已验签安装器；检测/提示 CDR 运行 | 新实现；不复用模块更新菜单 |
| `UpdateStateStore` | 最近检查、跳过版本、下载状态、待安装器、最高 sequence | 新实现；可复用原子写文件模式 |
| `StartupAttemptGuard` | 同进程启动失败后不再反复加载/更新 | 迁移 `ModuleStartupGate` 概念 |
| `PackageAssemblyLoader` | 固定 App 加载 + `AssemblyResolve` + 包清单校验 | 迁移 `InstalledModuleLoader`/`ModuleLoadGate` |

`UpdateChecker` 必须在 Host 未 Ready、Host 加载失败时也能由 Shell 调用；当前旧入口先要求 `_hostReady`（`AddonEntry.cs:249-258`），这会把“Host 坏了就不能修复”固化，不能沿用。

### 7.7 下载/进度/取消

- 下载到 `%LOCALAPPDATA%\Moyu.Cdr\Updates\downloads\<releaseId>.partial`，完成校验后再改名为 `.exe`；未验证文件绝不执行。
- `Content-Length` 必须与签名元数据 `sizeBytes` 一致；超过上限/为 0/类型不对立即拒绝。
- 进度按已接收字节/总大小计算；UI 更新不超过约 4 次/秒；支持取消令牌，取消后关闭流并删除 `.partial`。
- 网络错误：DNS/连接/超时/5xx 可有限重试（建议 2 次、指数退避）；4xx、证书错误、摘要不匹配、签名错误不重试。
- 允许系统代理，但不得把 Bearer/Authorization 发到下载 URL；公开安装包不需要认证头。
- 断点续传、分块、差分更新不是最小版本必需；可后置，不能以“没有断点续传”为由省略进度/取消/完整性。

### 7.8 安装器与 CorelDRAW 关闭

当前 NSIS 先把 `app.7z` 解压到 `$INSTDIR`（`Moyu.Cdr.nsi:211-219`），随后调用 `Install-Moyu.Cdr.ps1 -Force`；`-Force` 直接删除 `App` 再复制（`Install-Moyu.Cdr.ps1:285-298`）。`PostInstall` 没有传 `-RegisterCorelDrawAddIn`，普通安装路径也不做目标进程检查；只有注册分支会检查指定版本进程（`Install-Moyu.Cdr.ps1:277-281`；`Moyu.Cdr.nsi:237`）。因此当前安装器在 CorelDRAW 运行时覆盖 App 是现实风险。

新安装器要求：

1. **preflight**：枚举所有 `CorelDRW.exe`（含多版本），检查可执行路径；发现任意目标进程则显示“请保存并关闭 CorelDRAW”，等待退出或用户取消；不得静默 `Stop-Process`/杀进程。
2. **不原地解压覆盖**：解压到 `$INSTDIR\Update\staging-<releaseId>` 或 `%TEMP%` 独立目录；校验 `package-manifest` 和文件 hash 后再进入替换阶段。
3. **目录级替换**：同卷 `App` 改名为 `App.backup-<version>-<timestamp>`，staging `App` 改名为 `App`；失败则回滚旧目录。避免逐文件覆盖运行中的 DLL。
4. **注册时机**：在 CorelDRAW 关闭后写 AddIn 注册；注册清单/目标版本必须由用户确认，不能猜多个版本。
5. **失败反馈**：安装器返回明确错误码并保留日志；失败自动恢复旧 App；成功后保留一份旧 App/上一安装器用于人工回滚。
6. **重启语义**：安装成功不尝试启动被占用的 CorelDRAW；可提供“安装完成后启动 CorelDRAW”选项，默认不自动启动。
7. **旧模块清理**：新安装成功后把 `Addons\Moyu.Cdr` 重命名为 `Addons\Moyu.Cdr.legacy-<timestamp>`，不立即删除；新 Shell 不读取；至少保留一个发布周期供回滚。审计阶段不执行。
8. **安装位置**：若采用 Program Files，`RequestExecutionLevel admin`；自定义安装目录若允许用户目录，必须警告“削弱预加载保护”，建议生产禁用任意目录。

**安装失败恢复边界：** 安装器自身失败可自动回滚 App；安装成功后运行期 Host 加载失败，不是安装器能自动感知的。最小方案是保留旧 App/上一安装器并提供官网手动重装；T4-09 再评估“修复/回滚”入口。不能把“有旧 App 备份”说成“运行时自动回退已实现”。

### 7.9 自动与手动的一致性

- 服务端一条 release 记录只有一个 `artifactKey`、一个 SHA-256、一个大小；自动直链与手动直链都从该对象生成，不允许管理员分别填写两个 URL。
- 手动页展示并复制 SHA-256/大小/签名者；页面本身可由服务端从 release 记录生成，不能由运营另传一个安装包。
- CI 必须实际请求自动 URL 和手动 URL，比较原始字节 SHA-256 与签名元数据一致；任一不一致即发布失败。
- 兼容性规则在签名元数据中一次定义，自动/手动共用；手动页不得自行放宽 CorelDRAW 版本。
- 安装包 URL 内容寻址/版本化，CDN 禁止覆盖同路径；旧版本保留只读，供回滚/手动下载。

### 7.10 UI 与强制更新

- **普通更新**：立即更新 / 手动下载 / 稍后提醒。
- **强制更新**：立即更新 / 手动下载；无“稍后提醒”。用户关闭更新窗口后，Shell 仍可显示图标，但不加载 Host 业务，直到更新/手动完成；不能通过关闭窗口继续使用旧版。
- **最低 Shell 版本**：当前 Shell < `minShellVersion` 时，自动更新可能不安全/不支持，只显示手动下载和原因；强制时仍阻止 Host 启动。
- **兼容性**：当前 CorelDRAW 版本不在兼容列表时，显示“此版本不支持当前 CorelDRAW”，不下载；不能安装后再失败。
- **手动下载**：用签名元数据中的 HTTPS `manualPageUrl` 打开默认浏览器；不传 Bearer；页面与安装包同源记录。
- **第二确认**：文案显示版本、SHA-256 前 12 位、签名者、安装后需关闭 CorelDRAW；只有用户点“安装”才启动。关闭/ESC/取消均不启动。
- **更新状态**：“稍后提醒”记录被跳过的版本和下次提醒时间；强制更新不受跳过状态影响；手动检查始终显示最新。

### 7.11 建议错误码

`UPDATE_METADATA_INVALID`、`UPDATE_SIGNATURE_INVALID`、`UPDATE_UNSUPPORTED_SHELL`、`UPDATE_INCOMPATIBLE_COREL`、`UPDATE_DOWNLOAD_FAILED`、`UPDATE_SIZE_MISMATCH`、`UPDATE_HASH_MISMATCH`、`UPDATE_AUTHENTICODE_INVALID`、`UPDATE_INSTALLER_START_FAILED`、`UPDATE_INSTALLER_FAILED`、`UPDATE_CANCELLED`。错误信息给用户可操作建议，日志记录 releaseId/correlationId/阶段，不记录 token。

---

## 8. 当前安装器/发布链审计发现

| ID | 发现 | 直接证据 | 影响 | 结论 |
| --- | --- | --- | --- | --- |
| I-01 | 生产包 stage 没有 `Payload\module` | `Invoke-MoyuPackage.ps1:136-141` 只复制 App/installer/tools；实际 `Host\bin\Debug\net48` 无 `Payload` 目录；仓库内未找到 `Payload\module` | 干净安装后第一次点击 `ModuleBootstrapper.InstallFirst` 无首装载荷；安装器静默不复制 | **P0 功能阻塞** |
| I-02 | 安装器缺载荷静默跳过 | `Install-Moyu.Cdr.ps1:315-326` 只有 sourcePayload 存在才复制，缺失不报错 | 安装显示成功但插件不可用 | **P0** |
| I-03 | NSIS 先覆盖解压，再 `-Force` 删 App | `Moyu.Cdr.nsi:211-219`、`Moyu.Cdr.nsi:237`、`Install-Moyu.Cdr.ps1:285-298` | CorelDRAW 运行时覆盖/删除 DLL，失败或损坏安装 | **P0 运行安全** |
| I-04 | 普通安装不做 CorelDRAW 进程检查 | 进程检查只在 `-RegisterCorelDrawAddIn` 分支（`Install-Moyu.Cdr.ps1:277-281`）；NSIS PostInstall 未传该开关 | 产品要求的“检测/提示关闭”未实现 | **P0** |
| I-05 | NSIS 默认用户可写安装根 | `Moyu.Cdr.nsi:3,29,72`；`RequestExecutionLevel user` | Shell/Cloud 在验签前加载，用户可替换；不能证明代码完整性 | **P0 安全** |
| I-06 | 安装器没有 Authenticode | `Invoke-MoyuNsisInstaller.ps1:154-170` 只 makensis；全目录构建脚本搜索无 Authenticode 步骤 | 无法证明安装器发布者/未被篡改 | **P0 供应链** |
| I-07 | 更新元数据/包清单没有独立签名 | `package-manifest.json` 由 `Invoke-MoyuPackage.ps1:166-190` 生成，含 `SourcePath/StageRoot` 绝对路径，无签名 | 不能作为可信版本/文件清单；泄露构建路径 | **P0** |
| I-08 | 安装包安装后不自动注册 AddIn | NSIS PostInstall 调 `Install-Moyu` 未传 `-RegisterCorelDrawAddIn`；注册需另行脚本/清单 | 用户安装后不会自动出现在 CorelDRAW，产品安装流程不闭环 | **P1** |
| I-09 | 旧“更新”只换模块，不换 Shell/App | `AddonEntry.cs:243-362` 走 `ModuleUpdateService`；模块安装到 `Addons\...\modules` | 无法交付完整安装包更新；Shell 仍旧 | **P0 产品差距** |
| I-10 | 旧更新依赖 Host 已 Ready | `AddonEntry.cs:249-258` | Host 启动失败时不能检查/修复更新 | **P1** |
| I-11 | 下载是内存 byte[]，无进度/取消 | `CloudApiClient.DownloadArtifact` 读入 `MemoryStream`（`CloudApiClient.cs:564-601`）；`ModuleDownloader` 同样内存 | 130MB+ 安装包内存峰值、无进度/取消、无法重试/断点 | **P0 体验/资源** |
| I-12 | 版本号多处硬编码 | `CloudRuntime.cs:33`、`CloudGateRuntime.cs:24,50`、`ModuleBootstrapper.cs:27-28`、`CloudApiClient.cs:580,643` 均 `0.1.0`；仓库根无 `VERSION` 文件 | 新旧版本比较、User-Agent、兼容性判断可能不一致 | **P0 正确性** |
| I-13 | 当前 `Release` 发布不验签/不复算制品 | `admin-ops.service.ts:31-60` 直接写管理员入参 `sha256/downloadUrl` | 不能作为签名更新源；Admin 可发布任意 URL/hash | **P0 供应链** |
| I-14 | 安装后无可靠 installed state/回滚 | `install-manifest.json` 只记录路径/注册信息（`Install-Moyu.Cdr.ps1:363-386`），无版本、包 hash、签名、备份 | 更新失败无法判断当前版本/自动恢复 | **P1** |
| I-15 | 生产模块根为空、生产签名未启用 | `clients/cdr/src/Cloud/Trust/root-keys.json` 为 `{}`；旧报告已记录 | 旧模块首装 fail-closed；不能把旧模块签名当作新包签名 | **P0（旧链）** |
| I-16 | 契约仍 FAIL | 本轮复跑：`validate-cdr-cloud` actual 18 vs expected 17（多 `GET /modules/keyring`）；`validate-platform-matrix` 34 vs 36，缺 `GET /modules/keyring` 与 `GET /modules/download/{ticket}` | 完整契约门禁不能 PASS；本轮禁止修 | **P1 既有** |
| I-17 | 真实宿主/WPF/3xx 未验证 | 旧报告/本轮均未操作真实 CorelDRAW | 不能宣称安装、点击、取消、关闭流程已验证 | **P0 验收** |

---

## 9. 服务端现状与复用判断

| 能力 | 当前状态 | 处置建议 |
| --- | --- | --- |
| 权益 catalog | `/modules/catalog` 有 Bearer+Device，返回模块与 latestRelease | 保留权益列表；`latestRelease` 可继续只读，不用于安装包更新 |
| 模块 release | `/modules/release`、`ModuleRelease`、PSS/artifact 校验 | 旧热更新链；停止新发布，保留历史只读；不扩展现有 `ModuleUpdateService` |
| 模块下载票据 | HS256 120 秒，绑定 user/device/module/host/version/release/hash/size | 旧链；多实例共享 secret 未证明；新安装包不使用 |
| 模块 keyring | `/modules/keyring` 无 Bearer/Device；只返回公共材料 | 旧链；不要当安装包信任根；当前契约漂移包含它 |
| 模块 artifact store | `MODULE_ARTIFACT_ROOT` 本地只读目录，max 512MB | 思路可复用；新安装包需要内容寻址、不可覆盖、生产对象存储 |
| 产品 `Release` | 管理员提交 sha/url，无签名、无制品读取 | 可复用表语义，必须替换发布/验证服务；旧行标记 `legacy-unverified` |
| `ModuleCatalogService.list` | 只给 `canExecute` 模块 latestRelease | 权益 UI 保留；更新检查走独立公开 `/releases/latest` |
| Admin 权限 | `release.write` + step-up | 新发布继续使用；禁止放宽；发布需审计 artifact digest/version/reason |

**服务端最小新增：** `UpdateManifestCodec`/verifier（Node）、`Release` 新字段或迁移、`/releases/latest`、不可覆盖制品下载、Admin 发布验证、手动页数据接口/页面。不要新增服务端签名私钥；服务端只验签。

**数据库：** 建议扩展现有 `Release`（字段：`forceUpdate/minShellVersion/manualUrl/manifestJson/manifestHash/signature/signatureKeyId/signatureAlgorithm/verificationStatus/verifiedAt/verifiedBy/artifactKey/sequence/compatibilityJson`），把现有行默认 `legacy-unverified`；不新建并行 `AppRelease` 表，除非评审认为 `Release` 历史含义不可复用。任何迁移只在本地测试库执行，生产迁移另行批准。

---

## 10. 正常加载迁移方案（推荐）

### 10.1 目标加载顺序

1. `%ProgramFiles%\Moyu\Cdr\App\Moyu.Cdr.AddonShell.dll` 由 CorelDRAW 加载（受 ACL 保护）。
2. Shell 读取 `%ProgramFiles%\Moyu\Cdr\package-manifest.json`，验证更新根签名和 `App` 文件 hash。
3. Shell 从固定 `App\Moyu.Cdr.Host.dll` `Assembly.LoadFrom`；注册 `AssemblyResolve`，每个候选按已签名清单校验。
4. 调 Host `ShowFromExternal`，等 Ready/面板可见；不再写 `active.json`/attempt；如需失败闩锁，由 Shell 进程内 `StartupAttemptGuard` 处理。
5. 安装器写 `install-state.json`（版本、包 hash、安装时间、备份路径、签名 keyId）；Shell 只读展示，不把不可信 state 当信任源。

### 10.2 为什么可行

- 安装包已把 Host 及其依赖复制到 `App`（`Invoke-MoyuPackage.ps1:137-139`；`Install-Moyu.Cdr.ps1:241-255`）。
- `Host` 被 Shell 反射调用，不要求位于版本目录；当前路径是 `ModuleBootstrapper` 选择的结果，不是 CLR 硬约束。
- `ModuleLoadGate` 的核心是“先验清单再 LoadFrom”；改为 App 清单后仍能保护 DLL/依赖。
- `ModuleLayout` 的安装根识别可迁移；`active/attempt/version-state` 可移除。
- 当前唯一的物理 Host 模块使“固定 App Host”不会破坏多模块分发，因为本来就没有多模块 DLL。

### 10.3 必须保留的验证

- 真实 CorelDRAW 中 Shell 的 `Assembly.Location` 是否在 App；`BaseDirectory` 仍是 Corel 程序目录。
- `AssemblyResolve` 在 Host 依赖（Core/Bridge/Infrastructure/WebView2）加载时是否命中 App；未列入清单的依赖必须拒绝。
- Shell/Cloud 在预加载阶段无法自验签的残余风险；Program Files ACL 是否足够。
- 多 CorelDRAW 版本同时安装/注册路径；x64 进程；用户切换。
- 旧 `Addons\Moyu.Cdr` 存在时新 Shell 是否完全忽略；不能误读旧 active。

### 10.4 迁移前不得做的事

- 不能先删除 `ModuleBootstrapper` 再改 Shell，否则当前安装直接不可启动。
- 不能把 `ModuleLoadGate` 简单改成“只检查 App 是否存在”；必须保留文件清单/签名校验。
- 不能把 `AssemblyResolve` 删除；Corel 的 CLR 探测目录不是 App。
- 不能把 `ModuleStartupGate` 直接复用为安装包更新锁；语义不同。

---

## 11. 风险登记册

| ID | 风险 | 等级 | 现状 | 关闭条件 |
| --- | --- | --- | --- | --- |
| R-01 | 生产包无首装载荷，首次点击失败 | P0 | 已证实 | 新安装包不再依赖 Payload；安装后 Health check/HostHarness + 真实 Corel 验证 |
| R-02 | 安装器覆盖运行中 CorelDRAW/App | P0 | 已证实 | preflight 等待关闭 + 目录替换 + 安装器实测 |
| R-03 | 无 Authenticode/元数据签名 | P0 | 已证实 | CI 签名、运行时 WinVerifyTrust、根签名验签 |
| R-04 | Shell/Cloud 预加载无密码学保护 | P0 | 已证实 | Program Files ACL 或技术负责人接受残余风险；不能宣称已闭合 |
| R-05 | 无完整安装包更新客户端 | P0 | 已证实 | T4-08 更新器 + 安装器 E2E |
| R-06 | 旧客户端无法自动迁移 | P0 | 高置信 | 技术负责人批准外部迁移/过渡方案；不能靠旧 Shell 自动更新 |
| R-07 | 生产密钥/证书托管未定 | P0 | 未知 | D-08 批准；离线根 + 代码签名证书方案落地 |
| R-08 | 版本号多源硬编码 | P0 | 已证实 | 单一版本源 + 构建注入 + 全链路断言 |
| R-09 | 服务端发布可写任意 URL/hash | P0 | 已证实 | 新发布验证服务 + 不可覆盖 artifact |
| R-10 | 安装失败/运行失败恢复不足 | P1 | 已证实 | 安装器回滚 + 旧安装器保留 + 修复流程 |
| R-11 | 下载内存/无进度/无取消 | P1 | 已证实 | 流式下载器 + 取消测试 |
| R-12 | 旧更新依赖 Host Ready | P1 | 已证实 | 新更新器与 Host 解耦 |
| R-13 | package-manifest 无签名/绝对路径 | P1 | 已证实 | 签名清单 + 构建隐私清理 |
| R-14 | 契约 FAIL | P1 | 已证实 | 另行批准修复；本轮不修 |
| R-15 | 旧模块 keyring 空/票据多实例 | P1（旧链） | 已证实/未证明 | 旧链退出或另行修复；不阻塞新包设计但阻塞旧链发布 |
| R-16 | 真实 Corel/WPF/多版本未验证 | P0（验收） | 未验证 | T4-09 真实验收 |
| R-17 | 安装器未自动注册 AddIn | P1 | 已证实 | 新安装器注册清单/确认流程 |
| R-18 | 安装路径可自定义到用户目录 | P1 | 已证实 | 生产限制路径或明确风险接受 |
| R-19 | 旧 Addons/active 残留误读 | P1 | 未验证 | 新 Shell 不读旧状态；迁移测试 |
| R-20 | 自动/手动制品漂移 | P0 | 设计未实现 | 单 artifact + CI 双 URL digest 测试 |
| R-21 | 强制更新绕过（关闭窗口继续用） | P0 | 设计未实现 | 强制态阻止 Host 启动 + 真实 UI 测试 |
| R-22 | 回放旧签名元数据降级/阻断 | P1 | 设计未实现 | `sequence` + 版本单调 + 测试 |
| R-23 | 下载 URL 被篡改/开放重定向 | P0 | 设计未实现 | HTTPS + 主机 allowlist + 禁用凭据 + 重定向策略 |
| R-24 | 多 CorelDRAW 版本进程/注册冲突 | P1 | 未验证 | 进程枚举/版本矩阵/注册清单 |
| R-25 | 卸载/升级旧版本清理破坏回滚 | P1 | 未验证 | 重命名保留旧 Addons/App，不立即删除 |

---

## 12. T4-06～T4-09 重划

### 12.1 T4-06：审计与架构裁决（本轮）

**状态：AUDIT COMPLETE — IMPLEMENTATION NOT STARTED。**

- 交付：本报告。
- 关闭/挂起：上一轮 endpoint 整改 `T4-06-endpoint-consistency-remediation-report.md` 继续 PARTIAL；旧模块签名/热更新验收不因产品决策改写历史，也不能当作新更新架构通过。
- 出口条件：技术负责人批准本报告的目标架构、安装位置、信任链、旧客户端迁移方向和 Git 基线处理。
- 禁止：本阶段不写实现、不改契约、不提交、不启动 T4-07。

### 12.2 T4-07：更新发布链与信任根

**目标：** 先打通“可签名、可验证、可发布、自动/手动同一制品”的供应链；不接客户端 UI、不替换安装器。

建议交付：
1. 单一版本源（如 `version.json`/Directory.Build.props），注入 Assembly/File/InformationalVersion、User-Agent、更新器；删除多源硬编码。
2. `UpdateManifestV1` canonical codec + Node/C# 共享测试向量；严格 JSON/重复 key/未知字段拒绝。
3. `UpdateRootTrust` 双内置根（测试根，生产根空/fail-closed）；与模块根分开。
4. `package-manifest.json` 签名版（无绝对路径，文件 hash/大小）；安装器/Shell 共用。
5. `Release` 模型/迁移（本地测试库）与 `/releases/latest` 公开只读接口。
6. Admin 发布：artifact + signed manifest + Authenticode 证据；服务端复算 hash/验签/版本单调/不可覆盖/step-up/审计。
7. CI 构建/签名/发布：Authenticode 测试证书、包清单签名、自动/手动 URL 同 SHA 校验。
8. 契约与平台矩阵同步（T4-07 内按新接口更新；不得再让 keyring/download 漂移扩大）。
9. 手动下载页数据接口/页面骨架，展示版本、SHA、大小、签名者、兼容性。

验收：
- 测试 release 可发布、可撤回 latest、不可覆盖同版本。
- 根签名坏、hash 不符、URL 非 HTTPS、版本倒退、重复版本均拒绝。
- 自动/手动 URL 原始字节 SHA-256 一致。
- 包清单签名/文件 hash 在测试安装目录可验证。
- 生产根仍为空或 fail-closed；未启用生产私钥。

### 12.3 T4-08：客户端更新器 + 完整安装包加载迁移

**目标：** 让 Shell 独立于 Host 完成更新，并让正常加载从版本目录迁移到固定 App；安装器可安全替换完整包。

建议交付：
1. `UpdateChecker`：公开签名元数据；版本/强制/最低 Shell/Corel 兼容性评估；Host 未 Ready 也能运行。
2. `UpdateDialog`：三选择、强制态、手动页、第二确认；`UpdateConfirmationPolicy` 语义迁移。
3. `UpdateDownloader`：流式、进度、取消、重试、大小/Content-Length 校验、临时文件清理。
4. `IntegrityVerifier`：SHA-256/大小、根签名、包清单、Authenticode/WinVerifyTrust/签名者指纹。
5. `InstallLauncher`：只在第二确认后启动；检测 CorelDRAW 运行；不传 token；错误反馈。
6. `UpdateStateStore`：检查时间、跳过版本、待安装器、最高 sequence、失败原因；原子写。
7. 安装器/NSIS/Install 脚本：preflight 等待 CDR、staging、App 备份/替换/失败回滚、注册、旧 Addons 重命名、install-state。
8. `PackageAssemblyLoader`/`PackageIntegrityGate`：固定 App Host + `AssemblyResolve` + 包清单校验；`ModuleBootstrapper` 从生产调用移除。
9. 停用旧更新菜单/旧 `ModuleUpdateService` 生产调用；不扩展旧服务；旧代码暂留归档。
10. 安装位置/配置迁移：Program Files 二进制 + LocalAppData 用户数据；安装器路径/ACL。
11. 单元/集成/HostHarness/安装器模拟；不操作真实 CorelDRAW（留 T4-09）。

验收：
- 自动下载进度/取消不产生安装；取消后无新进程、无残留执行文件。
- 坏 hash/坏签名/坏 Authenticode/非 HTTPS/错误签名者全部拒绝，且不启动安装器。
- 第二确认关闭/ESC/取消时 `Process.Start` 0 次。
- 安装器模拟：CorelDRAW 进程存在时等待/取消；替换失败回滚旧 App；成功写 install-state。
- 正常加载：固定 App Host + 包清单门禁 + AssemblyResolve 六场景通过；旧 active/attempt 不再写。
- 旧更新路径生产调用为 0；测试可保留但不得作为产品入口。
- 所有实现未提交前仍为工作区验证；T4-08 不宣称生产可用。

### 12.4 T4-09：真实宿主验收与发布就绪

**目标：** 在隔离真实 CorelDRAW 环境完成全链路验收，并做生产发布/迁移/回滚演练；不把 Harness 当真实宿主。

建议交付/验收：
1. 真实 CorelDRAW 多版本矩阵：加载 Shell、Host Ready、面板可见、Bridge/COM、关闭/重启。
2. 自动更新全链路：签名测试元数据 -> 下载 -> 进度/取消 -> hash/包清单/Authenticode -> 第二确认 -> 安装器等待关闭 -> App 替换 -> 重启 -> 新版本 Ready。
3. 手动链路：官网/下载页与自动同一 SHA；手动安装；安装后仍验签/包清单。
4. 强制更新：关闭窗口后 Host 不启动；手动 fallback 可用；最低 Shell 态；不兼容 Corel 态。
5. 故障矩阵：断网、超时、部分下载、取消、hash 错、元数据签名错、包清单错、Authenticode 错、安装器退出非 0、替换失败回滚、运行期 Host 失败修复。
6. 旧客户端迁移演练：旧模块版 -> 完整安装包；旧 Addons/active 残留不误读；至少保留一回滚路径。
7. 生产就绪：D-08/D-09 密钥/证书托管、制品存储/CDN、离线根、签名机、CI 签名、监控/日志、发布/撤回/回滚 SOP、密钥轮换演练。
8. 旧模块链退出：确认生产调用 0、旧接口停止新发布、数据/文档归档方案获批；删除动作另行批准，不在审计阶段执行。
9. 文档同步：PROJECT_MAP/ARCHITECTURE/AGENTS/验收清单/发布手册。

**出口：** 技术负责人签字验收；在此之前不得称“已生产可用”。

### 12.5 最小可交付版本

**M1（可对外的最小完整版）** 必须同时具备：
- 签名更新元数据 + Authenticode 安装器 + 签名包清单；
- 自动与手动同制品；
- 自动下载进度/取消；
- 完整性/签名失败拒绝；
- 第二确认后才启动安装器；
- 安装器检测/等待 CorelDRAW 关闭；
- 完整 App 替换 + 安装器失败回滚；
- 重启 CorelDRAW 生效；
- 强制/最低 Shell/Corel 兼容性由签名元数据控制；
- 固定 App Host 加载 + 包清单门禁。

**不作为 M1 必需：** 断点续传、差分更新、后台静默安装、自动重启 CorelDRAW、跨版本自动回退、复杂灰度/遥测。它们可后置，但不能替代 M1 的安全/确认/关闭/回滚项。

---

## 13. 生产发布前安全清单

- [ ] 版本单一来源，Assembly/File/User-Agent/更新器/安装包/NSIS 全部一致。
- [ ] 更新元数据由离线根私钥签名；服务端/Admin/仓库无私钥。
- [ ] 安装器 Authenticode SHA-256 + RFC3161 时间戳；签名者指纹与 Shell 内置 pin 匹配。
- [ ] 安装包内 `package-manifest` 无绝对路径、已签名、文件 hash/大小完整。
- [ ] 自动/手动 URL 同 artifact、同 SHA、同 size；CI 双 URL 实测。
- [ ] 制品 URL HTTPS、内容寻址、不可覆盖、旧版本可回滚。
- [ ] 安装根位于 Program Files/受 ACL 保护；用户数据在 LocalAppData。
- [ ] 安装器 preflight 枚举所有 CorelDRAW，等待关闭，不杀进程；失败自动回滚 App。
- [ ] 第二确认前不 `Process.Start`；取消/关闭/ESC 均不安装。
- [ ] 强制更新关闭窗口后 Host 不启动；手动 fallback 可用；不兼容/最低 Shell 明确提示。
- [ ] `sequence`/版本单调，防旧签名回放；撤回只停止 latest，不假装回收。
- [ ] 真实 CorelDRAW 多版本矩阵、旧客户端迁移、回滚、密钥轮换演练均有证据。
- [ ] 旧模块 release/keyring/ticket 停止新发布；旧 `Addons` 不误读；删除旧代码另获批准。
- [ ] 日志无 token/密钥/用户隐私；错误可定位 releaseId/阶段。
- [ ] 契约、平台矩阵、Admin 权限/step-up、审计通过。
- [ ] 文档、验收清单、发布/回滚 SOP 同步。

---

## 14. 需要技术负责人裁决的问题

| 编号 | 问题 | 本报告建议 |
| --- | --- | --- |
| D-01 | 生产安装到 Program Files（UAC）还是继续 LocalAppData？ | 选 Program Files 二进制 + LocalAppData 数据；否则必须书面接受 Shell/Cloud 预加载不可保护 |
| D-02 | 当前只有 Host 一个物理模块；未来是否需要独立签名的功能模块？ | 当前按完整安装包；如未来需要，另立模块体系，不与安装包更新混用 |
| D-03 | 更新信任链是否采用“双内置根 + 固定 Authenticode pin”，v1 不做 update keyring？ | 建议采用；keyring 仅在需要在线吊销/高频轮换时另立 |
| D-04 | `/releases/latest` 和安装包是否公开只读？ | 建议公开；否则未登录/授权异常用户无法更新，手动页一致性也难保证 |
| D-05 | 旧客户端如何迁移？ | 建议官网/下载页/外部通知的手动迁移为最小方案；一次性过渡包需单独批准，不能扩旧 ModuleUpdateService |
| D-06 | 安装失败之外的运行期失败，是否要求自动回退？ | M1 只保证安装器失败回滚 + 旧安装器保留；运行期自动回退需另立版本启动器，成本高 |
| D-07 | 当前 75 项混合工作区如何进入 T4-07？ | 需技术负责人给提交边界/隔离基线；本报告不 commit、不 stash、不 checkout |
| D-08 | 生产更新根私钥、Authenticode 证书/HSM、时间戳服务如何托管？ | 离线根 + 受控签名机/HSM；服务端/仓库无私钥；具体供应商待批准，不虚构 |
| D-09 | 生产制品存储/CDN 使用什么？ | 需支持 HTTPS、内容寻址、不可覆盖、访问日志；具体供应商待批准 |

---

## 15. 审计结论

1. **正常插件加载机制可以保留，但必须从“模块版本目录 + active/attempt + 首装载荷”迁移为“受保护 App 内固定 Host + 包清单完整性门禁”。**
2. **旧运行时模块热更新正式退出产品；旧代码目前仍被正常启动链引用，不能凭类名删除，必须先迁移、再证明零调用、最后归档/移除。**
3. **新更新机制必须是完整安装包 + 独立签名元数据 + Authenticode + 同制品自动/手动 + 用户二次确认 + 安装器等待关闭 CorelDRAW + 重启生效。**
4. **当前仓库存在多项 P0 发布阻塞，尤其是缺 Payload、运行中覆盖 App、无 Authenticode/独立签名、用户可写预加载目录、旧客户端无法自动迁移。**
5. **本报告不批准 T4-07，不批准任何代码实施，不把旧 383 项测试/旧 endpoint 报告当成新架构验收。**

**AUDIT COMPLETE — IMPLEMENTATION NOT STARTED**

---

## 附录 A：审计开始时完整工作区清单（75 项，`-uall`）

> `git status --short` 为 72 项，因为未跟踪目录被折叠；下表为 `--porcelain=v1 -uall` 的 75 项。本报告新增后总数再加 1 项（本报告自身，未跟踪）。

| 状态 | 文件 |
| --- | --- |
| M | `admin-web/src/api/types.ts` |
| M | `admin-web/src/pages/ModuleReleasesPage.tsx` |
| M | `admin-web/tests/module-releases-page.test.tsx` |
| M | `clients/cdr/Moyu.Cdr.sln` |
| M | `clients/cdr/build/scripts/Invoke-MoyuNsisInstaller.ps1` |
| M | `clients/cdr/build/scripts/Invoke-MoyuPackage.ps1` |
| M | `clients/cdr/build/scripts/Test-MoyuPackage.ps1` |
| M | `clients/cdr/build/scripts/Test-MoyuReleaseInstall.ps1` |
| M | `clients/cdr/docs/ARCHITECTURE.md` |
| M | `clients/cdr/installer/Get-MoyuCorelRegistrationPlan.ps1` |
| M | `clients/cdr/installer/Get-MoyuCorelRegistrationPreview.ps1` |
| M | `clients/cdr/installer/Install-Moyu.Cdr.ps1` |
| M | `clients/cdr/installer/Test-MoyuInstallPrerequisites.ps1` |
| M | `clients/cdr/src/AddonShell/Addons/AddonEntry.cs` |
| M | `clients/cdr/src/Cloud/CloudApiClient.cs` |
| M | `clients/cdr/src/Cloud/ICloudAccessGate.cs` |
| M | `clients/cdr/src/Cloud/Modules/ModuleInstaller.cs` |
| M | `clients/cdr/src/Cloud/Modules/ModuleKeyringCache.cs` |
| M | `clients/cdr/src/Cloud/Modules/ModuleLoadGate.cs` |
| M | `clients/cdr/src/Cloud/Modules/ModuleTrustStore.cs` |
| M | `clients/cdr/src/Cloud/Moyu.Cdr.Cloud.csproj` |
| M | `clients/cdr/src/Core/Bridge/BridgeDispatcher.cs` |
| M | `clients/cdr/src/Core/Composition/CloudRuntime.cs` |
| M | `clients/cdr/src/Core/Tools/Cloud/CloudCatalogCommands.cs` |
| M | `clients/cdr/src/Host/Addons/AddonEntry.cs` |
| M | `clients/cdr/src/Shared/ErrorCodes.cs` |
| M | `clients/cdr/src/Shared/RuntimeStateMapper.cs` |
| M | `clients/cdr/tests/HostHarness/Moyu.Cdr.HostHarness/Moyu.Cdr.HostHarness.csproj` |
| M | `clients/cdr/tests/HostHarness/Moyu.Cdr.HostHarness/Program.cs` |
| M | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/BridgeCloudGateTests.cs` |
| M | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/BridgeDispatcherTests.cs` |
| M | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleInstallerGateTests.cs` |
| M | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/Moyu.Cdr.Tests.csproj` |
| M | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/PermissiveCloudGate.cs` |
| M | `contracts/admin-api.v1.json` |
| M | `contracts/validate-admin-api.mjs` |
| M | `docs/archive/phase4/T4-06-final-acceptance-report.md` |
| M | `server/src/catalog/module-catalog.module.ts` |
| M | `server/test/admin.e2e-spec.ts` |
| ?? | `admin-web/src/pages/moduleReleasePayload.ts` |
| ?? | `admin-web/tests/module-release-payload.test.ts` |
| ?? | `clients/cdr/src/AddonShell/Addons/UpdateConfirmationPolicy.cs` |
| ?? | `clients/cdr/src/Cloud/CloudGateRuntime.cs` |
| ?? | `clients/cdr/src/Cloud/CloudTransportErrorClassifier.cs` |
| ?? | `clients/cdr/src/Cloud/Modules/CloudEndpointConfig.cs` |
| ?? | `clients/cdr/src/Cloud/Modules/InstalledModuleLoader.cs` |
| ?? | `clients/cdr/src/Cloud/Modules/ModuleActivationStore.cs` |
| ?? | `clients/cdr/src/Cloud/Modules/ModuleBootstrapper.cs` |
| ?? | `clients/cdr/src/Cloud/Modules/ModuleKeyringRefreshService.cs` |
| ?? | `clients/cdr/src/Cloud/Modules/ModuleOperationCoordinator.cs` |
| ?? | `clients/cdr/src/Cloud/Modules/ModulePackageIndex.cs` |
| ?? | `clients/cdr/src/Cloud/Modules/ModuleRootTrust.cs` |
| ?? | `clients/cdr/src/Cloud/Modules/ModuleRuntimeGuard.cs` |
| ?? | `clients/cdr/src/Cloud/Modules/ModuleStartupGate.cs` |
| ?? | `clients/cdr/src/Cloud/Modules/ModuleUpdateService.cs` |
| ?? | `clients/cdr/src/Cloud/Modules/ModuleVersionStateStore.cs` |
| ?? | `clients/cdr/src/Cloud/Trust/root-keys.json` |
| ?? | `clients/cdr/tests/Fixtures/SmokeAncillary/Moyu.Cdr.Smoke.Ancillary.csproj` |
| ?? | `clients/cdr/tests/Fixtures/SmokeAncillary/SmokeAncillaryApi.cs` |
| ?? | `clients/cdr/tests/Fixtures/SmokeMain/Moyu.Cdr.Smoke.Main.csproj` |
| ?? | `clients/cdr/tests/Fixtures/SmokeMain/SmokeMainApi.cs` |
| ?? | `clients/cdr/tests/HostHarness/run-module-bootstrap-smoke.ps1` |
| ?? | `clients/cdr/tests/HostHarness/run-module-load-smoke.ps1` |
| ?? | `clients/cdr/tests/Support/ModuleTestSupport.cs` |
| ?? | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/CloudTransportErrorClassifierTests.cs` |
| ?? | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/EndpointConsistencyTests.cs` |
| ?? | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleBootstrapTests.cs` |
| ?? | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleKeyringRefreshServiceTests.cs` |
| ?? | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleUpdateServiceTests.cs` |
| ?? | `docs/archive/phase4/P0-T4-05-readonly-verification.md` |
| ?? | `docs/archive/phase4/T4-05-final-readonly-review.md` |
| ?? | `docs/archive/phase4/T4-05-final-scope-review.md` |
| ?? | `docs/archive/phase4/T4-06-endpoint-consistency-remediation-report.md` |
| ?? | `docs/archive/phase4/T4-06-step3-supplement-readonly-review.md` |
| ?? | `server/test/module-test-package.ts` |

---

## 附录 B：关键证据索引

| 主题 | 证据 |
| --- | --- |
| Corel 加载 Shell | `clients/cdr/src/AddonShell/Addons/AddonEntry.cs`；`Install-Moyu.Cdr.ps1:266,334` |
| Shell -> Host | `AddonEntry.cs:161-198`；`Host/Addons/AddonEntry.cs:157-169` |
| Host 生命周期 | `Host/Startup/MoyuCdrAddIn.cs:10-14`；`Host/Lifecycle/PluginLifecycleManager.cs:80-100` |
| 版本激活/回退 | `ModuleBootstrapper.cs:82-192`；`ModuleActivationStore.cs:109-235` |
| 首装载荷 | `ModuleBootstrapper.cs:219-315`；`Install-Moyu.Cdr.ps1:315-326` |
| 加载门禁 | `ModuleLoadGate.cs:11-52`；`InstalledModuleLoader.cs:18-107` |
| 版本 keyring 窗口 | `ModuleVersionStateStore.cs:10-35` |
| 进程内启动闩锁 | `ModuleStartupGate.cs:12-23`；`AddonEntry.cs:142-207` |
| 运行中 key 吊销 | `ModuleRuntimeGuard.cs:17-113`；`BridgeDispatcher.cs` |
| 启动/更新互斥 | `ModuleOperationCoordinator.cs:5-49`；`AddonEntry.cs:148,260` |
| 旧更新流程 | `AddonEntry.cs:243-362`；`ModuleUpdateService.cs:27-208` |
| 模块下载内存 | `CloudApiClient.cs:564-601`；`ModuleInstaller.cs:21-56` |
| 当前安装包生成 | `Invoke-MoyuPackage.ps1:96-199`；`Invoke-MoyuNsisInstaller.ps1:107-170` |
| NSIS 安装 | `Moyu.Cdr.nsi:29,72,211-257` |
| 安装脚本删除/复制 App | `Install-Moyu.Cdr.ps1:277-326` |
| 安装清单 | `Install-Moyu.Cdr.ps1:363-386` |
| 生产模块根为空 | `clients/cdr/src/Cloud/Trust/root-keys.json` |
| 服务端模块发布 | `server/src/catalog/module-catalog.service.ts:290-403` |
| 服务端模块目录/下载 | `module-catalog.controller.ts:15-72`；`module-catalog.service.ts:29-62` |
| 服务端产品 Release | `server/prisma/schema.prisma:269-289`；`admin-ops.service.ts:31-60`；`ops/releases.service.ts:34-72` |
| 版本硬编码 | `CloudRuntime.cs:33`；`CloudGateRuntime.cs:24,50`；`ModuleBootstrapper.cs:27-28`；`CloudApiClient.cs:580,643` |
| 旧契约漂移 | 本轮复跑 `validate-cdr-cloud`/`validate-platform-matrix` 输出 |

---

## 附录 C：未验证与未知

- 真实 CorelDRAW 是否允许从受保护 App 直接加载 Host，以及 `AssemblyResolve` 的真实依赖探测顺序。
- CorelDRAW 多版本安装/注册/进程路径的完整矩阵；哪些版本需要单独注册。
- 生产代码签名证书类型/提供商、HSM/签名服务、时间戳服务；当前仓库无生产证书。
- 生产密钥托管设施（D-08）、制品存储/CDN 供应商（D-09）未确认；本报告不虚构 KMS/云厂商。
- 旧用户规模、升级渠道、是否有客服/运营触达能力；决定手动迁移方案。
- 用户是否接受每次更新 UAC；若不可接受，需要重新评估安装位置/权限模型。
- 服务端多实例 ticket secret 共享（旧模块链）；旧链若继续运行必须证明。
- 真实 3xx、真实设备票据、真实 HTTPS、真实 WPF 取消/关闭交互。
- 现有 `Release` 表历史数据能否安全扩展；数据库迁移未执行。
- 运行期 Host 失败的修复体验；是否建设独立修复器/版本启动器，需产品决策。

---

**AUDIT COMPLETE — IMPLEMENTATION NOT STARTED**
