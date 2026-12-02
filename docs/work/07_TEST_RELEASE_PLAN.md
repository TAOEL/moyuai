# 07｜POC、测试与发布计划（TEST_PLAN / RELEASE_PLAN）

> **2026-11-21 更新：离线授权已退役。** 所有 CDR 业务命令必须联网并完成在线 License 校验。本文涉及 OfflineGrant、离线宽限或离线 allowlist 的内容为历史设计记录；当前口径见 `docs/archive/m3/M3_C_ONLINE_ONLY_AUTHORIZATION.md`。


## 测试原则

- 真实宿主测试是兼容声明的唯一依据，mock、单元测试和静态检查不能替代宿主验收。
- 机器“已安装”不等于“已测试”；每项结论必须绑定 build、OS、架构、用例、结果和证据。
- 未执行项写 `NOT TESTED` 或 `BLOCKED`，不得写 `PASS`；失败的旧能力不得靠隐藏错误伪装成功。
- 开发基线、冒烟版本、目标待测版本分开管理，详见 `03_TECH_STACK_COMPATIBILITY.md`。

## 当前环境记录

以下为 2026-11-19 对当前 Windows 开发机的只读登记；“状态”只表示 POC 前的事实，不是兼容认证。

| 项目 | 实际版本 / 路径 | 当前角色 | 状态 |
|---|---|---|---|
| Windows | Windows 11 专业版，10.0.26300，64 位 | 当前开发 OS | 已安装，未做系统兼容认证 |
| CorelDRAW 2024 | 25.0.0.230，`C:\Program Files\Corel\CorelDRAW Graphics Suite\25\` | 唯一开发 / 调试宿主 | 已安装；M0 主链路 PASS；M1 P0 主链路 PASS；M1 文本切片五命令 PASS，见 `m1/STATUS.md` |
| CorelDRAW 2025 | 26.2，`C:\Program Files\Corel\CorelDRAW Graphics Suite\26\` | 本机冒烟候选 | 已安装，不可抢占 2024 调试链路 |
| CorelDRAW 2026 | 27.0.0.121，`C:\Program Files\Corel\CorelDRAW Graphics Suite\27\` | 本机冒烟候选 | 已安装，未测试 |
| CorelDRAW 2020 | 未安装 | 远期 Target | NOT TESTED / NOT INSTALLED |
| Photoshop 2026 | 27.9.1.1，`C:\Program Files\Adobe\Adobe Photoshop 2026` | CEP 开发基线 | 已安装，POC 未开始 |
| Illustrator 2026 | 30.0，`C:\Program Files\Adobe\Adobe Illustrator 2026` | CEP 开发基线 | 已安装，POC 未开始 |
| .NET Framework | 4.8.10008，Release 534296 | CDR 运行时 | 已安装；net48 无界面加载与 CDR 2024 内加载均通过 |
| WebView2 Runtime | 157.0.4341.60 | CDR UI 运行时 | 已安装；CDR 2024 内嵌入与本地 UI 已验证 |
| Windows 10 22H2 | 无 | 外部测试目标 | NOT TESTED |
| macOS Intel / Apple Silicon | 无 | Adobe 外部测试目标 | NOT TESTED |

补充规则：

- Photoshop 最低版本不能沿用原 UXP 22.0 候选；必须在 PS 2026 CEP POC 后另行定义。
- CorelDRAW 2025 / 2026 的安装与注册必须与 2024 隔离；任何测试不得改写 2024 的调试配置或文件关联。
- 本机版本发生变化时，先更新本表，再重跑对应 POC。

## M0：宿主技术 POC

### CorelDRAW 2024（优先）

环境：CDR 2024 25.0.0.230、当前 Windows 11 x64、.NET Framework 4.8、WebView2 Evergreen 157.x。

当前执行状态（2026-11-19 16:05）：net48/x64 构建与无界面 Bridge 测试通过；CDR 2024 真实宿主已在虚拟桌面完成 Docker 显示、WebView2 本地 UI、Bridge 往返、文档/选区读取、矩形创建与修改、SelectionChange、Close 和文档重开，主链路 **PASS**。Docker 关闭/重开、UI 独立退订、WebView2 初始化失败恢复当时为 `NOT TESTED`；截至 2026-11-20 均已补测 PASS（见下方状态段）。证据与限制见 `m0/STATUS.md`、`m1/STATUS.md` 与 `m1/evidence/host-poc-validation-20261119.md`。

M1 P0 执行状态（2026-11-19 17:45）：WebView2 安全基线、host-UI-STA COM 串行调度、命令组/单位还原/RCW、首快照回退、操作锁与强制解锁已落地；CDR 2024 真实宿主完成快照、创建、修改、SelectionChange 订阅/退订、外部导航阻断、外部资源 403、Geolocation 拒绝、120 秒自动解锁、强制解锁与命令组一次撤销回归，主链路 **PASS**。关键修复是 UI 改为读取 PascalCase 字段，并确认 Add-on `IVGApplication` 必须运行在宿主 UI STA。Docker 真正 Dispose/WebView2 重建当时为 **PARTIAL**，2026-11-20 已由面板内受控关闭/重开补测为 **PASS**（见下方 10:40 状态）；WebView2 初始化失败恢复当时为 `NOT TESTED`，后已补测 PASS。证据见 `m1/STATUS.md` 与 `m1/evidence/host-poc-validation-20261119.md`。

M1 文本切片执行状态（2026-11-19 19:35，20:15 更新）：`font.list`、`text.list`、`text.replaceFont`、`text.fitSize`、`text.setFillColor` 五命令在 CDR 2024 `25.0.0.230` 真实宿主 **PASS**。字体枚举 2693 个家族约 8 秒；`1_1.cdr` 页面读取 314 个文本候选并截断到 200；单文本 `FITTEST` 完成 `20×10 mm`、`padding=1 mm` 的字号拟合（24 pt → 12.422 pt）与 `#1E88E5` 改色回读。拟合宽/高/内边距已统一为 mm 输入，宿主按 `document.Unit` 自动换算；实测文档标尺显示毫米但内部 `document.Unit=cdrInch`，换算仍正确。`1_1.cdr` 全选 321 对象、314 文本执行批量改色，返回 `LIMIT_EXCEEDED` 且页面未被修改，确认严格拒绝策略；字体替换、字号拟合、改色均验证一次 `Ctrl+Z` 整体撤销。证据见 `m1/evidence/host-poc-validation-20261119.md` 第 7 节、`host-poc-text-fit-mm-20261119.png`、`host-poc-limit-exceeded-20261119.png`、`host-poc-undo-fit-20261119.png` 与 `host-poc-undo-color-20261119.png`。WebView2 异常恢复已在 2026-11-20 补测：注入一次性失败标记后显示错误与“重试 WebView2”，点击重试后 UI 与 Bridge 恢复；重试改为由 `DockerEntry` 重建整个 `PocControl`/WebView2，重试后键盘刷新返回快照、键盘创建返回 `1 个对象 · #4`。CU 虚拟桌面鼠标点击 HTML `button` 在重试后仍不稳定，需真实鼠标复测；证据 `host-poc-webview2-init-failure-20261120b.png` / `host-poc-webview2-retry-success-20261120f.png`。

M1 WebView2 重试定因（2026-11-20 10:20）：① CDR 自动备份恢复与损坏位图读取的模态对话框会阻塞面板全部输入，测试前必须取消；② 页面启动 `run(hello)` 会先禁用全部按钮，已改为直接 `hello()` 并先 `setBusy(false)`；③ CU 单次点击不触发 HTML `button` 的 click，双击或键盘 `Enter` 才能触发；④ 原地重建 WebView2 后按钮鼠标命中异常，已改为重建整个 `PocControl`。上述均已在 CDR 2024 真实宿主验证，详见 `m1/evidence/host-poc-validation-20261119.md` 第 7.7 节。

M1 Docker 生命周期执行状态（2026-11-20 10:40）：面板内自绘“关闭” + `ShutdownRequested` 已落地并在 CDR 2024 真实宿主连续两轮 **PASS**。关闭时释放 WebView2/Bridge，显示“已关闭 / 重新打开面板”；重开重建 `PocControl`/WebView2，Bridge 恢复，快照与创建矩形均成功。日志关键行 `Panel shutdown requested; WebView2 disposed`、`Panel reopened; new PocControl and WebView2 host created`；证据 `host-poc-lifecycle-closed-20261120.png` / `host-poc-lifecycle-reopened-20261120.png`，详见 `m1/evidence/host-poc-validation-20261119.md` 第 7.8 节。宿主 chrome `X` 仍不触发插件 Dispose，按宿主行为保留。

M1 退出门评审（2026-11-20）：用户已确认关闭 M1，评审结论 **GO（POC 阶段）**，不构成发布或兼容声明。评审、已知限制与后续门禁见 `m1/M1_EXIT_REVIEW.md`。发布前硬化拆到 `m1/RELEASE_HARDENING_CHECKLIST.md`，状态 `ACCEPTED`，发布目标 `0.1.0` / 便携部署包 ZIP；CDR 2025/2026 隔离冒烟拆到 `m1/CDR_VERSION_SMOKE_CHECKLIST.md`，状态 `PLANNED / NOT EXECUTED`，需用户明确批准后执行。自 2026-11-20 起 M1 代码冻结，只允许缺陷修复与测试钩子清理。

发布候选构建状态（2026-11-20 12:00）：`0.1.0` 便携部署包已生成 `artifacts/releases/DesignStudio-0.1.0-portable.zip`，SHA-256 `2a6b4f9d721a391cb5385ec8f61caff9648d1a670ed9015aa58dd8ef2cfb9c74`，载荷 12 个文件。临时目录干净安装/卸载 PASS；真实 `Program Files` 通过 `Install.cmd` / `Uninstall.cmd` 覆盖安装、卸载、重装 PASS，安装目录无 workspace 备份、无 PDB、无 `security-resource-test.*`；CDR 2024 `25.0.0.230` 重启后 `窗口 > 泊坞窗 > DESIGN STUDIO 0.1.0` 可见，Bridge 已连接，创建矩形 `50.8 × 25.4 mm` PASS。新增缺陷修复：为 Docker 根控件设置 `MinWidth=320 / MinHeight=480`，解决宿主恢复布局时面板只剩标题条；安装器在覆盖前清空 `UI`/`runtimes`，防止旧测试页残留；程序集产品名/公司名统一为 `DESIGN STUDIO`；便携 PS1 改为 UTF-8 BOM，CMD 入口消息改 ASCII，避免 Windows PowerShell 5.1 解析中文时乱码。证据见 `m1/evidence/host-0.1.0-panel-final-20261120.png`、`host-0.1.0-panel-20261120.png`。

安全回归状态（2026-11-20 12:20）：RH-32/RH-33 PASS。真实宿主临时放入独立测试页，外部图片探针产生 `Blocked external resource`，外部导航产生 `Blocked navigation`，页面停留原页；证据 `m1/evidence/security-regression-0.1.0-20261120.png`、`m1/evidence/security-regression-20261120.log`。测试后已用 0.1.0 便携包重新安装恢复，真实目录无测试页，发布 ZIP 哈希未变。

发布风险接受（2026-11-20）：用户选择方案 A，接受 RH-09/RH-10（真实鼠标人工验收未执行）与 RH-38（`PARTIAL_COMMIT` 未自然触发）为 `0.1.0` 内部技术预览已知风险。风险范围、发布约束和撤回条件见 `m1/RISK_ACCEPTANCE_0.1.0.md`。发布阻塞已清零，`0.1.0` 便携包可作为内部技术预览交付；不对外商业分发，不声明 CDR 2025/2026 或兼容认证。


验收：

1. C# 插件在 CDR 2024 中加载成功。
2. WPF Docker 可显示、隐藏、关闭和重开，不留下不可恢复的宿主状态（CDR 2024 已 PASS：面板内受控关闭/重开两轮）。
3. WebView2 正常嵌入并加载本地 UI；用户数据目录可写且不位于受保护安装目录。
4. JS → C#、C# → JS 双向通信成功，schema、消息上限、超时和错误响应生效。
5. 获取活动文档和选区；无文档 / 无选区返回明确错误。
6. 创建矩形、读取属性、修改尺寸。
7. 至少一种宿主事件监听；退订后不再触发。
8. 文档切换、关闭和插件重载无崩溃、无悬空引用。
9. WebView2 初始化失败时，宿主可恢复或给出安全错误，不破坏文档（CDR 2024 已 PASS：错误面板 + 重建式重试 + 键盘闭环）。
10. 依赖检测与缺失引导正常。
11. 记录插件加载、面板打开、Bridge 往返、内存增量基线，供后续回归比较。

### Photoshop 2026 CEP

架构：CEP Panel → CSInterface → 固定命令 / 白名单参数 → ExtendScript/JSX Adapter → DOM，必要时 ActionManager。

验收：

1. CEP Panel 在 PS 2026 中加载、显示、关闭、重开。
2. `manifest.xml` 的 Host 范围、面板入口与版本信息实际生效。
3. CSInterface ↔ ExtendScript 双向通信成功；消息与错误可追踪。
4. 获取活动文档、活动图层与基础文档信息。
5. 完成至少一种安全写入：创建图层 / 文本或修改一个基础属性。
6. DOM 不覆盖的操作有明确 ActionManager 回退路径与失败错误。
7. `evalScript` 只执行固定命令和校验参数，拒绝任意脚本输入。
8. 至少一种文档事件监听或受控事件桥可用；文档切换 / 关闭后正确解绑。
9. 无文档、无图层、锁定图层、大文档等异常路径不导致面板或宿主崩溃。
10. 面板重载、ExtendScript 异常、网络失败后能恢复。
11. 记录 CEP / CSInterface / Chromium / Node 实际运行时信息，不靠版本名称猜测。

### Illustrator 2026 CEP

验收：

1. CEP Panel 在 Illustrator 2026 中加载、显示、关闭、重开。
2. `manifest.xml` Host 配置正确，CSInterface ↔ ExtendScript 通信成功。
3. 获取活动文档与至少一种页面 / 对象信息。
4. 完成一种安全写入并通过 Undo 回退。
5. ExtendScript 异常被转换为明确错误，不冻结面板。
6. 文档切换 / 关闭、面板重载后无悬空引用。
7. 记录 CEP / Chromium / Node 运行时和实际加载路径。

## M1 / M2：插件与共享契约测试

- 协议 schema、请求大小、来源、权限、超时、取消和错误码测试。
- CDR Host Adapter / Dispatcher 单元测试与真实宿主集成测试。
- Photoshop / Illustrator ExtendScript 固定命令测试、ES3 兼容检查、异常路径测试。
- 无文档、无选区、锁定对象、空文档、大文档、批量操作、文档关闭、插件重载。
- TypeScript contract 与 C# DTO 的 fixture 对齐测试；Bridge 向后兼容与未知字段处理。
- 能力检测返回 `UNSUPPORTED_CAPABILITY` 时，UI 必须降级或隐藏入口，不伪造成功。

## M3：平台（P0）

覆盖：注册 / 登录、Access / Refresh Token、设备绑定 / 解绑、License 激活 / 刷新 / 撤销、Entitlement、Admin 权限、网络中断与离线宽限。

M3-A 当前状态（2026-11-20）：Cloud API v1 契约已按 7 项正式决策更新，并经 C1-8 双凭证修订；`contracts/cloud.v1.json` 当前覆盖 20 operations / 19 paths / 34 schemas / 28 error codes / 19 fixtures，`contracts/offline-grant.v1.json` 固定独立 `aud` / `tokenUse` / 19 claims，`contracts/validate-cloud.mjs` 与 `contracts/validate-offline-grant.mjs` 均 PASS。在线 LicenseToken 使用短期 `exp`；离线授权使用独立 OfflineGrant，不再依赖 LicenseToken 的 7 天有效期。契约边界与决策见 `m3/M3_A_PLATFORM_CONTRACT.md`、`m3/M3_C_OFFLINE_TOKEN_TTL_DECISION.md`。

M3-B 当前状态（2026-11-22）：NestJS 11 + Prisma 6 + PostgreSQL 服务端已实现 22 个操作（C3-A2 增补 releases / announcements / feedback）；首版迁移 `20261120084505_init` APPLIED，C3-A2 迁移 `20261122101641_c3_release_announcement_feedback` APPLIED。C2 后当前 `npm run build` PASS、`npm test` PASS 16/16、`npm run test:e2e` PASS 42/42（C1 20 + C2 Admin 15 + Admin 限流 3 + C3-A2 ops 5；覆盖设备上限、激活码并发原子消费、Refresh 轮换/重放、幂等冲突、凭证不可重放、RS256 LicenseToken、OfflineGrant 墓碑、审计、轮换与跨进程限流、Admin TOTP/权限矩阵/Step-up/产品策略/密钥执行/BFF Cookie+CSRF/MFA+Step-up+多实例限流、发布/公告/反馈三端点）。实现与边界见 `m3/M3_B_SERVER_IMPLEMENTATION.md`，迁移见 `m3/M3_B_MIGRATION.md`，C2 状态见 `m3/M3_C_C2_ADMIN_IMPLEMENTATION.md`，C3-A2 见 `m3/M3_C_C3_A2_OPS_MODULES.md`，验收冻结见 `m3/M3_C_C1_SECOND_BATCH_ACCEPTANCE.md`。C2 服务端范围为 CONDITIONAL PASS；Admin UI、KMS/HSM DEFERRED，生产密钥按 `m3/M3_C_DEPLOY_SECRETS_BASELINE.md` 受管文件基线；C2 key rotation execution（仅 CLI）、面板侧三模块入口、生产邮件 Provider 与生产多实例压测仍未完成。

P0 不测试自动计费、订单支付和额度账本；这些属于 P1，不能通过在 P0 里“顺手跑一下”就宣称完成。

安全与可靠性场景：

- Token 刷新轮换、撤销后旧 Token 失效、时钟偏差、服务端不可达。
- 设备 ID 冲突 / 重复注册、License Token 篡改、错误签名、密钥轮换。
- 授权失败时本地基础功能仍可用，云端功能安全禁用。
- 日志不包含密码、完整 Token、Provider Key 或原始设计内容。

## M4：AI、Worker、订单额度与更新（P1）

覆盖：订单 / 支付回调、额度预留 / 扣减 / 返还、AI Provider 超时 / 限流 / 失败、任务取消 / 重试、Worker 缺失 / 崩溃 / 升级、临时文件清理、自动更新。

并发与安全：

- 同一幂等键重复请求不重复扣费、不重复创建对象或任务。
- 并发预留不超卖、失败正确返还、账本与余额一致。
- 支付回调重放与乱序不产生重复权益。
- Worker 仅监听 loopback，会话令牌与来源校验生效，其他本机进程无法越权调用。
- 更新清单篡改、回退版本、哈希不符、DLL 被宿主占用时均安全失败并可恢复。

## 自动化与人工测试

- TypeScript：类型检查、Lint、单元测试、契约 fixture 测试。
- Cloud API：集成测试、OpenAPI 契约测试、并发与幂等测试。
- C#：Bridge 单元测试、Adapter 测试、真实 CDR 集成测试。
- ExtendScript：ES3 语法检查、固定命令测试、PS / Illustrator 真实宿主集成测试。
- Web：Playwright；不能替代 CEP / CDR 的真实宿主验收。
- 每个宿主 POC 由人工执行并保存截图 / 日志 / 版本信息；自动化结果单独记录，不混写为宿主兼容证据。

## 发布门槛

### POC 门槛

- 约定的 POC 用例真实执行，关键失败已修复或有明确降级结论。
- 记录精确宿主 build、OS、运行时和证据。
- 不对外发布兼容声明；POC 通过只代表技术路径可继续，不代表商业可用。

### P0 门槛

- P0 范围测试通过，无严重安全问题。
- CDR / PS / Illustrator 的真实宿主核心用例完成；未测版本明确标为 NOT TESTED。
- 安装、手工升级、回滚、卸载通过；授权失效不破坏文档。
- 兼容矩阵、变更日志、回滚方案、已知问题齐全。
- 发布文件生成 SHA-256 并归档；P0 不要求已具备自动更新。
- 名词、协议版本、支持版本与 `08_AI_AGENT_RULES_DECISIONS.md` 一致。

### P1 门槛

- 额度并发、订单回调幂等、AI 任务取消 / 重试、Worker 故障恢复通过。
- 自动更新完成独立验签、防降级、原子替换和回滚演练。
- 未签名安装包风险已披露；不得要求关闭 Defender / SmartScreen 或绕过企业策略。

## 证据登记模板

| 字段 | 要求 |
|---|---|
| 日期 | YYYY-MM-DD |
| 宿主 / 运行时 | 产品、精确 build、OS、架构、CEP / WebView2 / .NET 版本 |
| 用例 ID | 对应本文件验收项 |
| 结果 | PASS / FAIL / BLOCKED / NOT TESTED |
| 证据 | 截图、日志、导出文件或构建产物路径 |
| 失败处理 | 修复、降级、限制版本或撤回声明 |
| 声明影响 | 是否影响对外兼容矩阵 |

## 阶段推进

1. M0：CDR 2024 优先；PS 2026 / Illustrator 2026 CEP 最小面板。
2. M1：CDR 2024 单宿主垂直切片。
3. M2：共享契约与 Adobe 最小面板。
4. M3：账号、设备、License、Entitlement，形成 P0 试点闭环。
5. M4：订单、额度、AI、Worker、自动更新，形成 P1 增长闭环。

M2 当前状态（2026-11-20）：共享契约 v1 已冻结，`contracts/bridge.v1.json`、`bridge.v1.ts`、28 个 fixture、`contracts/validate.mjs`、`contracts/test-ui-capabilities.mjs`、`contracts/test-ui-behavior.mjs` 与 `contracts/test-adobe-cep.mjs` 已建立；校验 PASS（12 命令、28 fixture、23 错误码），CDR UI 能力绑定 PASS（10 绑定、10 能力），CDR UI 降级行为 PASS，Adobe CEP 静态校验 PASS（7 文件）。真实宿主正常与缺能力路径已在 CDR 2024 验证；PS 2026 `27.9.1.1` 与 AI 2026 `30.0.0` 已完成 CEP 加载、hello、文档/页面/图层/单位快照，PS 选区 `1 个对象`，AI 选区在面板聚焦时为 `0` 并标 `PARTIAL`。契约与 C# 的大小写差异按 v1 现状保留，v2 再统一；M2-E 门禁判定 `CONDITIONAL PASS`，未关闭项见 `m2/M2_EXIT_GATE.md`。

工期在 POC 完成后再估算，不以未经验证的时间承诺排期。