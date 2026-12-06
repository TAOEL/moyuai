# 当前开发态验收运行手册

本文档用于当前仓库开发态验收，不等同于最终发布包安装说明。当前真实宿主使用 CorelDRAW 27（2026）；历史记录中的 v26 只代表当时口径，不再作为当前限制。

## 1. 当前验收目标

本轮重点验证：

- CorelDRAW 27 启动后 Moyu.Cdr icon 是否正常。
- 点击 icon 后 WPF 悬浮 Dock 是否正常显示、移动、贴边隐藏。
- Dock 中 `我的 / 工具 / AI` 三个入口是否能打开对应面板。
- 工具面板是否能打开四个 WPF 原生参数窗口。
- 四个参数窗口是否都接入统一运行状态模型。
- 批量转曲智能检测和执行链路是否符合真实文档结果。
- 验收前保存并隔离当前文档，避免影响正在使用的生产设计。

## 2. 验收前必须确认

在 PowerShell 中先执行：

```powershell
Get-Process CorelDRW -ErrorAction SilentlyContinue | Select-Object Id,ProcessName,Path
```

确认结果：

- 如果只看到 CorelDRAW 27：先保存当前文档并新建隔离测试文档，再部署和验证。
- 如果看到 CorelDRAW 26：本轮不以 v26 为目标；不要影响已打开的 v26 文档。
- 如果 v26 和 v27 都在运行：只在 v27 的隔离测试文档上执行验收；不要结束或干扰 v26。

## 3. 当前开发态部署命令

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Install-MoyuCorelDrawAddon.ps1 `
  -CorelProgramsDirectory "C:\Program Files\Corel\CorelDRAW Graphics Suite\27\Programs64" `
  -SourcePath "C:\Users\Administrator\Desktop\DEo\codex\CDRWFP\src\Host\bin\Debug\net48" `
  -AddonName Moyu.Cdr `
  -Force `
  -EnableAutoLoad `
  -FailOnError
```

通过标准：

```text
Status: OK
AutoLoadEnabled: True
```

## 4. v27 内人工验收顺序

### 4.1 启动入口

1. 手动启动 CorelDRAW 27。
2. 等待欢迎界面或主界面可操作。
3. 查看 Moyu.Cdr icon 是否显示。
4. 点击 Moyu.Cdr icon。

期望结果：

- 出现 WPF 悬浮 Dock。
- 不出现旧工具条二级菜单。
- 不影响生产文档；如果当前实例正在编辑生产文档，先保存并切换到隔离测试文档，再执行 Moyu.Cdr 挂载和功能验证。

### 4.2 Dock 验收

逐项测试：

- Dock 只显示 `我的 / 工具 / AI`。
- Dock 可拖动，拖动不跳动、不明显卡顿。
- Dock 支持贴边隐藏。
- 偏好设置中可切换横向 / 竖向。
- 偏好设置中可切换仅图标 / 图标 + 文字。
- 暗黑 / 浅色主题能同步到 Dock 和面板。

### 4.3 三主面板验收

逐项测试：

- 点击 `我的`：打开我的面板。
- 点击 `我的 -> 偏好设置`：打开外观设置子页面。
- 点击 `工具`：打开工具面板。
- 点击 `AI`：打开 AI 面板。
- 关闭任意面板后再次打开：内容不能空白。

### 4.4 WPF 参数窗口验收

在 `工具` 面板中依次打开：

- 批量转曲
- 一键居中
- 冗余清理
- 尺寸规整

期望结果：

- 左侧工具面板不关闭。
- 右侧参数窗口能直接切换到新工具。
- 参数窗口可移动、可关闭、可收起 / 展开。
- 标题栏高度、按钮图标、圆角与当前 UI 规范一致。

### 4.5 统一运行状态验收

在无文档状态下打开四个工具：

- 执行按钮应禁用。
- 应出现轻量警告提示，约 3 秒自动消失。

打开测试文档但不选对象：

- 执行按钮应禁用。
- 应出现轻量警告提示，约 3 秒自动消失。

选中对象后：

- 一键居中、尺寸规整应进入可执行状态。
- 执行按钮应启用。
- 不应弹出额外提示。

冗余清理：

- 未勾选确认时执行按钮禁用。
- 勾选确认后进入可执行状态。

批量转曲：

- 智能检测结果应显示文字、轮廓、形状数量。
- 切换处理范围和处理类型时，状态和数量应刷新。
- 检测过程不应弹出提示。
- 同一结果只能出现一个可见提示：保留页脚状态栏，不显示 Toast / 轻量弹窗和按钮下方成功标签。

## 5. 当前自动化验证命令

修改 C# 后至少运行：

```powershell
dotnet build Moyu.Cdr.sln --no-restore
dotnet test tests\Unit\Moyu.Cdr.Tests\Moyu.Cdr.Tests.csproj --no-build --verbosity minimal
```

当前通过标准：

```text
构建：0 警告，0 错误
单元测试：75 / 75 通过
```

## 6. 快速稳定性冒烟

不启动 CorelDRAW 时可先跑：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\stress\Invoke-MoyuPanelStress.ps1 -Iterations 20 -DelayMs 10
powershell -NoProfile -ExecutionPolicy Bypass -File tools\stress\Invoke-MoyuRecoveryStress.ps1 -Iterations 3 -DelayMs 50
powershell -NoProfile -ExecutionPolicy Bypass -File tools\stress\Invoke-MoyuDocumentCloseStress.ps1 -Iterations 3 -DelayMs 50
powershell -NoProfile -ExecutionPolicy Bypass -File tools\stress\Invoke-MoyuHostEventStress.ps1 -Iterations 3 -DelayMs 50
```

如果 CorelDRAW 27 已经打开，可做快速内存采样：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\stress\Invoke-MoyuMemoryWatch.ps1 `
  -ProcessName CorelDRW `
  -ProcessPathContains "Graphics Suite\27\Programs64" `
  -SampleCount 2 `
  -IntervalSeconds 1
```

## 7. 停止条件

出现以下情况立即停止验收并记录：

- CorelDRAW 27 卡死。
- 生产文档被影响或出现未保存修改风险。
- 面板二次打开空白。
- 工具参数窗口无法切换。
- 执行按钮状态和状态栏明显不一致。
- 日志持续刷异常。
- 文档对象被错误批量修改且无法撤销。

## 8. 本轮记录

### 2026-09-24：发布流水线刷新与验收包复核

- 执行命令：`Invoke-MoyuBuild.ps1 -Configuration Release -ReleasePipeline`
- 功能文档门禁：`Status: OK`，`FeatureCount=11`，`MappedActionCount=20`
- 前端验证：`npm audit` 为 `0 vulnerabilities`，`npm run build` 通过，输出刷新到 `src/WebUI`
- Release 构建：`dotnet build` 通过，`0` 警告、`0` 错误
- Release 单元测试：`271/271` 通过
- 发布包：`artifacts\release\moyu-cdr-v0.1.0-20260924-170758.zip`
- 包校验：`Status: OK`，`FileCount=2550`，`ChecksumEntryCount=2548`
- 发布安装 / 卸载冒烟：`Status: OK`；本轮只使用受控 HKCU smoke 注册路径，最终已反注册清理
- Readiness：`READY_FOR_MANUAL_HOST_VALIDATION`，`WebView2RuntimeVersion=153.0.4234.48`，`CorelDrawTypeLibCount=3`
- 运行中宿主：检测到 `CorelDRAW 27` 正在运行，`RunningNonTargetCorelDrawVersions=27`
- 验收包：`artifacts\validation\real-host-acceptance-kit-20260924-171142`
- 验收包状态：`OpenValidationItemCount=45`，Safety Notes 已提示不要把 CorelDRAW 26 验收动作落到 CorelDRAW 27
- 验收记录校验：`Status: INCOMPLETE`，`OpenValidationItemCount=45`，`MissingSummaryFieldCount=4`
- 说明：本轮未执行 CorelDRAW 26 部署、注册、挂载或真实 UI 验收；下一步仍需关闭 / 避开非目标 CorelDRAW 27 后，按验收包回填真实宿主结果。

### 2026-09-24：生命周期摘要字段修复复核

- 修复：`Invoke-MoyuBuild.ps1` 在未显式传入 `-AcceptanceKitTimestamp` 时，现在会定位最新生成的 `real-host-acceptance-kit-*`，并使用正确的 `-ValidationRecordPath` 参数读取验收记录校验结果。
- 复核命令：`Invoke-MoyuBuild.ps1 -Configuration Release -SkipWeb -SkipTests -ReleasePipeline -PackageTimestamp 20260924-173000 -AcceptanceKitTimestamp 20260924-173000`
- 复核结果：Release 构建通过，发布包 `artifacts\release\moyu-cdr-v0.1.0-20260924-173000.zip` 包校验和发布安装 / 卸载冒烟均为 `Status: OK`。
- 新生命周期摘要：`artifacts\validation\lifecycle-summary-20260924-173000\moyu-cdr-lifecycle-summary.md` 已正确显示 `Acceptance kit` 路径、`ValidationRecordStatus=INCOMPLETE`、`OpenValidationItemCount=45` 和非目标 CorelDRAW 27 阻塞。
- 完成态门禁复核：追加 `-RequireCompleteLifecycle` 后按预期失败，失败原因明确为 `ValidationRecordStatus is INCOMPLETE`、`OpenValidationItemCount is 45` 和 `Running non-target CorelDRAW version(s): 27`。
- 说明：本次为脚本与摘要复核，跳过 Web 构建和单元测试；完整 Web / 测试证据仍以前一轮 `moyu-cdr-v0.1.0-20260924-170758.zip` 流水线为准。

### 2026-08-17：验收记录未回填项统计

- 发布包：`artifacts\release\moyu-cdr-v0.1.0-20260817-153839.zip`
- 流水线补强：`Invoke-MoyuBuild.ps1` 新增 `-ReleasePipeline`，复用现有脚本串起构建 / 测试、发布包生成、包校验、发布安装 / 卸载冒烟、真实宿主 readiness、验收包生成和 `lifecycle-summary-*` 摘要；可用 `-PackageTimestamp`、`-AcceptanceKitTimestamp` 复现同名产物；可用 `-RequireCompleteLifecycle` 把未回填验收项或非目标 CorelDRAW 进程作为失败门禁。
- 改动：`New-MoyuRealHostAcceptanceKit.ps1` 新增 `OpenValidationItemCount` 和 `OpenValidationItems`，扫描验收记录草稿中“结果”列仍为空的项目，并在 README 中输出 `Validation Follow-up` 区块。
- 编码修正：未回填项扫描避免在 PowerShell 5.1 无 BOM 脚本中直接使用中文字符串字面量，改用 Unicode code point 生成“结果”表头文本。
- 冒烟验证：用上一版包生成验收包时返回 `OpenValidationItemCount=45`。
- 功能文档门禁：`Test-MoyuFeatureDocs.ps1 -FailOnError` 返回 `Status: OK`，`FeatureCount=11`，`MappedActionCount=20`
- 打包结果：`Invoke-MoyuPackage.ps1` 生成 `artifacts\release\moyu-cdr-v0.1.0-20260817-153839.zip`
- 包校验：`Test-MoyuPackage.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-153839.zip" -FailOnError` 返回 `Status: OK`，`FileCount=2541`，`ChecksumEntryCount=2539`
- 安装 / 卸载冒烟：`Test-MoyuReleaseInstall.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-153839.zip" -FailOnError` 返回 `Status: OK`
- Readiness 结果：`READY_FOR_MANUAL_HOST_VALIDATION`，`RunningCorelDrawProcessCount=1`
- Readiness 报告：`artifacts\validation\moyu-cdr-real-host-readiness-20260817-155339.md`
- 验收包目录：`artifacts\validation\real-host-acceptance-kit-20260817-154259`
- 复现验证：`Invoke-MoyuPackage.ps1 -Timestamp 20260817-153839` 和 `New-MoyuRealHostAcceptanceKit.ps1 -Timestamp 20260817-154259` 均可复现同名产物，避免文档记录与自动时间戳互相漂移。
- 验收包输出：控制台和 README 均显示 `RunningCorelDrawVersions=27`、`RunningNonTargetCorelDrawVersions=27`、`OpenValidationItemCount=45`。
- 生命周期摘要：`artifacts\validation\lifecycle-summary-20260817-154259\moyu-cdr-lifecycle-summary.md` 显示 `BuildStatus=OK`、`PackageVerificationStatus=OK`、`ReleaseInstallSmokeStatus=OK`、`ReadinessStatus=READY_FOR_MANUAL_HOST_VALIDATION`、`ValidationRecordStatus=INCOMPLETE`、`OpenValidationItemCount=45`，剩余阻塞为运行中的非目标 CorelDRAW 27。
- 完成态门禁：`Invoke-MoyuBuild.ps1 -Configuration Release -SkipWeb -SkipTests -ReleasePipeline -RequireCompleteLifecycle -PackageTimestamp 20260817-153839 -AcceptanceKitTimestamp 20260817-154259` 按预期失败，原因是 `ValidationRecordStatus is INCOMPLETE`、`OpenValidationItemCount is 45` 和 `Running non-target CorelDRAW version(s): 27`。
- 验收记录校验：`Test-MoyuRealHostValidationRecord.ps1` 对草稿记录返回 `Status: INCOMPLETE`，`OpenValidationItemCount=45`，保留人工真实宿主回填门槛。
- 说明：本轮仍只做只读检查和受控临时安装 / 卸载冒烟；未对 CorelDRAW 26 / 27 执行真实部署、注册、挂载或 UI 验收。

### 2026-08-17：写入型脚本非目标宿主保护

- 发布包：`artifacts\release\moyu-cdr-v0.1.0-20260817-143750.zip`
- 改动：`Install-Moyu.Cdr.ps1`、`Uninstall-Moyu.Cdr.ps1`、`Install-MoyuCorelDrawAddon.ps1` 和 `Set-MoyuCorelDrawAddonAutoLoad.ps1` 新增非目标 CorelDRAW 运行保护；目标为 CDR26 且 CDR27 正在运行时，脚本会在写文件、删文件或写注册表前失败。
- 保护实测：当前 CDR27 正在运行时，`Install-MoyuCorelDrawAddon.ps1` 目标 CDR26 返回 `Status: FAILED`，失败文案包含 `Non-target CorelDRAW process is running`。
- 保护实测：当前 CDR27 正在运行时，`Set-MoyuCorelDrawAddonAutoLoad.ps1` 目标 CDR26 返回 `Status: FAILED`，失败文案包含 `Non-target CorelDRAW process is running`。
- 保护实测：临时 CDR26 confirmed manifest 调用 `Install-Moyu.Cdr.ps1` 返回退出码 `1`，且 `InstallRootExists=False`。
- 保护实测：临时 CDR26 confirmed manifest 调用 `Uninstall-Moyu.Cdr.ps1` 返回退出码 `1`，且 `AppStillExists=True`。
- 功能文档门禁：`Test-MoyuFeatureDocs.ps1 -FailOnError` 返回 `Status: OK`，`FeatureCount=11`，`MappedActionCount=20`
- 打包结果：`Invoke-MoyuPackage.ps1` 生成 `artifacts\release\moyu-cdr-v0.1.0-20260817-143750.zip`
- 包校验：`Test-MoyuPackage.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-143750.zip" -FailOnError` 返回 `Status: OK`，`FileCount=2540`，`ChecksumEntryCount=2538`
- 安装 / 卸载冒烟：`Test-MoyuReleaseInstall.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-143750.zip" -FailOnError` 返回 `Status: OK`
- Readiness 结果：`READY_FOR_MANUAL_HOST_VALIDATION`，`RunningCorelDrawProcessCount=1`
- Readiness 报告：`artifacts\validation\moyu-cdr-real-host-readiness-20260817-144244.md`
- 验收包目录：`artifacts\validation\real-host-acceptance-kit-20260817-144301`
- 验收包输出：控制台和 README 均显示 `RunningCorelDrawVersions=27`、`RunningNonTargetCorelDrawVersions=27`。
- 说明：本轮仍只做只读检查和受控临时安装 / 卸载冒烟；未对 CorelDRAW 26 / 27 执行真实部署、注册、挂载或 UI 验收。

### 2026-08-17：包内脚本命令引用门禁

- 发布包：`artifacts\release\moyu-cdr-v0.1.0-20260817-142100.zip`
- 改动：`Test-MoyuPackage.ps1` 新增包内文档 `.ps1` 命令引用门禁，校验根 README、真实宿主验收文档和 `tools/**/README.md` 中的 `installer\...ps1` / `tools\...ps1` 路径目标存在；`build\scripts` 保持仓库级命令，不作为发布包内文件要求。
- 旧包验证：用新门禁检查 `moyu-cdr-v0.1.0-20260817-140905.zip` 返回 `Status: OK`。
- 功能文档门禁：`Test-MoyuFeatureDocs.ps1 -FailOnError` 返回 `Status: OK`，`FeatureCount=11`，`MappedActionCount=20`
- 打包结果：`Invoke-MoyuPackage.ps1` 生成 `artifacts\release\moyu-cdr-v0.1.0-20260817-142100.zip`
- 包校验：`Test-MoyuPackage.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-142100.zip" -FailOnError` 返回 `Status: OK`，`FileCount=2540`，`ChecksumEntryCount=2538`
- 安装 / 卸载冒烟：`Test-MoyuReleaseInstall.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-142100.zip" -FailOnError` 返回 `Status: OK`
- Readiness 结果：`READY_FOR_MANUAL_HOST_VALIDATION`，`RunningCorelDrawProcessCount=1`
- Readiness 报告：`artifacts\validation\moyu-cdr-real-host-readiness-20260817-142426.md`
- 验收包目录：`artifacts\validation\real-host-acceptance-kit-20260817-142439`
- 验收包输出：控制台和 README 均显示 `RunningCorelDrawVersions=27`、`RunningNonTargetCorelDrawVersions=27`。
- 说明：本轮仍只做只读检查和受控临时安装 / 卸载冒烟；未对 CorelDRAW 26 / 27 执行真实部署、注册、挂载或 UI 验收。

### 2026-08-17：RapidOCR 发布资产门禁

- 发布包：`artifacts\release\moyu-cdr-v0.1.0-20260817-140905.zip`
- 改动：`Test-MoyuPackage.ps1` 新增 RapidOCR 本地 OCR 关键资产门禁，校验 `App\Assets\RapidOCR\python.exe`、`rapidocr_worker.py`、ONNX Runtime DLL、RapidOCR 包入口和 PP-OCRv5 关键模型随包交付。
- 旧包验证：用新门禁检查 `moyu-cdr-v0.1.0-20260817-135921.zip` 返回 `Status: OK`，说明现有包已包含这些关键资产。
- 打包结果：`Invoke-MoyuPackage.ps1` 生成 `artifacts\release\moyu-cdr-v0.1.0-20260817-140905.zip`
- 包校验：`Test-MoyuPackage.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-140905.zip" -FailOnError` 返回 `Status: OK`，`FileCount=2540`，`ChecksumEntryCount=2538`
- 安装 / 卸载冒烟：`Test-MoyuReleaseInstall.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-140905.zip" -FailOnError` 返回 `Status: OK`
- Readiness 结果：`READY_FOR_MANUAL_HOST_VALIDATION`，`RunningCorelDrawProcessCount=1`
- Readiness 报告：`artifacts\validation\moyu-cdr-real-host-readiness-20260817-141138.md`
- 验收包目录：`artifacts\validation\real-host-acceptance-kit-20260817-141103`
- 验收包输出：控制台和 README 均显示 `RunningCorelDrawVersions=27`、`RunningNonTargetCorelDrawVersions=27`。
- 说明：本轮仍只做只读检查和受控临时安装 / 卸载冒烟；未对 CorelDRAW 26 / 27 执行真实部署、注册、挂载或 UI 验收。

### 2026-08-17：发布文档链接门禁范围校准

- 发布包：`artifacts\release\moyu-cdr-v0.1.0-20260817-135921.zip`
- 改动：`Test-MoyuPackage.ps1` 的 Markdown 链接门禁范围校准为根 `README.md`、`docs/**/*.md` 和 `tools/**/*.md`，避免把 RapidOCR / Python 第三方运行时内部 Markdown 作为 Moyu.Cdr 发布文档维护范围。
- 打包结果：`Invoke-MoyuPackage.ps1` 生成 `artifacts\release\moyu-cdr-v0.1.0-20260817-135921.zip`
- 包校验：`Test-MoyuPackage.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-135921.zip" -FailOnError` 返回 `Status: OK`，`FileCount=2540`，`ChecksumEntryCount=2538`
- 安装 / 卸载冒烟：`Test-MoyuReleaseInstall.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-135921.zip" -FailOnError` 返回 `Status: OK`
- Readiness 结果：`READY_FOR_MANUAL_HOST_VALIDATION`，`RunningCorelDrawProcessCount=1`
- Readiness 报告：`artifacts\validation\moyu-cdr-real-host-readiness-20260817-140353.md`
- 验收包目录：`artifacts\validation\real-host-acceptance-kit-20260817-140319`
- 验收包输出：控制台和 README 均显示 `RunningCorelDrawVersions=27`、`RunningNonTargetCorelDrawVersions=27`。
- 说明：本轮仍只做只读检查和受控临时安装 / 卸载冒烟；未对 CorelDRAW 26 / 27 执行真实部署、注册、挂载或 UI 验收。

### 2026-08-17：发布包文档 Markdown 链接门禁

- 发布包：`artifacts\release\moyu-cdr-v0.1.0-20260817-135050.zip`
- 改动：发布包改为携带完整 `tools/` 目录；`Test-MoyuPackage.ps1` 会校验根 `README.md`、`docs/**/*.md` 和 `tools/**/*.md` 的本地 Markdown 链接目标存在且不逃出包根。
- 旧包验证：用新门禁检查 `moyu-cdr-v0.1.0-20260817-134225.zip` 返回 `Status: FAILED`，发现根 README 中 `tools/diagnostics/README.md`、`tools/sdk/README.md`、`tools/config/README.md`、`tools/harness/README.md`、`tools/stress/README.md` 断链。
- 打包结果：`Invoke-MoyuPackage.ps1` 生成 `artifacts\release\moyu-cdr-v0.1.0-20260817-135050.zip`
- 包校验：`Test-MoyuPackage.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-135050.zip" -FailOnError` 返回 `Status: OK`，`FileCount=2540`，`ChecksumEntryCount=2538`
- 安装 / 卸载冒烟：`Test-MoyuReleaseInstall.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-135050.zip" -FailOnError` 返回 `Status: OK`
- Readiness 结果：`READY_FOR_MANUAL_HOST_VALIDATION`，`RunningCorelDrawProcessCount=1`
- Readiness 报告：`artifacts\validation\moyu-cdr-real-host-readiness-20260817-135316.md`
- 验收包目录：`artifacts\validation\real-host-acceptance-kit-20260817-135249`
- 验收包输出：控制台和 README 均显示 `RunningCorelDrawVersions=27`、`RunningNonTargetCorelDrawVersions=27`。
- 说明：本轮仍只做只读检查和受控临时安装 / 卸载冒烟；未对 CorelDRAW 26 / 27 执行真实部署、注册、挂载或 UI 验收。

### 2026-08-17：发布包文档总入口断链门禁

- 发布包：`artifacts\release\moyu-cdr-v0.1.0-20260817-134225.zip`
- 改动：`Invoke-MoyuPackage.ps1` 改为复制完整 `docs/` 目录；`Test-MoyuPackage.ps1` 会校验 `docs\README.md` 中本地 Markdown 链接目标存在。
- 旧包验证：用新门禁检查 `moyu-cdr-v0.1.0-20260817-133448.zip` 返回 `Status: FAILED`，发现 `DEVELOPMENT.md`、`REAL_HOST_MANUAL_ACCEPTANCE_CHECKLIST.md`、`ARCHITECTURE.md`、`MESSAGE_PROTOCOL.md`、`BRIDGE_API_CONTRACT.md`、`COM_SAFETY.md`、`UI_DESIGN_SYSTEM.md`、`NATIVE_WINDOW_UI.md`、`HOST_WINDOW_BOUNDARY_RULES.md`、`CURRENT_ACCEPTANCE_RUNBOOK.md`、`TODOS.md` 等入口断链。
- 打包结果：`Invoke-MoyuPackage.ps1` 生成 `artifacts\release\moyu-cdr-v0.1.0-20260817-134225.zip`
- 包校验：`Test-MoyuPackage.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-134225.zip" -FailOnError` 返回 `Status: OK`，`FileCount=2523`，`ChecksumEntryCount=2521`
- 安装 / 卸载冒烟：`Test-MoyuReleaseInstall.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-134225.zip" -FailOnError` 返回 `Status: OK`
- Readiness 结果：`READY_FOR_MANUAL_HOST_VALIDATION`，`RunningCorelDrawProcessCount=1`
- Readiness 报告：`artifacts\validation\moyu-cdr-real-host-readiness-20260817-134439.md`
- 验收包目录：`artifacts\validation\real-host-acceptance-kit-20260817-134412`
- 验收包输出：控制台和 README 均显示 `RunningCorelDrawVersions=27`、`RunningNonTargetCorelDrawVersions=27`。
- 说明：本轮仍只做只读检查和受控临时安装 / 卸载冒烟；未对 CorelDRAW 26 / 27 执行真实部署、注册、挂载或 UI 验收。

### 2026-08-17：功能文档门禁已知功能清单验证

- 发布包：`artifacts\release\moyu-cdr-v0.1.0-20260817-133448.zip`
- 改动：`Test-MoyuFeatureDocs.ps1` 现在会阻断缺失的已映射功能目录，并阻断未登记到已知功能清单的游离功能目录；`ai-model` 与 `rapid-ocr` 作为文档型功能包纳入检查。
- 功能文档门禁：`Test-MoyuFeatureDocs.ps1 -FailOnError` 返回 `Status: OK`，`FeatureCount=11`，`MappedActionCount=20`
- JSON 输出：`DocumentationOnlyFeatures = ai-model, rapid-ocr`
- 打包结果：`Invoke-MoyuPackage.ps1` 生成 `artifacts\release\moyu-cdr-v0.1.0-20260817-133448.zip`
- 包校验：`Test-MoyuPackage.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-133448.zip" -FailOnError` 返回 `Status: OK`
- 安装 / 卸载冒烟：`Test-MoyuReleaseInstall.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-133448.zip" -FailOnError` 返回 `Status: OK`
- Readiness 结果：`READY_FOR_MANUAL_HOST_VALIDATION`，`RunningCorelDrawProcessCount=1`
- Readiness 报告：`artifacts\validation\moyu-cdr-real-host-readiness-20260817-133655.md`
- 验收包目录：`artifacts\validation\real-host-acceptance-kit-20260817-133628`
- 验收包输出：控制台和 README 均显示 `RunningCorelDrawVersions=27`、`RunningNonTargetCorelDrawVersions=27`。
- 说明：本轮仍只做只读检查和受控临时安装 / 卸载冒烟；未对 CorelDRAW 26 / 27 执行真实部署、注册、挂载或 UI 验收。

### 2026-08-17：发布包验收包安全字段门禁

- 发布包：`artifacts\release\moyu-cdr-v0.1.0-20260817-132752.zip`
- 改动：`Test-MoyuPackage.ps1` 的真实宿主验收包冒烟现在会校验 README 必须包含 `RunningCorelDrawProcessCount`、`RunningCorelDrawVersions`、`RunningNonTargetCorelDrawVersions` 和 `Safety Notes`。
- 打包结果：`Invoke-MoyuPackage.ps1` 生成 `artifacts\release\moyu-cdr-v0.1.0-20260817-132752.zip`
- 包校验：`Test-MoyuPackage.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-132752.zip" -FailOnError` 返回 `Status: OK`
- 安装 / 卸载冒烟：`Test-MoyuReleaseInstall.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-132752.zip" -FailOnError` 返回 `Status: OK`
- Readiness 结果：`READY_FOR_MANUAL_HOST_VALIDATION`，`RunningCorelDrawProcessCount=1`
- Readiness 报告：`artifacts\validation\moyu-cdr-real-host-readiness-20260817-132959.md`
- 验收包目录：`artifacts\validation\real-host-acceptance-kit-20260817-132933`
- 验收包输出：README 显示 `RunningCorelDrawVersions=27`、`RunningNonTargetCorelDrawVersions=27`，并包含 Safety Notes。
- 说明：本轮仍只做只读检查和受控临时安装 / 卸载冒烟；未对 CorelDRAW 26 / 27 执行真实部署、注册、挂载或 UI 验收。

### 2026-08-17：最新发布包验收包非目标宿主警告验证

- 发布包：`artifacts\release\moyu-cdr-v0.1.0-20260817-132102.zip`
- 构建验证：`Invoke-MoyuBuild.ps1` 通过，`FeatureCount=11`，`MappedActionCount=20`，`npm audit=0 vulnerabilities`，单元测试 `271/271` 通过。
- 包校验：`Test-MoyuPackage.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-132102.zip" -FailOnError` 返回 `Status: OK`
- 安装 / 卸载冒烟：`Test-MoyuReleaseInstall.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-132102.zip" -FailOnError` 返回 `Status: OK`
- Readiness 结果：`READY_FOR_MANUAL_HOST_VALIDATION`，`RunningCorelDrawProcessCount=1`
- Readiness 报告：`artifacts\validation\moyu-cdr-real-host-readiness-20260817-132232.md`
- 验收包目录：`artifacts\validation\real-host-acceptance-kit-20260817-132201`
- 验收包输出：控制台和 `README.md` 均显示 `RunningCorelDrawProcessCount=1`、`RunningCorelDrawVersions=27`、`RunningNonTargetCorelDrawVersions=27`
- 安全提示：验收目标为 CorelDRAW 26 时，验收包 README 已提示不要把 CDR26 验收注册、挂载或运行到当前运行中的 CDR27。
- 门禁补强：`Test-MoyuPackage.ps1` 已把验收包首页的 `RunningCorelDrawProcessCount`、`RunningCorelDrawVersions`、`RunningNonTargetCorelDrawVersions` 和 `Safety Notes` 纳入包校验冒烟；用该 zip 复跑包校验返回 `Status: OK`。
- 说明：本轮仍只做只读检查；未对 CorelDRAW 26 / 27 执行部署、注册、挂载或真实 UI 验收。

### 2026-08-17：验收包首页透出运行中 CorelDRAW 摘要

- 发布包：`artifacts\release\moyu-cdr-v0.1.0-20260817-131414.zip`
- 改动：`New-MoyuRealHostAcceptanceKit.ps1` 会把 readiness 的 `RunningCorelDrawProcessCount` 和 `RunningCorelDrawVersions` 写入验收包 README、JSON 结果和控制台输出。
- 安全提示：当运行中 CorelDRAW 版本不等于验收目标 `CorelVersionIdentifier` 时，验收包 README 会显示 `RunningNonTargetCorelDrawVersions` 和 Safety Notes。
- 验收包验证：`artifacts\validation\real-host-acceptance-kit-20260817-131852\README.md` 已显示 `RunningNonTargetCorelDrawVersions=27`，并提示不要把 CorelDRAW 26 验收注册、挂载或运行到该版本。
- 构建验证：`Invoke-MoyuBuild.ps1` 通过，`FeatureCount=11`，`MappedActionCount=20`，`npm audit=0 vulnerabilities`，单元测试 `271/271` 通过。
- 包校验：`Test-MoyuPackage.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-131414.zip" -FailOnError` 返回 `Status: OK`
- 安装 / 卸载冒烟：`Test-MoyuReleaseInstall.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-131414.zip" -FailOnError` 返回 `Status: OK`
- Readiness 结果：`READY_FOR_MANUAL_HOST_VALIDATION`，`RunningCorelDrawProcessCount=1`
- 验收包目录：`artifacts\validation\real-host-acceptance-kit-20260817-131515`
- 验收包输出：控制台和 `README.md` 均显示 `RunningCorelDrawProcessCount=1`、`RunningCorelDrawVersions=27`
- 说明：本轮仍只做只读检查；未对 CorelDRAW 26 / 27 执行部署、注册、挂载或真实 UI 验收。

### 2026-08-17：readiness 运行中 CorelDRAW 进程探测

- 发布包：`artifacts\release\moyu-cdr-v0.1.0-20260817-130716.zip`
- 改动：`Test-MoyuRealHostReadiness.ps1` 报告新增运行中 `CorelDRW.exe` 进程列表，记录 PID、路径和推断版本。
- 验收包联动：`New-MoyuRealHostAcceptanceKit.ps1` 会把 readiness 的运行进程摘要写入验收包 README、JSON 结果和控制台输出。
- 验收包验证：`artifacts\validation\real-host-acceptance-kit-20260817-131159\README.md` 已显示 `RunningCorelDrawProcessCount=1` 和 `RunningCorelDrawVersions=27`。
- 构建验证：`Invoke-MoyuBuild.ps1` 通过，`FeatureCount=11`，`MappedActionCount=20`，`npm audit=0 vulnerabilities`，单元测试 `271/271` 通过。
- 包校验：`Test-MoyuPackage.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-130716.zip" -FailOnError` 返回 `Status: OK`
- 安装 / 卸载冒烟：`Test-MoyuReleaseInstall.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-130716.zip" -FailOnError` 返回 `Status: OK`
- Readiness 命令：`Test-MoyuRealHostReadiness.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-130716.zip" -FailOnError`
- Readiness 结果：`READY_FOR_MANUAL_HOST_VALIDATION`
- Readiness 报告：`artifacts\validation\moyu-cdr-real-host-readiness-20260817-130837.md`
- 运行中 CorelDRAW：`RunningCorelDrawProcessCount=1`，推断版本为 `27`
- 说明：本轮仍只做只读检查；未对 CorelDRAW 26 / 27 执行部署、注册、挂载或真实 UI 验收。

### 2026-08-17：最新发布包真实宿主验收前只读检查

- 发布包：`artifacts\release\moyu-cdr-v0.1.0-20260817-125939.zip`
- CorelDRAW 运行状态：检测到 CorelDRAW 27 正在运行，本轮未做注册、部署、挂载或启动宿主操作。
- Readiness 进程探测：脚本已记录 `RunningCorelDrawProcessCount=1`，推断运行版本为 `27`。
- 包校验：`Test-MoyuPackage.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-125939.zip" -FailOnError` 返回 `Status: OK`
- 安装 / 卸载冒烟：`Test-MoyuReleaseInstall.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-125939.zip" -FailOnError` 返回 `Status: OK`
- Readiness 命令：`Test-MoyuRealHostReadiness.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-125939.zip" -FailOnError`
- Readiness 结果：`READY_FOR_MANUAL_HOST_VALIDATION`
- Readiness 报告：`artifacts\validation\moyu-cdr-real-host-readiness-20260817-130233.md`
- WebView2 Runtime：`151.0.4129.86`
- CorelDRAW TypeLib：`CorelDrawTypeLibCount=3`
- 验收包命令：`New-MoyuRealHostAcceptanceKit.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-125939.zip" -CorelDrawVersion "CorelDRAW 26" -CorelVersionIdentifier 26 -SkipRegistrationPlan -FailOnError`
- 验收包目录：`artifacts\validation\real-host-acceptance-kit-20260817-130207`
- 验收包结果：`ReadinessStatus=READY_FOR_MANUAL_HOST_VALIDATION`，已生成 readiness、执行计划、命令清单、验收记录草稿和注册确认草稿。
- 说明：本轮只完成真实宿主验收前置检查；CorelDRAW 26 真实 UI、Dock、启动台、AI 工作台和 WPF 参数窗口人工验收仍未执行。

### 2026-08-17：真实宿主验收前只读检查

- 发布包：`artifacts\release\moyu-cdr-v0.1.0-20260817-125106.zip`
- CorelDRAW 运行状态：检测到 CorelDRAW 27 正在运行，本轮未做注册、部署、挂载或启动宿主操作。
- Readiness 命令：`Test-MoyuRealHostReadiness.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-125106.zip" -FailOnError`
- Readiness 结果：`READY_FOR_MANUAL_HOST_VALIDATION`
- Readiness 报告：`artifacts\validation\moyu-cdr-real-host-readiness-20260817-125609.md`
- WebView2 Runtime：`151.0.4129.86`
- CorelDRAW TypeLib：`CorelDrawTypeLibCount=3`
- 验收包命令：`New-MoyuRealHostAcceptanceKit.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-125106.zip" -CorelDrawVersion "CorelDRAW 26" -CorelVersionIdentifier 26 -SkipRegistrationPlan -FailOnError`
- 验收包目录：`artifacts\validation\real-host-acceptance-kit-20260817-125623`
- 验收包结果：`ReadinessStatus=READY_FOR_MANUAL_HOST_VALIDATION`，已生成 readiness、执行计划、命令清单、验收记录草稿和注册确认草稿。
- Web 退役占位页：`npm run preview -- --port 4174 --strictPort` 后，`http://127.0.0.1:4174/` 返回 `StatusCode=200`，构建产物包含 `Web 主面板已移除` 和 `WPF 原生参数面板` 文案。
- 说明：本轮只完成真实宿主验收前置检查；CorelDRAW 26 真实 UI、Dock、启动台、AI 工作台和 WPF 参数窗口人工验收仍未执行。

### 2026-08-17：发布 zip 安装 / 卸载冒烟（action 映射门禁）

- 发布包：`artifacts\release\moyu-cdr-v0.1.0-20260817-125106.zip`
- 命令：`Test-MoyuPackage.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-125106.zip" -FailOnError`
- 包校验：`Status: OK`，`FileCount=2506`，`ChecksumEntryCount=2504`
- 源码功能文档门禁：`Status: OK`，`FeatureCount=11`，`ActionSourceAvailable=True`，`MappedActionCount=20`
- 包内功能文档门禁：`Status: OK`，`FeatureCount=11`，`ActionSourceAvailable=False`，`MappedActionCount=20`
- 安装冒烟命令：`Test-MoyuReleaseInstall.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-125106.zip" -FailOnError`
- 注册计划：`Status: NEEDS_CONFIRMATION`，只用于生成候选和确认模板。
- 临时确认 manifest：`Status: CONFIRMED`，启用目标 `CorelVersionIdentifier=27`。
- 注册预览：`Status: OK`
- 临时安装：`Status: OK`，`RegistryWritten=True`
- 安装后状态核查：`Status: OK`
- 卸载：已反注册受控 smoke 注册表路径，默认保留配置和日志。
- 最终结果：`Moyu.Cdr release install smoke Status: OK`

### 2026-08-17：发布 zip 安装 / 卸载冒烟（功能文档包 11 个）

- 发布包：`artifacts\release\moyu-cdr-v0.1.0-20260817-123956.zip`
- 命令：`Test-MoyuPackage.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-123956.zip" -FailOnError`
- 包校验：`Status: OK`，`FileCount=2506`，`ChecksumEntryCount=2504`
- 功能文档门禁：`Invoke-MoyuBuild.ps1` 中返回 `Status: OK`，`FeatureCount=11`
- 安装冒烟命令：`Test-MoyuReleaseInstall.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-123956.zip" -FailOnError`
- 注册计划：`Status: NEEDS_CONFIRMATION`，只用于生成候选和确认模板。
- 临时确认 manifest：`Status: CONFIRMED`，启用目标 `CorelVersionIdentifier=27`。
- 注册预览：`Status: OK`
- 临时安装：`Status: OK`，`RegistryWritten=True`
- 安装后状态核查：`Status: OK`
- 卸载：已反注册受控 smoke 注册表路径，默认保留配置和日志。
- 最终结果：`Moyu.Cdr release install smoke Status: OK`

### 2026-08-17：发布 zip 安装 / 卸载冒烟（功能文档包 9 个）

- 发布包：`artifacts\release\moyu-cdr-v0.1.0-20260817-123319.zip`
- 命令：`Test-MoyuPackage.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-123319.zip" -FailOnError`
- 包校验：`Status: OK`，`FileCount=2498`，`ChecksumEntryCount=2496`
- 功能文档门禁：`Invoke-MoyuBuild.ps1` 中返回 `Status: OK`，`FeatureCount=9`
- 安装冒烟命令：`Test-MoyuReleaseInstall.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-123319.zip" -FailOnError`
- 注册计划：`Status: NEEDS_CONFIRMATION`，只用于生成候选和确认模板。
- 临时确认 manifest：`Status: CONFIRMED`，启用目标 `CorelVersionIdentifier=27`。
- 注册预览：`Status: OK`
- 临时安装：`Status: OK`，`RegistryWritten=True`
- 安装后状态核查：`Status: OK`
- 卸载：已反注册受控 smoke 注册表路径，默认保留配置和日志。
- 最终结果：`Moyu.Cdr release install smoke Status: OK`

### 2026-08-17：发布 zip 安装 / 卸载冒烟（功能文档包 8 个）

- 发布包：`artifacts\release\moyu-cdr-v0.1.0-20260817-122755.zip`
- 命令：`Test-MoyuPackage.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-122755.zip" -FailOnError`
- 包校验：`Status: OK`，`FileCount=2494`，`ChecksumEntryCount=2492`
- 功能文档门禁：`Test-MoyuFeatureDocs.ps1 -FailOnError` 返回 `Status: OK`，`FeatureCount=8`
- 安装冒烟命令：`Test-MoyuReleaseInstall.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-122755.zip" -FailOnError`
- 注册计划：`Status: NEEDS_CONFIRMATION`，只用于生成候选和确认模板。
- 临时确认 manifest：`Status: CONFIRMED`，启用目标 `CorelVersionIdentifier=27`。
- 注册预览：`Status: OK`
- 临时安装：`Status: OK`，`RegistryWritten=True`
- 安装后状态核查：`Status: OK`
- 卸载：已反注册受控 smoke 注册表路径，默认保留配置和日志。
- 最终结果：`Moyu.Cdr release install smoke Status: OK`

### 2026-08-17：发布 zip 安装 / 卸载冒烟

- 发布包：`artifacts\release\moyu-cdr-v0.1.0-20260817-121704.zip`
- 命令：`Test-MoyuReleaseInstall.ps1 -PackagePath "artifacts\release\moyu-cdr-v0.1.0-20260817-121704.zip" -FailOnError`
- 包校验：`Status: OK`
- 注册计划：`Status: NEEDS_CONFIRMATION`，只用于生成候选和确认模板。
- 临时确认 manifest：`Status: CONFIRMED`，启用目标 `CorelVersionIdentifier=27`，注册路径位于受控 smoke HKCU 路径。
- 注册预览：`Status: OK`
- 临时安装：`Status: OK`，`RegistryWritten=True`
- 安装后状态核查：`Status: OK`
- 卸载：已反注册受控 smoke 注册表路径，默认保留配置和日志。
- 最终结果：`Moyu.Cdr release install smoke Status: OK`

### 2026-08-17：CorelDRAW v25 部署与加载验证

- 部署命令：`Install-MoyuCorelDrawAddon.ps1 -CorelProgramsDirectory "C:\Program Files\Corel\CorelDRAW Graphics Suite\25\Programs64" -SourcePath "src\Host\bin\Release\net48" -AddonName Moyu.Cdr -Force -EnableAutoLoad`
- 安装结果：`Status: OK`
- 实际宿主：`C:\Program Files\Corel\CorelDRAW Graphics Suite\25\Programs64\CorelDRW.exe`
- 宿主状态检查：`Test-MoyuCorelDrawAddonState.ps1` 返回 `Status: OK`
- 结果摘要：`AppUIValid=True`、`UserUiValid=True`、`AutoLoadEnabled=True`、`AppUiHasHostedType=True`、`StandardToolbarMount=True`、`HostedTypeLoadable=True`、`LoadedAddonModuleCount=11`
- 说明：CorelDRAW 26 仍是当前验收主目标；v25 仅作为本轮部署和加载验证结果记录，不影响后续 v26 真实宿主验收口径。
