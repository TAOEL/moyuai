# M1 P0 CDR 2024 真实宿主回归证据

日期：2026-11-19  
宿主：CorelDRAW 2024 `25.0.0.230`  
桌面：Windows 11 x64，虚拟桌面 `pip`  
部署：`C:\Program Files\Corel\CorelDRAW Graphics Suite\25\Programs64\Addons\DesignStudioPoc`

## 1. 本轮修复时间线

| 时间 | 操作 | 结果 |
|---|---|---|
| 16:35–16:39 | 第一轮：异步 Bridge + WebView2 安全基线 | `WebMessage dispatch failed: InvalidOperationException 调用线程无法访问此对象` |
| 16:39 | 改为 `await Dispatcher.InvokeAsync(() => PostMessage(response))` | 回包线程问题消除 |
| 16:42–16:45 | 第二轮：独立 STA + `Marshal.GetActiveObject` | `MK_E_UNAVAILABLE`；回退 RCW 后 `Documents.Count=0` |
| 16:49 | 使用 `CoMarshalInterThreadInterfaceInStream` 封送 Add-on Application | 封送成功，但 `Documents.Count` 仍为 0 |
| 16:54–16:57 | 改为 host-UI-STA（复用宿主 UI Dispatcher） | `host.snapshot: thread=1; com=True; documents=1` |
| 16:57 | 首次发现 UI 仍显示“无活动文档” | 日志证明宿主快照有 1 个文档 |
| 17:00 | 定位 `JavaScriptSerializer` 输出 PascalCase，而 `app.js` 读 camelCase | 修正 UI 字段映射 |
| 17:02–17:04 | 重建/部署后重启 CDR 2024 | 版本 `25.0.0.230`、文档 `未命名-1`、页/图层/单位正常 |
| 17:04 | 创建矩形 | `1 个对象 · #4` |
| 17:05 | 修改矩形 | 宽 `76.2 mm`、高 `38.1 mm`，文档单位仍 `cdrInch` |
| 17:05 | 订阅 SelectionChange / Close | `subscriptionId=24f1e60192d443c9c11648361c53994` |
| 17:06 | 取消订阅 | 面板“未订阅”；日志 `Unsubscribed from document events.` |
| 17:07 | 按 F12 | 未出现 DevTools 窗口 |

## 2. 关键日志

```text
2026-11-19T16:39:51.8074756+08:00 [ERROR] bridge.request: WebMessage dispatch failed.
System.InvalidOperationException: 调用线程无法访问此对象，因为另一个线程拥有该对象。

2026-11-19T16:49:32.4581565+08:00 [INFO] host.dispatch: Application marshaled for STA dispatcher; hr=0x00000000; stream=True
2026-11-19T16:49:32.6897733+08:00 [INFO] host.dispatch: Marshaled the Add-on application object onto the STA dispatcher.

2026-11-19T16:56:51.0646769+08:00 [INFO] host.dispatch: Host dispatcher mode=host-UI-STA; application=available
2026-11-19T16:56:51.0737170+08:00 [INFO] host.dispatch: Using the application object supplied by the Add-on host.

2026-11-19T16:57:47.9968092+08:00 [INFO] host.snapshot: thread=1; com=True; documents=1
2026-11-19T16:59:50.9416582+08:00 [INFO] host.snapshot: thread=1; com=True; documents=1

2026-11-19T17:05:48.2694707+08:00 [INFO] host.events: Subscribed to SelectionChange and Close.
2026-11-19T17:06:52.8136835+08:00 [INFO] host.events: Unsubscribed from document events.
```

## 3. 关键根因

### 3.1 Bridge 回包线程

`PocControl.OnWebMessageReceived` 是 `async void`，在 `await router.HandleMessageAsync` 之后不保证回到 UI 线程；`CoreWebView2.PostWebMessageAsJson` 是 UI 线程对象。修复方式是显式 `Dispatcher.InvokeAsync`。

### 3.2 Add-on 的 `IVGApplication` 是 UI STA 绑定

- 独立 STA 线程调用 `Marshal.GetActiveObject("CorelDRAW.Application.25")` 返回 `MK_E_UNAVAILABLE`。
- 把宿主传入的 RCW 直接交给独立 STA 线程，`Documents.Count` 为 0，`ActiveDocument` 为 null。
- 用 `CoMarshalInterThreadInterfaceInStream` 封送后，代理仍不能读到文档集合。
- 结论：`IVGApplication` 必须回到创建它的 CorelDRAW WPF/UI STA 上使用；当前采用 host-UI-STA，未来若需真正后台 COM，应使用独立 helper 进程。

### 3.3 UI 字段映射

`BridgeJson` 使用 `JavaScriptSerializer`，`HostSnapshot` 序列化为：

```json
{
  "HasDocument": true,
  "DocumentName": "未命名-1",
  "HostVersion": "25.0.0.230",
  "DocumentUnit": "cdrInch"
}
```

`app.js` 原来读取 `snapshot.hasDocument / documentName / hostVersion`，全部为 `undefined`，因此永远走“无活动文档”分支。已改为 PascalCase 字段。

## 4. 验收边界

| 项 | 状态 | 说明 |
|---|---|---|
| 快照、创建、修改、选中、订阅/退订 | PASS | 已在真实宿主截图与日志确认 |
| DevTools | PASS（弱） | F12 无窗口；未做自动化 DevTools 协议探测 |
| 外部导航阻断 | PASS | `Blocked navigation: https://example.com/` |
| 外部资源 403 | PASS | 独立测试页图片请求被 `WebResourceRequested` 403；日志 `Blocked external resource` |
| 权限请求拒绝 | PASS | `Permission denied: Geolocation`；JS 回调 `User denied Geolocation` |
| 120 秒操作锁自动解锁 | PASS | 模拟超过 120 秒；1 秒检查触发自动解锁日志 |
| 强制解锁 | PASS | 模拟挂起锁后点击“强制解锁”，日志与按钮状态恢复 |
| 命令组一次撤销 | PASS | 一次 `Ctrl+Z` 同时回退尺寸与位移 |
| Docker 关闭/重开 | PARTIAL（当时）→ PASS（2026-11-20） | 当时菜单可隐藏/显示，未触发 `DockerEntry disposed`；后由 7.8 面板内受控关闭/重开补测 PASS |
| WebView2 初始化失败恢复 | NOT TESTED（当时）→ PASS（2026-11-20） | 需异常注入；后由 7.6/7.7 补测 PASS |
| CDR 2025/2026 冒烟 | NOT TESTED | 用户锁定 CDR 2024 为唯一开发宿主 |

## 5. 17:20–17:45 安全 / 锁 / 撤销补测

### 5.1 外部资源 403 与权限拒绝

为不削弱主 UI 的 CSP，外部资源 403 使用独立测试页 `ui/security-resource-test.html`，该页仅允许 `img-src https://example.com`；主 UI 仍是 `connect-src 'none'`、`img-src 'self' data:`。

```text
2026-11-19T17:22:13.2938585+08:00 [INFO] webview.security: Permission denied: Geolocation from https://designstudio.poc/
2026-11-19T17:24:33.2725542+08:00 [INFO] webview.security: Blocked navigation: https://example.com/
2026-11-19T17:24:33.2808079+08:00 [INFO] webview.security: Blocked external resource: https://example.com/
2026-11-19T17:24:33.2888336+08:00 [ERROR] webview.lifecycle: Local UI navigation failed. | System.InvalidOperationException: OperationCanceled
2026-11-19T17:27:59.2559601+08:00 [INFO] webview.security: Blocked external resource: https://example.com/favicon.ico?ds=1795080479250
```

UI 侧：
- 权限请求按钮返回 `权限请求失败：User denied Geolocation`
- 外部导航按钮未离开 UI，日志记录尝试导航
- 测试页显示 `外部资源请求失败；预期为 WebResourceRequested 返回 403。`

证据：`host-poc-external-resource-403-20261119.png`。

### 5.2 120 秒锁与强制解锁

```text
[17:22:51] 操作锁
已模拟超过 120 秒的挂起；等待 1 秒检查自动解锁。

[17:22:52] ERROR 操作锁
操作超过 120 秒，已自动解锁；请先关闭 CorelDRAW 的对话框。

[17:23:11] 操作锁
已模拟挂起锁；请点击“强制解锁”。

[17:24:06] ERROR 操作锁
用户点击“强制解锁”。
```

结果：1 秒定时检查能自动释放超过 120 秒的锁；挂起锁可由“强制解锁”立即释放，按钮恢复可用。

### 5.3 命令组一次撤销

操作：创建矩形（2in × 1in），再修改为 3in × 1.5in、ΔX 0.25in、ΔY 0.25in；选中对象后执行一次 `Ctrl+Z`。

属性栏观测：

| 状态 | 宽 | 高 | X |
|---|---:|---:|---:|
| 修改后 | 76.2 mm | 38.1 mm | 69.85 mm |
| 一次撤销后 | 50.8 mm | 25.4 mm | 50.8 mm |

结论：一次撤销同时回退了尺寸与位移，命令组边界成立。证据：`host-poc-undo-before-20261119.png`、`host-poc-undo-after-20261119.png`。

### 5.4 Docker 关闭/重开

本轮补测（20:16–20:18）：

- 点击 POC 标题栏右侧 `X` 两次，面板无变化，日志无 `docker.lifecycle` unload/dispose 记录。该 `X` 是 CorelDRAW 泊坞窗标题栏的宿主 chrome，不是 POC 自绘按钮；当前停靠状态下点击不触发。
- 通过 `窗口 > 泊坞窗 > DESIGN STUDIO POC` 取消勾选，面板隐藏；再次勾选，面板立即恢复，状态（文本列表、日志）保持不变。日志仍无 `DockerEntry disposed`，也没有新的 `DockerEntry constructed` 或 WebView2 初始化。

结论为 **PARTIAL / 宿主生命周期限制**：菜单可见性切换可用；POC 实例和 WebView2 被 Corel 保留，插件无法强制 Dispose 或触发重建。若产品需要显式“关闭并释放”，应新增面板内自绘关闭按钮并调用受控 Shutdown，而不是依赖宿主 `X`。

**后续（2026-11-20 10:33–10:38）**：已实现面板内 WPF“关闭”按钮 + `ShutdownRequested`，由 `DockerEntry` 受控释放 WebView2/Bridge 并显示“重新打开面板”；连续两轮关闭/重开 PASS，详见 7.8。宿主 `X` 仍不触发插件 Dispose，按宿主行为保留。

## 6. 产物

- `docs/archive/m1/evidence/host-poc-snapshot-20261119-1708.png`
- `docs/archive/m1/evidence/host-poc-events-log-20261119-1710.png`
- `docs/archive/m1/evidence/host-poc-external-resource-403-20261119.png`
- `docs/archive/m1/evidence/host-poc-undo-before-20261119.png`
- `docs/archive/m1/evidence/host-poc-undo-after-20261119.png`
- `docs/archive/m1/evidence/cdr2024-poc-m1-20261119.log`
- `docs/archive/m1/STATUS.md`
- `artifacts/managed-load-bridge-tests-m1.txt`
- `%LOCALAPPDATA%\DesignStudio\Logs\cdr2024-poc.log`

## 7. M1 文本批量切片真实宿主验证（19:20–19:55）

### 7.1 环境

- 宿主：CorelDRAW 2024 `25.0.0.230`，虚拟桌面 `pip`
- 部署：`C:\Program Files\Corel\CorelDRAW Graphics Suite\25\Programs64\Addons\DesignStudioPoc`
- 文档：`未命名-1`，文档单位 `cdrInch`（英寸）；另开 `1_1.cdr` 仅做只读采集
- 测试文本：`FITTEST`，美术字，Arial 24 pt，初始约 36.286 × 6.265 mm

### 7.2 五命令验证

| 命令 | 用例 | 结果 | 证据 |
|---|---|---|---|
| `font.list` | 刷新字体 | PASS，约 8 秒返回；本机 2693 个字体家族；目标字体下拉出现 `283-上首舞狮体` | 面板字体下拉；`D24` |
| `text.list` | `1_1.cdr` 全选 321 对象 | PASS，314 个候选，显示 200，`truncated=true` | 面板“314 个候选 · 显示 200 · 已截断” |
| `text.list` | `FITTEST` 单文本选区 | PASS，`total=1 / returned=1`；`#4 - 美术字 Arial: 24 pt · #332C2B · 7字符 FITTEST` | `host-poc-text-slice-20261119.png` |
| `text.replaceFont` | `TEST` → `283-上首舞狮体` | PASS，CDR 顶部字体框与文本列表同步变更；一次 `Ctrl+Z` 恢复 `Arial` | 宿主截图与撤销观测 |
| `text.fitSize` | `FITTEST`，`20 × 10 mm`，`padding=1 mm` | PASS，字号 `24 pt → 12.422 pt`；`document.Unit=cdrInch` 而 CDR 标尺显示毫米，宿主按 mm 换算后正确缩小 | `host-poc-text-fit-mm-20261119.png`、`host-poc-text-unit-cdrInch-mm-20261119.png` |
| `text.setFillColor` | `FITTEST` → `#1E88E5` | PASS，CDR 状态栏 `R:30 G:136 B:229`，文本列表 `#1E88E5` | `host-poc-text-slice-20261119.png` |
| 页面级写操作超限 | `1_1.cdr` 全选 321 对象（314 文本）后执行“批量改色” | PASS（拒绝），返回 `LIMIT_EXCEEDED: 候选对象 314 个，超过上限 200；请缩小选区或分批处理`，页面对象未被修改 | `host-poc-limit-exceeded-20261119.png` |
| 文本命令组整体撤销 | `UNDOTEST`：拟合 `24 → 10.89 pt` 后一次 `Ctrl+Z`；改色 `#332C2B → #F15A0F` 后一次 `Ctrl+Z` | PASS，拟合恢复 24 pt；改色回读 `#332C2B`；均一次撤销完成 | `host-poc-undo-fit-20261119.png`、`host-poc-undo-color-20261119.png` |

### 7.3 关键发现与修复

1. **字号拟合单位已统一为 mm**：原先宽度/高度按文档单位解释，新文档 `document.Unit=cdrInch` 时 `20×10` 会被当成 20×10 英寸，返回 `skipped/already_fits`。现改为 `text.fitSize` 固定 `unit="mm"`，UI 标签显示 `可用宽 (mm)`、`可用高 (mm)`、`内边距 (mm)`，宿主按 `document.Unit` 自动换算；复测 `20×10 mm` + `padding=1 mm` 从 24 pt 缩到 12.422 pt。注意：CDR 标尺可显示毫米，但 `document.Unit` 仍是 `cdrInch`，不能只看标尺判断内部单位。
2. **`Application.FontList` 不可用**：500 项逐项 COM 读取 30 秒、60 秒均超时；改为 `InstalledFontCollection` 后 8 秒内完成，并加 5 分钟缓存（仅 `query=null && limit>=500`）。
3. **WebView2 资源缓存**：部署后面板仍执行旧 `app.js`，表现为宽/高读空；给本地资源加版本查询 `app.js?v=20261119b` 后强制重新加载，问题消除。
4. **写操作上限**：`1_1.cdr` 有 314 个文本，超过写操作 200 上限；批量替换/改色/拟合必须使用小选区或单文本验证，整篇页面写操作应返回 `LIMIT_EXCEEDED`。
5. **面板快照刷新边界**：`text.replaceFont` / `text.fitSize` / `text.setFillColor` 成功后 UI 已自动重读文本列表；但用户在 CDR 里按 `Ctrl+Z` 撤销时不会自动触发重读，需要手动点“读取文本”。因此撤销回归的证据截图以“顶部字号 24 pt + 文本列表 24 pt / #332C2B”为准。
6. **Redo 快捷键**：CDR 2024 中 `Ctrl+Y` 未恢复字号拟合；改色场景使用 `Ctrl+Shift+Z` 能恢复橙色填充（状态栏 `R:230 G:101 B:15`），再次 `Ctrl+Z` 后文本列表回读 `#332C2B`。后续 UI 文案应提示 `Ctrl+Shift+Z`，不依赖 `Ctrl+Y`。

### 7.4 验收边界

| 项 | 状态 | 说明 |
|---|---|---|
| 五命令真实宿主主链路 | PASS | `font.list`、`text.list`、`text.replaceFont`、`text.fitSize`、`text.setFillColor` 均在 CDR 2024 执行并回读 |
| 单文本选区 | PASS | `total=1`，字体/字号/颜色/字符数可读 |
| 页面级大选区读取 | PASS | 314 文本，`truncated=true`，未越界 |
| 页面级批量写操作 | PASS（严格拒绝） | 314 > 200，返回 `LIMIT_EXCEEDED`，未修改页面对象；未做自动分批 |
| 文本命令组整体撤销 | PASS | 字体替换、字号拟合、改色均一次 `Ctrl+Z` 恢复 |
| UI 文档单位提示 | PASS | 拟合输入已统一 `(mm)`，宿主按 `document.Unit` 换算 |
| 面板操作后自动刷新 | PASS（操作后） | 写操作成功后自动重读；外部 `Ctrl+Z` 后需手动“读取文本” |
| WebView2 初始化失败恢复 | PASS（重建式重试 + 键盘闭环） | 强制失败后显示错误、日志路径与重试按钮；重试后 `DockerEntry` 重建 `PocControl`，快照读取与创建矩形通过键盘完成（见 7.6/7.7） |
| Docker 受控关闭 / 重开 | PASS | 面板内“关闭”释放 WebView2 与 Bridge；重开重建 `PocControl`，连续两轮快照与创建成功（见 7.8） |

### 7.5 本轮日志

- 运行日志：`%LOCALAPPDATA%\DesignStudio\Logs\cdr2024-poc.log`
- 归档副本：`docs/archive/m1/evidence/cdr2024-poc-m1-text-20261119.log`
- 毫米复测日志：`docs/archive/m1/evidence/cdr2024-poc-m1-mm-20261119.log`
- 超限/撤销日志：`docs/archive/m1/evidence/cdr2024-poc-m1-limit-undo-20261119.log`
- 关键日志：`19:22:04 host.snapshot documents=2`；`19:28:55 / 19:30:39 / 19:32:26 host.snapshot`；`text.list total=1 returned=1`；`text.fitSize skipped/already_fits`（旧单位误填）；毫米复测 `19:51:04` 重新初始化，`19:53:48 host.snapshot documents=1`，无错误；`text.setFillColor` 回读 `#1E88E5`
- 20:08:12 超限日志：`LIMIT_EXCEEDED: 候选对象 314 个，超过上限 200；请缩小选区或分批处理。`
- 20:13:04 撤销后回读：`text.list` 显示 `宋体 24 pt · #332C2B · 8字符 UNDOTEST`

### 7.6 WebView2 初始化失败与重试（2026-11-20 09:30–09:32）

操作：

1. 在 `%LOCALAPPDATA%\DesignStudio\Cdr2024Poc` 放置一次性标记 `simulate-webview-failure.once`。
2. 重启 CDR 2024，打开 POC Docker。宿主先弹出自动备份对话框，按 `Esc` 取消。
3. POC 面板显示：`WebView2 初始化失败：模拟 WebView2 初始化失败（测试标记 simulate-webview-failure.once）。`，并显示日志路径与“重试 WebView2”按钮。
4. 点击“重试 WebView2”，约 8–10 秒后本地 UI 加载，Bridge 恢复“已连接”，宿主快照进入可操作状态。

日志：

```text
09:30:57.529 [INFO] webview.test: Consumed forced WebView2 failure marker.
09:30:57.530 [ERROR] webview.lifecycle: WebView2 initialization failed.
  System.InvalidOperationException: 模拟 WebView2 初始化失败（测试标记 simulate-webview-failure.once）。
09:31:46.836 [INFO] webview.lifecycle: WebView2 initialized and navigation started.
09:31:46.979 [INFO] webview.lifecycle: Local UI navigation completed.
```

结果：**PASS**。失败时不再停留在“正在初始化”空白页，而是给出可读错误、日志路径和手动重试入口；重试后 WebView2 与 Bridge 可恢复。标记已被消费删除；该钩子仅用于 POC，发布前必须移除。

证据：`host-poc-webview2-init-failure-20261120.png`、`host-poc-webview2-retry-success-20261120.png`。

### 7.7 重试后输入异常定因与重建式恢复（2026-11-20 09:43–10:20）

**现象**：强制失败后点击“重试 WebView2”，本地 UI 能加载、Bridge 显示“已连接”，但刷新快照与创建矩形通过鼠标点击没有产生宿主请求；滚轮可滚动，输入框可聚焦并输入，键盘 `Tab + Enter` 能触发按钮。

**定因**：

1. **CDR 模态对话框阻塞**：每次启动 CDR 2024 都会弹出“硬盘上找到自动备份文件，是否打开”；期间还会弹出损坏位图读取错误。两者都是模态框，存在时面板整体无输入。必须明确点“取消/忽略”，不能只凭截图判断没有对话框（可能被其他窗口遮住）。
2. **启动握手占用业务操作锁**：旧版 `app.js` 在页面加载时执行 `run(hello)`，先 `setBusy(true)` 禁用全部按钮；连接完成后按钮未可靠恢复。已改为启动直接 `hello()`，先 `setBusy(false)`，业务操作才进入 120 秒锁。
3. **CU 单次点击不触发 HTML button 的 click**：输入框只需 `mousedown` 即可聚焦，因此看起来“只有按钮坏”。`cu.left_double` 或键盘 `Tab + Enter` 能触发；这属于虚拟桌面测试工具限制。
4. **原地重建 WebView2 的按钮鼠标命中异常**：在同一 `PocControl` 内 Dispose 后重新创建 WebView2，键盘与输入框正常，`button` 鼠标点击仍不进入 handler。已改为 `PocControl.RetryRequested` 事件，由 `DockerEntry` 重建整个 `PocControl`/WebView2 宿主并释放旧控件。

**验证（重建式重试）**：

- 构建 0 warning / 0 error；部署到 CDR 2024 Addons。
- 10:16:59 消费失败标记；10:18:35 日志 `PocControl rebuilt for WebView2 retry; previous host disposed.`；10:18:36 `WebView2 initialized and navigation started`；随后 `Local UI navigation completed`。
- 重试后通过键盘 `Shift+Tab` 聚焦“刷新”，`Enter` 触发 `host.getSnapshot`，面板回填 `25.0.0.230`、`未命名-1`、`页 1 / 图层 1`、`0 个对象`、`cdrInch`。
- 通过键盘从 X 输入框 `Tab` 到“创建并选中矩形”并 `Enter`，宿主创建并选中 `1 个对象 · #4`，属性栏 `50.8 mm × 25.4 mm`。

**验收边界**：重试后的浏览器、Bridge、宿主命令均正常；CU 虚拟桌面鼠标点击 HTML `button` 在重试后仍不稳定，发布前需用真实鼠标复测。测试钩子 `simulate-webview-failure.once` 已消费删除，发布前必须移除。

证据：`host-poc-webview2-init-failure-20261120b.png`、`host-poc-webview2-retry-success-20261120f.png`；日志归档 `cdr2024-poc-m1-webview2-retry-20261120.log`（运行日志 `%LOCALAPPDATA%\DesignStudio\Logs\cdr2024-poc.log`）。

### 7.8 Docker 受控关闭 / 重开（2026-11-20 10:33–10:38）

**实现**：

- `PocControl` 新增顶部 34px WPF header：`DESIGN STUDIO · POC` + 右侧“关闭”按钮；WebView2 与错误面板放在 Grid 第 2 行。
- “关闭”按钮只触发 `ShutdownRequested`，不直接 Dispose。
- `DockerEntry` 收到事件后：`_control = null`，`Content = BuildClosedPanel()`，显示“DESIGN STUDIO POC 已关闭”“WebView2 与 Bridge 已释放；可随时重新打开”“重新打开面板”；随后释放旧 `PocControl`。
- “重新打开面板”调用 `CreateControl()`，`Content = _control`，并 `await _control.StartAsync()`；`StartAsync` 失败仍进入错误面板与重试路径。
- `OnLoaded` / `OnUnloaded` / `Dispose` 增加 `_control != null` 空值保护，并取消 `RetryRequested` / `ShutdownRequested` 订阅。

**验证**（CDR 2024 `25.0.0.230`，pip 虚拟桌面，文档 `未命名-1`）：

1. 启动 CDR 2024，取消“自动备份文件”模态框，新建 `未命名-1`；POC 顶部出现 `DESIGN STUDIO · POC` 与“关闭”。
2. 双击“刷新”，快照回填 `25.0.0.230 / 未命名-1 / 页 1 / 图层 1 / 0 个对象 / cdrInch`。
3. 点击顶部“关闭”：面板切换为“DESIGN STUDIO POC 已关闭 / WebView2 与 Bridge 已释放；可随时重新打开”；WebView2 消失，只剩深色关闭态面板与“重新打开面板”。
4. 点击“重新打开面板”：约 6 秒后 WebView2 与本地 UI 恢复，Bridge 显示“已连接”；双击“刷新”后快照回填。
5. 双击“创建并选中矩形”：宿主创建并选中 `1 个对象 · #4`，属性栏 `50.8 mm × 25.4 mm`；说明重开后的 WebView2/Bridge/宿主写命令完整可用，CU 鼠标双击也能触发 HTML `button`。
6. 连续执行第二轮“关闭 → 重开 → 刷新”，仍成功；未出现 Dispatcher、WebView2 或 RCW 异常。

**日志**：

```text
10:36:00.994 [INFO] docker.lifecycle: Panel shutdown requested; WebView2 disposed; reopen affordance shown.
10:36:15.606 [INFO] docker.lifecycle: Panel reopened; new PocControl and WebView2 host created.
10:36:16.015 [INFO] webview.security: WebView2 security baseline applied: devtools=off, permissions=deny, resources=local-only.
10:36:16.017 [INFO] webview.lifecycle: WebView2 initialized and navigation started.
10:36:16.137 [INFO] webview.lifecycle: Local UI navigation completed.
10:36:32.412 [INFO] host.snapshot: thread=1; com=True; documents=1
10:37:08.573 [INFO] docker.lifecycle: Panel shutdown requested; WebView2 disposed; reopen affordance shown.
10:37:22.929 [INFO] docker.lifecycle: Panel reopened; new PocControl and WebView2 host created.
10:37:23.283 [INFO] webview.lifecycle: WebView2 initialized and navigation started.
10:37:29.047 [INFO] host.snapshot: thread=1; com=True; documents=1
```

**结果：PASS**。受控关闭会真正释放 WebView2 与 Bridge；重开通过重建整个 `PocControl` 恢复，不依赖宿主 chrome `X`，也不依赖原地重建 WebView2。宿主 `X` 仍由 Corel 管理，点击不触发插件 Dispose，作为宿主行为保留记录。

**边界**：关闭态面板是 WPF 自绘，不是 WebView2；关闭期间不接收 Bridge 请求。发布前仍需真实鼠标复测重开后的 HTML 按钮（CU 单次 click 不触发 `button`，双击已验证）。

证据：`host-poc-lifecycle-closed-20261120.png`、`host-poc-lifecycle-reopened-20261120.png`；日志归档 `cdr2024-poc-m1-lifecycle-20261120.log`。
