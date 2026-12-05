# 任务卡 ↔ Issue 盘点映射表（Issue #34 · Batch 0 只读盘点）

> 本文件由 Issue #34「Batch 0：全仓 T-/M- 任务卡盘点（只读，不改旧文档）」产出。
> 设计依据：Issue #33 评论 `7442717603` 第三节「T-/M- 任务卡与 Issue 拆分方案」。
> 盘点基线：`main` `a49a325e92cfe5ef785e62956356cbff51c648da`；工作树分支 `taoel/home-34-batch0-inventory`。
> 本次为**只读盘点**：不修改任何旧文档、不批量建 Issue、不删除历史记录。旧文档里的勾选 / PASS 只是历史状态，不代表本次复核通过。

## 0. 口径与判定规则

### 0.1 什么算「真实任务卡」

同时满足以下条件才登记为真实任务卡候选：

1. 有明确任务编号（`T-###`、`M-###`、`T4-##`、`T-<域>-##` 等）；
2. 卡面写明一句话目标 / 交付内容 / 验收口径中的至少两项；
3. 不是模板示例、验收条件编号、纯报告或纯证据记录。

### 0.2 什么登记为「非任务卡 / 证据来源」

- 验收记录、最终实施报告、整改 / 复核 / 只读核验报告、审计与边界基线、技术设计与产品定义草案；
- 模板文件与模板工程（含 `.github/ISSUE_TEMPLATE/`、`docs/templates/`）；
- 决策点中口头提及、但没有卡面与验收口径的「条件小卡」；
- 验收条件编号族（`AC-###`、`AC-##-##`）、冒烟编号（`VS-##`）、早期本地阶段编号（`C1-*`、`C3-*`、`ACT-*`）、现行治理验收编号（`G2-##`、`G3-##`）、风险编号（`RH-##`）——这些都不是可转换的任务卡。

### 0.3 状态字段约定

- **原状态（历史）**：旧文档 / 旧报告当时记录的状态，原样登记，不翻案、不转写成本次通过。
- **本次复核状态**：Batch 0 一律为「待复核」；旧勾选、旧 PASS 不作为当前完成依据。

### 0.4 批次划分（沿用 #33 评论 7442717603 第三节）

| 拟转换批次 | 覆盖范围 |
| :--- | :--- |
| Batch 1 | Harness 基线 / 治理卡 `T-001～T-104` + 迁移卡 `M-001～M-017` |
| Batch 2 | Harness 迁移执行 / 核验卡 `T-105～T-117`、`T-201～T-206` |
| Batch 3 | Harness 交接复用卡 `T-301～T-305` |
| Batch 4 | 阶段三产品卡（`T-WEB-07/08/09/10/12`、`T-ADMIN-09/10/11/12`、`T-COMM-*`、`T-CREDIT-01`、`T-MKT-*`、`T-OPS-01`、`T-QA-01`、`T-SDK-*`） |
| Batch 5 | 阶段四 `T4-*`（含更新器子卡与计费 / 权益主题） |
| Batch 6 | 早期归档遗留：Admin Refine 卡、阶段二用户网页卡 |

## 1. 可复核总数

> 统计方法：以基线 `a49a325e` 为准，用 `git -c core.quotepath=false ls-tree -r --name-only a49a325e` 枚举跟踪文件（关闭 Git 的中文路径八进制转义，避免中文文件名被漏计）；对全部跟踪 Markdown 用正则提取 `T-###` / `M-###` / `T4-##` / `T-<域>-##` 编号；JSON / TXT 作为补充来源单独检索。数字均可在本工作树复跑复核。

### 1.1 扫描文件数

| 类别 | 数量 | 说明 |
| :--- | ---: | :--- |
| Git 跟踪文件总计 | 1717 | `git -c core.quotepath=false ls-tree -r --name-only a49a325e` |
| 跟踪 Markdown（`.md`） | **353** | 主扫描范围；353 是真实跟踪 Markdown 数（含 12 个中文名文件，逐项见 §3.8） |
| 跟踪 JSON（`.json`） | 118 | 索引 / 契约 / 证据，补充检索任务编号；无中文名文件 |
| 跟踪 TXT（`.txt`） | 68 | 探针 / 日志证据，未发现任务卡定义；无中文名文件 |
| 其他跟踪文件（源码、图片、锁文件等） | 1178 | 不在编号扫描范围 |

> **口径说明（为什么不是 341）**：`npm run check:docs`（`scripts/governance/check-doc-links.mjs`）内部用 `execSync('git ls-files')` 且未关闭 `core.quotepath=false`；在 Windows + Git 默认配置下，含中文的路径会被转成 `"docs/AI\346\211..."` 这类八进制转义字符串，脚本 `readFileSync` 读不到后走 `catch { continue }` 静默跳过。因此该脚本当前基线只枚举到 **341** 个 Markdown（加入本盘点文件后为 342），这个数字是脚本编码限制造成的漏计，**不能作为全仓 Markdown 总数依据**；真实总数以本表 353 为准。本任务不修改该脚本，修复建议见 §7 第 5 条。

### 1.2 记录与去重计数

> 覆盖率：本次已全量覆盖基线 `a49a325e` 的全部 **353** 个跟踪 Markdown（含 12 个中文名文件，逐项核对见 §3.8），不存在因文件名编码被跳过的文档。复现命令：
> `git -c core.quotepath=false ls-tree -r --name-only a49a325e | Where-Object { $_ -match '\.md$' }`
>
> 编号提取范围同时包含正文与文件名 slug；同一编号在多份报告 / 证据 / 模板中重复出现时，按文件分别计记录对。

| 指标 | 数量 | 口径 |
| :--- | ---: | :--- |
| 卡片族记录对（`T-###` / `T-<域>-##` / `M-###` / `T4-##` 及子卡） | 575 | 可转换任务卡所属编号族；按「文件 × 编号」去重后逐文件累加 |
| 卡片族编号字符串级去重 | 117 | 其中 **116** 为真实任务卡候选，另 1 个 `T4-05-20` 是审计矩阵文件名 slug（`T4-05-20-global-audit.md`），非独立卡 |
| 其他编号族记录对（`AC-*` / `VS-*` / `G2-*` / `G3-*` / `RH-*` / 早期本地编号 / 运行标识） | 489 | 非任务卡编号族，登记见 §3.7 |
| 其他编号族编号字符串级去重 | 154 | 同上 |
| **记录对合计（两族）** | **1064** | — |
| **编号字符串级去重合计（两族）** | **271** | 含报告文件名 slug、子卡号段等非独立卡 |
| **去重后真实任务卡候选（合计）** | **116** | 明细见第 2 节；不含非任务卡与证据来源 |

> 加入 12 份中文名文档后，卡片族仅新增 2 条 `T4-09` 松散引用（G3-01、G3-03 报告正文），`T4-09` 本就在 116 张候选内；**本次未新增任务卡，真实卡候选仍为 116**。
>
> 说明：本版记录对 / 去重数按上述全量重扫口径给出；上一版报告中的 749 / 174 来自编码受限（漏计 12 份中文名文档）的旧扫描，已被本版数字替换，不再沿用。

### 1.3 真实卡候选分族计数

| 卡族 | 数量 | 拟转换批次 |
| :--- | ---: | :--- |
| Harness 目录重构卡 `T-001～T-305` | 39 | Batch 1 / 2 / 3 |
| 目录迁移卡 `M-001～M-017` | 17 | Batch 1 |
| Admin Refine 卡 `T-ADMIN-01～07` | 7 | Batch 6 |
| 阶段二用户网页卡 `T-WEB-01～06`、`T-ADMIN-08` | 7 | Batch 6 |
| 阶段三产品卡 | 19 | Batch 4 |
| 阶段四已执行卡 `T4-01～T4-09` | 9 | Batch 5 |
| T4-08 更新器子卡 `T4-08-01～06`（含 `02-s1`） | 7 | Batch 5 |
| 阶段四审计矩阵候选卡 `T4-10～T4-20` | 11 | Batch 5（复核后再定是否建 Issue） |
| **合计** | **116** | — |

## 2. 真实任务卡候选明细

> 「关联现有 Issue/PR」列：经 `gh issue list --state all`、`gh pr list --state all` 实际查询；「无」表示未发现能完整代表该卡的现有 Issue / PR。

### 2.1 Batch 1 — Harness 基线 / 治理卡（来源：`.spec-flow/archive/moyu-project-harness/tasks.md`）

| 原 ID | 原文件 / 锚点 | 标题 | 所属阶段 | 依赖 | 原状态（历史） | 是否真实任务卡 | 关联现有 Issue/PR | 拟转换批次 | 排除理由 / 备注 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T-001 | `.spec-flow/archive/moyu-project-harness/tasks.md` §Setup | 重新记录 Git、worktree 和当前工作区基线 | 方案 C 目录重构 · Setup | 无 | 旧勾选 [x] | 是 | 无 | Batch 1 | — |
| T-002 | 同上 §Setup | 检查备份/恢复目录、磁盘空间和工具可用性 | Setup | T-001 | 旧勾选 [x] | 是 | 无 | Batch 1 | — |
| T-003 | 同上 §Setup | 实现可重复执行的本地备份脚本 | Setup | T-002 | 旧勾选 [x] | 是 | 无 | Batch 1 | — |
| T-004 | 同上 §Setup | 实现备份校验与隔离恢复脚本 | Setup | T-003 | 旧勾选 [x] | 是 | 无 | Batch 1 | — |
| T-005 | 同上 §Setup | 用合成样本验证备份门禁与回退动作 | Setup | T-004 | 旧勾选 [x] | 是 | 无 | Batch 1 | — |
| T-006 | 同上 §Setup | 执行真实工作区快照与 Git 历史备份 | Setup | T-005 | 旧勾选 [x] | 是 | 无 | Batch 1 | — |
| T-007 | 同上 §Setup | 执行独立恢复演练并保存证据 | Setup | T-006 | 旧勾选 [x] | 是 | 无 | Batch 1 | — |
| T-008 | 同上 §Setup | 记录契约与设计令牌的迁移前基线 | Setup | T-007 | 旧勾选 [x] | 是 | 无 | Batch 1 | — |
| T-009 | 同上 §Setup | 记录 Cloud 的迁移前测试与构建基线 | Setup | T-007 | 旧勾选 [x] | 是 | 无 | Batch 1 | — |
| T-010 | 同上 §Setup | 记录用户端与管理端的迁移前基线 | Setup | T-007 | 旧勾选 [x] | 是 | 无 | Batch 1 | — |
| T-011 | 同上 §Setup | 记录 .NET、PowerShell 与隔离进程测试基线 | Setup | T-007 | 旧勾选 [x] | 是 | 无 | Batch 1 | — |
| T-101 | 同上 §Implementation | 建立三个人类/AI 入口和当前交接 | Implementation | T-008、T-009、T-010、T-011 | 旧勾选 [x] | 是 | 无 | Batch 1 | — |
| T-102 | 同上 §Implementation | 统一规则入口、文档状态和经验收件箱 | Implementation | T-101 | 旧勾选 [x] | 是 | 无 | Batch 1 | — |
| T-103 | 同上 §Implementation | 建立实体迁移清单与路径/Markdown 检查器 | Implementation | T-101 | 旧勾选 [x] | 是 | 无 | Batch 1 | — |
| T-104 | 同上 §Implementation | 建立 AI 入口与经验收件箱的秘密负向检查 | Implementation | T-102 | 旧勾选 [x] | 是 | 无 | Batch 1 | — |

### 2.2 Batch 1 — 目录迁移卡（来源：`PROJECT_MAP.md` §4；机器可读索引 `migration-map.json`；人读版 `docs/DOC-MIGRATION-MAP.md`）

| 原 ID | 原文件 / 锚点 | 标题（源 → 目标） | 所属阶段 | 依赖 | 原状态（历史） | 是否真实任务卡 | 关联现有 Issue/PR | 拟转换批次 | 排除理由 / 备注 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| M-001 | `PROJECT_MAP.md` §4；`migration-map.json` id=M-001 | `server/` → `services/cloud/` 整体移动 | 方案 C 目录重构 · 迁移批 B4 | T-103 | done（2026-12-02） | 是 | 无 | Batch 1 | — |
| M-002 | 同上；id=M-002 | `user-web/` → `apps/user-web/` 整体移动 | 迁移批 B3 | T-103 | done（2026-12-02） | 是 | 无 | Batch 1 | — |
| M-003 | 同上；id=M-003 | `admin-web/` → `apps/admin-web/` 整体移动 | 迁移批 B3 | T-103 | done（2026-12-02） | 是 | 无 | Batch 1 | — |
| M-004 | 同上；id=M-004 | `src/Moyu.Platform.Sdk/` → `packages/platform-sdk/` | 迁移批 B2 | T-103 | done（2026-12-02） | 是 | 无 | Batch 1 | — |
| M-005 | 同上；id=M-005 | `src/Moyu.AdobeCep/` → `clients/adobe-cep/` | 迁移批 B2 | T-103 | done（2026-12-02） | 是 | 无 | Batch 1 | — |
| M-006 | 同上；id=M-006 | `clients/cdr/` 保持原位（解决方案内部引用完整） | 例外 | — | keep 例外 | 是（迁移登记卡） | 无 | Batch 1 | 非代码执行任务，属路径保留决策登记 |
| M-007 | 同上；id=M-007 | `contracts/` 保持原位（跨端事实源，非 npm 包） | 例外 | — | keep 例外 | 是（迁移登记卡） | 无 | Batch 1 | 同上 |
| M-008 | 同上；id=M-008 | `tests/` 保持原位（公共 fixture） | 例外 | — | keep 例外 | 是（迁移登记卡） | 无 | Batch 1 | 同上 |
| M-009 | 同上；id=M-009 | `tools/release/` → `scripts/release/` | 迁移批 B2 | T-103 | done（2026-12-02） | 是 | 无 | Batch 1 | — |
| M-010 | 同上；id=M-010 | `demo/` → `docs/prototypes/admin/` | 迁移批 B5 | T-103 | done（2026-12-02） | 是 | 无 | Batch 1 | — |
| M-011 | 同上；id=M-011 | `刀-t4-08-verify/` → `docs/evidence/t4-08/`（只移动，不改写原始证据） | 迁移批 B5 | T-103 | done（2026-12-02） | 是 | 无 | Batch 1 | — |
| M-012 | 同上；id=M-012 | `legacy/` 明确例外，保持原位 | 例外 | — | keep 例外 | 是（迁移登记卡） | 无 | Batch 1 | 历史供体，不接活动流水线 |
| M-013 | 同上；id=M-013 | `docs/` 分类治理：155 条逐文件映射，经人工批准后搬迁 | 迁移批 B6 | T-116、T-117 | done（2026-12-02） | 是 | 无 | Batch 1 | — |
| M-014 | 同上；id=M-014 | `clients/cdr/docs/` 保持原位（模块文档留在模块旁） | 例外 | — | keep 例外 | 是（迁移登记卡） | 无 | Batch 1 | 同上 |
| M-015 | 同上；id=M-015 | `clients/cdr/memory/` 保持原位并标注历史，不再作为冷启动入口 | 例外 | — | PROJECT_MAP 记「已标注」；`migration-map.json` 记 keep 例外（口径差异，见 §4.4） | 是（迁移登记卡） | 无 | Batch 1 | — |
| M-016 | 同上；id=M-016 | `src/` 业务内容迁走后复核为空并移除 | 收尾 | T-105 | done（2026-12-02） | 是 | 无 | Batch 1 | — |
| M-017 | 同上；id=M-017 | `tools/` 业务内容迁走后复核为空并移除 | 收尾 | T-107 | done（2026-12-02） | 是 | 无 | Batch 1 | — |

### 2.3 Batch 2 — Harness 迁移执行 / 核验卡（来源：`.spec-flow/archive/moyu-project-harness/tasks.md`）

| 原 ID | 原文件 / 锚点 | 标题 | 所属阶段 | 依赖 | 原状态（历史） | 是否真实任务卡 | 关联现有 Issue/PR | 拟转换批次 | 排除理由 / 备注 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T-105 | `tasks.md` §Implementation | 迁移共享 SDK 到 `packages/platform-sdk` | Implementation | T-103、T-104 | 旧勾选 [x] | 是 | 无 | Batch 2 | — |
| T-106 | 同上 | 迁移 Adobe CEP 并修复其静态检查与安装/构建路径 | Implementation | T-105 | 旧勾选 [x] | 是 | 无 | Batch 2 | — |
| T-107 | 同上 | 迁移发布工具到 `scripts/release` | Implementation | T-106 | 旧勾选 [x] | 是 | 无 | Batch 2 | — |
| T-108 | 同上 | 验证 B2 的 SDK、CEP 与发布脚本 | Implementation | T-107 | 旧勾选 [x] | 是 | 无 | Batch 2 | — |
| T-109 | 同上 | 迁移用户端与管理端到 `apps` | Implementation | T-108 | 旧勾选 [x] | 是 | 无 | Batch 2 | — |
| T-110 | 同上 | 修复应用迁移后的根命令、启动、页面注册表和设计令牌路径 | Implementation | T-109 | 旧勾选 [x] | 是 | 无 | Batch 2 | — |
| T-111 | 同上 | 验证 B3 两端测试、构建和启动脚本 | Implementation | T-110 | 旧勾选 [x] | 是 | 无 | Batch 2 | — |
| T-112 | 同上 | 迁移 Cloud 到 `services/cloud` | Implementation | T-111 | 旧勾选 [x] | 是 | 无 | Batch 2 | — |
| T-113 | 同上 | 修复 Cloud 迁移后的根命令、启动、发布和测试路径 | Implementation | T-112 | 旧勾选 [x] | 是 | 无 | Batch 2 | — |
| T-114 | 同上 | 验证 B4 Cloud 测试、构建和进程守卫 | Implementation | T-113 | 旧勾选 [x] | 是 | 无 | Batch 2 | — |
| T-115 | 同上 | 分离历史证据、新运行输出并迁移原型 | Implementation | T-114 | 旧勾选 [x] | 是 | 无 | Batch 2 | — |
| T-116 | 同上 | 生成全部文档的逐文件迁移与状态映射，并等待人工批准 | Implementation | T-115 | 旧勾选 [x]；产物 `document-map.json` / `document-map-review.md` / `docs/DOC-MIGRATION-MAP.md` | 是 | 无 | Batch 2 | — |
| T-117 | 同上 | 按批准映射迁移文档并更新索引与相对链接 | Implementation | T-116 + 用户明确批准文档映射 | 旧勾选 [x] | 是 | 无 | Batch 2 | — |
| T-201 | 同上 §Testing | 复跑契约、设计令牌和文档路径检查 | Testing | T-117 | 旧勾选 [x] | 是 | 无 | Batch 2 | — |
| T-202 | 同上 §Testing | 复跑 Cloud 全部适用静态检查、单测和构建 | Testing | T-201 | 旧勾选 [x] | 是 | 无 | Batch 2 | — |
| T-203 | 同上 §Testing | 复跑用户端与管理端全部适用测试和构建 | Testing | T-201 | 旧勾选 [x] | 是 | 无 | Batch 2 | — |
| T-204 | 同上 §Testing | 复跑 SDK、CDR、CEP 和发布脚本可用检查 | Testing | T-201 | 旧勾选 [x] | 是 | 无 | Batch 2 | — |
| T-205 | 同上 §Testing | 复跑隔离进程归属与生命周期测试 | Testing | T-202、T-203 | 旧勾选 [x] | 是 | 无 | Batch 2 | — |
| T-206 | 同上 §Testing | 执行秘密负向测试、Git 范围和最终差异审计 | Testing | T-201～T-205 | 旧勾选 [x] | 是 | 无 | Batch 2 | — |

### 2.4 Batch 3 — Harness 交接复用卡（来源：`tasks.md` §Documentation）

| 原 ID | 原文件 / 锚点 | 标题 | 所属阶段 | 依赖 | 原状态（历史） | 是否真实任务卡 | 关联现有 Issue/PR | 拟转换批次 | 排除理由 / 备注 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T-301 | `tasks.md` §Documentation | 把根入口、项目地图和 HANDOFF 更新为最终真实状态 | Documentation | T-206 | 旧勾选 [x] | 是 | 无 | Batch 3 | — |
| T-302 | 同上 | 沉淀六项关键架构决策记录 | Documentation | T-301 | 旧勾选 [x] | 是 | 无 | Batch 3 | — |
| T-303 | 同上 | 制作通用项目底座模板并做合成项目套版测试 | Documentation | T-301 | 旧勾选 [x] | 是 | 无 | Batch 3 | 模板工程产物本身见 §3 非卡登记 |
| T-304 | 同上 | 执行无历史上下文的冷启动交接验收 | Documentation | T-301 | 旧勾选 [x]；验收记录 `docs/acceptance/project-harness-cold-start.md` | 是 | 无 | Batch 3 | — |
| T-305 | 同上 | 形成最终验收报告并交付，不自动提交 | Documentation | T-302、T-303、T-304 | 旧勾选 [x]；验收记录 `docs/acceptance/project-harness-final.md` | 是 | 无 | Batch 3 | — |

### 2.5 Batch 6 — Admin Refine 卡（来源：`docs/archive/13_ADMIN_REFINE_BASELINE.md` §6；`docs/archive/admin-refine/` 卡文件；验收汇总 `docs/acceptance/14_ADMIN_REFINE_ACCEPTANCE.md`）

| 原 ID | 原文件 / 锚点 | 标题 | 所属阶段 | 依赖 | 原状态（历史） | 是否真实任务卡 | 关联现有 Issue/PR | 拟转换批次 | 排除理由 / 备注 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T-ADMIN-01 | `13_ADMIN_REFINE_BASELINE.md` §6 | Refine 壳与登录（TOTP + step-up） | Admin Refine POC | 基线 `BB-ADMIN-REFINE-2026-11-24-v1` | 验收记录：核心 POC 通过，待用户人工确认 | 是 | 无 | Batch 6 | 无独立归档卡文件，卡面在基线文档 §6 |
| T-ADMIN-02 | 同上 §6 | 订单列表与确认 | Admin Refine POC | T-ADMIN-01；D7 已确认 | 同上 | 是 | 无 | Batch 6 | 同上 |
| T-ADMIN-03 | 同上 §6 | POC 入口与回退准备 | Admin Refine POC | T-ADMIN-01、T-ADMIN-02；D8 已确认 | 同上 | 是 | 无 | Batch 6 | 同上 |
| T-ADMIN-04 | `docs/archive/admin-refine/T-ADMIN-04-subscription-ledger.md` | 订阅只读台账 | Admin Refine 追加 | 基线 `BB-ADMIN-REFINE-2026-11-24-v2` / D10–D15 | AI 侧三项收口完成，待用户人工确认 | 是 | 无 | Batch 6 | 同卡另有 `T-ADMIN-04-ui-contract.md`（UI 契约附件）、`T-ADMIN-04-acceptance.md`（验收记录），不另计卡 |
| T-ADMIN-05 | `13_ADMIN_REFINE_BASELINE.md` §6；`admin-refine/T-ADMIN-05-audit-ui.md` | 审计查询与导出 | Admin Refine 追加 | T-ADMIN-01；服务端审计接口已存在 | 验收记录：通过（验证档），导出角色真实验收后已停用；AC-05-04 仅自动化覆盖 | 是 | 无 | Batch 6 | 同卡 `T-ADMIN-05-acceptance.md` 为验收记录，不另计卡 |
| T-ADMIN-06 | `docs/archive/admin-refine/T-ADMIN-06-page-config-core.md` | PageConfig Core（第一阶段：数据模型 + 只读 API + 只读页面库） | Admin Refine 追加 | 方案 A 轻量 PageConfig Core | 第一阶段完成，待用户人工确认 | 是 | 无 | Batch 6 | — |
| T-ADMIN-07 | `docs/archive/admin-refine/T-ADMIN-07-page-registry-navigation.md` | 页面注册与导航管理（阶段 1） | Admin Refine 追加 | T-ADMIN-06 | 阶段 1 实现与本地验证完成，待用户人工确认 | 是 | 无 | Batch 6 | — |

### 2.6 Batch 6 — 阶段二用户网页卡（来源：`docs/archive/15_PHASE2_USER_WEB_AUDIT_PLAN.md` §13；`docs/archive/user-web/` 验收记录；汇总 `docs/acceptance/16_PHASE2_FINAL_REPORT.md`）

| 原 ID | 原文件 / 锚点 | 标题 | 所属阶段 | 依赖 | 原状态（历史） | 是否真实任务卡 | 关联现有 Issue/PR | 拟转换批次 | 排除理由 / 备注 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T-WEB-01 | `15_PHASE2_USER_WEB_AUDIT_PLAN.md` §13；`user-web/T-WEB-01-web-session.md` | 服务端 Web Session 地基（重 / 验证档） | 阶段二 | 无（全局门禁） | 开发完成，自动化 + 真实浏览器验证通过，待用户确认 | 是 | 无 | Batch 6 | — |
| T-WEB-02 | 同上；`user-web/T-WEB-02-skeleton.md` | user-web 工程骨架与首页（中 / 验证档） | 阶段二 | T-WEB-01 | 同上 | 是 | 无 | Batch 6 | — |
| T-WEB-03 | 同上；`user-web/T-WEB-03-auth-session.md` | 登录 / 注册 / 账户概览 + 会话恢复（重 / 验证档） | 阶段二 | T-WEB-01、T-WEB-02 | 同上 | 是 | 无 | Batch 6 | — |
| T-WEB-04 | 同上；`user-web/T-WEB-04-page-registry.md` | 页面注册清单与同步（中 / 验证档） | 阶段二 | T-WEB-03；D5 已拍板 | 全部 AC 通过，待用户确认 | 是 | 无 | Batch 6 | — |
| T-WEB-05 | 同上；`user-web/T-WEB-05-public-navigation.md` | 公开导航接口与前台消费（轻 / 常规档 + 浏览器复核） | 阶段二 | T-WEB-04 | 同上 | 是 | 无 | Batch 6 | — |
| T-ADMIN-08 | 同上；`user-web/T-ADMIN-08-user-management.md` | Admin 用户管理最小能力（重 / 验证档） | 阶段二 | 可与 T-WEB-04/05 并行 | 同上 | 是 | 无 | Batch 6 | — |
| T-WEB-06 | 同上；`user-web/T-WEB-06-total-regression.md` | 总回归、证据归档与文档同步（中 / 验证档） | 阶段二 | 其余阶段二卡 | 同上 | 是 | 无 | Batch 6 | — |

### 2.7 Batch 4 — 阶段三产品卡（来源：`docs/archive/17_PHASE3_PLAN.md` §13；`docs/archive/stage3/` 验收记录；汇总 `docs/acceptance/20_PHASE3_FINAL_REPORT.md`）

| 原 ID | 原文件 / 锚点 | 标题 | 所属阶段（批次） | 依赖 | 原状态（历史） | 是否真实任务卡 | 关联现有 Issue/PR | 拟转换批次 | 排除理由 / 备注 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T-ADMIN-10 | `stage3/T-ADMIN-10-admin-contract-policy.md` | Admin 契约校准与策略 v4 | 阶段三 P0 | 无（P0 先行） | 旧报告记 PASS | 是 | 无 | Batch 4 | — |
| T-OPS-01 | `stage3/T-OPS-01-runtime-baseline.md` | 本机运行脚本与部署基线 | 阶段三 P0 | 无（P0 并行） | 旧报告记 PASS | 是 | 无 | Batch 4 | — |
| T-MKT-01 | `stage3/T-MKT-01-market-schema.md` | 市场数据模型与种子 | 阶段三 P1 | T-ADMIN-10 | 旧报告记 PASS | 是 | 无 | Batch 4 | — |
| T-MKT-02 | `stage3/T-MKT-02-public-market-api.md` | 公开市场 API | 阶段三 P1 | T-MKT-01 | 旧报告记 PASS | 是 | 无 | Batch 4 | — |
| T-WEB-07 | `stage3/T-WEB-07-page-registry.md` | 页面注册与账户信息架构扩展 | 阶段三 P1 | 无（建立在 T-WEB-05 导航体系之上） | 旧报告记 PASS | 是 | 无 | Batch 4 | — |
| T-MKT-03 | `stage3/T-MKT-03-market-pages.md` | 市场列表与详情页 | 阶段三 P1 | T-MKT-02、T-WEB-07 | 旧报告记 PASS | 是 | 无 | Batch 4 | — |
| T-ADMIN-09 | `stage3/T-ADMIN-09-market-management.md` | 市场内容管理（API + UI） | 阶段三 P1 | T-MKT-01、T-MKT-02、T-ADMIN-10 | 旧报告记 PASS | 是 | 无 | Batch 4 | — |
| T-WEB-08 | `stage3/T-WEB-08-account-bff.md` | 账户 BFF 读接口 | 阶段三 P2 | T-ADMIN-10 | 旧报告记 PASS | 是 | 无 | Batch 4 | — |
| T-WEB-09 | `stage3/T-WEB-09-orders-subscriptions.md` | 订单与订阅页 | 阶段三 P2 | T-WEB-08、T-WEB-07、T-MKT-03 | 旧报告记 PASS | 是 | 无 | Batch 4 | — |
| T-WEB-10 | `stage3/T-WEB-10-account-settings.md` | 账户设置页（资料 / 邮箱 / 密码 / 设备） | 阶段三 P2 | T-WEB-08、T-WEB-07 | 旧报告记 PASS | 是 | 无 | Batch 4 | — |
| T-ADMIN-11 | `stage3/T-ADMIN-11-plans-and-grants.md` | 套餐与模块授予管理（API + UI） | 阶段三 P2 | T-ADMIN-09、T-ADMIN-10、T-WEB-09 | 旧报告记 PASS | 是 | 无 | Batch 4 | — |
| T-CREDIT-01 | `stage3/T-CREDIT-01-credit-wallet.md` | 积分钱包与不可变流水 | 阶段三 P3 | T-ADMIN-10、T-WEB-07 | 旧报告记 PASS | 是 | 无 | Batch 4 | — |
| T-WEB-12 | `stage3/T-WEB-12-account-credits.md` | 账户积分页 | 阶段三 P3 | T-CREDIT-01、T-WEB-07 | 旧报告记 PASS | 是 | 无 | Batch 4 | — |
| T-COMM-01 | `stage3/T-COMM-01-payment-adapter.md` | 支付适配层与回调骨架 | 阶段三 P3 | T-WEB-09、T-ADMIN-11 | 旧报告记 PASS | 是 | 无 | Batch 4 | — |
| T-COMM-02 | `stage3/T-COMM-02-renewal-lifecycle.md` | 续费、到期与权益变更验收卡 | 阶段三 P3 | T-COMM-01、T-WEB-09（计划 P3） | 旧报告记 PASS | 是 | 无 | Batch 4 | 卡面未单列前置行，依赖按计划批次推定 |
| T-ADMIN-12 | `stage3/T-ADMIN-12-module-releases.md` | 模块发布管理验收卡 | 阶段三 P3 | T-ADMIN-11（计划 P3） | 旧报告记 PASS | 是 | 无 | Batch 4 | 同上 |
| T-SDK-01 | `17_PHASE3_PLAN.md` §P4；交付物 `docs/architecture/19_PLATFORM_API_MATRIX.md` | 平台 API 契约与能力矩阵 | 阶段三 P4 | T-ADMIN-10（计划 P4） | 旧报告记 PASS | 是 | 无 | Batch 4 | 仓库内无独立 stage3 卡文件，卡面在计划文档；交付见矩阵文档 |
| T-SDK-02 | `stage3/T-SDK-02-csharp-sdk.md` | C# 最小 SDK | 阶段三 P4 | T-SDK-01（计划 P4） | 旧报告记 PASS | 是 | 无 | Batch 4 | — |
| T-QA-01 | `stage3/T-QA-01-stage3-acceptance.md` | 阶段三集成验收 | 阶段三 P4 | 其余 18 张阶段三卡（汇总验收） | 旧报告记 PASS（本卡即验收卡） | 是 | 无 | Batch 4 | 汇总验收卡；转换时按 QA 卡处理 |

### 2.8 Batch 5 — 阶段四已执行卡（来源：`docs/archive/phase4/`、`docs/archive/stage4/` 各实施 / 验收报告；矩阵 `T4-05-20-global-audit.md`）

> 说明：本批原始任务书为技术负责人外部下发附件，仓库内保存的是实施 / 验收 / 整改报告；卡面目标与验收口径以报告头部与审计矩阵为准。编号新旧错位见 §4.1–4.3。

| 原 ID | 原文件 / 锚点 | 标题 | 所属阶段 | 依赖 | 原状态（历史） | 是否真实任务卡 | 关联现有 Issue/PR | 拟转换批次 | 排除理由 / 备注 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T4-01 | `docs/archive/stage4/T4-01-cdr-baseline-audit.md` | 阶段四基线审计：CDR 工程与入库方案 | 阶段四 · 入库 | 无（阶段四起点） | 源码已导入 `clients/cdr/`，构建 / 测试通过 | 是 | 无 | Batch 5 | — |
| T4-02 | `docs/archive/phase4/T4-02-contract-governance-report.md` | 契约与生成器治理 | 阶段四 · 契约治理 | T4-01 | 实现完成，待用户验收；T4-03/04/05 当时未启动 | 是 | 无 | Batch 5 | — |
| T4-03 | `docs/archive/phase4/T4-03-test-environment-report.md`、`T4-03-remediation-report.md` | 测试环境治理与针对性修复 | 阶段四 · 环境治理 | T4-02 | 原报告 PASS 已撤销；复核未通过后进入针对性修复 | 是 | 无 | Batch 5 | 两份报告分别为复核修订版与整改记录 |
| T4-04 | `docs/archive/phase4/T4-04-acceptance.md` | 管理后台页面按需加载 | 阶段四 · 前端加载 | T4-02 | 技术验收通过；提交号见交付回传 | 是 | 无 | Batch 5 | 另含 `T4-04-admin-web-build-after`、`T4-04-lazy-loading-evidence` 证据片段，不另计卡 |
| T4-05 | `docs/archive/phase4/T4-05-design-token-implementation-report.md` 等 | CDR 工程集成与设计令牌治理 | 阶段四 · 设计令牌 | T4-04 | 实施完成，待技术负责人审查；矩阵记「部分」 | 是 | 无 | Batch 5 | 多份整改 / 只读复核报告见 §3.3 |
| T4-06 | `docs/archive/phase4/T4-06-architecture-review.md`、`T4-06-stage0~5-report.md`、`T4-06-final-acceptance-report.md` 等 | 模块真实签名与验签 | 阶段四 · 签名验签 | T4-05 | 已交付待复验；复核未通过进入整改；矩阵记「部分」 | 是 | 无 | Batch 5 | 多阶段报告与复核记录见 §3.3 |
| T4-07 | `docs/archive/phase4/T4-07-implementation-report.md`、`T4-07-authenticode-trust-boundary-review.md`、`T4-07-closure-verification.md` 等 | 更新供应链地基（Authenticode 信任边界） | 阶段四 · 供应链 | T4-06 | PARTIAL / LOCAL ONLY PASS；真实安装包签名与生产存储验收未执行 | 是 | 无 | Batch 5 | 注意：仓库内 T4-07 标题为供应链地基，与审计矩阵 T4-07「模块发布流水线」含义错位，见 §4.2 |
| T4-08 | 矩阵 `T4-05-20-global-audit.md` §四 T4-08 行 | 模块下载服务 | 阶段四 · 下载链路 | T4-07 | 矩阵记「部分」：缺服务端字节下载、范围请求、校验和、下载鉴权 | 是（矩阵登记候选） | 无 | Batch 5 | 与更新器子卡号段 `T4-08-01～06` 及计费前缀同名，见 §4.3 |
| T4-09 | `docs/archive/phase4/T4-09-delivery-verification.md` | CDR 客户端模块更新器（真机交付验证，B 路线扁平包） | 阶段四 · 客户端更新 | T4-06、T4-08 | 真机验证「有条件通过」；矩阵原记「缺失」，报告后补，状态需复核 | 是 | 无 | Batch 5 | 仅松散引用：PR #20 边界注记提到「T4-09/B 手工扁平包」，PR 本身不代表本卡 |

### 2.9 Batch 5 — T4-08 更新器子卡（来源：`docs/archive/phase4/T4-08-task-cards.md`；实施记录 `T4-08-card-01/02/06-report.md`）

| 原 ID | 原文件 / 锚点 | 标题 | 所属阶段 | 依赖 | 原状态（历史） | 是否真实任务卡 | 关联现有 Issue/PR | 拟转换批次 | 排除理由 / 备注 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T4-08-01 | `T4-08-task-cards.md` §卡 1；`T4-08-card-01-report.md` | 更新检查与状态存储 | 更新器链 · 卡 1 | 基线 `B-T4-08-01` v2 | DONE（历史）；待技术负责人复核 | 是 | 无 | Batch 5 | — |
| T4-08-02 | `T4-08-task-cards.md` §卡 2；`T4-08-card-02-report.md` | 下载、完整性验证与根信任 | 更新器链 · 卡 2 | T4-08-01 | DONE（历史）；生产发布链路缺包清单交付源 | 是 | 无 | Batch 5 | — |
| T4-08-02-s1 | `T4-08-task-cards.md` §卡 2 补充；`T4-08-card-02-manifest-sidecar-report.md` | Package Manifest Sidecar 服务端交付与客户端集成（卡 2 补充子任务） | 更新器链 · 卡 2 补充 | T4-08-02 | DONE（历史） | 是（子任务卡） | 无 | Batch 5 | 依附 T4-08-02，不独立成大卡 |
| T4-08-03 | `T4-08-task-cards.md` §卡 3 | 更新 UI、二次确认与安装启动器 | 更新器链 · 卡 3 | T4-08-02 | SUPERSEDED（「一律不签名 + 人工分发」裁决后失去前提） | 是（历史卡，已被取代） | 无 | Batch 5 | 转换时登记为已取消 / 被取代，不重建实施任务 |
| T4-08-04 | `T4-08-task-cards.md` §卡 4 | 安装器迁移、替换与回滚 | 更新器链 · 卡 4 | T4-08-02 | DONE（历史）；AC-05（旧 `%LOCALAPPDATA%` 布局迁移）未覆盖 | 是 | 无 | Batch 5 | 遗留缺口需在复核时单列 |
| T4-08-05 | `T4-08-task-cards.md` §卡 5 | 固定 App 加载迁移与旧更新退役 | 更新器链 · 卡 5 | T4-08-04 | SUPERSEDED（同卡 3 裁决） | 是（历史卡，已被取代） | 无 | Batch 5 | 同卡 3 |
| T4-08-06 | `T4-08-task-cards.md` §卡 6；`T4-08-card-06-report.md` | 全量验证、报告与验收记录（卡 6 总账） | 更新器链 · 卡 6 | 卡 1～5 | 报告已出；总账验收记录 | 是 | 无 | Batch 5 | — |

### 2.10 Batch 5 — 阶段四审计矩阵候选卡 `T4-10～T4-20`（来源：`T4-05-20-global-audit.md` §四矩阵；原始任务书附件未入库）

> 判定：仓库内仅有审计矩阵摘要（要求 / 现有实现 / 差距 / 状态），**没有独立卡面与验收文档**。先登记为候选，Batch 5 复核时需回原始任务书附件核对后再决定是否建 Issue；本批不据此批量建单。

| 原 ID | 原文件 / 锚点 | 标题 | 所属阶段 | 依赖（矩阵 §五） | 原状态（矩阵登记） | 是否真实任务卡 | 关联现有 Issue/PR | 拟转换批次 | 排除理由 / 备注 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T4-10 | 矩阵 §四 T4-10 行 | 真实支付 Provider | 阶段四 · 支付链路 | T4-11 上游前置 | 部分 / 阻塞（无真实渠道商户凭据） | 候选（矩阵登记） | 无 | Batch 5 | 仓库内无卡面；未实施 |
| T4-11 | 矩阵 §四 T4-11 行 | 支付通知、订单与权益联动 | 阶段四 · 支付链路 | T4-10 | 部分（仅 fake / 手工路径验证） | 候选（矩阵登记） | 无 | Batch 5 | 同上 |
| T4-12 | 矩阵 §四 T4-12 行 | 退款与订阅调整 | 阶段四 · 支付链路 | T4-11 | 缺失 / 阻塞 | 候选（矩阵登记） | 无 | Batch 5 | 同上 |
| T4-13 | 矩阵 §四 T4-13 行 | 商业运营能力 | 阶段四 · 支付链路 | T4-11 | 部分（缺退款 / 异常订单 / 对账 / 运营看板闭环） | 候选（矩阵登记） | 无 | Batch 5 | 同上 |
| T4-14 | 矩阵 §四 T4-14 行 | AI Task 服务 | 阶段四 · AI 任务链路 | T4-15 上游 | 缺失（无任务模型 / 状态机 / 执行 / 重试 / 取消） | 候选（矩阵登记） | 无 | Batch 5 | 同上 |
| T4-15 | 矩阵 §四 T4-15 行 | 积分预占与结算 | 阶段四 · AI 任务链路 | T4-14 | 部分（无预占 / 结算 / 释放 / 并发与幂等） | 候选（矩阵登记） | 无 | Batch 5 | 同上 |
| T4-16 | 矩阵 §四 T4-16 行 | 用户任务记录 | 阶段四 · AI 任务链路 | T4-15 | 缺失 | 候选（矩阵登记） | 无 | Batch 5 | 同上 |
| T4-17 | 矩阵 §四 T4-17 行 | Admin 任务运营 | 阶段四 · AI 任务链路 | T4-14、T4-15 | 缺失 | 候选（矩阵登记） | 无 | Batch 5 | 同上 |
| T4-18 | 矩阵 §四 T4-18 行 | 生产部署 | 阶段四 · 生产化链路 | T4-05 | 部分 / 阻塞（现有 compose 为开发用，不能直接当生产方案） | 候选（矩阵登记） | 无 | Batch 5 | 同上 |
| T4-19 | 矩阵 §四 T4-19 行 | 监控与备份 | 阶段四 · 生产化链路 | T4-18 | 缺失 / 阻塞 | 候选（矩阵登记） | 无 | Batch 5 | 同上 |
| T4-20 | 矩阵 §四 T4-20 行 | 完整总验收 | 阶段四 · 生产化链路 | T4-13、T4-17、T4-19 | 缺失（无逐卡证据汇总与最终签署） | 候选（矩阵登记） | 无 | Batch 5 | 同上 |

## 3. 非任务卡 / 证据来源 / 模板与重复登记（不单独建 Issue）

### 3.1 验收记录与最终实施报告

| 文件 | 类型 | 排除理由 |
| :--- | :--- | :--- |
| `docs/acceptance/14_ADMIN_REFINE_ACCEPTANCE.md` | Admin Refine 汇总验收记录 | 证据 / 验收汇总，卡面见 §2.5 |
| `docs/acceptance/16_PHASE2_FINAL_REPORT.md` | 阶段二最终收尾报告 | 汇总证据，卡面见 §2.6 |
| `docs/acceptance/20_PHASE3_FINAL_REPORT.md` | 阶段三最终实施报告 | 汇总证据，卡面见 §2.7 |
| `docs/acceptance/project-harness-cold-start.md` | T-304 冷启动交接验收记录 | 验收证据，卡面见 §2.4 |
| `docs/acceptance/project-harness-final.md` | Harness 最终验收报告 | 验收证据，卡面见 §2.4 |
| `docs/archive/stage3/T-QA-01-stage3-acceptance.md` | 阶段三集成验收卡兼证据 | 本身已在 §2.7 计为 QA 卡；其报告段落不另计 |
| `docs/evidence/t4-08/subscription/REPORT-2026-12-01.md` | 订阅 / 权益真机证据报告 | 证据记录，非独立任务卡 |
| `docs/archive/phase4/T4-08-card-06-report.md` | 更新器链卡 6 总账验收记录 | 证据记录，卡面见 §2.9 |

### 3.2 审计、边界基线、设计与产品定义草案

| 文件 | 类型 | 排除理由 |
| :--- | :--- | :--- |
| `docs/archive/13_ADMIN_REFINE_BASELINE.md` | Admin Refine 边界基线 v1 + 卡面 §6 | 基线 / 决策记录；其中 §6 卡面已计入 §2.5 |
| `docs/archive/admin-refine/BB-ADMIN-REFINE-2026-11-24-v2.md` | 边界基线 v2 | 基线 / 决策记录，非任务卡 |
| `docs/archive/phase4/T4-08-boundary-baseline.md` | T4-08 边界基线 `B-T4-08-01` v2 | 基线文档，非任务卡 |
| `docs/archive/phase4/T4-08-preflight-audit.md` | T4-08 开工前现状审计 | 只读审计，非任务卡 |
| `docs/archive/phase4/T4-06-architecture-review.md` | T4-06 方案审查与设计批准 | 技术方案 / 审批依据，非执行卡 |
| `docs/archive/phase4/T4-06-update-architecture-impact-audit.md` | 更新架构调整影响审计与实施规划 | 只读技术审计，非任务卡 |
| `docs/archive/phase4/T4-05-20-global-audit.md` | T4-05～T4-20 全局只读审计与评估 | 审计矩阵；其登记行已计入 §2.8 / §2.10 |
| `docs/phase4/T4-08-billing-module-audit.md` | 计费与权益模块产品定义审计报告（首轮快照） | 审计报告，非执行卡；**计费主题已纳入盘点范围，未漏卡** |
| `docs/phase4/T4-08-billing-product-definition-v1.1.md` | 计费 / 权益产品定义 v1.1（PROPOSED，待批准） | 设计正文 / 产品草案，非执行卡；内含待拆实施方向，后续另开卡 |
| `.spec-flow/archive/moyu-project-harness/proposal.md` | 目录重构提案 | 提案文档，非任务卡 |
| `.spec-flow/archive/moyu-project-harness/design.md` | 目录重构技术设计 | 技术设计文档，非任务卡 |
| `.spec-flow/archive/moyu-project-harness/requirements.md` | 需求与验收标准（`AC-001～AC-053`） | 验收条件清单，非任务卡 |

### 3.3 阶段四整改 / 复核 / 核验类报告（对应 §2.8 各卡的过程证据）

| 文件 | 类型 | 排除理由 |
| :--- | :--- | :--- |
| `docs/archive/phase4/P0-T4-05-readonly-verification.md` | T4-05 只读验收核验 | 核验证据 |
| `docs/archive/phase4/T4-05-final-readonly-review.md` | T4-05 整改最终只读代码复核 | 复核证据 |
| `docs/archive/phase4/T4-05-final-remediation-report.md` | T4-05 最终整改报告 | 整改证据 |
| `docs/archive/phase4/T4-05-final-scope-review.md` | T4-05 最终范围只读核验 | 核验证据 |
| `docs/archive/phase4/T4-05-third-remediation-report.md` | T4-05 第三轮定向整改报告 | 整改证据 |
| `docs/archive/phase4/T4-05-validator-remediation-report.md` | T4-05 漂移校验完整性整改报告 | 整改证据 |
| `docs/archive/phase4/T4-06-endpoint-consistency-remediation-report.md` | T4-06 endpoint 一致性整改报告 | 整改证据 |
| `docs/archive/phase4/T4-06-step3-supplement-readonly-review.md` | T4-06 第 3 步补充改动只读复核 | 复核证据 |
| `docs/archive/phase4/T4-06-stage0-report.md` ～ `stage5-report.md` | T4-06 分阶段实施记录 | 实施过程证据 |
| `docs/archive/phase4/T4-07-authenticode-deferral-policy.md` | T4-07 延期策略落地报告 | 策略 / 证据 |
| `docs/archive/phase4/T4-07-authenticode-trust-boundary-remediation.md` | T4-07 信任边界 P0 整改与复验 | 整改证据 |
| `docs/archive/phase4/T4-07-authenticode-trust-boundary-remediation-2.md` | T4-07 信任边界修复第二阶段完工报告 | 整改证据 |
| `docs/archive/phase4/T4-07-authenticode-trust-boundary-review.md` | T4-07 最终信任边界核查 | 复核证据 |
| `docs/archive/phase4/T4-07-closure-verification.md` | T4-07 闭环验证（LOCAL ONLY） | 验收证据 |
| `docs/archive/phase4/T4-07-historical-workspace-commit-plan.md` | 历史工作区归档提交方案 | 方案 / 证据 |
| `docs/archive/phase4/T4-07-historical-workspace-commit-result.md` | 历史工作区归档提交结果 | 结果证据 |
| `docs/archive/phase4/T4-07-preflight-git-baseline-audit.md` | T4-07 开工前 Git 基线审计 | 只读审计 |
| `docs/archive/phase4/T4-07-trial-evidence-replay-review.md` | 试用证据陈旧与重放风险核查整改 | 核查 / 整改证据 |
| `docs/archive/phase4/T4-07-trial-package-handoff.md` | 试装包交付记录 | 交付证据 |
| `docs/archive/phase4/T4-07-workspace-freeze-manifest.md` | 历史工作区冻结与逐文件快照 | 取证 / 快照证据 |
| `docs/archive/phase4/T4-07-workspace-freeze-verification.md` | 冻结清单独立复核 | 复核证据 |
| `docs/archive/phase4/T4-08-card-02-manifest-sidecar-report.md` | 卡 2 补充子任务实施记录 | 子任务证据，依附 §2.9 |
| `docs/archive/phase4/T4-08-web-v2-delivery.md` | Web v2 批 1-3 交付报告 | 交付证据，非独立任务卡 |
| `docs/archive/phase4/P0-module-release-lockdown-report.md` | `/modules/release` 未授权访问临时安全封锁报告 | 临时修复记录，非任务卡 |

### 3.4 计划 / 方案 / 清单类文档（非卡面定义源）

| 文件 | 类型 | 排除理由 |
| :--- | :--- | :--- |
| `docs/archive/15_PHASE2_USER_WEB_AUDIT_PLAN.md` | 阶段二审计方案与卡表 §13 | 计划 / 方案；卡面已计入 §2.6 |
| `docs/archive/17_PHASE3_PLAN.md` | 阶段三实施计划与卡表 §13 | 计划 / 方案；卡面已计入 §2.7 |
| `docs/archive/10_RENAME_MAP.md` | 全量更名映射表 | 方案 / 迁移对照，非任务卡 |
| `docs/work/07_TEST_RELEASE_PLAN.md` | 测试与发布计划（含 RH-## 风险编号） | 计划文档；`RH-##` 为风险编号，非任务卡 |
| `docs/archive/m0/`、`m1/`、`m2/`、`m3/` 下计划 / 状态 / 清单 / 验收记录 | 早期本地阶段工作记录 | 本地编号族（`C0`、`C1-*`、`C2`、`C3-*`、`C4-*`、`C5`、`C6`、`M3-6`、`VS-##`、`ACT-*`），非本方案 T-/M- 任务卡；作为历史证据保留 |
| `docs/archive/README.md` | 归档目录说明 | 目录说明，非任务卡 |
| `docs/archive/stage3/00_BASELINE.md` | 阶段三实施基线记录 | 基线记录，非任务卡 |

### 3.5 模板与模板工程（示例，不可转 Issue）

| 文件 / 目录 | 类型 | 排除理由 |
| :--- | :--- | :--- |
| `.github/ISSUE_TEMPLATE/task.md` | 执行任务 Issue 模板 | 空白模板，无真实任务内容 |
| `docs/templates/需求卡.md` | 需求卡模板 | 空白模板；正文 `AC-01` 为占位检查项编号，非真实卡 |
| `docs/templates/实现记录.md` | 实现记录模板 | 模板示例 |
| `docs/templates/边界基线.md` | 边界基线模板 | 空白模板，无任务编号 |
| `docs/templates/验收记录.md` | 验收记录模板 | 空白模板；正文 `AC-01` 为占位检查项编号，非真实卡 |
| `docs/templates/README.md` | 模板说明 | 模板说明 |
| `docs/templates/project-base/**`（含其 `.spec-flow/tasks.md`） | 通用项目底座模板工程 | 套版模板；其中任务清单为示例，不对应仓库真实任务。其 `PROJECT_MAP.md` 里的 `M-001` 是空白占位行（`| M-001 | | | | 待办 |`），不是真实迁移卡，不与 §2.2 的 M-001 重复计数 |

### 3.6 决策提及但未建卡的编号

| 编号 | 出处 | 排除理由 |
| :--- | :--- | :--- |
| T-CONTRACT-01 | `15_PHASE2_USER_WEB_AUDIT_PLAN.md` D7 | 仅为「cloud.v1.json 补 M4 契约」的条件小卡提及；无独立卡面、无验收口径、未随 T-WEB-06 实施；登记为候选缺口，不建 Issue |

### 3.7 非任务用编号族（汇总，不再逐条建卡）

| 编号族 | 示例 | 用途 |
| :--- | :--- | :--- |
| `AC-001～AC-053`、`AC-##-##` | 验收条件编号 | 需求 / 卡面下的检查项，不是任务卡 |
| `VS-##` | 版本冒烟编号 | 冒烟验收步骤，不是任务卡 |
| `C1-*`、`C2`、`C3-*`、`C4-*`、`C5`、`C6` | m3 早期本地阶段编号 | 历史阶段工作项，见 §3.4 |
| `ACT-*`、`lic_*`、`dev_*` | 激活码 / License / 设备标识 | 运行数据标识，非任务卡 |
| `G2-01/02`、`G3-01～04` | 现行治理 / 真实宿主验收线编号 | 对应 GitHub Issue #3/#15/#16/#19/#21/#24/#27 与 `docs/reports/G2-*`、`G3-*`，不与历史 T-/M- 卡重复 |
| `RH-##` | 风险编号 | 风险登记，非任务卡 |

### 3.8 中文文件名文档全量核对（12 份）

> 这 12 份 Markdown 因文件名含中文，在旧扫描（`core.quotepath=true` 编码陷阱）中被静默跳过；本次已逐份打开核对内容，**无一份是独立历史任务卡**。现行 G2/G3 验收线与 GitHub Issue / PR 的对应关系经 `gh issue list`、`gh pr list` 实际查询核对。

| # | 文件路径 | 类型 | 是否任务卡 | 排除理由 / 对应关系 |
| ---: | :--- | :--- | :--- | :--- |
| 1 | `docs/AI_EXECUTION_CONTRACT.md` | 通用执行契约 / 历史参考模板 | 否 | 面向实施 Agent 的通用流程契约与配套模板说明；**不是规则入口**（规则入口为根 `AGENTS.md` / 项目 `AGENTS.md`，该定位经 Issue #33 的 C 线裁决确定）；全文无 `T-` / `M-` / `T4-` 任务编号。备注：该文件在盘点基线 `a49a325e` 时为中文名 `docs/AI执行契约.md`，Issue #39 已改用英文命名（仅改文件名、正文未动），排除理由不变 |
| 2 | `docs/reports/G2-01-主分支与交接状态证据盘点.md` | 现行治理验收线 G2-01 证据报告 | 否 | 现行治理线验收报告，关联 Issue #3、PR #11（Issue #16、PR #18 为 G2-01 口径修订跟进）；正文 `AC-030`、`AC-052` 是验收条件编号；不与历史 T-/M- 卡重复 |
| 3 | `docs/reports/G2-02-产品现状盘点.md` | 现行治理验收线 G2-02 证据报告 | 否 | 关联 Issue #15、PR #17；正文仅 `G2-02` 验收线编号；非历史任务卡 |
| 4 | `docs/reports/G3-01-当前版本P0真实宿主完整验收.md` | 现行真实宿主验收线 G3-01 报告 | 否 | 关联 Issue #19；PR #20（首轮验收）、#23（0.1.6 复验）、#26（0.1.7 复验）；正文 `T4-09` 为对历史卡的**松散引用**（非卡面），`G3-01` 为验收线编号；非历史任务卡 |
| 5 | `docs/reports/G3-02-P0阻塞修复与真实宿主复验.md` | 现行真实宿主验收线 G3-02 报告 | 否 | 关联 Issue #21、PR #22；正文 `G3-01`、`G3-02` 为验收线编号；非历史任务卡 |
| 6 | `docs/reports/G3-03-插件面板文档与选区快照展示验收.md` | 现行真实宿主验收线 G3-03 报告 | 否 | 关联 Issue #24、PR #25；正文 `T4-09` 为松散引用，`G3-01`、`G3-03` 为验收线编号；非历史任务卡 |
| 7 | `docs/reports/G3-04-官方发布链补齐验收.md` | 现行真实宿主验收线 G3-04 报告 | 否 | 关联 Issue #27、PR #28；正文仅 `G3-04` 验收线编号；非历史任务卡 |
| 8 | `docs/reports/周报-2026-11-17至11-23.md` | 早期分支提交统计周报 | 否 | 基于 `git log` / `git diff --shortstat` 的提交量统计；无任何 `T-` / `M-` / `T4-` 任务编号；非任务卡 |
| 9 | `docs/research/第三方CDR插件取证价值评估-20261119.md` | 只读研究 / 取证价值评估 | 否 | 对第三方 CDR 插件的只读取证与价值判断；无任务编号；非执行卡 |
| 10 | `docs/templates/边界基线.md` | 空白模板 | 否 | 边界基线模板，字段留空；无任务编号；模板示例不转 Issue（见 §3.5） |
| 11 | `docs/templates/需求卡.md` | 空白模板 | 否 | 需求卡模板，`AC-01` 为占位检查项编号；模板示例不转 Issue（见 §3.5） |
| 12 | `docs/templates/验收记录.md` | 空白模板 | 否 | 验收记录模板，`AC-01` 为占位检查项编号；模板示例不转 Issue（见 §3.5） |

## 4. 编号错位与遗留风险（转换前必须人工复核）

### 4.1 T4-05 新旧编号含义切换

旧计划曾把「模块真实签名与验签」记为 T4-05；审计矩阵新编号将其改为 T4-06，原 T4-05 含义映射到新 T4-06。转换 Batch 5 卡时不得混用两套编号。

### 4.2 T4-07 仓库标题与矩阵标题错位

仓库内 T4-07 各报告标题为「更新供应链地基 / Authenticode 信任边界」；审计矩阵 T4-07 为「模块发布流水线」。两者是否为同一任务的不同阶段，需回原始任务书附件核对，不臆测合并。

### 4.3 T4-08 一名三用

1. 审计矩阵 T4-08 = 模块下载服务；
2. `T4-08-task-cards.md` 子卡号段 `T4-08-01～06` = 客户端更新器链；
3. `docs/phase4/` 两份 `T4-08` 前缀文档 = 计费 / 权益主题（审计报告 + 产品定义 v1.1）。

转换时必须按本节口径区分，避免把更新器子卡、下载服务卡与计费文档混为一谈。**计费 / 权益主题已在本盘点中覆盖（见 §3.2），不存在因归档或计费主题漏卡。**

### 4.4 M-015 口径差异

`PROJECT_MAP.md` 记 M-015「已标注（2026-12-02）」；`migration-map.json` 记 `keep` 例外。两者不冲突，属登记口径不同，复核时统一表述。

### 4.5 T4-09 状态待复核

审计矩阵原记 T4-09「缺失」，仓库后补 `T4-09-delivery-verification.md`（B 路线扁平包真机有条件通过）。历史状态并存，Batch 5 复核时以最新证据为准，不沿用矩阵旧判定。

## 5. 现有 GitHub Issue / PR 去重查询结果

> 查询方式：`gh issue list --state all --limit 200`、`gh pr list --state all --limit 200`，逐条比对标题与正文编号。查询时点：本盘点基线 `a49a325e`。

- 基线时点现有 Issue 共 14 个、PR 共 23 个（不含本盘点自身的 PR #38；未合并的 #35/#36/#37 文档 PR 不计入基线历史）。
- **未发现**任何现有 Issue / PR 能完整代表第 2 节中的历史 T-/M-/T4- 任务卡；因此本批不做 Issue 复用，后续按批次新建。
- 现行治理 / 验收线（`G2-01/02`、`G3-01～04`）已有对应 Issue 与 PR，报告位于 `docs/reports/`，不重复建卡：

| 现行编号 | 关联 Issue | 关联 PR | 报告 |
| :--- | :--- | :--- | :--- |
| G2-01 | #3（跟进修订 Issue #16） | #11（跟进修订 PR #18） | `docs/reports/G2-01-主分支与交接状态证据盘点.md` |
| G2-02 | #15 | #17 | `docs/reports/G2-02-产品现状盘点.md` |
| G3-01 | #19 | #20、#23、#26 | `docs/reports/G3-01-当前版本P0真实宿主完整验收.md` |
| G3-02 | #21 | #22 | `docs/reports/G3-02-P0阻塞修复与真实宿主复验.md` |
| G3-03 | #24 | #25 | `docs/reports/G3-03-插件面板文档与选区快照展示验收.md` |
| G3-04 | #27 | #28 | `docs/reports/G3-04-官方发布链补齐验收.md` |

- 松散引用（不构成重复 Issue）：
  - PR #20 正文边界注记提到「T4-09/B 手工扁平包」；
  - PR #1 关闭说明提到「T4-07」；
  - Issue #34 即本盘点本身；Issue #33 为 HANDOFF 冷启动与骨架打通。

## 6. 回退方式

- 本盘点只新增 `docs/work/TASK-CARD-ISSUE-MAP.md`，未改动任何旧文档、代码、契约或配置。
- 若需撤回本产物：删除该新文件即可；本分支相对基线 `a49a325e` 不产生其他改动。
- 后续批次转换 Issue 前，应以本文件第 2 节为底稿逐条复核；历史状态不得直接当作当前完成口径。

## 7. 未解决项与下一步

1. `T4-10～T4-20` 原始任务书附件不在仓库，Batch 5 复核时需取回附件核对卡面与验收口径。
2. §4.2 / §4.3 的 T4 编号错位需技术负责人确认口径后再批量转换。
3. 阶段三 `T-COMM-02`、`T-ADMIN-12`、`T-SDK-01`、`T-SDK-02` 的前置依赖按计划批次推定，复核时回计划文档与卡面确认。
4. 计费 / 权益产品定义 v1.1 中待拆的实施方向，待产品定义批准后另开新卡，不在本盘点内建单。
5. `scripts/governance/check-doc-links.mjs` 未设置 `core.quotepath=false`，含中文的文件名在 Windows Git 默认配置下被转成八进制转义字符串，读取失败后被 `catch { continue }` 静默跳过（脚本当前基线只枚举到 341 个 Markdown，加入本文件后 342；相对链接 176，断链 0）。该脚本问题超出本盘点任务范围，未做修改；建议后续单独提任务修复（在 `git ls-files` 前加 `-c core.quotepath=false`，或对读取失败的文件显式告警而不是静默跳过）。
