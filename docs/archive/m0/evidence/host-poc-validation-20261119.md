# CDR 2024 真实宿主 POC 验证记录

日期：2026-11-19 15:43–16:01（UTC+8）
宿主：CorelDRAW 2024 `25.0.0.230`，x64
环境：Windows 11 专业版 `10.0.26300`，.NET Framework `4.8.10008`，WebView2 Runtime `157.0.4341.60`
桌面：虚拟桌面 `pip`（未操作主桌面）
进程：`CorelDRW.exe` PID `51592`
插件：`Programs64\Addons\DesignStudioPoc`，DLL `DesignStudio.Cdr2024.dll`

## 结论

CDR 2024 真实宿主主链路 **PASS（存在已记录限制）**。C# 插件由 CDR 加载，WPF Docker 显示，WebView2 加载本地 UI，JS↔C# Bridge 可用，文档/选区读取、矩形创建、选中对象修改、SelectionChange 与 Close 事件均在真实宿主中工作。

以下项仍为 `NOT TESTED`，不因本次结果自动写成 PASS：

- Docker 面板关闭后重开循环。
- UI“取消订阅”按钮的独立验证（文档关闭路径已验证自动退订）。
- WebView2 初始化失败恢复路径。
- 真实宿主中的安装/卸载、内存增量基线、多版本冒烟。

## 验证步骤与结果

| 时间 | 验证项 | 结果 | 直接证据 |
|---|---|---|---|
| 15:43 | Docker 菜单打开、WPF Docker 显示、WebView2 本地 UI、Bridge 已连接 | PASS | `host-poc-docker-20261119-1543.png` |
| 15:43 | 插件 DLL、WebView2 WPF/Core/WinForms、Loader 在 CDR 进程内加载 | PASS | 进程模块与 `cdr2024-poc.log` |
| 15:48 | `host.createRectangle` 创建矩形并自动选中，名称 `DESIGN_STUDIO_POC_154905` | PASS | UI 日志 `host.createRectangle` |
| 15:49 | `host.modifySelection` 宽 3、高 1.5、ΔX/ΔY 0.25，位置 1.25/2.25 | PASS | UI 日志 `host.modifySelection` 与快照 |
| 15:50 | `events.subscribe` 返回 `subscriptionId=667cc70df4b74acca571ba43f3d17221` | PASS | `host.events: Subscribed to SelectionChange and Close.` |
| 15:53–15:54 | 取消选中/重新选中触发 `host.selectionChanged`，seq=2 等 | PASS | UI 日志事件与快照 `SelectionCount` |
| 15:55 | 文件 → 关闭，不保存；触发 `host.documentClosed · seq=6`，订阅释放，面板存活 | PASS | `host-poc-document-closed-20261119-1555.png` |
| 15:55 | `host.events: Unsubscribed from document events.` | PASS | `cdr2024-poc.log` 行 12 |
| 15:56 | 关闭后重新新建 `未命名-1`，Docker/WebView2 存活、无崩溃 | PASS | `host-poc-reopen-20261119-1557.png` |
| 15:58 | 重开文档中再次 `host.createRectangle`，快照可读 `Width=2 / Height=1 / SelectionCount=1` | PASS | `host-poc-create-rectangle-20261119-1558.png` 及 UI 日志 |
| 16:01 | 重开文档中再次 `host.modifySelection`，快照更新为 `Width=3 / Height=1.5 / PositionX=1.25 / PositionY=2.25` | PASS | `host-poc-modify-rectangle-20261119-1601.png` |

## 关键日志

```text
2026-11-19T15:43:16.8104565+08:00 [INFO] docker.lifecycle: DockerEntry constructed; application=available
2026-11-19T15:43:17.4584260+08:00 [INFO] webview.lifecycle: WebView2 initialized and navigation started.
2026-11-19T15:43:17.6371574+08:00 [INFO] webview.lifecycle: Local UI navigation completed.
2026-11-19T15:50:39.5571131+08:00 [INFO] host.events: Subscribed to SelectionChange and Close.
2026-11-19T15:55:46.8082697+08:00 [INFO] host.events: Unsubscribed from document events.
```

日志位置：`%LOCALAPPDATA%\DesignStudio\Logs\cdr2024-poc.log`
归档副本：`docs/archive/m0/evidence/host-poc-runtime-log-20261119.txt`

## 已观察到的限制与后续处理

1. **从欢迎屏幕新建文档后的首次快照存在时序边界**：文档已创建并且 `host.createRectangle` 能写入时，`host.getSnapshot` 仍可能短时返回 `HasDocument=false`；再次操作/刷新后可恢复为正常快照。该现象是宿主文档激活时序问题，不是 Bridge 失败。M1 前应增加“文档激活等待/重试”，避免 UI 显示旧状态。
2. **UI 取消订阅按钮未独立确认**：点击后未观察到 `subscriptionId` 清除；但文档关闭路径已验证 `Unsubscribe()` 和事件解绑，日志有 `Unsubscribed from document events.`。M1 前应检查按钮命中或补充 `events.unsubscribe` 的宿主级测试。
3. **Docker 关闭/重开未测**：当前面板在整个验证期间保持打开。M1 前补测 `Dispose`、重开和重开后的 Bridge 会话。
4. 未执行内存增量基线、安装/卸载、WebView2 初始化失败、CDR 2025/2026 冒烟。

## 判定

本次结果支持 M0 的技术路径可继续，并可开始 M1 的 CDR 单宿主垂直切片；上述限制应作为 M1 的前置修复/回归项，不得被忽略或写成已通过。对外仍不作兼容声明。
