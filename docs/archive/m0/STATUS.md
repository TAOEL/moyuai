# DESIGN STUDIO · M0 CDR 2024 当前状态

更新时间：2026-11-19 16:05（UTC+8）

## 结论

M0 **真实宿主主链路已通过，可以开始 M1 的 CDR 单宿主垂直切片**；M0 当时的 Docker 关闭/重开、UI 独立退订、WebView2 初始化失败恢复为 `NOT TESTED`，截至 2026-11-20 已由 M1 前置回归补测为 **PASS**（见 `docs/archive/m1/STATUS.md` 与 `docs/archive/m1/evidence/host-poc-validation-20261119.md` 第 7 节）。

net48/x64 工程、WPF Docker、WebView2 本地 UI、受控 Bridge 与 CDR Host Adapter 已在 CDR 2024 `25.0.0.230` 真实宿主中验证。旧启动阶段的 `BEX64` 与错误 Add-on XSLT 强相关，修正命名空间及结构后已消除；工作区曾被首次错误 UserUI 写入无效节点，已通过带备份/校验/回滚的修复脚本清理。

## 已完成验证

### 构建与无界面测试

| 验证项 | 结果 | 证据 |
|---|---|---|
| .NET Framework 4.8 / x64 Release 构建 | PASS | `evidence/build-static-checks.txt` |
| PE32+、32BITREQ=0、32BITPREF=0 | PASS | 同上 |
| XSLT XML 解析、JavaScript 语法 | PASS | 同上 |
| WebView2 x64 Loader 随包生成 | PASS | 同上 |
| net48 WPF `DockerEntry` 构造与释放 | PASS（无界面） | `evidence/managed-load-bridge-tests.txt` |
| `bridge.hello / helloAck`、`host.ping` | PASS（无界面） | 同上 |
| 错误会话、未知命令、宿主缺失的结构化错误 | PASS（无界面） | 同上 |

无界面结果不能替代 CDR 真实宿主验收。

### CDR 2024 真实宿主（虚拟桌面 pip，PID 51592）

| 验收项 | 状态 | 证据 |
|---|---|---|
| C# 插件由 CDR 2024 加载 | PASS | 进程模块与 `cdr2024-poc.log` |
| WPF Docker 显示，菜单项可打开 | PASS | `evidence/host-poc-docker-20261119-1543.png` |
| WebView2 嵌入并加载本地 UI | PASS | 同上及 `webview.lifecycle` 日志 |
| 宿主快照读取（版本、文档、页面、图层、选区） | PASS | UI 日志 `host.getSnapshot` |
| 创建矩形并自动选中 | PASS | `evidence/host-poc-create-rectangle-20261119-1558.png` |
| 修改选中矩形尺寸与位移 | PASS | `evidence/host-poc-modify-rectangle-20261119-1601.png` |
| SelectionChange 事件 | PASS | UI 日志 `host.selectionChanged` |
| Close 事件、订阅释放、面板存活 | PASS | `evidence/host-poc-document-closed-20261119-1555.png` |
| 文档关闭后重新新建，Docker/WebView2 存活 | PASS | `evidence/host-poc-reopen-20261119-1557.png` |
| Docker 关闭 / 重开循环 | PASS（M1 补测） | 2026-11-20 面板内受控关闭/重开连续两轮 PASS；证据 `m1/evidence/host-poc-lifecycle-*-20261120.png` |
| UI“取消订阅”按钮独立验证 | PASS（M1 补测） | 关闭文档路径已验证自动退订；M1 记录 UI 独立“取消订阅” |
| WebView2 初始化失败恢复 | PASS（M1 补测） | 错误面板 + 重建式重试 + 键盘闭环；证据 `m1/evidence/host-poc-webview2-*-20261120*.png` |
| 安装 / 卸载 / 内存增量基线 | NOT TESTED | 待发布前补齐 |

完整时间线与限制见 `evidence/host-poc-validation-20261119.md`。

## 已知限制

1. 从欢迎屏幕新建文档后的首次快照有时序边界：文档已可写、`host.createRectangle` 已成功时，`host.getSnapshot` 仍可能短时返回 `HasDocument=false`；再次操作/刷新后可恢复。M1 前应增加文档激活等待或一次重试，避免 UI 显示旧状态。
2. UI“取消订阅”按钮点击后未观察到 `subscriptionId` 清除；文档关闭时 `Unsubscribe()` 与 `Close` 解绑已验证。需在 M1 前定位是按钮命中、WebView 焦点还是命令路径问题。
3. Docker 面板关闭/重开、重开后的 Bridge 会话当时未测；2026-11-20 M1 已补测 PASS。
4. 真实宿主仍缺安装/卸载、失败恢复、内存基线和 CDR 2025/2026 冒烟。

## 当前部署与工作区状态

- 部署目录：`C:\Program Files\Corel\CorelDRAW Graphics Suite\25\Programs64\Addons\DesignStudioPoc`，含 DLL、WebView2、UI、runtimes、XSLT、所有权标记和安装清单。
- 旧隔离副本：`artifacts\DesignStudioPoc-quarantine-20261119-1443`。
- 构建输出：`artifacts\cdr2024-poc`。
- 默认工作区已修复并保留备份：
  - `artifacts\cdr2024-poc\workspace-backup-20261119-1530.cdws`
  - `artifacts\cdr2024-poc\workspace-backup-20261119-1533.cdws`
  - `artifacts\cdr2024-poc\workspace-pre-repair-20261119-1533.cdws`
- 修复后完整 XML：`artifacts\cdr2024-poc\workspace-repaired-20261119.xml`。
- 修复脚本：Agent 工作区 `repair-workspace.ps1`，包含备份、双重 XSLT、校验和回滚。
- 按用户要求，真实验证只在虚拟桌面 `pip` 进行，未操作主桌面键鼠；主桌面 CDR 2026 未被关闭或修改。

## M1 前置项完成情况（2026-11-20 复核）

1. 文档激活后快照时序：**PASS**，已增加 `ActiveDocument` 回退与 3×150ms 重试。
2. `events.unsubscribe` 独立验证：**PASS**，解绑后 SelectionChange 不再投递。
3. Docker 关闭/重开及 Bridge 会话重建：**PASS**，面板内受控关闭/重开连续两轮通过。
4. WebView2 初始化失败错误路径：**PASS**，错误面板 + 重建式重试 + 键盘闭环。
5. 真实宿主证据：截图、日志、宿主版本与结果字段已归档到 `m1/evidence/`。

## 可重复命令

```powershell
.\scripts\Build-Cdr2024.ps1
& "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -STA -File .\scripts\Test-Cdr2024ManagedLoad.ps1
.\scripts\Install-Cdr2024Poc.ps1
```
