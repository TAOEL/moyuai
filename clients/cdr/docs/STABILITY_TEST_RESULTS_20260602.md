# QiTuCDR 稳定性压力测试结果记录（2026-06-02）

本文档记录 2026-06-02 在本地工程环境执行的自动化稳定性压测结果。该记录不等同于真实 CorelDRAW 26 大文档验收；真实宿主验收仍需按 [CorelDRAW 26 人工验收清单](REAL_HOST_MANUAL_ACCEPTANCE_CHECKLIST.md) 执行。

## 1. 测试范围

本轮覆盖：

- 前端构建。
- C# 还原、构建和单元测试。
- HostHarness 面板 100 次开关。
- HostHarness WebView2 恢复链路。
- HostHarness 文档关闭取消链路。
- HostHarness 宿主事件入口链路。
- 快速内存采样脚本。
- CorelDRAW 26 路径过滤参数冒烟验证。

本轮未覆盖：

- CorelDRAW 26 中 5000+ Shape 真实大文档批量转曲。
- CorelDRAW 26 中真实 WebView2 渲染进程崩溃。
- CorelDRAW 26 中任务执行期间关闭真实文档。
- 24 小时挂起内存涨幅验收。

## 2. 构建与单测

执行命令：

```powershell
powershell -ExecutionPolicy Bypass -File build\scripts\Invoke-QiTuBuild.ps1
```

结果：

```text
npm install/build：通过
dotnet restore：通过
dotnet build：通过，0 警告，0 错误
dotnet test：通过，59 / 59
```

## 3. 自动化压测结果

| 项目 | 命令 | 结果 | 报告 |
|------|------|------|------|
| 基线报告 | `tools\stress\Invoke-QiTuStressBaseline.ps1` | 通过 | `artifacts\stress\qitucdr-stress-baseline-20260602-181356.md` |
| 面板 100 次开关 | `tools\stress\Invoke-QiTuPanelStress.ps1 -Iterations 100 -DelayMs 10` | 通过，`WebViewCreateCount = 1` | `artifacts\stress\qitucdr-panel-stress-20260602-181407.md` |
| 恢复压测 | `tools\stress\Invoke-QiTuRecoveryStress.ps1 -Iterations 3 -DelayMs 50` | 通过，最终 `State = Ready` | `artifacts\stress\qitucdr-recovery-stress-20260602-181416.md` |
| 文档关闭压测 | `tools\stress\Invoke-QiTuDocumentCloseStress.ps1 -Iterations 3 -DelayMs 50` | 通过，`DocumentCloseCancelCount = 3` | `artifacts\stress\qitucdr-document-close-stress-20260602-181420.md` |
| 宿主事件压测 | `tools\stress\Invoke-QiTuHostEventStress.ps1 -Iterations 3 -DelayMs 50` | 通过，文档关闭、文档激活、选区变化和宿主退出计数正常 | `artifacts\stress\qitucdr-host-event-stress-20260602-181427.md` |
| 快速内存采样 | `tools\stress\Invoke-QiTuMemoryWatch.ps1 -SampleCount 2 -IntervalSeconds 1` | 脚本通过，但采样到的是当前运行的 CorelDRAW 27，只能证明采样脚本可运行 | `artifacts\stress\qitucdr-memory-watch-20260602-181434.md` |
| CorelDRAW 26 路径过滤冒烟 | `tools\stress\Invoke-QiTuMemoryWatch.ps1 -ProcessName CorelDRW -ProcessPathContains "Graphics Suite\26\Programs64" -SampleCount 1 -IntervalSeconds 1` | 通过，当前未检测到 v26 进程，未误采样 v27 | `artifacts\stress\qitucdr-memory-watch-20260602-181626.md` |

## 4. 本轮发现并修复的问题

### 4.1 基线脚本参数绑定错误

问题：

`Invoke-QiTuStressBaseline.ps1` 内部函数参数名为 `FilePath`，传给子 PowerShell 的 `-File` 被 PowerShell 缩写匹配成函数参数，导致构建脚本错误接收到 `Configuration = powershell`。

修复：

- 将包装函数参数从 `FilePath` 改为 `Executable`。
- `-SkipTests` 只在开关为真时传入，不再传 `-SkipTests:$false` 字符串。

影响：

基线脚本现在可以直接执行完整构建，不需要 `-SkipBuild` 绕过。

### 4.2 日志文件并发占用

问题：

并行运行多个 HostHarness 压测时，多个进程同时写 `%LOCALAPPDATA%\QiTuCDR\Logs\yyyyMMdd.log`，原 `FileLogger` 使用独占追加写入，可能抛出 `IOException` 并中断宿主事件压测。

修复：

- `FileLogger` 改为共享追加写入。
- 日志 IO 异常不再向外抛出，避免日志失败拖垮生命周期和宿主事件链路。

影响：

日志系统不再成为宿主稳定性风险点。

### 4.3 内存采样误纳入 CorelDRAW 27

问题：

默认内存采样按进程名 `CorelDRW` 采样，在 CorelDRAW 27 正在运行时容易把 v27 误算成 v26 验收结果。

修复：

- `Invoke-QiTuMemoryWatch.ps1` 新增 `-ProcessPathContains` 参数。
- 文档要求真实 CorelDRAW 26 验收使用：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\stress\Invoke-QiTuMemoryWatch.ps1 -ProcessName CorelDRW -ProcessPathContains "Graphics Suite\26\Programs64" -DurationHours 24 -IntervalSeconds 60
```

影响：

后续真实验收可只采样 CorelDRAW 26，不影响、不误判 CorelDRAW 27。

## 5. 当前结论

自动化稳定性基线已通过，可以进入 CorelDRAW 26 人工验收阶段。

仍不能标记为 100% 完成，原因是以下真实宿主项目未执行：

- CorelDRAW 26 中 5000+ Shape 压测。
- CorelDRAW 26 中四大工具真实文档功能验收。
- CorelDRAW 26 中真实 WebView2 crash / 降级恢复。
- CorelDRAW 26 中 24 小时挂起内存验收。

## 6. 追加记录（2026-06-26）

本轮进入 M8 真实宿主稳定性推进，优先补齐 M8-02 高频开关面板的可追溯验收入口。

### 6.1 当前代码 HostHarness 基线

执行命令：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\stress\Invoke-QiTuPanelStress.ps1 -Iterations 100 -DelayMs 10
```

结果：

```text
PASSED
State = Ready
WebViewCreateCount = 1
WebViewAttachCallCount = 120
BrowserRecoveryCount = 0
```

报告：

```text
artifacts\stress\qitucdr-panel-stress-20260626-105410.md
```

### 6.2 CDRv26 真实宿主记录入口

新增脚本：

```powershell
tools\stress\Invoke-QiTuRealHostPanelStressRecord.ps1
```

用途：

- 在真实 CDRv26 高频开关面板验收前后采样。
- 只采样目标 CorelDRAW 26 进程和其 WebView2 子进程。
- 读取 `%LOCALAPPDATA%\QiTuCDR\Logs\coreldraw-addon-entry.log` 中的 `show-stability` 快照。
- 目标 v26 未运行时只生成 `BLOCKED` 记录，不允许误判通过。

脚本冒烟：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\stress\Invoke-QiTuRealHostPanelStressRecord.ps1 -AllowNotRunning
```

结果：

```text
Result: BLOCKED: CorelDRAW 26 target process was not running.
```

报告：

```text
artifacts\stress\qitucdr-real-host-panel-stress-20260626-110058.md
```

### 6.3 本轮构建和部署

```text
dotnet build QiTuCDR.sln --no-restore：通过，0 警告，0 错误
dotnet test QiTuCDR.sln --no-build：通过，149 / 149
dotnet build QiTuCDR.sln -c Release --no-restore：通过，0 警告，0 错误
dotnet test QiTuCDR.sln -c Release --no-build：通过，149 / 149
CDRv26 Addons 部署：Status: OK
```

静态状态检查：

```text
AppUIValid = True
UserUIValid = True
AppUIHostedType = True
HostedTypeLoadable = True
AutoLoadEnabled = True
```

`Test-QiTuCorelDrawAddonState.ps1` 标记 `FAILED` 的原因是 CDRv26 当前未运行，模块加载项无法验证；这不是安装目录或 XSLT 静态配置失败。

### 6.4 下一步

启动 CorelDRAW 26 后执行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\stress\Invoke-QiTuRealHostPanelStressRecord.ps1 -WaitForManualRun
```

按提示完成 100 次关闭 / 打开主面板，并中途切换 `我的 / 工具 / AI`。通过标准仍为：

- `WebViewCreateCount <= 1`。
- 最终 `State = Ready`。
- 不出现黑屏空面板。
- 不出现 CorelDRAW 崩溃或“服务器正在运行中”循环弹窗。

### 6.5 CDRv26 真实宿主面板开关验收通过

用户已在 CorelDRAW 26 中完成 QiTuCDR 主面板 100 次关闭 / 打开，并中途切换 `我的 / 工具 / AI`。生命周期修正后，真实宿主快照已从 `Preheating` 正常回到 `Ready`。

主验收报告：

```text
artifacts\stress\qitucdr-real-host-panel-stress-20260626-114232.md
```

补充复核报告：

```text
artifacts\stress\qitucdr-real-host-panel-stress-20260626-114541.md
artifacts\stress\qitucdr-real-host-panel-stress-20260626-114648.md
```

结果：

```text
Result = PASSED
State = Ready
WebViewCreateCount = 1
WebViewAttachCallCount = 3
DockHostFallbackCount = 0
BrowserRecoveryCount = 0
```

结论：

M8-02 高频开关面板真实宿主验收通过；后续仍需继续执行 M8-03 WebView2 crash / 降级恢复、M8-04 执行中文档关闭、M8-05 24 小时挂起和 M8-01 大文档压测。

### 6.6 M8-03 WebView2 恢复推进记录

本轮补齐真实宿主 WebView2 恢复记录入口，并为生命周期恢复链路新增运行日志点：

```text
Browser recovery completed: BrowserRecoveryCount=...;State=Ready
```

HostHarness 恢复压测：

```text
artifacts\stress\qitucdr-recovery-stress-20260626-115425.md
Result = PASSED
State = Ready
BrowserRecoveryCount = 3
WebViewCreateCount = 1
```

CDRv26 真实宿主观察模式：

```text
artifacts\stress\qitucdr-real-host-webview-recovery-20260626-115425.md
Result = PENDING
Reason = No recovery trigger requested
```

结论：

M8-03 的自动化恢复链路与真实宿主采样入口已就绪；真实 WebView2 子进程 crash 验收仍需在重新部署新 DLL 后执行 `Invoke-QiTuRealHostWebViewRecoveryRecord.ps1 -KillWebView2Child`。
