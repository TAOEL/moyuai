# V1.0 里程碑排期

本文档用于跟踪 Moyu.Cdr V1.0 从工程骨架到发布交付的阶段排期。状态以当前仓库实现为准，后续推进时同步更新。

## 状态说明

| 状态 | 含义 |
|------|------|
| 已完成 | 已有代码、文档和基础验证闭环 |
| 基本完成 | 工程链路已闭合，但仍需要真实 CorelDRAW 宿主或大文档验收 |
| 推进中 | 已开始实现，但仍有明确缺口 |
| 待开始 | 尚未进入工程实施 |

## 总览

| 阶段 | 状态 | 核心交付 | 当前说明 |
|------|------|----------|----------|
| M1 | 已完成 | Solution 和 React 工程骨架 | `src/`、`web/`、`tests/`、构建脚本、DTO、错误码已建立 |
| M2 | 已完成 | 生命周期、Dock Shell、状态机、日志 | `PluginLifecycleManager`、`PluginStateMachine`、`DebugDockPanelHost`、文件日志已实现 |
| M3 | 已完成 | WebView2 单例、延迟预热、降级面板 | `WebView2Manager` 单例、4 秒延迟预热、WPF fallback 已具备 |
| M4 | 已完成 | Bridge 通信层、序列化、EventBus | 标准 Request/Response/Event DTO、`BridgeDispatcher`、前端 bridge 已实现 |
| M5 | 已完成 | Echo 双向互通与状态拦截 | Echo、getState、Busy 拦截、非法 JSON 容错已有测试覆盖 |
| M6 | 基本完成 | 批量转曲完整链路 | 转曲服务、选区快照重解析、分批进度、取消、终态事件、事务壳已完成；待真实 CorelDRAW 大文档验收 |
| M7 | 基本完成 | 一键居中、冗余清理、尺寸规整 | 三项工具均已具备 Native 服务、前端运行态、取消、终态事件和 dynamic/typed adapter 事务壳；待真实 CorelDRAW 文档验收 |
| M8 | 推进中 | 压测与稳定性加固 | HostHarness 100 次面板开关压测已通过；M8-02 CDRv26 真实宿主面板 100 次开关验收已通过；WebView2 恢复、文档关闭取消、24 小时挂起和大文档压测继续推进 |
| M9 | 推进中 | 安装包与发布交付 | Release 发布包、验包、从包安装/卸载冒烟、DLL 版本一致性、注册计划覆盖报告、注册 manifest 闭环和 NativePanel 默认配置已通过；当前真实验收目标收敛到 CorelDRAW 26，真实 AddIn 注册路径和 Docker 接入待确认 |
| BL | 已完成 | 批量排版功能阶段 | 已建立 `docs/features/batch-layout/` 独立文档包；Web/WPF/Core/Host 链路、文本 / 图片绑定、模板快照、分页、PowerClip 图片导入、状态系统和路径缺失校验已通过 CDRv26 验收 |

## M1：工程骨架

**目标：** 从空仓库建立可构建、可扩展、可测试的工程基础。

**交付内容：**
- `.NET Framework 4.8` solution。
- `Shared`、`Bridge`、`Infrastructure`、`Core`、`Host` 分层项目。
- React + TypeScript + Vite 前端工程。
- `src/WebUI` 静态产物输出。
- 基础 DTO、错误码、构建脚本和测试项目。

**状态：已完成。**

## M2：生命周期与状态机

**目标：** 建立 Native 插件生命周期闸门，避免业务绕过状态管理。

**交付内容：**
- `PluginLifecycleManager`。
- `PluginStateMachine`。
- WPF Dock Shell 调试宿主。
- 本地文件日志。
- 启动、预热、Ready、Busy、Recovering、Disposing、Disposed 状态流。

**状态：已完成。**

## M3：WebView2 单例与降级

**目标：** 确保插件全生命周期只有一个 WebView2 实例，并在 WebView 不可用时降级。

**交付内容：**
- `WebView2Manager` 单例管理。
- 延迟预热。
- 面板关闭隐藏策略。
- WebView2 初始化失败检测。
- WPF 原生 fallback 面板。

**状态：已完成。**

## M4：Bridge 与 EventBus

**目标：** 建立 Web 与 Native 的标准通信协议和事件分发机制。

**交付内容：**
- `RequestDto`、`ResponseDto`、`EventDto`。
- JSON 序列化和非法输入容错。
- `BridgeDispatcher`。
- `EventBus`。
- 前端 `nativeBridge` 封装。

**状态：已完成。**

## M5：Echo 联调闭环

**目标：** 验证 Web -> Native -> Web 的最小闭环和状态机拦截。

**交付内容：**
- `echo`。
- `getState`。
- `cancelCurrentTask`。
- Busy 状态重复请求拦截。
- 非法 action / 非法 JSON 标准响应。

**状态：已完成。**

## M6：批量转曲

**目标：** 用第一个真实工具验证完整业务链路。

**交付内容：**
- `convertText` 标准命令。
- range / includeHidden 参数。
- includeText / includeOutline / includeShape 三类处理参数。
- 选区快照 `SelectionSnapshot.ShapeIds`。
- ShapeId 执行前重解析。
- 50 个对象分批进度。
- 跳过隐藏/锁定/异常对象。
- `task.progress`、`task.completed`、`task.failed`，并返回文字、轮廓、形状统计。
- 取消任务。
- dynamic / typed adapter 转曲路径，支持文字转曲、轮廓转对象、预设形状转曲。
- CorelDRAW 文档命令组事务壳。
- React 运行态、取消按钮和进度条。

**状态：基本完成。**

**剩余验收：**
- 在真实 CorelDRAW 文档中验证 5000+ Shape。
- 加固群组递归和 PowerClip 递归。
- 验证锁定对象、隐藏对象、空选区、文档关闭时行为。
- 验证 Undo/Redo 命令组表现。

## M7：其余三项核心工具

**目标：** 补齐 V1.0 核心工具集。

**交付内容：**
- 一键居中。
- 冗余清理。
- 尺寸规整。

**当前状态：基本完成。**

**已完成：**
- 一键居中：模式校验、选区快照重解析、取消/完成事件、事务壳、React 运行态。
- 尺寸规整：宽高/描边校验、仅描边规整、选区快照重解析、取消/完成事件、事务壳、Outline COM 释放、React 运行态。
- 冗余清理：二次确认、取消/完成/失败事件、React 运行态、dynamic/typed adapter 命令组事务壳；当前实现会尽力清理页面辅助线、隐藏空图层和空文本对象，单项失败只记录日志并继续。

**剩余验收：**
- 在真实 CorelDRAW 文档中验证辅助线、隐藏空图层、空文本对象的清理覆盖率。
- 验证清理过程中的取消、文档关闭和 Undo/Redo 命令组表现。

## M8：压测与稳定性

**目标：** 验证插件在真实生产场景下长期稳定。

**计划场景：**
- 5000+ Shape 批处理。
- 面板 100 次开关不新增 WebView2 实例。
- WebView2 crash 降级恢复。
- 文档执行中关闭。
- 24 小时挂起运行。
- 内存涨幅监控。

**状态：推进中。**

**已完成：**
- 新增 [M8 稳定性与压测计划](STABILITY_TEST_PLAN.md)。
- 新增 `tools/stress/Invoke-MoyuStressBaseline.ps1`，可生成构建、诊断、WebUI 产物和进程快照基线报告。
- 新增 HostHarness `-PanelStress` 高频开关模式和 `tools/stress/Invoke-MoyuPanelStress.ps1`，用于验证本地 WPF Shell 不创建第二个 WebView2 控件。
- 新增生命周期护栏单测，覆盖重复业务调度、异常后回到 Ready、取消中心复用。
- HostHarness 100 次面板开关压测已通过：最终状态 `Ready`，`WebViewCreateCount = 1`，`BrowserRecoveryCount = 0`。
- 2026-06-26 重新执行当前代码 HostHarness 100 次面板开关压测，通过：最终状态 `Ready`，`WebViewCreateCount = 1`，`WebViewAttachCallCount = 120`，`BrowserRecoveryCount = 0`。
- 修复 WebView2 延迟预热跨线程访问问题，WebView 初始化和消息投递统一回到 WebView Dispatcher。
- 加固生命周期 Dispose，卸载阶段异常只记录日志，不再冒泡到宿主。
- 新增 `tools/stress/Invoke-MoyuMemoryWatch.ps1`，用于 24 小时挂起内存涨幅采样并生成 CSV / Markdown 报告。
- 新增 [真实 CorelDRAW 宿主验收记录模板](REAL_HOST_VALIDATION_TEMPLATE.md)，统一记录 M6-M8 真实宿主回归结果。
- 新增 HostHarness WebView2 恢复压测模式和 `tools/stress/Invoke-MoyuRecoveryStress.ps1`，可模拟 browser failure 并验证状态回到 `Ready`。
- 加固 WebView2 browser failure 恢复流程，触发恢复时会同步 `CancelAll` 当前任务。
- 2026-06-26 重新执行 HostHarness WebView2 恢复压测，通过：`State = Ready`、`BrowserRecoveryCount = 3`、`WebViewCreateCount = 1`。
- 新增文档关闭取消入口 `PluginLifecycleManager.NotifyDocumentClosing()`，AddIn 与 HostHarness 共用该路径。
- 新增 HostHarness 文档关闭压测模式和 `tools/stress/Invoke-MoyuDocumentCloseStress.ps1`，可验证文档关闭时取消当前任务并保持 `Ready`。
- 新增 CDRv26 真实宿主面板开关记录脚本 `tools/stress/Invoke-MoyuRealHostPanelStressRecord.ps1`，可在人工 100 次开关前后采样 v26 进程、WebView2 子进程和 `show-stability` 快照，避免把 v27 或 HostHarness 误记为真实宿主通过。
- M8-02 CDRv26 真实宿主面板 100 次开关验收通过：`moyu-cdr-real-host-panel-stress-20260626-114232.md`、`moyu-cdr-real-host-panel-stress-20260626-114541.md` 和脚本冒烟复核 `moyu-cdr-real-host-panel-stress-20260626-114648.md` 均显示 `State = Ready`、`WebViewCreateCount = 1`、`BrowserRecoveryCount = 0`。
- 新增 CDRv26 真实宿主 WebView2 恢复记录脚本 `tools/stress/Invoke-MoyuRealHostWebViewRecoveryRecord.ps1`，默认只观察，显式 `-KillWebView2Child` 才会终止目标 v26 的 WebView2 子进程用于 M8-03 受控验收。

**待完成：**
- 真实 CorelDRAW 5000+ Shape 压测。
- WebView2 crash 恢复真实宿主触发验证。
- 真实 CorelDRAW 任务执行中关闭文档验证。
- 24 小时挂起内存涨幅真实宿主验证。

## M9：安装包与发布

**目标：** 完成可交付安装包和发布前检查。

**计划内容：**
- CorelDRAW AddIn 注册。
- 原生 Docker 接入。
- WebView2 Runtime 检测。
- `%LOCALAPPDATA%\Moyu.Cdr` 初始化。
- 安装、升级、卸载脚本。
- 发布检查清单执行。

**状态：推进中。**

**已完成：**
- 新增 `installer/Test-MoyuInstallPrerequisites.ps1`，安装前检查 Host DLL、WebUI 产物和环境诊断状态。
- 新增 `installer/Install-Moyu.Cdr.ps1`，可初始化安装目录、配置目录、日志目录，复制 Host 输出并生成 `install-manifest.json`。
- 新增 `installer/Uninstall-Moyu.Cdr.ps1`，默认删除 App 文件并保留用户配置/日志，可显式完整清理。
- 注册表写入采用显式参数，不猜测 CorelDRAW 私有注册路径。
- 新增 `build/scripts/Invoke-MoyuPackage.ps1`，可生成发布目录、zip、`package-manifest.json` 和 `SHA256SUMS.txt`。
- 新增 `build/scripts/Test-MoyuPackage.ps1`，可验证发布目录或 zip 的必需文件、manifest 和 SHA256 校验清单。
- 新增 `build/scripts/Test-MoyuReleaseInstall.ps1`，可从发布包执行安装、检查、默认卸载冒烟。
- 安装脚本改为自包含默认配置初始化，不再依赖仓库内 `tools/config`。
- 新增 `installer/Get-MoyuCorelRegistrationPlan.ps1`，只读探测 CorelDRAW TypeLib 和注册表候选项，输出注册计划报告。
- 发布包验证脚本已将注册计划脚本列为必需文件；发布安装冒烟会从包内执行该脚本并确认报告生成。
- 构建与打包脚本支持 `Configuration` 参数；发布包默认读取 `Release` 输出。
- 新增根目录 `VERSION`，打包脚本默认读取该版本号并将其复制进发布包，验包脚本会校验 manifest 与 `VERSION` 一致。
- .NET 程序集版本由 `Directory.Build.props` 集中读取 `VERSION`，发布包验证会校验 Host DLL 产品版本与 manifest 一致。
- 注册计划脚本新增目标版本覆盖报告，可显示当前机器已发现和缺失的 CorelDRAW 版本标识。
- 新增注册 manifest 模板生成与校验脚本，安装/卸载脚本可基于 `CONFIRMED` manifest 批量注册或反注册多个目标版本路径。
- 已完成受控 HKCU 注册/反注册冒烟，测试注册键最终清理完成。
- 安装脚本默认配置已包含 `AllowOfficialCorelDockerAdapter = false` 和完整 `NativePanel` 节点，覆盖窗口置顶、主窗口位置、弹层位置、工具参数默认值和预留提示/备份开关。
- 新增 `IDockPanelHostFactory`，生命周期层不再直接创建 `DebugDockPanelHost`；真实 CorelDRAW Docker 后续可通过新增工厂接入。
- 新增 `CorelDockPanelHost` 和 `CorelDockPanelHostFactory` 占位结构，未接入官方 Docker API 时会明确失败并回退调试宿主。
- 新增 `DockHostMode` 配置和 Dock 工厂选择器，默认 `Debug`，误切 `CorelDocker` 时会记录错误并回退调试宿主。
- 新增文档激活、选区变化、宿主退出事件入口，统一转入生命周期层；文档切换/关闭会取消当前任务，选区变化只发事件不读 COM。
- 新增 HostHarness 宿主事件入口压测和 `Invoke-MoyuHostEventStress.ps1`，已完成本地串行冒烟。
- 新增 `docs/CORELDRAW_HOST_BINDING_CHECKLIST.md`，明确真实 CorelDRAW AddIn、Docker、事件绑定和验收入口。
- 已生成并验证 `0.1.0` Release 发布包：发布包验证状态 `OK`，发布安装冒烟状态 `OK`；具体包 ID 以 `package-manifest.json` 为准。
- 已抽查 `src/Host/bin/Release/net48/Moyu.Cdr.Host.dll`：`ProductVersion = 0.1.0`，`FileVersion = 0.1.0.0`。

**待完成：**
- 基于注册计划报告确认 CorelDRAW 2021-2026 AddIn 注册表路径或官方注册机制。
- 以 CorelDRAW 26 为当前真实验收目标完成加载、独立窗口、状态栏反馈、取消任务、二次确认和配置持久化复核；不启动 CorelDRAW 27。
- 接入真实 CorelDRAW Docker 面板。
- 选择正式安装包技术方案。
- 真实安装、升级、卸载回归。

## 当前推进焦点

截至 2026-06-26，当前焦点是：

1. 批量排版阶段已完成 CDRv26 验收，后续只进入回归和稳定性守护，不再混入新功能范围。
2. 推进 M8 真实宿主压测：面板 100 次开关、WebView2 恢复、文档关闭取消、长时间挂起和大文档场景。
3. 推进 M9 发布交付：正式安装包方案、真实 Docker 接入和 CorelDRAW 2021-2026 注册机制确认。

## 批量排版插入阶段：数据驱动版面生成

状态：已完成。

目标：在批量类中新增可落地交付的批量排版能力，从表格或粘贴数据导入多行记录，将字段绑定到 CorelDRAW 模板对象，按参数批量复制生成版面，并替换文本或图片。

已完成：

- 建立 `docs/features/batch-layout/README.md`、`FLOW.md`、`CONTRACT.md`、`ACCEPTANCE.md` 独立文档包。
- Web 原型完成视觉验收，WPF 原生参数面板完成像素级视觉和深浅主题对齐。
- 数据导入支持 `.xlsx`、`.xls`、`.txt`、`.csv`、`.tsv`、剪贴板粘贴和手动添加，导入后默认全选。
- 文本绑定、图片绑定、模板快照、批量生成、自动分页、群组、PowerClip 图片导入和图片适配已完成。
- 批量排版状态栏提示、进度条、阻断弹窗和绑定失败短提示已按低打扰原则收敛。
- 图片路径缺失执行前校验已完成，失败响应包含 `missingImagePaths`，不进入 CorelDRAW COM 排版。
- Debug / Release 构建和单元测试通过，当前单元测试数为 149。
- CDRv26 Addons 部署通过，用户确认真实宿主测试验证通过。

后续边界：

- 本阶段不做条码 / 二维码。
- 本阶段不做远程图片下载。
- 本阶段不引入 Web 端业务执行逻辑，Web 只保留视觉原型和轻交互演示。
## 结构调整插入阶段：悬浮 Dock + 三主面板

状态：推进中。

目标：把 V1.0 主入口从“工具条 + 二级菜单 + 独立 WPF 工具窗口”调整为“悬浮 Dock + 我的 / 工具 / AI 三主面板”。

验收标准：

- `http://127.0.0.1:4174/` 显示新的悬浮 Dock 主界面。
- 底部导航可以切换 `我的 / 工具 / AI`。
- 浏览器预览中工具面板可打开 Web 参数浮层。
- CorelDRAW 真实宿主中四个已实现工具通过 WPF 参数窗口发送标准 DTO。
- 浏览器 Web 预览显示三主面板和工具入口；CorelDRAW 26 真实宿主显示可拖动 Dock 与 WPF 参数窗口。
- 不新增第二个 WebView2。
- 不启动 CorelDRAW 27。

## 2026-05-31 插入阶段：Web 工具面板 + WPF 参数窗共存

状态：推进中，已完成代码接入，待 CorelDRAW 26 截图验收。

目标：工具页仍由单 WebView2 显示，具体工具参数继续使用 WPF 原生独立窗口，二者可以同时显示。

验收标准：

- 点击 CorelDRAW 顶部 Moyu.Cdr icon 后显示 WPF 悬浮 Dock。
- 点击 Dock 的 `工具` 后打开 Web 工具面板。
- 点击 `批量转曲 / 一键居中 / 冗余清理 / 尺寸规整` 后打开 WPF 原生参数窗。
- 打开参数窗时 Web 工具面板不关闭、不被替换、不进入黑色容器。
- 参数窗优先靠近当前 Web 工具面板显示；用户已保存位置时尊重本地配置。
- 全程不新增第二个 WebView2。
- 真实验证只使用 CorelDRAW 26，不影响 CorelDRAW 27。
