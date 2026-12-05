# 真实 CorelDRAW 验收快速开始

本文档用于拿到 Moyu.Cdr 发布包后，在真实 CorelDRAW 测试机上按顺序执行验收。它不替代真实记录；最终结果必须回填到 `moyu-cdr-real-host-validation-*.md`。

## 适用范围

- 目标机器已安装 CorelDRAW 27（2026）；当前阶段真实验收使用 v27。
- 目标机器为 Windows 10 / Windows 11 x64。
- 当前目标是验证安装、注册、加载、面板和卸载清理链路。
- 当前不代表真实 Docker adapter 已完成；默认仍应保持 `DockHostMode = Debug`。
- CorelDRAW 27 如果正在编辑生产文档，必须先保存并新建隔离测试文档；禁止在未保存的生产文档上执行写操作。
- 进入真实宿主前，先用 `http://127.0.0.1:4174/` 验证 Web 视觉和工具入口；WPF 参数窗口、配置持久化、状态栏反馈和无文档 `NO_DOCUMENT` 必须在 CorelDRAW 27 真实宿主内验证。

## 1. 解压发布包

将 `moyu-cdr-v*.zip` 解压到一个临时目录，例如：

```text
C:\Moyu.Cdr-Release
```

后续命令都在这个目录下执行。

## 2. 验证发布包完整性

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build\scripts\Test-MoyuPackage.ps1 -FailOnError
```

如果你拿到的是仅包含发布内容的 zip，且没有仓库级 `build\scripts` 目录，则跳过这一步，改为检查发布包内必须存在：

- `App\Moyu.Cdr.Host.dll`
- `App\WebUI\index.html`
- `installer\Install-Moyu.Cdr.ps1`
- `installer\Uninstall-Moyu.Cdr.ps1`
- `installer\Get-MoyuCorelRegistrationPlan.ps1`
- `tools\validation\New-MoyuRealHostExecutionPlan.ps1`
- `tools\validation\New-MoyuRealHostValidationRecord.ps1`
- `docs\REAL_HOST_EXECUTION_PLAN_TEMPLATE.md`
- `docs\REAL_HOST_VALIDATION_TEMPLATE.md`

## 3. 生成执行计划

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\New-MoyuRealHostExecutionPlan.ps1 `
  -CorelDrawVersion "CorelDRAW 27" `
  -CorelVersionIdentifier 27
```

通过标准：`artifacts\validation` 下生成 `moyu-cdr-real-host-execution-plan-*.md`。

## 4. 生成验收记录草稿

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\New-MoyuRealHostValidationRecord.ps1 `
  -CorelDrawVersion "CorelDRAW 27" `
  -CorelVersionIdentifier 27
```

通过标准：生成以下文件：

- `moyu-cdr-real-host-validation-*.md`
- `moyu-cdr-registration-confirmation-*.md`
- 注册计划 JSON / Markdown 报告

## 5. 人工确认注册路径

打开最新的 `moyu-cdr-registration-confirmation-*.md`，只在证据充分时填写最终注册路径。

不要把下面这种示例路径当作真实路径：

```text
HKCU:\Software\Corel\...
```

确认依据必须来自官方文档、SDK、目标机器实测证据或已保存的注册确认记录。

## 6. 生成 CONFIRMED manifest

真实路径确认后再执行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\New-MoyuConfirmedCorelRegistrationManifest.ps1 `
  -CorelVersionIdentifier 27 `
  -RegistrationKind AddIn `
  -RegistryPath "HKCU:\Software\Corel\..." `
  -ConfirmationSource "artifacts\validation\moyu-cdr-registration-confirmation-....md"
```

通过标准：脚本输出 `Status: OK`。

## 7. 写入前预览

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\Install-Moyu.Cdr.ps1 `
  -PreviewCorelDrawRegistration `
  -CorelDrawRegistrationManifestPath "artifacts\registration\moyu-cdr-coreldraw-registration-manifest.confirmed-27-*.json"
```

通过标准：

- 输出 `WouldWriteCount`
- 输出 `RegistryPath`
- 输出 `AssemblyPath`
- 输出 `Preview only. No files or registry entries were changed.`

如果预览路径和注册确认记录不一致，立即停止。

## 8. 安装并注册

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\Install-Moyu.Cdr.ps1 `
  -SourcePath App `
  -Force `
  -RegisterCorelDrawAddIn `
  -CorelDrawRegistrationManifestPath "artifacts\registration\moyu-cdr-coreldraw-registration-manifest.confirmed-27-*.json"
```

通过标准：

- 输出 `RegistryWritten: True`
- 输出 `RegisteredPaths`
- `%LOCALAPPDATA%\Moyu.Cdr\install-manifest.json` 包含 `RegisteredCorelDrawAddInEntries`

## 9. 启动 CorelDRAW 验证

手动启动目标 CorelDRAW 版本，检查：

- CorelDRAW 是否正常启动。
- Moyu.Cdr 是否被加载。
- Moyu.Cdr 面板是否能打开。
- 面板关闭是否只隐藏。
- 独立 WPF 工具窗口是否能打开。
- 无文档点击工具主按钮时，状态栏是否显示 `NO_DOCUMENT` 的中文反馈。
- “取消任务”、冗余清理二次确认、窗口位置保存和工具参数保存是否按当前配置生效。
- `%LOCALAPPDATA%\Moyu.Cdr\Logs` 是否持续出现异常。

通过标准：CorelDRAW 不崩溃，Moyu.Cdr 可见，面板可打开。

## 10. 卸载并反注册

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\Uninstall-Moyu.Cdr.ps1 `
  -UnregisterCorelDrawAddIn `
  -CorelDrawRegistrationManifestPath "artifacts\registration\moyu-cdr-coreldraw-registration-manifest.confirmed-27-*.json"
```

通过标准：

- 输出 `UnregisteredPaths`
- 目标注册路径不再存在
- 重启 CorelDRAW 后不再加载 Moyu.Cdr

## 11. 回填验收记录

把每一步的结果写回 `moyu-cdr-real-host-validation-*.md`，至少包括：

- 注册 manifest 校验结果
- 安装注册结果
- CorelDRAW 加载结果
- 面板打开结果
- 注册清理结果
- 卸载后验证结果

## 停止条件 / Stop conditions

遇到以下任一情况立即停止：

- 注册路径无法确认。
- manifest 校验失败。
- 预览输出与确认记录不一致。
- 安装后 manifest 没有记录注册写入明细。
- CorelDRAW 启动异常。
- 日志出现未处理异常。
## 当前入口验收口径（2026-05-29）

真实宿主验收入口已调整为“悬浮 Dock + 三主面板”：

- 打开插件后应看到悬浮 Dock，而不是旧工具条二级菜单。
- Dock 底部应有 `我的 / 工具 / AI` 三个导航。
- `工具` 面板中的已实现工具应能打开 WPF 原生参数窗口。
- WPF 参数窗口点击执行后必须进入标准 Bridge / Core 命令链路。
- `AI` 面板和 `我的` 面板中的账号入口只做占位，不应触发外网请求或登录流程。

真实宿主测试使用 CorelDRAW 27（2026）；若当前实例正在编辑生产文档，先保存并切换到隔离测试文档，再启动、注册、挂载或执行 Moyu.Cdr 测试。
