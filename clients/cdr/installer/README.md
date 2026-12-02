# 安装与发布交付

本目录用于放置 Moyu.Cdr V1 的安装、卸载、依赖检测和 CorelDRAW 注册辅助脚本。

当前阶段是 M9 发布交付骨架，不直接绑定某一个安装包工具。后续可以在此基础上接入 WiX、Inno Setup、MSIX 或企业内部分发脚本。

## 脚本

### `Test-MoyuInstallPrerequisites.ps1`

用途：

- 调用项目环境诊断脚本。
- 检查构建产物目录是否包含 `Moyu.Cdr.Host.dll`。
- 检查构建产物目录是否包含 `WebUI/index.html`。
- 输出安装前可读报告。

示例：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\Test-MoyuInstallPrerequisites.ps1
```

### `Install-Moyu.Cdr.ps1`

用途：

- 初始化 `%LOCALAPPDATA%\Moyu.Cdr\App`、`Config`、`Logs`。
- 将 Host 构建产物复制到安装目录。
- 确保默认配置文件存在。
- 生成 `install-manifest.json`。
- 可选从已确认的 CorelDRAW 注册 manifest 批量写入多个目标版本路径。
- 真实写入注册表时，会在 `install-manifest.json` 中记录实际写入的注册路径和值，便于回滚和排查。

默认安装：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\Install-Moyu.Cdr.ps1
```

安装到临时目录：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\Install-Moyu.Cdr.ps1 -InstallRoot artifacts\installer-smoke
```

注册表说明：

- 脚本不会猜测 CorelDRAW AddIn 注册表路径。
- 生产注册必须传入 `-CorelDrawRegistrationManifestPath`。
- manifest 必须为 `CONFIRMED`，且目标项必须显式 `Enabled = true`。
- 启用项必须填写 `ProductLabel`、`RegistryPath`、`ConfirmationSource`、`ConfirmedBy` 和合法 `ConfirmedAt`。
- 直接传 `-CorelDrawAddInRegistryPath` 默认会被拒绝；只有受控测试可以额外传 `-AllowDirectRegistryPathForTesting`。
- 真实注册路径需要在 CorelDRAW SDK / 目标版本环境中确认后再固化。

使用已确认 manifest 注册：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\Install-Moyu.Cdr.ps1 `
  -RegisterCorelDrawAddIn `
  -CorelDrawRegistrationManifestPath artifacts\registration\moyu-cdr-coreldraw-registration-manifest.confirmed.json
```

真实写注册表前，建议先执行预览：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\Install-Moyu.Cdr.ps1 `
  -PreviewCorelDrawRegistration `
  -CorelDrawRegistrationManifestPath artifacts\registration\moyu-cdr-coreldraw-registration-manifest.confirmed.json
```

预览只显示即将写入的注册表路径和值，不复制文件，不写注册表。

### `Uninstall-Moyu.Cdr.ps1`

用途：

- 删除安装目录中的 App 文件。
- 可选删除配置和日志。
- 可选从注册 manifest 读取并删除多个已启用目标路径。

示例：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\Uninstall-Moyu.Cdr.ps1
```

保留用户配置和日志是默认行为。需要完整清理时显式传入：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\Uninstall-Moyu.Cdr.ps1 -RemoveConfig -RemoveLogs
```

从 manifest 反注册：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\Uninstall-Moyu.Cdr.ps1 `
  -UnregisterCorelDrawAddIn `
  -CorelDrawRegistrationManifestPath artifacts\registration\moyu-cdr-coreldraw-registration-manifest.confirmed.json
```

反注册会输出已删除的注册路径；如果目标路径本来不存在，会输出到 `MissingRegistryPaths`，方便确认是否已经清理过。

受控测试才允许直接指定单一路径：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\Uninstall-Moyu.Cdr.ps1 `
  -UnregisterCorelDrawAddIn `
  -CorelDrawAddInRegistryPath "HKCU:\Software\Corel\Moyu.CdrTest" `
  -AllowDirectRegistryPathForTesting
```

### `Get-MoyuCorelRegistrationPlan.ps1`

用途：

- 探测本机 CorelDRAW TypeLib。
- 只读扫描 Corel / CorelDRAW 相关注册表候选项。
- 生成 JSON 和 Markdown 注册计划报告。
- 报告会输出 `EvidenceSummary`、目标版本覆盖情况、候选注册表路径评分、版本提示和 manifest 字段检查清单。
- 为后续确认 CorelDRAW 2021-2026 AddIn 注册路径提供证据。

示例：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\Get-MoyuCorelRegistrationPlan.ps1
```

报告默认输出到：

```text
artifacts\registration\
```

注意：该脚本不会写注册表，也不会证明最终注册路径。候选路径只用于人工复核；真实注册路径必须在目标 CorelDRAW SDK / 版本环境中确认后，写入 `CONFIRMED` manifest，再交给安装脚本处理。

### `Get-MoyuCorelRegistrationPreview.ps1`

用途：

- 只读检查 `CONFIRMED` manifest。
- 输出安装脚本将要写入的注册表路径和值。
- 支持 `-Json`，可供发布包验证和自动化检查使用。
- 不写注册表，不复制文件。

示例：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\Get-MoyuCorelRegistrationPreview.ps1 `
  -ManifestPath artifacts\registration\moyu-cdr-coreldraw-registration-manifest.confirmed.json
```

### `New-MoyuCorelRegistrationManifest.ps1`

用途：

- 生成 CorelDRAW 注册 manifest 模板。
- 默认覆盖目标版本标识 `23`、`24`、`25`、`26`、`27`。
- 输出 `DRAFT` 状态，默认不会被安装脚本用于写注册表。
- 可在真实注册路径已确认后，生成只启用一个目标版本的 `CONFIRMED` manifest。

示例：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\New-MoyuCorelRegistrationManifest.ps1
```

确认真实路径后，应人工把对应目标项改为：

- `Status = CONFIRMED`
- `Enabled = true`
- 填写 `ProductLabel`
- 填写 `RegistryPath`
- 填写 `ConfirmationSource`
- 填写 `ConfirmedBy`
- 填写合法 `ConfirmedAt`

更推荐使用脚本直接生成单目标确认 manifest，减少手工改 JSON 的字段遗漏：

```powershell
$confirmedAt = (Get-Date).ToString("o")

powershell -NoProfile -ExecutionPolicy Bypass -File installer\New-MoyuCorelRegistrationManifest.ps1 `
  -OutputPath artifacts\registration\moyu-cdr-coreldraw-registration-manifest.confirmed.json `
  -Status CONFIRMED `
  -EnableCorelVersionIdentifier 27 `
  -ProductLabel Moyu.Cdr `
  -RegistrationKind AddIn `
  -RegistryPath "HKCU:\Software\Corel\..." `
  -ConfirmationSource "CORELDRAW_REGISTRATION_CONFIRMATION_TEMPLATE.md" `
  -ConfirmedBy $env:USERNAME `
  -ConfirmedAt $confirmedAt
```

生成后仍必须执行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\Test-MoyuCorelRegistrationManifest.ps1 `
  -ManifestPath artifacts\registration\moyu-cdr-coreldraw-registration-manifest.confirmed.json `
  -RequireConfirmed `
  -FailOnError
```

该脚本只生成 JSON，不写注册表。真实路径仍必须来自官方文档、SDK 或目标机器实测证据。

### `New-MoyuConfirmedCorelRegistrationManifest.ps1`

用途：

- 在真实 CorelDRAW 注册路径已经确认后，生成单目标 `CONFIRMED` manifest。
- 自动调用 `New-MoyuCorelRegistrationManifest.ps1` 生成 JSON。
- 自动调用 `Test-MoyuCorelRegistrationManifest.ps1 -RequireConfirmed -FailOnError` 校验。
- 不写注册表，只生成可交给安装脚本使用的确认文件。

示例：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\New-MoyuConfirmedCorelRegistrationManifest.ps1 `
  -CorelVersionIdentifier 27 `
  -RegistrationKind AddIn `
  -RegistryPath "HKCU:\Software\Corel\..." `
  -ConfirmationSource "docs\CORELDRAW_REGISTRATION_CONFIRMATION_TEMPLATE.md"
```

生成成功后，再把输出路径传给安装脚本：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\Install-Moyu.Cdr.ps1 `
  -RegisterCorelDrawAddIn `
  -CorelDrawRegistrationManifestPath artifacts\registration\moyu-cdr-coreldraw-registration-manifest.confirmed-27-*.json
```

### `Test-MoyuCorelRegistrationManifest.ps1`

用途：

- 校验注册 manifest 结构。
- 发布前可要求 manifest 为 `CONFIRMED`。
- 默认要求启用项的注册表路径位于 `HKCU:\Software\Corel\` 或 `HKLM:\Software\Corel\` 下。
- 启用项必须具备完整确认信息，不能只填一个注册表路径。

示例：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\Test-MoyuCorelRegistrationManifest.ps1 `
  -ManifestPath artifacts\registration\moyu-cdr-coreldraw-registration-manifest.confirmed.json `
  -RequireConfirmed `
  -FailOnError
```

## 安全规则

- 安装脚本只复制构建产物，不修改 CorelDRAW 私有文件。
- 卸载脚本只允许删除 `Moyu.Cdr` 安装根内的路径。
- 注册表写入必须显式传入路径，不做版本猜测。
- 注册表写入默认必须走 `CONFIRMED` manifest；直接路径只允许受控测试。
- manifest 注册必须为 `CONFIRMED`，并且只处理显式启用且确认信息完整的目标项。
- WebView2 Runtime 缺失不会阻止安装，但会在运行时进入 WPF 降级面板；发布前仍应提示用户安装 Runtime。

## 当前版本的两条手动分发路线（T4-08）

当前版本明确**不做数字签名**，两种安装包都由人工分发、人工双击安装：

| 路线 | 产物 | 入口 |
| --- | --- | --- |
| ZIP | `Moyu.Cdr-<version>.zip` | 解压后双击包根 `install.cmd` |
| EXE | `Moyu.Cdr-Setup-v<version>-<timestamp>.exe` | 双击 EXE，按界面提示安装 |

两条路线共用同一个安装核心 `Install-Moyu.Cdr.Release.ps1`：先校验发布包、检查 CorelDRAW 是否在运行，再把新版本复制到 staging，把旧 `App` 改名为备份，最后用 staging 顶上；任一步失败会把备份搬回，不留半安装状态。EXE 通过 NSIS 解压到临时目录后调用同一个脚本。

### `install.cmd`

ZIP 包根的双击入口。它只对**本次进程**放行执行策略（`-ExecutionPolicy Bypass`），不修改系统 ExecutionPolicy，然后把参数转交给 `Install-Moyu.Cdr.Release.ps1`。

### `Install-Moyu.Cdr.Release.ps1`

参数：

- `-PackageRoot`：解压后的包根（内含 `App\`），默认脚本所在目录。
- `-InstallRoot`：安装根目录，默认 `%LOCALAPPDATA%\Moyu.Cdr`。
- `-Force`：覆盖已有安装。
- `-SkipProcessCheck`：跳过 CorelDRAW 进程检查（仅测试用）。
- `-KeepBackups`：保留备份份数，默认 1。
- `-TestFailAfterSwap`：仅测试回滚用的故障注入开关。

退出码：`0` 成功、`2` 发布包不完整、`3` CorelDRAW 正在运行、`4` 权限不足、`1` 其他失败。

### 装完之后：宿主目录由安装器自动部署（T4-09 起）

**真机结论**：CorelDRAW 认插件的机制不是 HKCU 注册表，而是
`<Programs64>\Addons\<插件名>\` 目录 + 一个 **0 字节** 的 `CorelDrw.addon` 标记文件 + `AppUI.xslt` / `UserUI.xslt` 两份 UI 模板。目录里有标记，宿主启动就会加载；没有，注册表写什么都不管用（此前 README 写的 HKCU 方向是错的，已在 T4-09 纠正）。

因此发布脚本 `Install-Moyu.Cdr.Release.ps1` 现在会：

1. 自动探测本机 `C:\Program Files\Corel\CorelDRAW Graphics Suite\<版本号>\Programs64`（只认目录里真有 `CorelDRW.exe` 的版本）；
2. 把 `App` 内容平铺复制进 `<Programs64>\Addons\Moyu.Cdr\`，写好 `AppUI.xslt`、`UserUI.xslt`、`CorelDrw.addon` 与 `moyu-cdr-addon-install-manifest.json`；
3. 旧插件目录改名成 `<Programs64>\Moyu.Cdr.backup-<时间戳>` 保留，**备份故意放在 `Addons` 之外**——放进去会被宿主当成第二个插件一起加载，出现"新旧两套同时挂着"；
4. 把这次部署的目标目录写进安装根下的 `install-manifest.json`（`CorelDrawAddons` 字段），卸载脚本靠它清理并恢复旧版本。

可选参数：

```powershell
# 只部署到指定版本（例如只装 CDR 26，不动别的版本）
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Moyu.Cdr.Release.ps1 `
  -PackageRoot "D:\Moyu.Cdr-0.1.0.zip" -Force `
  -CorelProgramsDirectories "C:\Program Files\Corel\CorelDRAW Graphics Suite\26\Programs64"

# 只装 App、完全不碰 CorelDRAW 目录（排查问题用）
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Moyu.Cdr.Release.ps1 -PackageRoot "D:\..." -Force -SkipCorelAddonDeploy
```

约束：

- 默认部署到**本机所有**检测到的 CorelDRAW 版本（25/26/27 都装），这是真实用户"装一次就能用"的需要；只想装某几个版本时用 `-CorelProgramsDirectories` 指定。
- 写 `Program Files` 需要管理员权限；没有权限时安装会整体回滚并返回退出码 `4`，不会留下"App 装了但插件没挂上"的半套状态。因此 NSIS 安装器已从 `RequestExecutionLevel user` 改成 `admin`（会弹 UAC）。
- 某个版本正在运行时，只跳过该版本的部署（其它版本照装），关掉后重跑安装即可。
- 手工兜底方案仍在：`clients\cdr\tools\validation\Install-MoyuCorelDrawAddon.ps1`（指定 `-CorelProgramsDirectory`、`-SourcePath`、`-EnableAutoLoad`），适合不跑完整安装器时单独修插件目录。

安装后可用同一目录下的卸载脚本移除（会顺带清掉上面部署的插件目录，并在有备份时把旧插件搬回去）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "$env:LOCALAPPDATA\Moyu.Cdr\installer\Uninstall-Moyu.Cdr.ps1" -InstallRoot "$env:LOCALAPPDATA\Moyu.Cdr"
```

说明：

- 未签名导致的 SmartScreen / “未知发布者” / UAC 提示属于当前版本预期行为，不构成安装失败。
- SHA-256 只用于校验文件完整性（`SHA256SUMS.txt`、`package-manifest.json`），不代表发布者身份。
- **扁平分发（T4-09/B）**：客户端不再走"模块化首装 + 验签解包"，改为直接从插件目录加载 `Moyu.Cdr.Host.dll`。模块热更新已停用；"检查更新"改走**发布通道**（`ReleaseUpdateChecker` + 内嵌 `root-prod-0001` 根公钥，只提示新版本并打开下载页，不替换运行中的程序）。服务端还需发布 release 记录才会真正返回"有新版本"，见 `docs/archive/phase4/T4-09-delivery-verification.md` 第八节。
