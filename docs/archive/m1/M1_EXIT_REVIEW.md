# DESIGN STUDIO · M1 退出门评审

日期：2026-11-20（UTC+8）
评审范围：M1 P0 · CDR 2024 `25.0.0.230` 单宿主垂直切片
评审结论：**GO（用户已确认关闭 M1，2026-11-20）**。该结论不构成发布许可、兼容声明或商业可用承诺。

## 1. 门禁结论

| 门禁项 | 结论 | 关键依据 |
|---|---|---|
| 代码与构建 | PASS | Release x64 构建 0 warning / 0 error；部署成功；net48 无界面加载与 Bridge 测试全部 PASS |
| Bridge 与宿主读写 | PASS | `bridge.hello`、`host.ping`、快照、创建/修改矩形、选区事件、退订均在 CDR 2024 真实宿主通过 |
| 文本批量切片 | PASS | `font.list`、`text.list`、`text.replaceFont`、`text.fitSize`、`text.setFillColor` 五命令真实宿主 PASS |
| 安全基线 | PASS | 外部导航阻断、外部资源 403、权限拒绝、DevTools 关闭、本地来源校验通过 |
| 生命周期与异常恢复 | PASS | 面板内受控关闭/重开连续两轮 PASS；WebView2 失败错误面板 + 重建式重试 PASS |
| 文档与证据 | PASS | `m1/STATUS.md`、`m1/evidence/host-poc-validation-20261119.md`、`07_TEST_RELEASE_PLAN.md`、`08_AI_AGENT_RULES_DECISIONS.md` 已同步 |
| P0 缺陷状态 | PASS | 不存在阻塞主链路的未关闭 P0 缺陷；已知限制均有明确归属和处置 |
| 发布前硬化 | ACCEPTED | 不属于 M1 门禁；已拆到 `RELEASE_HARDENING_CHECKLIST.md`。RH-01–RH-08、RH-17/RH-18/RH-20/RH-21/RH-22/RH-24、RH-32/RH-33 PASS；RH-09/RH-10/RH-38 由用户 2026-11-20 按方案 A 接受风险，见 `RISK_ACCEPTANCE_0.1.0.md` |
| CDR 2025 / 2026 隔离冒烟 | PARTIAL | 2025（`26.2.0.170`）VS-01～VS-11 PASS，证据 `evidence/version-smoke/cdr2025/`；2024 用同版自测通道复跑 14/15；2026（`27.0.0.121`）按用户决定暂缓，用户实例占用 DLL。结论只作冒烟事实，不构成兼容声明 |
| 对外兼容声明 | 不适用 | POC 阶段不发布支持声明；未测版本一律 `NOT TESTED` |

**GO 的含义**：M1 不再新增 POC 功能，只允许修复缺陷、清理测试钩子和补证据。任何“顺手加一个能力”的需求进入下一阶段重新排期，不在 M1 里继续堆。

## 2. 已完成能力

### 2.1 宿主与 Bridge

- C# / .NET Framework 4.8 x64 Add-on 在 CDR 2024 加载。
- WPF Docker + WebView2 本地 UI。
- 受控 JS ↔ C# Bridge：会话、命令白名单、schema、来源校验、超时与结构化错误。
- `host-UI-STA` COM 调度：队列串行、30 秒超时、`HOST_BUSY` / `HOST_TIMEOUT`。
- 文档快照：版本、文档、页面/图层、选区、单位；`ActiveDocument` 回退与短重试。
- 创建/修改矩形、SelectionChange 订阅与退订、命令组一次撤销、120 秒操作锁与强制解锁。

### 2.2 文本批量切片

| 命令 | 结果 |
|---|---|
| `font.list` | Windows 系统字体 2693 个家族，约 8 秒，5 分钟缓存 |
| `text.list` | 单文本 `total=1/returned=1`；`1_1.cdr` 页面 314 文本、显示 200、`truncated=true` |
| `text.replaceFont` | `TEST` → `283-上首舞狮体`，CDR 字体框同步，一次 `Ctrl+Z` 恢复 |
| `text.fitSize` | `20×10 mm` + `padding=1 mm`，24 pt → 12.422 pt；宿主按 `document.Unit` 换算 |
| `text.setFillColor` | `#1E88E5`，CDR 状态栏 `R:30 G:136 B:229`，一次 `Ctrl+Z` 恢复 |

### 2.3 异常与生命周期

- WebView2 初始化失败：显示错误原因、日志路径和“重试 WebView2”；重试由 `DockerEntry` 重建整个 `PocControl`/WebView2。
- Docker 受控关闭：面板内 WPF“关闭” → `ShutdownRequested` → 释放 WebView2/Bridge → 显示“已关闭 / 重新打开面板”。
- Docker 重开：重建 `PocControl` 与 WebView2，Bridge 恢复，快照与创建矩形可用；连续两轮 PASS。
- 宿主 chrome `X` 不触发插件 Dispose，按 Corel 宿主生命周期行为保留。

## 3. 证据索引

| 证据 | 路径 |
|---|---|
| M1 总状态 | `docs/archive/m1/STATUS.md` |
| 真实宿主验证全文 | `docs/archive/m1/evidence/host-poc-validation-20261119.md` |
| 生命周期关闭态 | `docs/archive/m1/evidence/host-poc-lifecycle-closed-20261120.png` |
| 生命周期重开态 | `docs/archive/m1/evidence/host-poc-lifecycle-reopened-20261120.png` |
| WebView2 失败面板 | `docs/archive/m1/evidence/host-poc-webview2-init-failure-20261120b.png` |
| WebView2 重试成功 | `docs/archive/m1/evidence/host-poc-webview2-retry-success-20261120f.png` |
| 文本拟合 mm 复测 | `docs/archive/m1/evidence/host-poc-text-fit-mm-20261119.png` |
| 批量写超限 | `docs/archive/m1/evidence/host-poc-limit-exceeded-20261119.png` |
| 生命周期日志 | `docs/archive/m1/evidence/cdr2024-poc-m1-lifecycle-20261120.log` |
| WebView2 重试日志 | `docs/archive/m1/evidence/cdr2024-poc-m1-webview2-retry-20261120.log` |

## 4. 已知限制与处置

| 限制 | 影响 | 处置 | 归属 |
|---|---|---|---|
| 宿主 chrome `X` 不触发插件 Dispose | 无法用宿主标题栏 `X` 释放 WebView2 | 使用面板内“关闭”；宿主 `X` 行为保留 | 已接受 |
| 外部 `Ctrl+Z` 后 UI 不自动重读 | 文本列表可能显示旧值 | 用户手动“读取文本”；后续可评估事件监听 | M2 |
| `Ctrl+Y` 在 CDR 2024 不可靠 | 重做路径不一致 | UI 提示 `Ctrl+Shift+Z`；不依赖 `Ctrl+Y` | 已接受 |
| CDR 自动备份/损坏位图模态框阻塞输入 | 测试或操作期间面板无响应 | 测试前明确取消/忽略；写入测试前置清单 | 发布前硬化 |
| CU 单次 click 不触发 HTML `button` | 自动化鼠标点击不稳定 | 双击或键盘 Enter；发布前真实鼠标复测 | 发布前硬化 |
| 页面级批量写操作 >200 严格拒绝 | 大选区需用户分批 | 保持 `LIMIT_EXCEEDED`；不自动分批 | 已接受 / 后续显式批次工具 |
| COM 仍在宿主 UI STA | 模态框可能阻塞 UI 线程 | POC 可接受；生产评估独立 helper 进程 | 生产化 |
| POC 失败注入钩子 | 正式包保留人工失败入口 | 发布前移除 `simulate-webview-failure.once` 及相关代码 | 发布前硬化 |
| POC 测试页与调试入口 | 不应进入正式包 | 发布前从安装清单排除或移除 | 发布前硬化 |

## 5. 后续门禁

### 5.1 发布前硬化

入口：确定发布目标、版本号和安装形态。
执行：`docs/archive/m1/RELEASE_HARDENING_CHECKLIST.md`。
出口：所有阻塞项 PASS，或形成用户接受的书面风险；发布文件有 SHA-256 和已知问题清单。

### 5.2 CDR 2025 / 2026 隔离冒烟

入口：用户明确批准；CDR 2024 已保存并关闭；2024 工作区/注册配置已备份；2026 主桌面实例不受影响。
执行：`docs/archive/m1/CDR_VERSION_SMOKE_CHECKLIST.md`。
出口：每版本单独记录 build、日志、截图和结果；不得把冒烟写成兼容认证。CDR 2026 若卡死，只做最小取证并停止，不转成深度取证。

### 5.3 M2 / 共享契约

- Bridge schema 与 C# DTO fixture 对齐。
- 能力检测、降级、未知字段、向后兼容。
- PS / Illustrator CEP POC 按既有路线另行排期，不混入本轮 CDR 结论。

## 6. 评审记录

| 项 | 记录 |
|---|---|
| 评审日期 | 2026-11-20 |
| 评审对象 | M1 P0 CDR 2024 垂直切片 |
| 评审结论 | GO（用户已确认关闭 M1） |
| 关闭日期 | 2026-11-20 |
| 关闭条件 | 用户确认本评审；自 2026-11-20 起 M1 代码冻结，仅允许缺陷修复与测试钩子清理 |
| 不包含 | 安装包发布、代码签名、自动更新、CDR 2025/2026 兼容声明、PS/AI POC |
