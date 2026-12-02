# DESIGN STUDIO · CDR 2025 / 2026 隔离冒烟清单

版本：1.0
日期：2026-11-20
状态：**PARTIAL / CLOSED WITH DECISION**。2026-11-22：CDR 2025 已测 VS-01～VS-11 PASS；CDR 2024 以同版自测通道复跑（最好 14/15，S6 已 PASS，文本用例被宿主启动弹窗阻断）；CDR 2026 按用户决定暂缓；**用户已决定采用“以 2025 结论为准”的方案，2024 不再追全自动**。本清单不构成兼容声明。证据见 `evidence/version-smoke/`。

## 0. 目的与边界

**目的**：只验证 POC 插件在 CDR 2025 / 2026 上能否最小加载、显示、读取和一次安全写入，为后续兼容矩阵提供事实，不扩展功能。

**不在本清单内**：

- 不新增 POC 能力，不修 2025/2026 专属功能，不做深度卡死取证。
- 不测试 CDR 2020。
- 不测试 PS / Illustrator。
- 不发布安装包、不签名、不做自动更新。
- 不把冒烟结果写成“已支持”或对外兼容声明。

**硬约束**

- CDR 2024 仍是唯一开发宿主；任何 2025/2026 测试不得改写 2024 的 Add-on、工作区、文件关联或调试配置。
- GUI 只在 pip 虚拟桌面，不操作 main；主桌面 CDR 2026 不由本任务关闭或修改，也不抢焦点。
- 每个版本独立部署目录、独立日志、独立用户数据；不得共用 2024 的目录。
- 测试文档必须是新建未保存文档；不打开、不保存用户原文件。

## 1. 启动前置（全部满足才可开始）

| ID | 前置条件 | 验收/检查 | 状态 |
|---|---|---|---|
| VS-P1 | 用户明确批准本次跨版本冒烟 | 对话记录或书面确认 | BLOCKED |
| VS-P2 | CDR 2024 已保存并完全退出 | 进程检查无 2024 实例；无未保存文档 | TODO |
| VS-P3 | 备份 2024 工作区与 Add-on 配置 | 工作区 XML、`Addons\DesignStudioPoc` 清单、注册项备份路径 | TODO |
| VS-P4 | 主桌面 CDR 2026 状态确认 | 若其运行阻止 pip 实例，暂停并由用户自行关闭或明确授权；本任务不代关 | TODO |
| VS-P5 | 版本路径与进程名核对 | 读取 26/27 安装目录、`Programs64` 可执行文件、实际 build | TODO |
| VS-P6 | 隔离部署方案 | 安装脚本支持 `-SuiteVersion 25/26/27` 或等价的独立目标目录；禁止手工覆盖 2024 | TODO |
| VS-P7 | 日志与用户数据隔离 | 每版本日志另存为 `cdr2025-poc.log` / `cdr2026-poc.log`；WebView2 用户数据不混用 | TODO |
| VS-P8 | 测试文档准备 | 新建空白文档；准备一段短文本用于只读列表；不打开用户 `.cdr` | TODO |
| VS-P9 | 回滚方案 | 记录 2025/2026 Add-on 目录与工作区原始状态；可删除新增目录并恢复 2024 | TODO |

## 2. 冒烟用例（每个版本各执行一遍）

| ID | 用例 | 通过标准 | 证据 | 2025 | 2026 |
|---|---|---|---|---|---|
| VS-01 | 启动宿主 | CDR 对应版本在 pip 启动，无 BEX64/崩溃 | 截图、进程 build | PASS（26.2.0.170） | TODO |
| VS-02 | Add-on 加载 | `DESIGN STUDIO POC` 出现在泊坞窗菜单；日志有 `DockerEntry constructed` | 截图、日志 | PASS | TODO |
| VS-03 | WPF Docker 显示 | 面板可见，无空白/错位 | 截图 | PASS | TODO |
| VS-04 | WebView2 本地 UI | 本地 UI 加载完成，Bridge 显示“已连接” | 截图、`Local UI navigation completed` | PASS | TODO |
| VS-05 | 宿主快照 | 版本、文档、页面/图层、选区、单位可读 | 截图、`host.snapshot` | PASS | TODO |
| VS-06 | 创建矩形 | 新建文档中创建并选中 1 个对象，尺寸正确 | 截图、属性栏 | PASS（`DESIGN_STUDIO_155335`） | TODO |
| VS-07 | 选区事件 | 点击对象触发 `SelectionChange`；退订后不再投递 | 日志 | PASS（注入订阅，收到 1 次事件） | TODO |
| VS-08 | 文本只读 | 新建短文本，`text.list` 返回 1 条，字段正确 | 截图、`text.list` | PASS（`#6` 美术字 / 宋体 24pt / 12 字符） | TODO |
| VS-09 | 一次安全写入 | 对新建文本执行 `text.replaceFont` 或 `text.setFillColor`，一次 `Ctrl+Z` 可恢复 | 截图、撤销前后 | PASS（字体→`291-上首简气体`，一次撤销回宋体） | TODO |
| VS-10 | 受控关闭/重开 | 关闭释放 WebView2，重开重建并恢复 Bridge/快照 | 截图、日志 | PASS（`DockerEntry unloaded` → 重建导航完成） | TODO |
| VS-11 | 退出与残留 | 关闭宿主后面板进程/WebView2 子进程退出，无残留 | 进程清单 | PASS（7 → 0） | TODO |
| VS-12 | 2024 回归 | 删除 2025/2026 Add-on 后，CDR 2024 仍能加载并读取快照 | 截图、日志 | PARTIAL（并存条件 PASS，删除后待复测） | TODO |

说明：

- VS-09 只做一次最小写入，不跑批量改色/拟合大选区；避免把跨版本冒烟变成功能测试。
- 若 VS-08 文本读取失败，停止该版本后续写入用例，保留日志，不盲目重试。
- 2026 若出现卡死，只收集：版本、时间、最后日志、进程状态、是否可复现；不做深度取证，不反复重启。

## 3. 取证与命名

每个版本建立独立子目录：

```text
docs/archive/m1/evidence/version-smoke/
  cdr2025/
    cdr2025-smoke-20261120.log
    cdr2025-01-launch.png
    cdr2025-04-bridge.png
    cdr2025-05-snapshot.png
    cdr2025-10-reopen.png
  cdr2026/
    cdr2026-smoke-20261120.log
    ...
```

日志归档前先备份/清空运行日志，避免 2024 与 2025/2026 混写。每条证据记录：日期、宿主 build、OS、运行时、用例 ID、结果、截图/日志路径。

## 4. 停止条件与回滚

**立即停止该版本测试**：

- 宿主崩溃、卡死、BEX64、无法启动。
- Add-on 加载失败且日志无明确原因。
- 打开/保存测试文档出现损坏或用户文件被改动。
- 2024 工作区、注册或启动受到任何影响。
- 主桌面 CDR 2026 被抢占焦点或被修改。

**回滚步骤**

1. 关闭对应版本宿主。
2. 删除该版本 `Addons\DesignStudioPoc`（仅删除本次新增且带所有权标记的目录）。
3. 恢复该版本工作区备份（如有改动）。
4. 重新启动 CDR 2024，执行快照 + 创建矩形 + 文本列表，确认 2024 回归 PASS。
5. 在冒烟记录中写明回滚结果，不删除失败日志。

## 5. 结果记录模板

| 字段 | 内容 |
|---|---|
| 日期 | YYYY-MM-DD |
| 宿主 | CorelDRAW 2025 / 2026，精确 build |
| OS / 架构 | Windows 11 x64 |
| 运行时 | .NET Framework 4.8、WebView2 Runtime 版本 |
| 部署目录 | 对应版本 `Addons\DesignStudioPoc` |
| 用例结果 | VS-01–VS-12 逐项 PASS / FAIL / BLOCKED |
| 关键日志 | 时间戳 + 关键行 |
| 截图 | 文件路径 |
| 结论 | 仅“冒烟通过/失败”，不写“支持” |
| 回滚 | 是否执行、2024 是否回归 PASS |

## 6. 当前状态

- CDR 2025：2026-11-22 已部署于 `26\Programs64\Addons\DesignStudioPoc`（hostBuild 26.2.0.170），VS-01～VS-11 PASS（07/08/09/10/11 通过 `selftest.flag` 注入自测与泊坞窗开关验证），VS-12 PARTIAL（并存条件已回归）；详见 `evidence/version-smoke/cdr2025/RESULT-20261122.md`。
- CDR 2026：**按用户决定暂缓（2026-11-22）**，用户在 27 实例中编辑文件占用 DLL，本任务不关闭其窗口；`27\Programs64\Addons\DesignStudioPoc` 部署与 VS-01～VS-12 全部 `NOT RUN`。
- CDR 2024 自测复跑：2026-11-22 用同一注入通道（`selftest.flag` + `host.dev*` 命令 + 结果落盘 `selftest-result.json`）在 pip 桌面跑，最好 14/15；唯一 S6 选区事件在 2025 已 PASS，在 2024 上被“外层脚本开面板时菜单模态 / 误弹创建文档对话框”打断，未稳定复现。详见 `evidence/version-smoke/cdr2024/RESULT-20261122.md`。
- 自动化：新增 `scripts/Invoke-CdrVersionSmoke.ps1`（部署→启动→等结果→判定→归档）与 `scripts/smoke/ds_panel_smoke.py`（pip 桌面驱动）；运行 `pwsh -File scripts\Invoke-CdrVersionSmoke.ps1 -SuiteVersion 25|26|27`。
- 2024 回归：2026-11-22 以“2025/2026 并存”条件完成一次 PASS（加载/授权/快照/建矩形，16 文件 sha256 与基线一致），详见 `evidence/version-smoke/cdr2024/RESULT-20261122.md`；删除 26/27 后的严格回归待 2026 测完补做。
- 已知限制：三版本共用 `cdr2024-poc.log`（以偏移切段归档，未满足 VS-P7）；2025 复用本机同一 installId，非独立用户数据隔离；虚拟桌面 GUI 对自绘菜单/面板按钮点击不稳定，后续改用注入方式验证，不再依赖人工点击。
