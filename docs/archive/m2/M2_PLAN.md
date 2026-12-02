# M2 共享契约与 Adobe 最小面板 · 计划

日期：2026-11-20  
状态：`CONDITIONAL PASS`（M2-A～D 已完成；门禁汇总见 `M2_EXIT_GATE.md`）  
前置：`0.1.0` 内部技术预览已收口；M1 代码冻结，M2 只新增契约与最小面板，不回改 M1 行为。

## 1. 目标

把 M1 已验证的 CDR Bridge 命令反推为可复用契约，并让 Photoshop 2026 / Illustrator 2026 的最小 CEP 面板共用同一套请求、响应、能力和错误模型。

M2 的完成标准不是“三个宿主都能跑”，而是：

- 同一份契约可以描述 CDR 2024 已实现命令，以及 PS/AI 计划中的最小命令。
- TypeScript 类型、C# DTO 和 fixture 三者对齐。
- 能力缺失、未知字段、错误码、超时和取消有统一语义。
- PS/AI 面板能加载、通信、读取文档/图层最小信息；不以 mock 代替真实宿主。
- 未验证宿主保持 `NOT TESTED`，不写兼容声明。

## 2. 范围

### 纳入

- Bridge v1 契约冻结：envelope、命令、payload、结果、错误码、事件、限制。
- 从契约生成/维护 TypeScript 类型；C# DTO fixture 对齐。
- 能力模型：`bridge.hello` 返回 capabilities；UI 对 `UNSUPPORTED_CAPABILITY` 降级或隐藏。
- 错误模型：`INVALID_ARGUMENT`、`NO_DOCUMENT`、`NO_SELECTION`、`LIMIT_EXCEEDED`、`PARTIAL_COMMIT`、`SESSION_MISMATCH` 等。
- PS 2026 / AI 2026 最小 CEP 面板：加载、CSInterface、ExtendScript 握手、文档/图层读取。
- 契约校验脚本与 fixture 回归。

### 不纳入

- 账号、设备、License、Entitlement（M3）。
- AI Provider、额度、订单、Worker、自动更新（M4）。
- CDR 2025/2026 兼容声明。
- 完整业务 UI；M2 的 Adobe 面板只做最小可验证闭环。
- 为统一大小写而破坏 0.1.0 的契约变更；破坏性变更另开 v2。

## 3. 当前契约事实

M1 现有返回结构不是完全统一：

| 命令 | 当前结果大小写 | 说明 |
|---|---|---|
| `bridge.hello`、`host.ping`、`events.*` | camelCase | `BridgeRouter` 匿名对象/字典 |
| `host.getSnapshot`、`host.createRectangle`、`host.modifySelection` | PascalCase | `HostSnapshot` / `ShapeSnapshot` 直接序列化 |
| `font.list`、`text.list`、`text.replaceFont`、`text.fitSize`、`text.setFillColor` | camelCase | `TextJson` 显式映射 |

M2 决定：**v1 契约先按现状冻结，不强行改 0.1.0 行为**；需要统一 camelCase 时另开 v2，并提供兼容层。当前契约用 `legacyCasing` 标注。

## 4. 工作流

| 阶段 | 内容 | 出口 |
|---|---|---|
| M2-A 契约冻结 | `contracts/bridge.v1.json`、`bridge.v1.ts`、fixture、校验脚本 | `node contracts/validate.mjs` PASS |
| M2-B C# 对齐 | 用 fixture 对照 `BridgeRouter` / `TextJson` / `HostSnapshot` | 差异清单关闭或有明确豁免 |
| M2-C 能力与错误 | 能力缺失、未知字段、错误码、超时/取消统一 | fixture + UI 降级验证 |
| M2-D Adobe 最小面板 | PS/AI CEP 加载、握手、文档/图层读取 | 每个宿主独立证据；失败即停 |
| M2-E 门禁 | 契约、C#、TS、Adobe 证据汇总 | M2 评审 |

## 5. 验收条件

- `contracts/bridge.v1.json` 的命令集合与 `BridgeRouter` 白名单一致。
- `bridge.hello` capabilities 与 `BridgeRouter` 返回一致。
- 所有 fixture 通过 `contracts/validate.mjs`；错误码在契约中登记。
- TypeScript 类型覆盖 v1 全部命令和结果；`tsc --noEmit` 可执行（若本机有 TypeScript）。
- C# fixture 对齐报告列出每个字段的来源和大小写差异；不允许“看起来一样”。
- PS/AI 面板已在真实宿主验证最小快照；未测宿主或未测命令保持 `NOT TESTED`，不以 mock 代替。AI 选区读取为 `PARTIAL`，不得写成 PASS。

## 6. 风险与约束

- **大小写不一致**：v1 冻结现状；v2 再统一。任何统一都要有兼容层和回归证据。
- **Adobe 宿主**：PS/AI 启动和 CEP 安装可能影响用户主桌面；必须先取得明确批准，并按隔离清单执行。
- **能力伪造**：UI 不得在 `UNSUPPORTED_CAPABILITY` 时假装成功。
- **契约漂移**：C# 与 TS 任一侧改动都必须同步 fixture 和校验脚本。

## 7. 2026-11-20 进展

### 7.1 契约与能力

- `contracts/bridge.v1.json`：12 命令、10 capabilities、23 错误码、2 事件；`bridge.hello` 的 `host` 已从 CDR 单值 const 放宽为三值枚举：`CorelDRAW 2024` / `Adobe Photoshop 2026` / `Adobe Illustrator 2026`。
- `contracts/bridge.v1.ts`：新增 `HostName` 联合类型，`HelloResult.host` 改为 `HostName`。
- `contracts/fixtures/`：28 个 fixture；新增 `hello-adobe.response.json`（PS 2026 `27.9.1.1`，capabilities 仅 `host.getSnapshot`）与 `unsupported.response.json`。
- `contracts/validate.mjs`：manifest 驱动；校验命令白名单、capabilities、错误码、envelope、payload 必填、结果形状、参数约束；最新结果 `PASS: 12 commands, 28 fixtures, 23 error codes`。
- `Bridge/CapabilityTable.cs`：服务端能力表，`Cdr2024()` 默认启用 10 个能力；`BridgeRouter` 用该表生成 `bridge.hello.capabilities`，已知但禁用命令返回 `UNSUPPORTED_CAPABILITY`，未知命令仍走 `COMMAND_NOT_ALLOWED`。
- 诊断变量 `DESIGNSTUDIO_DISABLED_CAPABILITIES` 只能移除能力；测试符号 `DESIGNSTUDIO_M2_DEGRADE_CREATE` 用于真实宿主降级验证。

### 7.2 CDR 真实宿主

- 正常路径：M2 Debug 构建部署到 CDR 2024 `25.0.0.230`，Bridge 连接，快照读取，创建矩形 `50.8×25.4 mm` 成功；截图 `docs/archive/m2/evidence/host-m2-capabilities-normal-20261120.png`。
- 降级路径：`DESIGNSTUDIO_M2_DEGRADE_CREATE` 构建省略 `host.createRectangle`，面板显示“当前宿主缺少能力：host.createRectangle。相关入口已禁用”，创建按钮禁用；截图 `docs/archive/m2/evidence/host-m2-capability-notice-20261120.png`、`host-m2-capability-disabled-20261120.png`。
- 验证后已用 `0.1.0` 便携包恢复真实 Addons；manifest `version=0.1.0`，13 项，目录 14 文件，发布 ZIP 哈希未变。证据 `docs/archive/m2/evidence/host-capability-table-20261120.txt`。
- `contracts/test-ui-capabilities.mjs`：10 个 UI 绑定与 10 个 capabilities 静态校验 PASS。
- `contracts/test-ui-behavior.mjs`：用 vm + 假 DOM 模拟宿主只返回 3 个能力，验证缺失入口禁用、`capabilityNotice` 显示、点击后预检拒绝且命令未发往 Bridge；PASS。

### 7.3 Adobe CEP 最小面板

- 源码目录 `src/DesignStudio.AdobeCep`：`CSXS/manifest.xml`、`js/CSInterface.js`、`js/app.js`、`jsx/DesignStudioBridge.jsx`、`index.html`、`styles.css`、`README.md`。
- manifest：`ExtensionBundleId=com.designstudio.cep`、`Extension Id=com.designstudio.cep.panel`、`MainPath=./index.html`、`ScriptPath=./jsx/DesignStudioBridge.jsx`、`Host=PHSP/PHXS/ILST [20.0,99.0]`、`RequiredRuntime CSXS 12.0`、`Menu=DESIGN STUDIO M2`。
- 面板只依赖本地资源；`js/app.js` 无 Node、文件、网络能力；capabilities 绑定只有 `host.getSnapshot`；`bridge.hello` 通过 JSX `DesignStudioBridge.getHostInfo()` 生成；`host.ping` 在面板本地处理。
- `jsx/DesignStudioBridge.jsx` 为受控 ES3 Bridge：不依赖 ExtendScript 原生 JSON（PS 真实宿主会报 `EvalScript error`），改为受控字符串字段解析与手工组包；不接受任意 JSX 字符串。
- `scripts/Install-AdobeCepPoc.ps1`：安装到 `%APPDATA%\Adobe\CEP\extensions\com.designstudio.cep`，拒绝覆盖非自有目录，写 `.designstudio-cep-owned`，设置 `HKCU:\Software\Adobe\CSXS.12\PlayerDebugMode=1`；`-Uninstall` 只删自有目录。
- `contracts/test-adobe-cep.mjs`：manifest 宿主、CSXS 12、MainPath/ScriptPath、capabilities、受控 JSX、无远程 URL、无 Node `require`、无 `JSON.parse/stringify`、无 `eval`；PASS `7 files, manifest hosts PHSP/PHXS/ILST, capability host.getSnapshot`。
- 已安装扩展：6 文件、约 24 KB；JSX SHA-256 `9E4417130B2959B84BB1D58B2DA7CFA55C48E44C38E538B1BCA17B039A06BDBD`；manifest SHA-256 `16509F09498B652C86058AEE930BD66CF80D0160F3FA6A5B232DA13935AD67F9`。

### 7.4 PS 2026 真实宿主

- PS 2026 `27.9.1.1`，CEP 引擎 12.0.0；面板可加载并显示 `CEP 已连接`。
- 无文档：宿主 `Adobe Photoshop 2026`、版本 `27.9.1`、无活动文档、capabilities `host.getSnapshot`。
- 默认文档：`未标题-1`、`Canvas / 背景`、`0 个对象`、`px`；无 `ReadError`。
- 画布 Ctrl+A 后刷新：`1 个对象`；日志 `host.getSnapshot doc=未标题-1 page=Canvas layer=背景 selection=1`，无新 `ReadError`。
- 证据：`docs/archive/m2/evidence/host-adobe-ps-panel-20261120.png`（301312 bytes）。
- 修复记录：首次打开面板出现 `EVAL_SCRIPT_ERROR: EvalScript error`，根因是 ExtendScript 无原生 JSON；改为手工 JSON 后重启 PS 成功。

### 7.5 AI 2026 真实宿主

- AI 2026 `30.0.0`，自有 CEP 引擎 12.1.0；无文档时 `窗口 > 扩展功能` 子菜单为空，创建 A4 后出现 `DESIGN STUDIO M2`。
- 面板握手成功：`CEP 已连接`、宿主 `Adobe Illustrator 2026`、版本 `30.0.0`、文档 `未标题-1`、页面/图层 `画板1 / 图层1`、单位 `mm`。
- 未保存文档不再伪造路径：最终 JSX 用 `doc.fullName.exists === true` 判定已保存；未保存文档 `FileName=null`。修复后日志只剩 `host.getSnapshot doc=未标题-1 page=画板1 layer=图层1 selection=0`，不再出现 `file=C:\Windows\System32\未标题-1`。
- 在画板创建矩形并 Ctrl+A 后，面板选区仍显示 `0 个对象`；这是 Illustrator 在 CEP 面板获得焦点时 `doc.selection` 为空的行为，矩形在画布上仍处于选中态。该项不阻塞“文档/页面/图层/单位”最小快照验收，但 AI 选区读取保持 `PARTIAL`，不作为兼容承诺。
- 证据：`docs/archive/m2/evidence/host-adobe-ai-panel-20261120.png`（193033 bytes）；文字记录 `docs/archive/m2/evidence/host-adobe-ai-20261120.txt`。

### 7.6 门禁未关闭项

- M2-E 已汇总为 `CONDITIONAL PASS`；本机无 `tsc`，`tsc --noEmit` 未执行，TypeScript 仅做 Node 类型剥离语法检查。
- Adobe 侧 `ProcessId` 固定 `0`（ExtendScript 无可靠 PID），合同只要求 integer；PS/AI 版本号按宿主字段记录。
- 未重建 `0.1.0` 发布包；M2 构建输出仅用于临时宿主验证，发布 ZIP 保持原哈希。

## 8. M2-E 门禁结果

- 门禁汇总：`docs/archive/m2/M2_EXIT_GATE.md`；证据：`docs/archive/m2/evidence/m2-gate-20261120.txt`。
- 判定：`CONDITIONAL PASS`。契约、C# 构建、CDR 能力门禁、Adobe 最小面板均可作为 M3 基线。
- 未关闭：本机无 `tsc`，`tsc --noEmit` 为 `BLOCKED`；AI 选区为 `PARTIAL`；Adobe 仅实现 `host.getSnapshot`；CDR 2025/2026 未测试。
- `0.1.0` ZIP 哈希 `2A6B4F9D721A391CB5385EC8F61CAFF9648D1A670ED9015AA58DD8EF2CFB9C74` 未变；真实 CDR Addons 已恢复 0.1.0。
