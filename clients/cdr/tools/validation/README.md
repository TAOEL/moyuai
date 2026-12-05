# 真实宿主验收工具

本目录用于生成真实 CorelDRAW 宿主验收记录草稿。脚本只生成 Markdown 记录和只读注册计划报告，不写注册表，不启动 CorelDRAW。

当前阶段真实验收目标为 CorelDRAW 27（2026）。v27 可在隔离测试文档上启动、注册、挂载和执行 Moyu.Cdr 测试；如果当前实例正在编辑生产文档，先保存并切换到隔离测试文档。

脚本会自动预填测试日期、当前用户、机器名、Windows 版本、WebView2 Runtime 版本、Moyu.Cdr 版本、注册确认记录路径、只读注册计划报告路径和默认 Docker adapter 门禁状态。其余需要真实人工验收的字段仍保持空白或标记为等待真实宿主快照，避免把未验证内容写成已完成结论。

脚本会只读 `%LOCALAPPDATA%\Moyu.Cdr\Config\settings.json`，把当前 `DockHostMode` 和 `AllowOfficialCorelDockerAdapter` 写入验收记录。配置文件不存在或损坏时会使用安全默认值：`DockHostMode = Debug`、`AllowOfficialCorelDockerAdapter = False`。脚本不会修改配置文件。

## 功能文档包检查

新增或推进功能前，先检查 `docs/features/<feature-key>/` 是否具备最低文档包，并确认功能入口已登记到 `docs/features/README.md`：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Test-MoyuFeatureDocs.ps1 -FailOnError
```

该脚本只读检查 `README.md / FLOW.md / CONTRACT.md / ACCEPTANCE.md`、功能索引、已知功能清单和 action 映射契约，不启动 CorelDRAW，不写注册表。

## 生成验收记录

如果只是想最快进入真实 CorelDRAW 人工测试，可以先生成一个集中验收包：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\New-MoyuRealHostAcceptanceKit.ps1
```

该脚本会自动查找最新发布 zip，并集中输出：

- readiness 报告
- 真实宿主执行计划
- 真实宿主命令清单
- 真实宿主验收记录草稿
- 注册确认记录草稿
- `README.md` 索引文件

验收包索引会直接显示 readiness 状态、目标 CorelDRAW 版本、当前运行中的 CorelDRAW 进程数量和推断版本。若运行版本不等于目标 `CorelVersionIdentifier`，索引会额外显示 `RunningNonTargetCorelDrawVersions` 和 Safety Notes；如果看到 `RunningNonTargetCorelDrawVersions: 27`，不要把本轮 CDR26 验收命令改向 v27。

验收包索引还会显示 `OpenValidationItemCount`，并列出验收记录草稿中尚未填写“结果”的前几个项目。该数量归零前，不应把真实宿主验收标记为完成。

回填验收记录后，使用记录校验脚本做最终门禁：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Test-MoyuRealHostValidationRecord.ps1 `
  -ValidationRecordPath "artifacts\validation\real-host-acceptance-kit-...\moyu-cdr-real-host-validation-....md" `
  -FailOnError
```

该脚本会检查验收表格中“结果”列是否仍有空项，并检查总结区是否填写。只有 `Status: OK` 才能把真实宿主验收记为完成。

默认输出到：

```text
artifacts\validation\real-host-acceptance-kit-*
```

需要复现同名验收包时，可固定时间戳：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\New-MoyuRealHostAcceptanceKit.ps1 -Timestamp 20260817-154259
```

如果 CorelDRAW 已经打开，可以先做只读 COM 连接烟测：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Invoke-MoyuCorelDrawComSmoke.ps1 -FailOnError
```

该烟测只读取 CorelDRAW 名称、版本、可见状态和进程信息，不修改文档。

如果目标是 CorelDRAW 26 Addons 目录测试，只需确认 CorelDRAW 26 自身没有运行并加载 Moyu.Cdr。CorelDRAW 27 可以继续作为日常工作环境运行；写入型 Addons 部署脚本只拒绝目标版本进程占用 v26 Addons：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Install-MoyuCorelDrawAddon.ps1 `
  -CorelProgramsDirectory "C:\Program Files\Corel\CorelDRAW Graphics Suite\26\Programs64" `
  -AddonName Moyu.Cdr `
  -Force
```

启动 CorelDRAW 26 后，检查 Moyu.Cdr 模块是否已经被 26 进程加载：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Test-MoyuCorelDrawAddonLoad.ps1 `
  -CorelProgramsDirectory "C:\Program Files\Corel\CorelDRAW Graphics Suite\26\Programs64" `
  -AddonName Moyu.Cdr `
  -FailOnError
```

如果需要一次性汇总 CorelDRAW 26 Addons 状态，包括进程、Addon 文件、XSLT、HostedType 反射、模块加载、WebView2 子进程和 AddonEntry 日志，可以运行：
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Test-MoyuCorelDrawAddonState.ps1 `
  -CorelProgramsDirectory "C:\Program Files\Corel\CorelDRAW Graphics Suite\26\Programs64" `
  -AddonName Moyu.Cdr `
  -FailOnError
```

默认禁用或显式启用 Moyu.Cdr Addons 自动加载时，使用专用开关脚本，避免手工改错文件名：
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Set-MoyuCorelDrawAddonAutoLoad.ps1 `
  -CorelProgramsDirectory "C:\Program Files\Corel\CorelDRAW Graphics Suite\26\Programs64" `
  -AddonName Moyu.Cdr `
  -Disable `
  -FailOnError
```

如果目标 CorelDRAW 已关闭，并且需要防止缓存 UI 配置继续拉起旧 DLL，可以增加 `-HardDisable`。目标 CorelDRAW 仍在运行并加载 Moyu.Cdr 时，该命令会拒绝执行：
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Set-MoyuCorelDrawAddonAutoLoad.ps1 `
  -CorelProgramsDirectory "C:\Program Files\Corel\CorelDRAW Graphics Suite\26\Programs64" `
  -AddonName Moyu.Cdr `
  -Disable `
  -HardDisable `
  -FailOnError
```

如果已经有验收包，只想重新生成命令清单：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\New-MoyuRealHostCommandChecklist.ps1
```

确认真实注册路径后，推荐先执行注册干跑。干跑会生成 `CONFIRMED` manifest，并执行结构化注册预览和安装脚本预览，但不会写注册表：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Invoke-MoyuRealHostRegistrationDryRun.ps1 `
  -CorelVersionIdentifier 26 `
  -RegistryPath "HKCU:\Software\Corel\..."
```

真实安装注册完成后，可以执行安装后核查。它不会启动 CorelDRAW，只检查安装目录、`install-manifest.json` 和注册表项是否一致：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Test-MoyuRealHostInstallState.ps1 `
  -CorelDrawRegistrationManifestPath "artifacts\registration\moyu-cdr-coreldraw-registration-manifest.confirmed-26.json"
```

真实验收前，建议先运行 readiness 检查，确认当前仓库或发布包已经具备人工验收所需的脚本、模板和运行时线索：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Test-MoyuRealHostReadiness.ps1
```

如果要检查某个发布 zip：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Test-MoyuRealHostReadiness.ps1 `
  -PackagePath artifacts\release\moyu-cdr-v0.1.0-xxxx.zip
```

readiness 检查只读执行，不启动 CorelDRAW，不写注册表。报告会记录当前运行中的 `CorelDRW.exe` 进程、路径和推断版本，便于确认是否有 CorelDRAW 27 正在生产使用。状态为 `READY_FOR_MANUAL_HOST_VALIDATION` 表示可以进入人工宿主验收；状态为 `BLOCKED` 表示还缺少文件、WebView2 Runtime、CorelDRAW TypeLib 或生成器冒烟输出，需要先处理报告中的阻断项。

建议真实验收前先生成执行计划：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\New-MoyuRealHostExecutionPlan.ps1 `
  -CorelDrawVersion "CorelDRAW 26" `
  -CorelVersionIdentifier 26
```

该计划只生成 Markdown 执行清单，不写注册表，不启动 CorelDRAW。

然后生成验收记录草稿：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\New-MoyuRealHostValidationRecord.ps1 `
  -CorelDrawVersion "CorelDRAW 26" `
  -CorelVersionIdentifier 26
```

默认输出到：

```text
artifacts\validation\
```

输出内容：

- `moyu-cdr-real-host-execution-plan-*.md`
- `moyu-cdr-real-host-validation-*.md`
- `moyu-cdr-registration-confirmation-*.md`
- `registration-plan-*\moyu-cdr-coreldraw-registration-plan-*.json`
- `registration-plan-*\moyu-cdr-coreldraw-registration-plan-*.md`

## 带真实宿主快照生成

真实 CorelDRAW 宿主内跑出稳定性快照后，可以把快照字段传给脚本：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\New-MoyuRealHostValidationRecord.ps1 `
  -CorelDrawVersion "CorelDRAW 26" `
  -CorelVersionIdentifier 26 `
  -DockHostMode CorelDocker `
  -AllowOfficialCorelDockerAdapter `
  -ActiveDockPanelHostKind CorelDocker `
  -ActiveDockerAdapterType CorelDockerAdapter `
  -IsDockerAdapterAttached True `
  -WebViewCreateCount 1
```

如果只是本地调试或尚未完成真实 Docker 验收，不要传 `-AllowOfficialCorelDockerAdapter`，也不要把快照字段手动写成通过。

## 使用规则

- 真实写入注册表前，必须先完成注册确认记录。
- `moyu-cdr-registration-confirmation-*.md` 中的 manifest 字段需要人工确认后再填写到 `CONFIRMED` manifest。
- 该脚本不会证明注册路径正确，只负责生成记录草稿和只读证据入口。
- 生成后的验收记录只是草稿，不代表真实 CorelDRAW 宿主验收已经通过。
- `AllowOfficialCorelDockerAdapter` 默认预填为本机配置值，安全默认值为 `False`。只有真实 Docker API 和真实宿主验收全部完成后，才允许传入 `-AllowOfficialCorelDockerAdapter`。
