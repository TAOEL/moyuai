# T4-08 开工准备：现状审计

- 审计日期：2026-11-29
- 仓库：`C:\Users\Administrator\Desktop\DEo\doubao\刀`
- 当前分支：`feat/t4-07-update-supply-chain`
- 当前 HEAD：`a06521a2547227d7bedd0120a50c41118ff02949`
- 任务性质：只读盘点和开工准备；未写代码、未改测试、未提交

## 0. 结论先行

1. 仓库内**没有独立的 T4-08 任务书**。目前可执行的最新口径是 `docs/phase4/T4-06-update-architecture-impact-audit.md` 第 12.3 节：**T4-08 = 客户端更新器 + 完整安装包加载迁移**。
2. `docs/phase4/T4-05-20-global-audit.md` 里的旧口径把 T4-08 写成“模块下载服务”，已被 T4-06 的“T4-06～T4-09 重划”取代；两份文档冲突，不能同时执行。
3. 客户端更新器主体**不存在**：没有 `UpdateChecker`、`UpdateDownloader`、`InstallLauncher`、`UpdateStateStore`、固定 App 包加载门禁；只有发布契约模型、验签函数和旧的模块热更新入口。
4. 安装器现状与 T4-08 验收冲突：当前是 `RequestExecutionLevel user` + `%LOCALAPPDATA%`，`-Force` 会直接 `Remove-Item -Recurse -Force` 删除 `App`，没有 staging 备份回滚，也没有普通安装时的 CorelDRAW 进程保护。
5. 开工前有一个硬阻塞：当前工作区仍有 **30 条未提交条目**，其中安装器、Host、发布工具与 T4-08 要改的文件重叠。T4-08 不能在这个脏工作区上直接开发。
6. 生产根信任、生产 Authenticode 证书、生产对象存储/CDN 都未配置。T4-08 只能使用测试材料和本机隔离环境，不能宣称生产可用。

## 1. 口径与冲突

| 来源 | 对 T4-08 的定义 | 判定 |
| --- | --- | --- |
| `docs/phase4/T4-06-update-architecture-impact-audit.md` §12.3 | 客户端更新器 + 完整安装包加载迁移 | **最新口径，建议采用** |
| `docs/phase4/T4-07-implementation-report.md` §12 | 客户端更新器接入 Release API、根信任固定、下载/校验/安装/回滚/旧客户端迁移 | 与 T4-06 一致 |
| `docs/phase4/T4-05-20-global-audit.md` §T4-08 | 模块下载服务：字节下载、Range、下载鉴权、存储抽象 | 旧口径，已被重划覆盖 |

T4-06 §12.3 的 11 项建议交付包括：

1. `UpdateChecker`：公开签名元数据；版本/强制/最低 Shell/Corel 兼容性评估；Host 未 Ready 也能运行。
2. `UpdateDialog`：三选择、强制态、手动页、第二确认；`UpdateConfirmationPolicy` 语义迁移。
3. `UpdateDownloader`：流式、进度、取消、重试、大小/Content-Length 校验、临时文件清理。
4. `IntegrityVerifier`：SHA-256/大小、根签名、包清单、Authenticode/WinVerifyTrust/签名者指纹。
5. `InstallLauncher`：只在第二确认后启动；检测 CorelDRAW 运行；不传 token；错误反馈。
6. `UpdateStateStore`：检查时间、跳过版本、待安装器、最高 sequence、失败原因；原子写。
7. 安装器/NSIS/Install 脚本：preflight 等待 CDR、staging、App 备份/替换/失败回滚、注册、旧 Addons 重命名、install-state。
8. `PackageAssemblyLoader`/`PackageIntegrityGate`：固定 App Host + `AssemblyResolve` + 包清单校验；`ModuleBootstrapper` 从生产调用移除。
9. 停用旧更新菜单/旧 `ModuleUpdateService` 生产调用；旧代码暂留归档。
10. 安装位置/配置迁移：Program Files 二进制 + LocalAppData 用户数据；安装器路径/ACL。
11. 单元/集成/HostHarness/安装器模拟；不操作真实 CorelDRAW（留 T4-09）。

## 2. Git 与工作区基线

### 2.1 已确认

| 项目 | 实际值 |
| --- | --- |
| 分支 | `feat/t4-07-update-supply-chain` |
| HEAD | `a06521a2547227d7bedd0120a50c41118ff02949` |
| 最近提交 | `fix: 关闭 T4-07 试用 Authenticode evidence 陈旧重放风险` |
| 暂存区 | 空 |
| 未提交条目 | 30 条：18 个已跟踪修改 + 12 个未跟踪文件 |
| 删除/重命名/冲突 | 0 |

### 2.2 未提交条目

已跟踪修改：

- `clients/cdr/build/scripts/Invoke-MoyuPackage.ps1`
- `clients/cdr/build/scripts/New-MoyuNsisSkin.ps1`
- `clients/cdr/build/scripts/Test-MoyuPackage.ps1`
- `clients/cdr/installer/Install-Moyu.Cdr.ps1`
- `clients/cdr/src/Cloud/keys/license-keys.json`
- `clients/cdr/src/Core/Composition/CoreServiceFactory.cs`
- `clients/cdr/src/Host/Addons/AddonDockPanelHost.cs`
- `clients/cdr/src/Host/NativePanels/NativeToolWindow.cs`
- `clients/cdr/src/Host/NativePanels/NativeToolWindowManager.cs`
- `clients/cdr/tests/Unit/Moyu.Cdr.Tests/RapidOcrTests.cs`
- `docs/phase4/T4-07-authenticode-trust-boundary-remediation-2.md`
- `server/scripts/release-keygen.ts`
- `server/scripts/release-sign-authenticode.ts`
- `server/scripts/windows-key-acl.ts`
- `server/src/releases/package-release.service.ts`
- `server/src/releases/release.controller.ts`
- `server/test/release-public.e2e-spec.ts`
- `tools/release/Test-AuthenticodeEvidenceSigning.ps1`

未跟踪文件：

- `clients/cdr/tests/Unit/Moyu.Cdr.Tests/RetiredNativeToolTests.cs`
- `docs/phase4/T4-07-authenticode-trust-boundary-review.md`
- `docs/phase4/T4-07-historical-workspace-commit-plan.md`
- `docs/phase4/T4-07-historical-workspace-commit-result.md`
- `docs/phase4/T4-07-trial-package-handoff.md`
- `docs/phase4/T4-07-workspace-freeze-manifest.md`
- `docs/phase4/T4-07-workspace-freeze-verification.md`
- `server/scripts/authenticode-package-snapshot.ts`
- `server/scripts/release-key-directory.ts`
- `server/test/unit/authenticode-package-snapshot.spec.ts`
- `server/test/unit/authenticode-signing-entry.spec.ts`
- `server/test/unit/release-key-directory.spec.ts`

### 2.3 与 T4-08 的重叠风险

T4-08 必然要改 `Install-Moyu.Cdr.ps1`、`Moyu.Cdr.nsi`、`AddonEntry.cs`、`AddonDockPanelHost.cs`、`ModuleBootstrapper.cs`、构建脚本等；其中安装器和 `AddonDockPanelHost.cs` 当前已有未提交修改。若直接在同一工作区开发：

- 无法判断失败来自 T4-08 还是前序遗留；
- 提交时容易夹带历史改动；
- 回滚会同时影响两批工作。

**结论：T4-08 实施前必须先解决工作区隔离。** 本轮不处理这 30 条，等你决定隔离方式。

## 3. 代码与能力盘点

| 项目 | 判定 | 证据 | 迁移影响 |
| --- | --- | --- | --- |
| 公开 Release API | 已存在 | `server/src/releases/release.controller.ts`：`/releases/latest`、`/releases/:version`、`/releases/artifacts/...`；公开只读、不要求登录 | 客户端可直接接入，不需要新建发布服务 |
| 发布元数据契约 | 已存在 | `clients/cdr/src/Cloud/Releases/ReleaseContract.cs` 的 `ReleaseMetadataV1`、`PackageManifestV1` | 更新器复用，不另造第二套清单 |
| 元数据/清单验签 | 部分存在 | `ReleaseSignatureVerifier.VerifyMetadata`、`VerifyPackageManifest`、`VerifyPackageBytes` | 只接受显式传入的 PEM；没有根信任/keyring 链 |
| Release keyring 根信任 | 不存在 | `clients/cdr/src/Cloud/Releases` 下无 keyring 验签代码 | T4-08 必须补“根签名 -> 找 key -> 验签”链，不能只信服务端返回的公钥 |
| 更新检查器 | 不存在 | 无 `UpdateChecker`；只有旧 `ModuleUpdateService.FindUpdate` | 需要新组件 |
| 更新 UI | 不存在正式更新对话框 | `AddonEntry.OnCheckUpdateMenuClick` 用 `MessageBox`，且要求 `_hostReady` 才能检查 | 新更新器必须 Host 未 Ready 也能运行；旧入口要退役 |
| 下载器 | 不存在 | 只有旧模块 `CloudApiClient.DownloadArtifact`（票据下载，不是完整安装包） | 需要流式下载、进度、取消、重试、临时文件 |
| 完整性验证 | 部分存在 | 现有 C# 验签覆盖 metadata/manifest/package hash；无 Authenticode 客户端校验 | 需要 WinVerifyTrust + 签名者指纹 + trial/stable 策略 |
| 安装启动器 | 不存在 | 旧路径直接调用安装器；无第二确认后启动的统一组件 | 需要 `InstallLauncher` 与进程检测 |
| 更新状态存储 | 不存在 | 无 `UpdateStateStore`；旧模块有 active/attempt 文件 | 需要原子写、跳过版本、待安装器、失败原因 |
| 安装器替换/回滚 | 部分存在且不安全 | `Install-Moyu.Cdr.ps1` 在 `-Force` 下 `Remove-Item -Recurse -Force` 删除 `App` 后复制；无 staging/备份/回滚 | 必须重写替换顺序，先 staging 校验，再备份，再切换，失败回滚 |
| 安装位置 | 与目标冲突 | `Moyu.Cdr.nsi`：`RequestExecutionLevel user`、`InstallDir $LOCALAPPDATA\Moyu.Cdr` | 目标为 Program Files 二进制 + LocalAppData 用户数据，需 UAC/迁移/ACL |
| CorelDRAW 进程保护 | 部分存在 | `Install-Moyu.Cdr.ps1` 在注册写入前检查目标版本；普通安装/NSIS 未统一等待关闭 | 安装器 preflight 必须统一枚举/等待/取消，不静默杀进程 |
| 固定 App 加载 | 不存在 | 仍走 `ModuleBootstrapper`/active/attempt 的模块目录加载 | 需要 `PackageAssemblyLoader`/`PackageIntegrityGate`，并移除生产调用 |
| 旧模块热更新 | 已存在，待退役 | `ModuleUpdateService`、`AddonEntry` “检查更新”菜单 | T4-08 停用生产调用，代码暂留归档，不删除 |
| 手动下载页 | 不存在 | `user-web` 未发现 release/download 页面 | T4-08 是否补页面或只用外部链接，需要锁定 |
| 强制更新字段 | 不存在 | `ReleaseMetadataV1` 无 `mandatory`；只有 `minHostVersion`/`minClientVersion` | 需要决定“派生强制态”或升级契约；不能靠猜 |
| 测试证书 | 可用但未常驻 | `signtool.exe` 在 `C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64\`；PATH 中没有 | 测试脚本应显式使用完整路径；T4-08 可新建 CurrentUser 测试证书 |
| 构建工具 | 可用 | `makensis.exe`：`C:\Program Files (x86)\NSIS\Bin\makensis.exe`；`dotnet` 可用 | NSIS 模拟可执行 |
| 生产信任/存储/CDN | 不存在 | T4-07 报告明确未配置 | T4-08 只做测试材料，不宣称生产 |

## 4. 上次可引用回归基线

以下结果来自 T4-07 最终提交 `a06521a` 所在改动集，当前脏工作区未重新跑，不能把脏工作区结果当作 T4-08 基线：

| 项目 | 结果 |
| --- | --- |
| Server build | PASS |
| Prisma validate | PASS |
| Server unit | 25 suites / 136 tests PASS |
| Server E2E | 15 suites / 148 tests PASS |
| C# Release build | 0 warning / 0 error |
| C# tests | 392 PASS |
| phase4 | 19 PASS / 2 FAIL / 21 |

既有失败：

- `contract:cdr-cloud`：实际 18 vs 期望 17；差异为 `GET /modules/keyring`。
- `contract:platform-matrix`：实际 34 vs 期望 36；`client cloud operations not fully covered: 2`。

这两个失败是基线，不得为了让 T4-08 通过而改预期值。

## 5. 开工阻塞与“无法确认”

### 5.1 阻塞

1. **工作区不干净**：30 条未提交条目，且与 T4-08 目标文件重叠。
2. **口径未锁定**：T4-05 与 T4-06 对 T4-08 的定义冲突。
3. **任务书缺失**：仓库内没有独立 T4-08 任务书；强制更新、手动页、trial 更新策略没有正式条款。
4. **生产条件缺失**：没有生产根信任、生产 Authenticode 证书、生产存储/CDN；T4-08 只能做测试闭环。

### 5.2 无法确认

- T4-08 是否必须交付官网手动下载页，还是允许打开外部市场页。
- trial 未签名安装包是否允许走自动更新；若允许，必须只限显式测试构建，不能成为生产默认。
- 旧客户端从模块版迁移到完整安装包时，是否要求保留一个可回退的旧安装目录。

## 6. 迁移建议

1. 先锁定 T4-08 口径和边界基线，再建干净工作区；不要在现有脏工作区直接写代码。
2. 先做只读更新检查、状态存储和 UI，不碰安装器；确认 Host 未 Ready 也能运行。
3. 再做下载、验签、Authenticode 和二次确认；任何验证失败都不启动安装器。
4. 然后单独重写安装器替换/回滚；先在模拟目录验证，再谈 Program Files/UAC。
5. 最后迁移固定 App 加载、停用旧模块热更新生产调用，做全量回归并写验收记录。
6. 真实 CorelDRAW 安装/更新/回滚留给 T4-09，不在 T4-08 冒充真实验收。
