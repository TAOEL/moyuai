# CDR 2024 启动观察与根因修正记录

## 2026-11-19 14:43 · 虚拟桌面，安装 POC

- 启动画面出现后未形成可用主窗口。
- Windows Application Error 记录：`CorelDRW.exe 25.0.0.230`，故障模块 `ucrtbase.dll 10.0.26100.9711`，异常 `0xc0000409 (BEX64)`，故障进程 ID `53648`。
- 随后检查的残留子进程未显示 `DesignStudio.Cdr2024.dll` 模块，且尚无 POC 日志，说明崩溃早于插件 DLL 托管代码加载。
- 当时将 `DesignStudioPoc` 移到项目隔离区做 A/B，未删除或修改其他插件。

## 2026-11-19 14:45 · 虚拟桌面，无 POC

- 再次启动 CDR 2024，进程存在且有活动线程，但 `MainWindowHandle=0`，虚拟桌面未显示主窗口。
- 相同时段未检出新的 CorelDRAW Application Error 事件。
- 该次观察说明虚拟桌面也存在启动阻塞，不能单凭时间关系把 BEX64 直接归因于 POC 托管代码。

## 2026-11-19 14:49 · 主桌面，无 POC 基线

- 在用户要求改为虚拟桌面之前，短暂进行过一次无 POC 基线启动。
- CDR 2024 能显示主窗口；出现自动备份恢复提示后选择“取消”，未打开备份文档。
- 此次只证明主桌面上的 CDR 2024 基线可启动，没有安装 POC，也不构成插件验证。
- 随后用户明确要求只在虚拟桌面验证、不要占用主桌面鼠标键盘，已停止主桌面操作。

## 2026-11-19 15:00 之后 · 桌面控制暂停

- 尝试切回虚拟桌面时，桌面控制会话连续报告用户中断/恢复；按规则停止继续桌面控制。
- 只读进程检查：主桌面没有遗留本任务启动的 CDR 2024；用户的 CDR 2026 保持运行。
- 后续恢复为纯虚拟桌面 `pip` 验证，不再切主桌面。

## 2026-11-19 15:30–15:38 · XSLT 根因与修复

- 对照本机正常 Add-on 后发现：正常插件统一使用 `xmlns:frmwrk="Corel Framework Data"`；POC 原 XSLT 使用自造命名空间 `Corel.framework.frmwrk`，且原 AppUI 直接替换整个 `/frmwrk:uiConfig` 根。
- 按正常插件的结构重写 XSLT：
  - AppUI 使用 `frmwrk:uiconfig/applicationInfo`，向 `uiConfig/items` 注入 `itemData`，向 `uiConfig/dockers` 注入 `dockerData`。
  - UserUI 使用 `frmwrk:compositeNode`，向窗口菜单插入 `item guidRef=...a02`。
- 重建并重新部署后，CDR 2024 启动恢复正常，BEX64 不再复现。结论：BEX64 与错误 Add-on XSLT 强相关，修正后消除；未单点证明到某一语句/属性。

## 2026-11-19 15:30–15:40 · 工作区污染与手术式修复

- 修正 XSLT 后 CDR 能启动，但泊坞窗菜单没有 `DESIGN STUDIO POC`，只有“学习”“字醒”。
- 只读解压默认工作区 `_default.cdws` 发现：第一次错误 UserUI 已把无效 `<item guid=...a02 xmlns:frmwrk="Corel.framework.frmwrk"/>` 和裸 `compositeNode` 写入工作区；正确 AppUI 未再被应用，因为 Corel 的 Add-on UI 每工作区只应用一次，F8 重新应用在本机无效。
- 采用带备份、校验和回滚的手术式工作区修复：备份原工作区，删除两个无效节点，再对工作区 XML 依次执行正确 AppUI、UserUI，写回压缩包 `content/workspace.xml`。
- 离线 `XslCompiledTransform` 校验、压缩包回读校验全部通过；输出检查为：
  - `dockerDataGuid=True`
  - `wpfHostGuid=True`
  - `menuGuidRef=True`
  - `wrongNamespaceAbsent=True`
  - `captionPresent=True`
- 修复后 `窗口 → 泊坞窗` 子菜单出现 `DESIGN STUDIO POC`。
- 备份、修复后 XML 与脚本路径见 `m0/STATUS.md`。

## 2026-11-19 15:43–16:01 · 真实宿主主链路验证

- POC 泊坞窗成功打开，WebView2 本地 UI 正常，Bridge 显示“已连接”。
- 新建文档、读取快照、创建矩形、修改尺寸/位移、SelectionChange、Close、文档重开全部在 CDR 2024 真实宿主通过。
- 文档关闭后 `host.documentClosed · seq=6`，订阅释放，POC 面板与 WebView 保持存活；重新新建文档后面板仍存活并再次完成创建/修改。
- 完整时间线、截图和限制见 `evidence/host-poc-validation-20261119.md`。

## 仍未关闭的问题

1. 从欢迎屏幕新建文档后，`host.getSnapshot` 存在短时 `HasDocument=false` 的时序边界，需要 M1 前增加激活等待/重试。
2. UI“取消订阅”按钮点击未独立观察到状态清除；文档关闭路径的自动退订已验证。
3. Docker 面板关闭/重开循环未测。
4. 真实宿主安装/卸载、WebView2 初始化失败恢复、内存增量基线未测。
