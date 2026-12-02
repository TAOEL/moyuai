# DESIGN STUDIO · M1 P0 当前状态

更新时间：2026-11-20 10:40（UTC+8）

## 结论

M1 P0 的代码改造已完成，并在 CDR 2024 `25.0.0.230` 真实宿主中完成主链路与安全/锁异常路径回归。当前结论为 **P0 主链路 PASS，安全与锁路径 PASS，Docker 受控关闭/重开 PASS**。

## 0.1.0 发布状态

- 2026-11-20 用户选择方案 A，接受 RH-09/RH-10（真实鼠标人工验收未执行）与 RH-38（`PARTIAL_COMMIT` 未自然触发）为内部技术预览已知风险；发布阻塞清零。记录见 `RISK_ACCEPTANCE_0.1.0.md`。
- 发布物：`artifacts/releases/DesignStudio-0.1.0-portable.zip`，SHA-256 `2a6b4f9d721a391cb5385ec8f61caff9648d1a670ed9015aa58dd8ef2cfb9c74`；真实安装目录已恢复为 0.1.0 包状态，无测试页。
- 安全回归：RH-32/RH-33 PASS，外部导航与外部资源均被阻断；证据 `evidence/security-regression-0.1.0-20261120.png`、`security-regression-20261120.log`。
- 口径：仅 CDR 2024 `25.0.0.230`、Windows 11 x64、本机内部技术预览；不对外商业分发，不声明 2025/2026 或兼容认证。

M1 文本批量切片（`font.list`、`text.list`、`text.replaceFont`、`text.fitSize`、`text.setFillColor`）已完成第一版并在 CDR 2024 真实宿主验证：字体枚举、单文本读取、页面大选区读取、字体替换、字号拟合和批量改色均 PASS。字号拟合的宽/高/内边距已统一改为 **mm 输入**，宿主按 `document.Unit` 自动换算；复测 `20×10 mm` 从 24 pt 缩到 12.422 pt。页面级批量写入已验证为严格 `LIMIT_EXCEEDED`，字体替换/字号拟合/改色均验证一次 `Ctrl+Z` 整体撤销。当前结论为 **M1 文本切片主链路 PASS**；Docker 的 `X` 已确认受 Corel 宿主生命周期控制，菜单隐藏/恢复可用但不会 Dispose。本轮已新增面板内自绘“关闭”与受控 `ShutdownRequested`：关闭后显示“已关闭 / 重新打开面板”，重开时由 `DockerEntry` 重建 `PocControl`/WebView2；连续两轮关闭/重开均成功，重开后快照与创建矩形可用，结论为 **Docker 受控关闭/重开 PASS**。WebView2 初始化失败路径已验证：错误面板显示失败原因与日志路径；“重试 WebView2”改为在 DockerEntry 层重建整个 `PocControl`/WebView2 宿主，Bridge 恢复连接，快照读取与创建矩形在重试后通过键盘操作闭环。注入/重试前后还确认了两个环境干扰：CDR 自动备份恢复与损坏位图读取的模态对话框会阻塞面板输入；CU 虚拟桌面单次点击不会在 HTML `button` 上产生 click，需双击或键盘 Enter。

本轮真实宿主回归发现并修复了五个问题：

1. **Bridge 回包跨线程异常**：`OnWebMessageReceived` 在 `await Task.Run` 之后直接 `PostMessage`，WebView2 报“调用线程无法访问此对象”。已改为 `await Dispatcher.InvokeAsync(() => PostMessage(response))`。
2. **Dedicated STA 无法使用 Add-on 的 `IVGApplication`**：新建独立 STA 线程后，`Marshal.GetActiveObject("CorelDRAW.Application.25")` 返回 `MK_E_UNAVAILABLE`，回退到宿主传入的 RCW 时 `Documents.Count=0`。说明 Add-on 的 `IVGApplication` 绑在 CorelDRAW 的 WPF/UI STA 上，不能用第二个 STA 线程直接访问。
3. **UI 读取了错误的 JSON 字段名**：`HostSnapshot` 由 `JavaScriptSerializer` 序列化为 PascalCase（`HasDocument`、`DocumentName`），但 `app.js` 读取 camelCase（`hasDocument`、`documentName`），导致宿主快照明明有文档，面板仍显示“无活动文档”。已把 UI 字段映射改为 PascalCase。
4. **启动握手占用了业务操作锁**：页面加载时 `run(hello)` 会先禁用全部按钮，连接完成后按钮状态恢复不可靠，表现为“Bridge 已连接但按钮点不动”。已改为启动直接 `hello()`，并先 `setBusy(false)`；只有业务操作才进入 120 秒操作锁。
5. **原地重建 WebView2 后 HTML 按钮鼠标命中异常**：失败后在同一 WPF 宿主里 Dispose 再创建 WebView2，输入框鼠标可用、`button` 只能键盘触发。已改为 `RetryRequested` 事件由 `DockerEntry` 重建整个 `PocControl`/WebView2；重试后键盘刷新与创建均成功。后续受控关闭/重开也采用整控件重建，重开后 CU 鼠标双击“刷新”和“创建并选中矩形”均成功；CU 单次 click 仍不触发 HTML `button`，属于测试工具行为，真实鼠标复测保留为发布前项。

## 当前架构决策

| 决策 | 结果 | 原因 |
|---|---|---|
| CDR COM 调用线程 | **宿主 UI STA（host-UI-STA）** | `IVGApplication` 由 Add-on 在宿主 UI STA 创建，跨 STA 使用返回空 `Documents`；`Marshal.GetActiveObject` 在进程内不可用 |
| 独立 STA 线程 | 保留为无界面/未来外部进程模式 | 真实宿主中不可用；`HostDispatcher` 在无 WPF Dispatcher 时仍走独立 STA，供测试与未来 helper 进程复用 |
| 串行化与超时 | `HostDispatcher` 队列/`InvokeAsync` + 30s 超时 | 保持单一入口；超时返回 `HOST_TIMEOUT`，队列满返回 `HOST_BUSY` |
| 命令组 | 写操作包 `BeginCommandGroup/EndCommandGroup` | 创建/修改各成一组，单位与 `Optimization` 在 `finally` 还原 |
| COM 资源 | Shape/Layer/ShapeRange/Page/Pages/Document 显式释放 | 降低 RCW 泄漏风险 |
| 文档快照 | `ActiveDocument` 为空时回退 `Documents[1]`，并保留 3×150ms 重试 | 覆盖欢迎屏幕新建文档的激活时序 |

> 生产硬化提示：如果未来需要“真正的后台 STA + UI 不阻塞”，必须把 COM 宿主放到**独立 helper 进程**（参考字醒的外部进程隔离），而不是在 Add-in 内再起 STA。当前 host-UI-STA 能保证正确性，但 CDR 弹出模态对话框时仍可能阻塞 UI 线程。

## 已完成验证

### 构建与无界面测试

| 验证项 | 结果 | 证据 |
|---|---|---|
| Release x64 构建，0 warning / 0 error | PASS | `artifacts/cdr2024-poc` 构建输出 |
| `node --check app.js` / `security-resource-test.js` | PASS | 构建前静态检查 |
| `Test-Cdr2024ManagedLoad.ps1` | PASS | `artifacts/managed-load-bridge-tests-m1.txt` |
| POC 部署到 CDR 2024 Addons | PASS | `Install-Cdr2024Poc.ps1` 输出 |

### CDR 2024 真实宿主（虚拟桌面 pip）

| 验收项 | 状态 | 证据 |
|---|---|---|
| Add-on 加载、WPF Docker、WebView2 本地 UI | PASS | `evidence/host-poc-snapshot-20261119-1708.png` |
| Bridge 连接、`bridge.hello` | PASS | 面板显示“Bridge 已连接” |
| 宿主快照：版本/文档/页面/图层/选区/单位 | PASS | 面板显示 `25.0.0.230`、`未命名-1`、`页 1 / 图层 1`、`0 个对象`、`cdrInch` |
| 新建文档后首次快照 | PASS | 本轮刷新后直接显示文档，无需再次操作 |
| 创建矩形并自动选中 | PASS | `1 个对象 · #4`；画布出现矩形 |
| 修改选中矩形（宽 3in / 高 1.5in / ΔX 0.25in / ΔY 0.25in） | PASS | 属性栏显示宽 76.2mm、高 38.1mm；文档单位仍为 `cdrInch` |
| `SelectionChange` 事件订阅 | PASS | 面板显示 `subscriptionId`；POC 日志出现 `host.events` 快照 |
| UI 独立“取消订阅” | PASS | 面板恢复“未订阅”；日志 `Unsubscribed from document events.` |
| DevTools | PASS（弱证据） | 面板焦点下按 F12 未出现 DevTools 窗口 |
| 120 秒操作锁自动解锁 | PASS | 模拟锁超过 120 秒；1 秒检查触发 `操作超过 120 秒，已自动解锁` |
| 强制解锁 | PASS | 模拟挂起锁后点击“强制解锁”；日志 `用户点击“强制解锁”`，按钮恢复可用 |
| 外部导航阻断 | PASS | 日志 `Blocked navigation: https://example.com/`；UI 未离开 |
| 外部资源 403 | PASS | 独立测试页请求 `https://example.com/favicon.ico`；日志 `Blocked external resource`，页面显示请求失败；截图 `host-poc-external-resource-403-20261119.png` |
| 权限请求拒绝 | PASS | 日志 `Permission denied: Geolocation`；JS 回调 `User denied Geolocation` |
| 命令组一次撤销 | PASS | 修改后宽 76.2mm / 高 38.1mm / X 69.85mm；一次 `Ctrl+Z` 恢复为宽 50.8mm / 高 25.4mm / X 50.8mm；截图 `host-poc-undo-before-20261119.png` / `host-poc-undo-after-20261119.png` |
| `font.list` | PASS | Windows 系统字体 2693 个家族，约 8 秒返回；目标字体下拉出现 `283-上首舞狮体` |
| `text.list`（单文本选区） | PASS | `FITTEST` 单文本，`total=1 / returned=1`；显示 `#4 - 美术字 Arial: 24 pt · #332C2B · 7字符` |
| `text.list`（页面大选区） | PASS | `1_1.cdr` 全选 321 对象，314 个文本候选，显示 200，`truncated=true` |
| `text.replaceFont` | PASS | `TEST` → `283-上首舞狮体`；CDR 字体框同步；一次 `Ctrl+Z` 恢复 `Arial` |
| `text.fitSize` | PASS | `FITTEST` 在 `20 × 10 mm`、`padding=1 mm` 下从 24 pt 缩到 12.422 pt；`document.Unit=cdrInch`，由宿主按 mm 换算；截图 `host-poc-text-fit-mm-20261119.png` |
| `text.setFillColor` | PASS | `FITTEST` → `#1E88E5`；CDR 状态栏 `R:30 G:136 B:229`；文本列表回读 `#1E88E5`；截图 `host-poc-text-slice-20261119.png` |
| 文本切片命令组撤销 | PASS | 字体替换、字号拟合、改色均一次 `Ctrl+Z` 恢复；截图 `host-poc-undo-fit-20261119.png` / `host-poc-undo-color-20261119.png` |
| 页面级批量文本写操作 | PASS（严格拒绝） | `1_1.cdr` 全选 321 对象、314 文本，批量改色返回 `LIMIT_EXCEEDED`；页面未被修改；截图 `host-poc-limit-exceeded-20261119.png` |
| 文本写操作后自动刷新 | PASS | 成功写操作后 UI 自动重读文本列表；外部撤销后需手动“读取文本” |
| Redo 快捷键 | PASS（带限制） | 改色场景 `Ctrl+Shift+Z` 能恢复橙色填充；`Ctrl+Y` 不可靠，UI 文案改用 `Ctrl+Shift+Z` |
| Docker 宿主 chrome `X` | PASS（结论：宿主接管） | 点击宿主 `X` 两次无事件、无 dispose；`窗口 > 泊坞窗 > DESIGN STUDIO POC` 可隐藏/恢复，Corel 保留实例与 WebView2 |
| Docker 受控关闭 / 重开 | PASS | 面板内“关闭”触发 `ShutdownRequested`；显示“DESIGN STUDIO POC 已关闭 / WebView2 与 Bridge 已释放 / 重新打开面板”；重开重建 `PocControl` 与 WebView2；连续两轮成功；日志 `Panel shutdown requested; WebView2 disposed`、`Panel reopened; new PocControl and WebView2 host created`；重开后快照 `25.0.0.230 / 未命名-1 / 页 1 / 图层 1 / 1 个对象 · #4 / cdrInch`；截图 `host-poc-lifecycle-closed-20261120.png` / `host-poc-lifecycle-reopened-20261120.png` |
| WebView2 初始化失败恢复 | PASS（重建式重试） | 注入一次性失败标记后显示错误原因/日志与“重试 WebView2”；点击后 `DockerEntry` 重建 `PocControl`，日志出现 `PocControl rebuilt for WebView2 retry`、`WebView2 initialized`、`Local UI navigation completed`；重试后键盘刷新返回快照，键盘创建返回 `1 个对象 · #4`；截图 `host-poc-webview2-init-failure-20261120b.png` / `host-poc-webview2-retry-success-20261120f.png` |
| CDR 2025 / 2026 隔离冒烟 | NOT TESTED | 按用户锁定，暂不启动 |

## 代码改动清单

| 文件 | 改动 |
|---|---|
| `src/DesignStudio.Cdr2024/UI/PocControl.cs` | WebView2 安全基线；失败错误面板 + “重试 WebView2”按钮 + 一次性失败测试标记；`RetryRequested` / `ShutdownRequested` 事件；顶部 34px WPF header（标题 + “关闭”按钮）；WebView2 位于 Grid 第 2 行 |
| `src/DesignStudio.Cdr2024/Addon/DockerEntry.cs` | 订阅 `RetryRequested` / `ShutdownRequested`；重试与重开均重建 `PocControl` 与 WebView2 宿主；关闭时置空 `_control`、显示 `BuildClosedPanel()` 并释放旧控件；`OnLoaded`/`OnUnloaded`/`Dispose` 空值保护 |
| `src/DesignStudio.Cdr2024/Host/HostDispatcher.cs` | 新增 host-UI-STA / 独立 STA 双模式；队列、30s 超时、`HOST_BUSY`/`HOST_TIMEOUT` |
| `src/DesignStudio.Cdr2024/Host/CdrHostAdapter.cs` | COM 串行化；`ActiveDocument` 回退；命令组/单位还原/RCW；事件回投 |
| `src/DesignStudio.Cdr2024/Bridge/BridgeRouter.cs` | 异步处理、订阅锁、安全退订 |
| `src/DesignStudio.Cdr2024/UI/app.js` | PascalCase 字段映射；35s 请求超时；120s 操作锁；启动直接 `hello()`，不占用业务操作锁；强制解锁；安全/锁测试入口 |
| `src/DesignStudio.Cdr2024/UI/index.html` | “强制解锁”按钮；“安全与锁测试”卡片 |
| `src/DesignStudio.Cdr2024/UI/security-resource-test.html` | 外部资源 403 测试页；仅该测试页放行 `img-src https://example.com` |
| `src/DesignStudio.Cdr2024/UI/security-resource-test.js` | 外部图片请求与结果展示 |
| `src/DesignStudio.Cdr2024/Bridge/BridgeContracts.cs` | 文本参数/颜色/枚举校验 |
| `src/DesignStudio.Cdr2024/Bridge/TextJson.cs` | 文本/字体响应 camelCase 映射 |
| `src/DesignStudio.Cdr2024/Bridge/BridgeRouter.cs` | 注册 `font.list`、`text.*`，追加 capabilities |
| `src/DesignStudio.Cdr2024/Host/TextModels.cs` | 文本/字体 DTO |
| `src/DesignStudio.Cdr2024/Host/TextCollector.cs` | 选区/页面遍历、群组展开、转曲/锁定/空文本标记 |
| `src/DesignStudio.Cdr2024/Host/TextOperations.cs` | 文本读取、字体替换、字号拟合、改色；字体枚举改用 Windows 字体 |
| `src/DesignStudio.Cdr2024/Host/CdrHostAdapter.cs` | 文本方法、`ExecuteTextWrite`、字体缓存 |
| `src/DesignStudio.Cdr2024/UI/index.html` / `app.js` / `styles.css` | 文本批量卡片、长超时、版本化资源、文本列表渲染 |

## M1 退出评审

2026-11-20 用户已确认关闭 M1；评审结论 **GO（POC 阶段）**。评审、已知限制与证据索引见 `M1_EXIT_REVIEW.md`。

- 自 2026-11-20 起冻结 M1 代码：只允许缺陷修复、测试钩子清理和证据补齐，不新增 POC 能力。
- 发布前硬化：`RELEASE_HARDENING_CHECKLIST.md`，状态 `ACCEPTED`；发布目标 `0.1.0`，便携部署包 ZIP，仅 CDR 2024 内部技术预览。RH-01–RH-08、安装/卸载、RH-32/RH-33 已 PASS；RH-09/RH-10/RH-38 已按方案 A 接受风险。
- 发布候选包：`artifacts/releases/DesignStudio-0.1.0-portable.zip`，SHA-256 `2a6b4f9d721a391cb5385ec8f61caff9648d1a670ed9015aa58dd8ef2cfb9c74`；12 个载荷文件；`Install.cmd` / `Uninstall.cmd` 与真实宿主 0.1.0 面板/Bridge 已复测。
- 发布卫生缺陷修复：Docker 根控件 `MinWidth=320 / MinHeight=480`，避免宿主恢复布局时只显示标题条；安装器覆盖前清空 `UI`/`runtimes`，避免旧测试页残留；程序集产品名/公司名统一为 `DESIGN STUDIO`。
- CDR 2025/2026 隔离冒烟：`CDR_VERSION_SMOKE_CHECKLIST.md`，状态 `PLANNED / NOT EXECUTED`，需用户明确批准。
- 该 GO 不代表发布许可、兼容声明或商业可用。

## 后续项（不阻塞 M1）

1. 生产化评估：把 COM 宿主迁到独立 helper 进程，彻底消除 UI 线程阻塞风险。
2. 发布前移除 POC 测试钩子 `simulate-webview-failure.once` 与对应检查；按 `RH-01` 验收（已 PASS）。
3. 真实鼠标复测 WebView2 重开后的 HTML 按钮；CU 单次 click 不触发 HTML `button`，双击已验证；RH-09/RH-10 已按方案 A 接受风险，人工手册见 `MANUAL_MOUSE_ACCEPTANCE_0.1.0.md`。
4. CDR 自动备份恢复、损坏位图读取等模态对话框必须先取消，否则面板整体无输入；按 `RH-12` 验收。
5. CDR 2026 卡死取证仍按用户要求后置；未开始。跨版本冒烟若触发卡死，只做最小取证并停止。

## 证据

- `evidence/host-poc-snapshot-20261119-1708.png`
- `evidence/host-poc-events-log-20261119-1710.png`
- `evidence/host-poc-external-resource-403-20261119.png`
- `evidence/host-poc-undo-before-20261119.png`
- `evidence/host-poc-undo-after-20261119.png`
- `evidence/host-poc-text-slice-20261119.png`（字号 11.656 pt、颜色 `#1E88E5` 回读）
- `evidence/host-poc-text-fit-mm-20261119.png`（`20×10 mm` → 12.422 pt）
- `evidence/host-poc-text-unit-cdrInch-mm-20261119.png`（标尺毫米 / 内部 `cdrInch` 对照）
- `evidence/host-poc-limit-exceeded-20261119.png`（314 文本 → `LIMIT_EXCEEDED`）
- `evidence/host-poc-undo-fit-20261119.png`（拟合撤销后 24 pt）
- `evidence/host-poc-undo-color-20261119.png`（改色撤销后 `#332C2B`）
- `evidence/host-poc-webview2-init-failure-20261120.png`（强制失败后的错误面板）
- `evidence/host-poc-webview2-init-failure-20261120b.png`（重建式重试前的错误面板）
- `evidence/host-poc-webview2-retry-success-20261120.png`（点击重试后 Bridge 恢复）
- `evidence/host-poc-webview2-retry-success-20261120f.png`（重试后键盘刷新 + 创建成功：快照与 1 个对象）
- `evidence/host-0.1.0-panel-20261120.png`（0.1.0 面板创建矩形、选区 50.8×25.4 mm）
- `evidence/host-0.1.0-panel-final-20261120.png`（最终包真实宿主：`DESIGN STUDIO · 0.1.0`、Bridge 已连接、宿主快照卡）
- `evidence/host-poc-lifecycle-closed-20261120.png`（受控关闭后的“已关闭 / 重新打开面板”）
- `evidence/host-poc-lifecycle-reopened-20261120.png`（重开后 Bridge 连接、快照与 1 个对象）
- `evidence/cdr2024-poc-m1-20261119.log`
- `evidence/cdr2024-poc-m1-text-20261119.log`
- `evidence/cdr2024-poc-m1-mm-20261119.log`
- `evidence/cdr2024-poc-m1-limit-undo-20261119.log`
- `evidence/cdr2024-poc-m1-webview2-retry-20261120.log`
- `evidence/cdr2024-poc-m1-lifecycle-20261120.log`
- `artifacts/managed-load-bridge-tests-m1.txt`
- 运行日志：`%LOCALAPPDATA%\DesignStudio\Logs\cdr2024-poc.log`

## 可重复命令

```powershell
.\scripts\Build-Cdr2024.ps1 -Configuration Release
& "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -STA -File .\scripts\Test-Cdr2024ManagedLoad.ps1
.\scripts\Install-Cdr2024Poc.ps1
```
