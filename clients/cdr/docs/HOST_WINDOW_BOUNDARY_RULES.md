# 宿主窗口边界与退出生命周期规则

本文档是 Moyu.Cdr 的宿主窗口边界标准。后续修改 Dock、品牌面板、启动台、AI 工作台、WebView2 主面板或 WPF 原生参数窗口时，必须先对照本文档。

最高优先级仍然是：

```text
CorelDRAW 宿主稳定性 > COM 安全 > 生命周期可控 > 资源释放 > 性能 > UI 体验
```

## 1. 适用范围

本规则适用于所有由 Moyu.Cdr 创建、显示或隐藏的 WPF / WebView2 窗口：

- WPF 悬浮 Dock。
- 品牌快捷弹窗。
- 独立主面板。
- 启动台。
- AI 工作台。
- WebView2 主面板。
- WPF 原生参数窗口。
- 参数窗口打开的轻量弹层。

## 2. 多进程隔离规则

用户可能同时打开多个 CorelDRAW 版本或多个 CorelDRAW 进程。Moyu.Cdr 的宿主窗口、生命周期、主窗口丢失检测、功能命令和 COM 调度必须只绑定当前加载插件的 CorelDRAW 进程。

必须遵守：

- 运行时代码只允许使用 `Process.GetCurrentProcess()` 判断当前宿主进程、主窗口句柄和边界。
- Dock、品牌面板、启动台、AI、WebView2 主面板和 WPF 参数窗口都只能挂到当前 CorelDRAW 进程 owner window。
- 功能命令只能通过当前生命周期持有的 `CorelHostContext.Application` / `ICorelDocumentAdapter` 访问当前宿主，不得跨进程查找或复用其他 CDR 的 COM application。
- `CorelApplicationResolver` 兜底解析 COM application 时，必须通过候选对象 `MainWindowHandle` 和 `GetWindowThreadProcessId` 验证窗口进程 ID 等于 `Process.GetCurrentProcess().Id`；仅版本号、ProgID、ROT 名称或应用名称匹配都不能作为接入依据。
- 当前进程触发 `host-main-window-lost`、`ProcessExit` 或 `Application.Exit` 时，只能释放当前进程内的 Moyu.Cdr 生命周期。
- 多开 CDR 时，一个进程的关闭、重启、隐藏、残留清理、窗口丢失检测、状态刷新、功能命令执行不得影响其他仍在工作的 CDR 进程。
- 部署、验证、压测等外部脚本如需枚举 `CorelDRW.exe`，必须按传入的 `CorelProgramsDirectory` 或明确路径过滤，不能按进程名粗暴处理全部 CorelDRAW。

禁止事项：

- 禁止运行时代码通过 `GetProcessesByName("CorelDRW")` 或全局进程枚举寻找其他 CorelDRAW。
- 禁止运行时代码关闭、结束、Kill 或发送窗口消息给其他 CorelDRAW 进程。
- 禁止把其他 CDR 进程的 `MainWindowHandle` 用作当前进程 Dock 或面板 owner。
- 禁止因同版本、同 ProgID 或 ROT 中存在 CorelDRAW 对象，就把其他进程的 COM application 当作当前宿主。
- 禁止向其他 CDR 进程发送 Moyu.Cdr Bridge 命令、Native 工具命令、窗口激活、置顶、隐藏、关闭、刷新或状态事件。
- 禁止因某一个 CDR 进程主窗口丢失而释放或隐藏其他 CDR 进程里的 Moyu.Cdr UI。

## 3. Dock 移动边界

Dock 是用户长期可见的轻量入口，移动边界使用 Windows 桌面工作区，而不是 CorelDRAW 主窗口客户区。

必须遵守：

- Dock 可以拖到 CorelDRAW 视窗外。
- CorelDRAW 窗口缩放不应强制重算 Dock 位置。
- Dock 不能超出 Windows 工作区，不能被任务栏遮挡。
- Dock 拖出工作区后必须夹回最近的有效边缘。
- Dock 只支持横向形态。

必须保留：

- Dock 仍然要挂到当前 CorelDRAW 进程 owner window。
- CorelDRAW 最小化时，Dock 必须随宿主隐藏。
- Dock 不允许作为独立桌面工具窗脱离宿主生命周期。

禁止事项：

- 禁止把 Dock 改成全局桌面常驻窗口。
- 禁止使用全局 `Topmost = true` 让 Dock 覆盖第三方软件。
- 禁止让 Dock 移动边界回到 CorelDRAW 主窗口矩形内。

## 4. 非 Dock 浮动窗口边界

非 Dock 窗口包括品牌主面板、启动台、AI 工作台、WebView2 主面板和 WPF 参数窗口。

必须遵守：

- 非 Dock 窗口默认以当前 CorelDRAW 进程主窗口为宿主边界。
- 这些窗口只能在宿主窗口有效时显示。
- 宿主窗口句柄缺失时，Windows 工作区只能作为降级 fallback。
- 大面板默认居中显示在当前 CorelDRAW 宿主窗口范围内。
- 小弹窗要根据 Dock 位置避让 Dock，不得遮住 Dock 主入口。

禁止事项：

- 禁止把非 Dock 面板默认定位到 Windows 桌面工作区。
- 禁止非 Dock 面板脱离当前 CorelDRAW 进程生命周期。
- 禁止为了视觉层级启用全局 `Topmost`。

## 5. 关闭与隐藏规则

用户点击 Moyu.Cdr UI 内部的关闭按钮时，窗口可以隐藏并保留热实例；CorelDRAW 宿主退出时，窗口必须真正放行关闭。

必须遵守：

- UI 内部关闭入口可以走 `Hide()`，用于提升再次打开速度。
- CorelDRAW owner window 触发关闭时，WPF `Closing` handler 不得设置 `e.Cancel = true`。
- Dock、WebView2 主面板、AI、品牌主面板、启动台等 owned window 必须允许宿主关闭。
- 关闭拦截只能用于用户主动隐藏场景，不得用于宿主退出场景。

禁止事项：

- 禁止在 owned window 的宿主退出路径中取消 `Closing`。
- 禁止用隐藏窗口代替宿主退出释放。
- 禁止让任何 Moyu.Cdr 窗口阻止 CorelDRAW 正常退出。

## 6. 退出释放规则

CorelDRAW 退出时，Moyu.Cdr 必须释放 WebView2、Dock、Native 工具执行器、任务取消中心和生命周期令牌。

必须遵守：

- `AddonEntry` 必须注册 `ProcessExit` 和 `Application.Exit` 兜底释放。
- `AddonEntry` 必须启用宿主主窗口丢失看门狗：生命周期启动后持续观察当前 CorelDRAW 进程 `MainWindowHandle`，当已确认主窗口曾存在、随后连续丢失时，必须主动进入 `host-main-window-lost` 释放路径。
- 退出时必须调用生命周期 `Dispose()`，即使 WPF `Unloaded` 未触发。
- 所有正在执行的任务必须先取消，再释放窗口和执行器。
- `NativeToolCommandExecutor` 必须在生命周期释放时 detach。
- WebView2 必须通过唯一 `WebView2Manager` 释放，不得残留子进程。

禁止事项：

- 禁止依赖单一 `Unloaded` 事件完成退出释放。
- 禁止只依赖 `ProcessExit` 判断退出；当 CorelDRAW 主窗口已消失但进程仍存活时，也必须主动释放插件生命周期。
- 禁止让退出释放异常冒泡到 CorelDRAW 宿主。
- 禁止因为释放失败阻塞 CorelDRAW 进程退出。

## 7. WPF Dispatcher 线程规则

WPF 窗口只能在所属 Dispatcher 线程访问和释放。

必须遵守：

- 跨线程进入窗口释放时，必须先检查窗口所属 Dispatcher。
- 非 UI 线程释放窗口时，必须派发回所属 Dispatcher。
- 宿主退出阶段派发释放必须设置短超时，当前标准为最多 2 秒。
- Dispatcher 已经 shutdown 时，应记录并放行退出，不得强行访问窗口句柄。

禁止事项：

- 禁止在 `ProcessExit` 线程直接访问 WPF `Window`、`CriticalHandle`、`Content` 或 `WindowInteropHelper`。
- 禁止无超时等待 UI Dispatcher。
- 禁止在退出路径里因为 UI Dispatcher 不可用而抛出未处理异常。

## 8. 验收口径

每次修改 Dock、主面板、启动台、AI、WebView2 主面板或 WPF 参数窗口生命周期后，必须至少验证：

```powershell
dotnet build Moyu.Cdr.sln --no-restore
dotnet test Moyu.Cdr.sln --no-build
dotnet build Moyu.Cdr.sln -c Release --no-restore
dotnet test Moyu.Cdr.sln -c Release --no-build
```

真实宿主关闭验证必须覆盖：

- 打开 CDR 目标版本。
- 打开 Moyu.Cdr Dock。
- 打开品牌主面板。
- 打开启动台或 AI 工作台。
- 打开至少一个 WPF 原生参数窗口。
- 直接关闭 CorelDRAW。
- 检查目标版本 `CorelDRW.exe` 是否仍在运行。
- 检查目标版本是否仍加载 Moyu.Cdr 模块。
- 检查是否残留 WebView2 子进程。

状态脚本验收重点：

```text
ProcessCount = 0
LoadedAddonModuleCount = 0
WebView2ChildProcessCount = 0
```

日志验收重点：

- 应出现 `lifecycle-stopping:process-exit`、`lifecycle-stopping:host-main-window-lost` 或等价宿主退出释放标记。
- 当主窗口先消失但进程尚未退出时，应出现 `host-main-window-lost`。
- 不应出现 `Dispose dock panel` 跨线程异常。
- 不应出现 `调用线程无法访问此对象`。
- 不应出现窗口 `Closing` 取消导致 CorelDRAW 无法退出。

## 9. 回归测试要求

当前必须保留以下契约测试方向：

- Host / Dock 运行时代码只能使用当前 CorelDRAW 进程，不得枚举、关闭或影响其他 `CorelDRW.exe`。
- Dock 使用 Windows 工作区移动边界，但仍为 CorelDRAW owned window。
- 非 Dock 浮动窗口默认使用当前 CorelDRAW 宿主窗口边界。
- Dock / Panel / AI / Brand / Launcher 的 `Closing` handler 不得 `e.Cancel = true`。
- Host `AddonEntry` 必须注册 `ProcessExit` / `Application.Exit`。
- Host `AddonEntry` 必须在 CorelDRAW 主窗口丢失时主动停止静态生命周期。
- Dock host `Dispose()` 必须回到所属 WPF Dispatcher，并带 2 秒超时。

新增窗口类型时，必须补充同类契约测试，不允许只靠人工验证。
