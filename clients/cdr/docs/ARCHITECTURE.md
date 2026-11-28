# Moyu.Cdr 架构说明

Moyu.Cdr 按 Native First 的 CorelDRAW 插件方式构建。Web 层是轻量操作面板，原生层负责生命周期、CorelDRAW 自动化、COM 访问、容灾恢复、日志、校验和任务控制。

## 当前实现

```text
CorelDRAW Host
  -> MoyuCdrAddIn
  -> PluginLifecycleManager
     -> PluginStateMachine
     -> IDockPanelHost
     -> RuntimeEnvironmentChecker
     -> JsonPluginConfigStore
     -> WebView2Manager
     -> BridgeDispatcher
     -> EventBus
     -> Core tool services
     -> CorelDocumentAdapterFactory
     -> ICorelDocumentAdapter
     -> ComDispatcher
  -> Single WebView2
  -> React Hash Router UI
```

当前仓库可以编译 .NET Framework 4.8 solution 和 React/Vite UI。CorelDRAW SDK/Interop 注册尚未提交到仓库；在接入目标 CorelDRAW SDK 之前，宿主边界由 `ICorelHostContext` 和 `dynamic` COM 访问表达。

## 项目边界

- `src/Shared`：稳定常量、枚举、错误码和底层共享类型。
- `src/Bridge`：消息 DTO、JSON 序列化、事件和命令契约。
- `src/Infrastructure`：日志、配置、取消任务、状态机和 COM 调度接口。
- `src/Cloud`：云授权客户端、LicenseToken 验签、设备密钥、会话存储和只读授权策略镜像；不依赖 Host/Core，可由多个宿主复用。
- `src/Core`：业务命令、校验器、工具服务、选区快照模型、CorelDRAW adapter 契约和 Bridge 分发器。
- `src/Host`：WPF Shell、DockPanelHost、运行时环境检测、WebView2 单例、生命周期管理、CorelDRAW 宿主上下文、dynamic adapter 和具体 COM 调度器。
- `web`：React UI、Bridge 客户端、页面和样式。
- `src/WebUI`：WebView2 加载的前端静态构建产物。

## 请求流

```text
React page
  -> nativeBridge.send(action, payload)
  -> WebView2 web message
  -> PluginLifecycleManager
  -> BridgeJsonSerializer
  -> BridgeDispatcher
  -> Cloud entitlement gate (free actions bypass)
  -> PluginStateMachine gate
  -> Tool command
  -> Validator / Service
  -> ICorelDocumentAdapter
  -> ComDispatcher
  -> CorelDRAW COM
  -> ResponseDto + EventDto
  -> React status console
```

工具级 action 的 payload、response、事件和错误码约定统一记录在 `docs/BRIDGE_API_CONTRACT.md`。新增真实工具必须先补齐该契约，再接入 `Actions.cs`、`IBridgeCommand`、Service、Adapter 和单元测试。

业务请求执行前进入 `Busy` 状态，执行完成后回到 `Ready`。`echo`、`getState`、`cancelCurrentTask` 这类非业务命令不要求插件处于 `Ready`。

Web 消息入口执行两级容错：先由 `BridgeJsonSerializer.TryDeserializeRequest` 过滤非法 JSON，并把缺失的 `payload` 归一化为空对象；再由 `PluginLifecycleManager.OnWebMessageReceived` 捕获后续所有异常。坏消息返回标准失败响应，不允许异常冒泡到 CorelDRAW 宿主消息循环。

## 不可破坏的规则

- 不允许创建第二个 WebView2 实例。
- 不允许 React 或 JavaScript 调用 CorelDRAW COM API。
- 不允许用静态字段或长生命周期成员持有 COM 对象。
- 不允许在 `Task.Run` 或任意后台线程中调用 COM。
- 不允许绕过 `PluginStateMachine`、`BridgeDispatcher` 或 `ComDispatcher`。
- 不允许 Web UI 保存 Shape、Document、Layer 或其他宿主对象状态。
- V1 不引入重型 UI 框架、WebGL、Three.js、云 API、账号系统或支付能力。

## WebView 生命周期

`WebView2Manager` 拥有唯一 WebView2 控件。`PluginLifecycleManager` 通过延迟执行 `EnsureCoreWebView2Async` 完成预热。面板关闭应隐藏 UI，而不是销毁 `WebView2Manager`。

CorelDRAW 26 真实宿主中，`我的 / 工具 / AI` 主面板采用“隐藏 + WebView2 热保留”策略：面板隐藏后短时间内保留已初始化的 WebView2 控件，再次打开时直接复用已加载内容，避免重新创建和重新导航导致的黑屏、白屏或迟滞。热保留窗口期结束后，Native 层才释放 WebView2 控件；如果 WebView2 渲染进程失败或控件状态不可恢复，则通过 `ResetBrowserForRecovery()` 主动释放旧控件，并在下一次显示时重新创建唯一实例。

`WebView2Manager` 对每次创建和重置维护浏览器代际。`EnsureCoreWebView2Async` 的迟到结果只允许作用于当前代际，旧 WebView2 被释放后的异步初始化、导航完成或失败回调不得修改新实例状态。初始化等待必须有超时恢复路径，不能无限停留在“navigation queued until initialization completes”状态；导航失败必须进入恢复重建，而不是依赖用户右键刷新。

主题切换由 Web UI 通过 `moyu.uiHost / syncTheme` 同步给 Native Dock，同时必须写回 `WebView2Manager` 的宿主主题缓存。后续主面板导航 URL 必须使用该缓存值生成 `theme=` 参数，避免用户选择浅色后再次打开页面被旧的 `dark` 参数拉回暗黑主题。

WPF 主题刷新只允许刷新已经拥有 Native 主题字典的资源根，不允许在整棵视觉树上给每个子控件插入主题字典。批量排版等复杂 WPF 参数窗口切换主题时必须保持 UI 线程可响应。

如果 WebView2 初始化失败或渲染进程崩溃，生命周期管理器会进入恢复流程，并把 WPF 内容切换到 `FallbackPanel`。

当前 `DebugDockPanelHost` 用单例 WPF `Window` 模拟 CorelDRAW Dock Panel。`ShowPanel` 重复调用不会创建多个窗口；窗口关闭会被拦截并隐藏。Dock 宿主由 `IDockPanelHostFactory` 创建，后续接入真实 CorelDRAW Docker 时，应新增真实工厂和 `IDockPanelHost` 实现，不改动业务生命周期。

`CorelDockPanelHostFactory` 目前会创建 `CorelDockPanelHost` 占位对象。占位对象在显示真实 Docker 时会明确报“未实现”，生命周期层会记录错误并回退 `DebugDockPanelHost`，避免误切 `CorelDocker` 时拖垮当前可运行调试环境。

`CorelDockPanelHost` 已拆出真实 Docker 接入的固定槽位：`CreateDockerContainer()`、`AttachWpfPanel()`、`ShowDocker()`、`HideDocker()`、`ReleaseDocker()`。这些方法现在仍是占位，不会假装真实 CorelDRAW Docker 已接通；后续只允许在这些槽位内补官方 API，不应把 Docker 细节扩散到 `PluginLifecycleManager` 或工具服务层。

稳定性快照会记录 `ConfiguredDockHostMode`、`ActiveDockPanelHostType` 和 `DockHostFallbackCount`。这样压测报告能直接说明“配置想用什么宿主”“实际用了什么宿主”“是否发生过 Docker 失败回退”，避免把调试窗口误判为真实 CorelDRAW Docker。

## 运行时检测

`RuntimeEnvironmentChecker` 在启动时检查：

- CorelDRAW host object 是否已注入。
- WebView2 Runtime 是否存在。
- CorelDRAW TypeLib 是否可发现。
- `src/WebUI/index.html` 是否可加载。

WebView2 Runtime 缺失被视为 fatal Web UI 故障，生命周期会进入 `Recovering` 并切换到 WPF 降级面板。CorelDRAW host object 缺失是 warning，方便本地调试壳运行，但真实宿主功能会返回标准错误。

## 宿主事件入口

`MoyuCdrAddIn` 只负责把 CorelDRAW 宿主事件转交给 `PluginLifecycleManager`，不在入口中直接执行业务或 COM 操作。

当前已预留入口：

- `OnDocumentBeforeClose()`：转入 `NotifyDocumentClosing()`，取消当前任务并发布 `host.documentChanged`，`reason = closing`。
- `OnDocumentActivated()`：转入 `NotifyDocumentActivated()`，取消当前任务并发布 `host.documentChanged`，`reason = activated`，避免任务跨文档继续执行。
- `OnSelectionChanged()`：转入 `NotifySelectionChanged()`，只发布 `host.selectionChanged`，不读取实时选区、不触发 COM 遍历。
- `OnApplicationQuit()` / `OnDisconnection()`：转入 `NotifyHostShuttingDown()`，取消所有任务，再执行生命周期释放。

这些入口是给真实 CorelDRAW 事件绑定使用的稳定边界。后续接 SDK 时，只绑定事件，不把业务逻辑写进 AddIn 入口。

## 本地配置

本地配置由 `JsonPluginConfigStore` 管理，默认文件为 `%LOCALAPPDATA%\Moyu.Cdr\Config\settings.json`。插件启动时先加载配置，再创建 Core 服务和 WebView2 预热任务。

当前配置项包括：

- `WebViewPreheatDelayMs`：WebView2 延迟预热时间，默认 `4000`。
- `BatchSize`：批处理分组大小，默认 `50`。
- `TaskTimeoutMs`：单次任务超时时间，默认 `120000`。
- `PreferTypedCorelInterop`：是否优先尝试 typed CorelDRAW Interop adapter，默认 `false`。
- `AllowOfficialCorelDockerAdapter`：是否允许尝试官方 CorelDRAW Docker adapter，默认 `false`；未完成真实宿主验收前不得开启。
- `DockHostMode`：Dock 宿主模式，默认 `Debug`；可选值为 `Debug`、`CorelDocker`。`CorelDocker` 当前只用于真实 Docker 接入占位，未确认官方 API 前会回退到调试宿主。
- `FloatingDock`：CorelDRAW 宿主悬浮 Dock 配置，默认 `DisplayMode = IconText`、`Orientation = Horizontal`、`ThemeMode = Dark`；偏好设置修改后由 Web UI 通过 `moyu.uiHost` 同步给 Native Dock 并写入本地配置。
- `NativePanel`：独立 WPF 工具窗口配置，默认开启窗口位置和参数保存；其中 `WindowTopmost` 只表示在 CorelDRAW 宿主内部保持前置意图，不允许启用 WPF 全局 `Topmost` 遮挡第三方软件；`SaveWindowPosition` 控制主窗口和标题栏弹层位置持久化，`SaveToolSettings` 控制工具字段默认值保存，`ToolSettings` 按工具 key 存储字段值。
- `Cloud`：云授权配置，`BaseUrl` 默认 `http://127.0.0.1:3000`，`ProductId` 默认 `prod_moyu`。Host、Shell 和更新下载客户端统一由 `CloudEndpointConfig.Resolve(installRoot, cloudConfigBaseUrl, cloudConfigProductId)` 解析，优先级为：`MOYU_CLOUD_BASE_URL` > `MOYU_CLOUD_URL` > 旧 `DESIGNSTUDIO_CLOUD_BASE_URL` > 安装根 `Config\settings.json` 的 `Cloud.BaseUrl` / `Cloud.ProductId` > 仅在 settings 文件不存在时的 `cloudConfig` 兼容回退 > 产品默认值。Endpoint 必须是绝对 URI；生产必须 HTTPS，HTTP 仅允许 loopback，且拒绝 userinfo/query/fragment。settings 文件存在但损坏或 Cloud 段缺 `BaseUrl` 时直接失败，不回退到另一套配置；设备密钥与会话令牌不进入该配置段。

独立 WPF 工具窗口的主按钮只允许进入标准命令链路：`WPF Panel -> RequestDto -> BridgeDispatcher -> Command -> Service -> Adapter`。当前验证入口收敛为浏览器 Web 预览和 CorelDRAW 26 真实宿主；已移除旧 WPF 独立预览器，避免维护一套与真实宿主差异较大的预览壳。

独立 WPF 工具窗口的“取消任务”按钮必须进入 `cancelCurrentTask` 命令链路，由 `TaskCancellationHub` 取消当前任务。UI 层不直接终止线程，也不直接访问 COM。

独立 WPF 工具窗口状态栏负责把标准 `ResponseDto` 转成用户可读中文反馈：失败时保留错误码，成功时优先展示结果摘要。状态栏只负责展示，不参与业务判断。

配置文件不存在时会自动写入默认配置。配置 JSON 损坏时会备份为 `settings.json.bad.<timestamp>`，然后回退并重写默认配置；异常只写入日志，不允许抛出到 CorelDRAW 宿主。

日志目录由同一套路径规范管理，默认写入 `%LOCALAPPDATA%\Moyu.Cdr\Logs`。

## COM 安全

`ICorelDocumentAdapter` 是 Core 工具服务访问 CorelDRAW 文档能力的边界。Core 工具服务不直接使用 `dynamic`、`ActiveSelectionRange` 或其他 COM API。

`IComDispatcher` 是 adapter 内部执行 COM 调用的调度抽象。`Host.COM.ComDispatcher` 将它绑定到 WPF Dispatcher，确保 CorelDRAW COM 调用停留在宿主 STA/UI 线程。

COM 处理必须遵循：

```csharp
try
{
    // 获取后快速执行。
}
finally
{
    Marshal.ReleaseComObject(obj);
    obj = null;
}
```

当前 `DynamicCorelDocumentAdapter` 将临时 `dynamic` 调用集中在 Host 层。下一步接入 SDK 时，应在同样边界内把它替换为类型化的 CorelDRAW Interop adapter。

typed Interop 骨架位于 `TypedCorelDocumentAdapter`，默认不参与主构建。开启 `EnableCorelDrawInterop=true` 且提供本地 `VGCore.dll` 后才会编译，用于逐步替换 dynamic adapter。

`PluginLifecycleManager` 不直接 new 具体 adapter，而是通过 `CorelDocumentAdapterFactory` 创建。默认构建只会创建 `DynamicCorelDocumentAdapter`；开启 typed Interop 编译并设置 `PreferTypedCorelInterop = true` 时，工厂才会优先尝试 `TypedCorelDocumentAdapter`。创建失败会记录日志并回退 dynamic adapter，避免 typed 接入问题阻断插件启动。

## 批量转曲进度

批量转曲通过 `ConvertTextProgressTracker` 按“已处理对象数”发布进度，而不是按成功转曲数量发布。`converted + skipped` 达到批大小时发布一次，最终对象处理完成时必须发布最终进度。

这样可以覆盖大量锁定对象、隐藏对象、异常跳过对象的场景，避免 `converted = 0` 时重复刷进度，也避免全跳过任务没有最终反馈。配置中的 `BatchSize` 非法时回退到默认 `50`。

批量转曲的对象类型参数已经进入 Native 安全链路：UI 只发送 `includeText`、`includeOutline`、`includeShape`，Core 服务校验至少选择一种类型，Host adapter 在 `IComDispatcher` 内判定和执行。三类目标必须互斥：文字仅为 `type=6`；轮廓为非文本对象且 `Outline.Width > 0.001`，带描边对象优先归入轮廓；预设形状为无有效描边的 `1/2/4/19/21/26`。勾选 `轮廓` 不得处理文字；勾选 `形状` 不得处理带描边轮廓对象。响应、进度和完成事件统一带回 `textCount`、`outlineCount`、`shapeCount`。

PowerClip 图文框转曲会同时遍历内部对象和容器框架；锁定对象按单对象临时解锁方式处理，成功或失败后尽量恢复锁定状态，失败只跳过当前对象。

## 状态机

```text
Starting -> Preheating -> Ready -> Busy -> Ready -> Disposing -> Disposed
                     \-> Faulted -> Recovering -> Ready
```

非法流转会立即抛出异常。业务命令只有在插件处于 `Ready` 时才允许执行，否则返回 `STATE_FORBIDDEN`。

## 前端纪律

React UI 使用 Hash Router，因为 WebView2 加载的是本地静态文件。前端可以收集参数、显示状态、发送 DTO、渲染响应，但不能执行 CorelDRAW 业务逻辑，不能缓存宿主状态，也不能推断文档模型细节。
## 当前产品入口结构（2026-05-29）

Moyu.Cdr 的主交互入口调整为“悬浮 Dock + 三主面板”：

```text
CorelDRAW Host
  -> WPF Native Shell
  -> WPF 悬浮 Dock
  -> Single WebView2 主面板
     -> 我的 My
     -> 工具 Tools
        -> openNativeTool UI Host 消息
        -> WPF 原生工具参数窗口
        -> RequestDto
     -> AI AI
```

关键边界：

- 仍然只有一个 WebView2 实例。
- CorelDRAW 真实宿主内，工具参数主路径为 WPF 原生工具参数窗口。
- 浏览器 Web 参数浮层只作为视觉预览和低风险调试入口，不代表真实宿主主路径。
- Web 主面板只负责展示入口、偏好设置和发送 UI Host / DTO 消息，不直接操作 COM。
- 所有真实工具仍进入 `RequestDto -> BridgeDispatcher -> Command -> Service -> Adapter -> IComDispatcher`。
- AI 面板 V1.0 只做入口占位，不接外网 AI。
- 我的面板账号入口不再占位：打开 WPF 原生“我的账号”面板，登录、激活、刷新、退出全部经 `cloud.*` Bridge 命令；账号页面不直接访问 HTTP，也不读取本地凭证文件。

## 当前宿主 UI 结构补充：Web 主面板 + WPF 原生工具窗（2026-05-31）

CorelDRAW 26 真实宿主中的当前主路径如下：

```text
CorelDRAW 标准工具条末尾 Moyu.Cdr icon
  -> WPF 悬浮 Dock 导航条
  -> 单 WebView2 主面板
     -> 我的 / 工具 / AI
     -> 工具面板只负责展示入口和发送 UI Host 消息
  -> WPF 原生独立工具参数窗口
     -> 批量转曲 / 一键居中 / 冗余清理 / 尺寸规整
```

边界规则：

- Web 主面板仍然只有一个 WebView2 实例。
- 工具参数窗口是 WPF 原生窗口，不嵌入 WebView2。
- Web 点击工具时只发送 `openNativeTool`，不保存文档、图层、Shape 或 COM 状态。
- Native 层通过 `NativeToolWindowManager.OpenTool(key, title, anchorWindow)` 打开工具参数窗。
- 参数窗以当前 Web 工具面板为锚点显示，优先在右侧，空间不足时自动换到左侧。
- 工具页和参数窗允许共存显示；打开参数窗不会关闭或替换工具页。
- 已保存窗口位置时优先使用本地配置，避免用户手动摆放位置被强制覆盖。

### 云账号授权入口（2026-11-23）

- 原生工具窗口检测到 `CLOUD_NOT_CONFIGURED`、`ONLINE_REQUIRED` 或 `ENTITLEMENT_REQUIRED` 时，在状态栏文字后动态显示“去登录”按钮，点击打开 `account` 原生面板；该面板与当前工具窗口可共存，不关闭用户正在填写的参数。
- 账号面板宽度 380px，展示登录态、设备短号、授权到期日和授权短号；登录成功但未激活时只显示激活码输入，激活成功后只保留刷新和退出。
- 登录密码与激活码进入 `NativeToolCommandExecutor` 前即被替换为 `<redacted>`，不写入本地日志。

## CorelDRAW 启动性能策略（2026-06-03）

CorelDRAW 启动期只允许加载轻量 Addon Shell：

```text
CorelDRAW AppUI.xslt
  -> Moyu.Cdr.AddonShell.dll
  -> Moyu.Cdr.AddonShell.Addons.AddonEntry
  -> 只渲染标准工具条末尾的 Moyu.Cdr icon
```

用户点击 Moyu.Cdr icon 后，Shell 才反射加载真实 Host：

```text
Moyu.Cdr.AddonShell
  -> Assembly.LoadFrom("Moyu.Cdr.Host.dll")
  -> Moyu.Cdr.Host.Addons.AddonEntry.ShowFromExternal("/")
  -> PluginLifecycleManager
  -> WPF 悬浮 Dock / WebView2 / Bridge / Core
```

这样可以避免 CorelDRAW 欢迎界面前加载 WebView2、Core、Bridge、Infrastructure 和 WebUI 相关依赖。启动期禁止初始化 WebView2，禁止创建 Dock / Panel / 参数窗口，禁止做运行时诊断和 Core 服务组合。

Addons UI 挂载规则：`AppUI.xslt` 只注册一个 `itemData type="wpfhost"`，并把该 item 追加到 CorelDRAW `Standard` 标准工具条 GUID `c2b44f69-6dec-444e-a37e-5dbf7ff43dae` 的末尾；不再创建独立 `Moyu.Cdr` toolbar。部署脚本会清理历史独立工具条 GUID `9ed84d98-2f9a-48cd-a3f4-c12772e2c424`，避免旧用户工作区继续显示独占一栏。
