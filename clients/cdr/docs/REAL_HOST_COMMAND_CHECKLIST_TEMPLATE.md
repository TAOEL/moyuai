# Moyu.Cdr 真实 CorelDRAW 测试命令清单

生成时间：__GENERATED_AT__

## 0. 当前测试对象

| 项目 | 值 |
|------|----|
| 发布包 | `__PACKAGE_PATH__` |
| 验收包目录 | `__KIT_DIRECTORY__` |
| CorelDRAW 版本标识 | `__COREL_VERSION_IDENTIFIER__` |
| 注册类型 | `__REGISTRATION_KIND__` |
| 待确认注册路径 | `__CONFIRMED_REGISTRY_PATH__` |
| 确认 manifest 路径 | `__CONFIRMED_MANIFEST_PATH__` |
| 安装目录 | `__INSTALL_ROOT__` |

> 当前阶段只允许在 CorelDRAW 26 测试。不要启动、注册或挂载到 CorelDRAW 27，避免影响正在编辑的生产文件。

## 1. 先看 readiness 和执行计划

如果 CorelDRAW 已打开，可以先做一次只读 COM 连接烟测：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Invoke-MoyuCorelDrawComSmoke.ps1 `
  -FailOnError
```

该步骤只连接 CorelDRAW COM、读取版本和进程信息，并立即释放 COM 引用，不修改文档。

先打开验收包索引：

```powershell
notepad "__KIT_INDEX_PATH__"
```

再打开执行计划：

```powershell
notepad "__EXECUTION_PLAN_PATH__"
```

如果 readiness 不是 `READY_FOR_MANUAL_HOST_VALIDATION`，先停止，不要进入真实注册。

进入真实 CorelDRAW 前，先用浏览器预览完成 Web 验收：悬浮 Dock、我的 / 工具 / AI 三主面板和工具入口应正常。WPF 参数窗口、参数保存、状态栏反馈和无文档 `NO_DOCUMENT` 反馈必须在 CorelDRAW 26 真实宿主中验收。

## 2. 生成注册计划报告

这一步只读，不写注册表，用来辅助人工确认真实 CorelDRAW 注册路径。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\Get-MoyuCorelRegistrationPlan.ps1 `
  -OutputDirectory "__REGISTRATION_PLAN_OUTPUT_DIRECTORY__"
```

打开生成的 Markdown 报告，人工判断真实注册路径。不要把候选路径直接当成已确认路径。

## 3. 生成 CONFIRMED manifest

只有当你已经确认真实注册路径后，才执行这一步。把下面的 `__CONFIRMED_REGISTRY_PATH__` 替换为真实路径后再运行。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\New-MoyuConfirmedCorelRegistrationManifest.ps1 `
  -OutputPath "__CONFIRMED_MANIFEST_PATH__" `
  -CorelVersionIdentifier "__COREL_VERSION_IDENTIFIER__" `
  -RegistrationKind "__REGISTRATION_KIND__" `
  -RegistryPath "__CONFIRMED_REGISTRY_PATH__" `
  -ConfirmationSource "real CorelDRAW host validation" `
  -ConfirmedBy "$env:USERNAME"
```

## 4. 预览注册写入

推荐先执行一键干跑。它会生成 `CONFIRMED` manifest，并执行结构化预览和安装脚本预览，但不会写注册表：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Invoke-MoyuRealHostRegistrationDryRun.ps1 `
  -SourcePath "App" `
  -InstallRoot "__INSTALL_ROOT__" `
  -CorelVersionIdentifier "__COREL_VERSION_IDENTIFIER__" `
  -RegistrationKind "__REGISTRATION_KIND__" `
  -RegistryPath "__CONFIRMED_REGISTRY_PATH__" `
  -ManifestPath "__CONFIRMED_MANIFEST_PATH__" `
  -FailOnError
```

这一步仍然不写注册表，只预览即将写入的位置和值。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\Install-Moyu.Cdr.ps1 `
  -SourcePath "App" `
  -InstallRoot "__INSTALL_ROOT__" `
  -CorelDrawRegistrationManifestPath "__CONFIRMED_MANIFEST_PATH__" `
  -PreviewCorelDrawRegistration
```

预览结果必须只包含你刚确认的 CorelDRAW 注册路径。如果路径不对，停止。

## 5. 安装并注册到 CorelDRAW

确认预览无误后再执行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\Install-Moyu.Cdr.ps1 `
  -SourcePath "App" `
  -InstallRoot "__INSTALL_ROOT__" `
  -CorelDrawRegistrationManifestPath "__CONFIRMED_MANIFEST_PATH__" `
  -RegisterCorelDrawAddIn `
  -Force
```

安装完成后，只打开 CorelDRAW 26，检查插件是否加载、面板是否出现。不要打开 CorelDRAW 27。

## 6. 安装后核查

安装注册完成后，先做一次安装状态核查。它不会启动 CorelDRAW，只检查安装目录、安装 manifest 和注册表项是否一致：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Test-MoyuRealHostInstallState.ps1 `
  -InstallRoot "__INSTALL_ROOT__" `
  -CorelDrawRegistrationManifestPath "__CONFIRMED_MANIFEST_PATH__" `
  -FailOnError
```

状态为 `OK` 后，再打开 CorelDRAW 26 做真实加载和功能测试。
功能窗口验收时必须额外确认：取消任务按钮可用，冗余清理未二次确认时不可执行，窗口位置和工具参数会按 `NativePanel` 配置保存。

## 7. 回填真实验收记录

打开验收记录草稿：

```powershell
notepad "__VALIDATION_RECORD_PATH__"
```

只把真实 CorelDRAW 内看到的结果填进去，不要把未测试内容写成通过。

回填后执行最终记录校验；状态不是 `OK` 时，不要把真实宿主验收标记为完成：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Test-MoyuRealHostValidationRecord.ps1 `
  -ValidationRecordPath "__VALIDATION_RECORD_PATH__" `
  -FailOnError
```

## 8. 反注册和卸载

真实测试结束后，建议执行反注册和卸载，确认不会残留注册项：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\Uninstall-Moyu.Cdr.ps1 `
  -InstallRoot "__INSTALL_ROOT__" `
  -UnregisterCorelDrawAddIn `
  -CorelDrawRegistrationManifestPath "__CONFIRMED_MANIFEST_PATH__"
```

## 9. 停止条件

遇到以下情况必须停止，不要继续写注册表或继续测试：

- 注册路径不能确认。
- 预览注册路径和人工确认路径不一致。
- manifest 校验失败。
- CorelDRAW 启动明显异常或崩溃。
- WebView2 反复初始化失败。
- 插件加载后出现多个 WebView2 实例。
- 文档操作出现无法恢复的 COM 异常。
## 悬浮 Dock 入口检查

| 检查项 | 结果 | 备注 |
|---|---|---|
| 点击 Moyu.Cdr icon 后显示 WPF 悬浮 Dock | | 不应出现旧工具条二级菜单作为主路径 |
| 底部导航显示 我的 / 工具 / AI | | 三项固定 |
| 点击工具卡片可打开 WPF 原生参数窗口 | | 工具面板与参数窗口可共存 |
| WPF 参数窗口可关闭、拖动、执行、取消 | | 执行进入标准命令链路 |
| AI 面板只显示占位入口 | | 不触发外网请求 |
| 我的面板账号入口只占位 | | 不触发登录注册 |
