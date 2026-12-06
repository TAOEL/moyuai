# 交接断点（HANDOFF）

> 给「新接手的 AI 或人」看的。**看完这页就能接着干**，不用翻历史聊天。
> 更新时间：2026-12-06 05:26（UTC+8，最近核对）｜执行者：AI（人类授权）｜**四阶段底座、22 条 AC 已闭环；G1/G2 已完成，G3-01～G3-04 已交付并合并；Issue #33/#34/#39 与第一批治理 #42、#45～#48 的 PR 已合并、Issue 已关闭；main HEAD 与 CI 不写死，规则见 §二 与 §六**

## 一、项目在做什么

「墨鱼 AI」仓库底座整理，路线为**方案 C**：把混乱的多套目录，收敛成
`apps / services / packages / clients` 四层，并让任何新接手的 AI 先读 `HANDOFF.md` 与 `AGENTS.md` §十一（约 15 分钟）了解现状与规则，按任务再读其余骨架文档。

- 提案 / 需求 / 设计 / 任务清单：`.spec-flow/archive/moyu-project-harness/`
- 目录现状与目标：`PROJECT_MAP.md`
- 项目规矩（唯一）：`AGENTS.md`

### 协作方式与角色

- 角色、账号、职责分工：[TEAM_ROLES.md](TEAM_ROLES.md)
- PR 一审/二审、证据与人类合并决定：[REVIEW.md](REVIEW.md)
- 云端/本地工作空间、Issue→PR 工作流、权限与双工位：[WORKSPACE.md](WORKSPACE.md)
- 唯一正式规则入口：[AGENTS.md](AGENTS.md)

新会话先读 `AGENTS.md` 与 `HANDOFF.md`；按当前任务再读以上三份协作文档。`HANDOFF.md` 维护项目状态和下一步，不重复维护角色规则或审查细则；三份文档与 `AGENTS.md` 冲突时，以 `AGENTS.md` 为准。

## 二、现在到哪一步了

| 阶段 | 状态 | 说明 |
| :--- | :--- | :--- |
| 第一阶段 Setup（T-001～T-011） | ✅ **完成** | 基线、备份脚本、负向测试、真实备份、隔离恢复、四组迁移前基线全部通过 |
| 第二阶段 Implementation（T-101～T-117） | ✅ **完成 17/17** | **B0～B6 全部完成**：SDK → `packages/platform-sdk`、CEP → `clients/adobe-cep`、发布工具 → `scripts/release`、两端 → `apps/`、Cloud → `services/cloud`、原型与证据 → `docs/prototypes/admin` 与 `docs/evidence/t4-08`、文档 → `docs/{product,architecture,decisions,work,acceptance,runbooks,archive}`。文档迁移：151 份 .md + 243 份附件、517 处引用改写；结构检查 0 警告、治理 14/14、契约 52/52 |
| 第三阶段 Testing（T-201～T-206） | ✅ **完成 6/6** | 契约 52/52、令牌 52/52、云端 142 项 + 构建 + `tsc --noEmit`、用户端 40/40、管理端 41/41、SDK 7/7、CDR 464/464、进程 33+90、假秘密被拦截；新增 `npm run check:docs`，全仓 319 个 Markdown 断链 0。真实数据库 e2e、宿主内运行、真实签名与发布**未验证**（都不在本次范围） |
| 第四阶段 Documentation（T-301～T-305） | ✅ **完成 5/5** | 入口文档定稿；ADR 体系（当时六份，后续增补至八份）；底座模板 + 合成套版测试 15/15；最终报告已入库；22 条 AC：**通过 22、部分 0**；AC-030（真实项目三轮）与 AC-052（模板底座 5/5）均于 2026-12-02 通过 |

**收尾实跑（2026-12-02）**：修复 `.env` 加载顺序缺陷（`a4f3c0f`）；三端口 3000/3001/5173 起栈、健康检查 5/5；两端登录页用真实账号走通；AC-004 单批回退演练通过（证据 `docs/evidence/project-harness/ac-004-revert-drill.md`）；管理端入口包 890 KB → 480 KB。

**远端 main**：不写死提交号，一律以 GitHub 为准（仓库 `main` 分支页面或 `git ls-remote origin main`）｜**默认分支**：`main`｜**最近核对**：2026-12-06 05:26（UTC+8），核对时 `main` HEAD 为 `ab807a2`（PR #54 合并提交），该提交的 main 推送 CI 为 success（run `47570221431`）。Issue #33 的 A/B/C 三线已随 PR #35、#36、#37 合并，Issue #34 的 Batch 0 盘点已随 PR #38 合并，Issue #39 的契约提炼已随 PR #41 合并，`.gitattributes` 已随 PR #44 合并，第一批治理 Issue #45～#48 分别随 PR #49、#50、#51、#52 合并，Issue #53 的快照同步已随 PR #54 合并；Issue #33、#34、#39、#42、#45～#48、#53 均已关闭。已合并任务分支不列入活跃工作，是否清理由人类另行决定。

### 第一阶段留下的东西（别重复做）

| 产物 | 位置 | 用途 |
| :--- | :--- | :--- |
| 有效备份 | `local\backups\pre-migration-r2`（原 `..\刀-t4-08-backup\方案C-迁移前-r2`） | 1640 文件 / 980,083,767 字节；含工作区快照 + `git/history.bundle` |
| 本次迁移备份 | `local\backups\git-20261202-194145`（原 `..\moyuai-git-backup-20261202-194145`） | `刀/.git` 完整副本、全引用 `all-refs.bundle`、迁移前现场记录；用于主目录迁移回退 |
| 恢复演练副本 | `..\刀-t4-08-restore-check\方案C-迁移前-r2\repository`（已随旧工作区退役，当前在回收站） | 1639 文件哈希一致、HEAD 一致、337 提交；仅作验证，**不要当工作区用** |
| 备份/恢复脚本 | `scripts/maintenance/Backup-MoyuProject.ps1`、`Test-MoyuProjectBackup.ps1` | 以退出码判定；目标已存在即失败；不删不改既有备份 |
| 证据 | `docs/evidence/project-harness/*.md` + `.spec-flow/.../evidence/*` | 备份恢复、契约令牌、Cloud、两端、宿主工具 |

**回退方法（一句话）**：把 r2 的 `worktree/` 覆盖回仓库（保留原 `.git`），Git 历史用 `history.bundle`；已验证逐文件哈希一致。

**主目录迁移回退**：本次迁移前已把 `刀/.git` 完整备份到 `local\backups\git-20261202-194145\knife-git`，并生成 `all-refs.bundle`；如需撤销迁移，先停掉所有 Git 进程，用该备份替换 `moyuai/.git`，再从回收站恢复 `刀`。

## 三、下一步做什么（按顺序，不要跳）

**已完成，别重复做**：T-105（SDK → `packages/platform-sdk`）、T-106（Adobe CEP → `clients/adobe-cep`）、T-107（发布工具 → `scripts/release`）、T-108（B2 验证）、T-109～T-111（两端迁 `apps/`，证据 `b3-verification.md`）、T-112～T-114（Cloud 迁 `services/cloud` 并验证，证据 `b4-verification.md`）、T-115（原型与证据归位）、T-116（文档映射）、T-117（文档搬迁，证据 `b6-doc-migration.md`），均 2026-12-02；AC-004 单批回退演练已于 2026-12-02 完成；M-015（`clients/cdr/memory/` 历史标注）已于 2026-12-02 补齐。

1. **收尾已执行（2026-12-02）**：过程记录归档到 `.spec-flow/archive/moyu-project-harness/`；原 `docs/AI执行契约.md` 已删除，内容提炼后并入 `WORKSPACE.md`「执行原则（通用参考）」；8 个空 `docs/` 旧目录与 `src/`、`tools/` 空壳已移除；测试账号 `smoke-20261202120334@example.test` 及其会话已清理。
2. **push 已完成（2026-12-02）**：`feat/web-v2-delivery` 已推送到 `https://github.com/TAOEL/moyuai`，远端分支同名；当时 `main` 未动，后续归档与收尾已提交并推送。

### 2026-12-03～06 治理与产品交付进展（G1/G2/G3）

- G1 协作治理已落地：PR #2、#4、#5、#6、#7、#10 已合并；10 个状态标签已建立；CI 工作流 `.github/workflows/ci.yml` 已存在。
- G2 已完成：G2-01 的 PR #11、G2-02 的 PR #17 已合并；Issue #16 治理文档修订已随 PR #18 完成。
- G3-01～G3-04 对应 Issue #19、#21、#24、#27 均已完成，相关 PR #20、#22、#23、#25、#26、#28 已合并；真实宿主验收的详细限制以对应报告为准，不把“已合并”写成“已发布”。
- Issue #29 双工位规则已随 PR #30 完成；Issue #31 已关闭，PR #32 已于 2026-12-05 合并。
- CI 当前跑七项静态检查，不覆盖云端、用户端、管理端、SDK、CDR 产品测试；`main` 在 `25dfe38` 的 [CI run](https://github.com/TAOEL/moyuai/actions/runs/47558708358) 为 success。
- 2026-12-06 查询 `main` 分支对象：保护对象存在（`protected: true`），但必需状态检查为 `off` 且 `contexts/checks` 为空；过渡规则仍适用，直推限制与审批失效细则不得写成已强制。

### 2026-12-06 管理员入口（Issue #79 / #80～#85）

按设计 Issue #79 评论 7458509084 拆成 6 条线，分支从 `c5c23a6` 起**堆叠**（每个 PR 的 base 是上一条分支，diff 只含本线）：

| 线 | Issue | 分支 | PR | 状态 |
| :--- | :--- | :--- | :--- | :--- |
| A 云端首次初始化 | #80 | `taoel/home-80-cloud-init` | #86（base `main`） | 已推送，待审 |
| B Demo 与启动安全 | #81 | `taoel/home-81-demo-safety` | #87（base A） | 已推送，待审 |
| D SSO 与会话安全 | #85 | `taoel/home-85-sso-session` | #88（base B） | 已推送，待审 |
| C 统一登录前端 | #82 | `taoel/home-82-unified-login` | #89（base D） | 已推送，待审 |
| F 自动化验收 | #84 | `taoel/home-84-acceptance` | #90（base C） | 已推送，待审 |
| E 迁移/契约/文档 | #83 | `taoel/home-83-migration-docs` | —（base F） | 本地提交，待推 |

合并顺序 A → B → D → C → F → E；未合并前一律写「待审」，不写成已完成。

新增运维口径见 [docs/runbooks/21_ADMIN_ENTRY.md](docs/runbooks/21_ADMIN_ENTRY.md)：首次初始化走一次性 ticket + 浏览器表单，后台不再单独收密码；演示模式只由后台开关控制，生产开启会拒绝启动；用户端到后台走一次性交接码（`#fragment`），前台退登联动后台会话失效。


当前按以下顺序推进：

1. Issue #33：A（文档搬家）已随 PR #35 合并；B（本快照，PR #36）与 C（PR #37）仍开放，按 B → C 顺序合并，三条线都保持 `Refs #33`，未合并前不写成已完成。
2. Issue #34：Batch 0 全仓任务卡只读盘点已随 PR #38 合并；后续批次转换须先经人类确认，不批量创建 Issue、不改旧任务文档。
3. 后续 G3 工作或新一批任务卡转换，等人类确认优先级后另行派单。

### P0 决策补记（来自 `refactor/user-web-inline-styles` 的 2026-12-03 快照）

- D1 v3 已确认 C：功能市场支持单功能订阅 + 三档打包并存，`effectiveTier` 由权益推导，AI 对正常用户通用，点数钱包独立，v1 不做组织/席位；D3 AI 抠图已确认。
- D4 POC 已执行并出 `docs/phase4/T4-10-P0-poc-report.md`，建议自研最小 AI 用量账本，结论待签收；D1 数值参数（单模块/套餐价格、赠送点数、点数包/审批）见 `docs/phase4/T4-10-P0-decisions.md`。
- 下一步先签收 D4 与 D1 数值，再做 P0-3 迁移/回退与 P0-4 契约，不写业务代码、不接真实支付/Provider。
- 该快照记录的 10 个 P0 文档提交已随本分支并入；2026-12-06 工作树 `main` 已对齐 `b5af344`。

冷启动（AC-030 / AC-052）已全部通过，**不要再重复测**。

历史任务的验收标准在归档的 `tasks.md` 里，只作追溯，不再作为当前任务单。

## 四、接手时必须知道的硬约束

| 约束 | 具体要求 |
| :--- | :--- |
| 语言 | 全程简体中文，对零基础用户说人话（专业词第一次出现要打比方） |
| 先确认 | 用户说「可以 / 开始 / 同意 / 执行第 N 阶段」之前，**不新建不修改不删除文件**；只读动作可以直接做 |
| 失败即停 | 任一验证失败立刻停，汇报现场，不带着错误继续、不重试覆盖 |
| 两次熔断 | 同一问题连续修 2 次没好，必须停下汇报并给取舍方案 |
| 不删文件 | 除用户明确点名的目录，不执行任何批量删除 |
| 不装东西 | 装软件/依赖前必须说明并获批（本轮已获批安装 PowerShell 7.7.0） |
| Git | 未经明确同意，不 `commit` / `push` / `reset` / `rebase` / `clean -fd` / 删分支。例外：**人类明确批准或创建**的任务 Issue，授权在该 Issue 对应分支上普通 `commit` / `push`；AI 单方面建单不构成授权；高危操作仍逐次人类授权（口径见 `AGENTS.md` §七、`WORKSPACE.md`「权限边界与授权」） |
| 生产 | 不连生产库、不改生产配置、不停用户常驻服务 |
| 界面 | 浏览器测试只用隔离窗口，不占用主窗口 |
| 终端 | 命令给 PowerShell 写法；`.ps1` 必须用 `pwsh` 跑（5.1 会因 UTF-8 无 BOM 误报语法错） |

## 五、容易踩的坑

当前无已知坑位。2026-12-02 迁移期的旧坑已归档到本页末尾折叠区，仅作追溯。

## 六、当前状态（核对时间：2026-12-06 05:26，UTC+8）

- 本地与远端基线：不写死 HEAD，以 GitHub 为准；最近核对 2026-12-06 05:26（UTC+8），核对时 `main` HEAD 为 `ab807a2`（PR #54 合并提交），本地与远端一致。
- G1/G2 已完成；G3-01～G3-04 对应 Issue 已完成、相关 PR 已合并，但这不等于已发布或完成生产部署。
- Issue #29、#31 均已完成，PR #30、#32 已合并；Issue #33 的三条线（PR #35、#36、#37）、Issue #34（PR #38）、Issue #39（PR #41）、Issue #42（PR #44）、第一批治理 Issue #45～#48（PR #49、#50、#51、#52）、Issue #53（PR #54）均已合并；Issue #33、#34、#39、#42、#45～#48、#53 均已关闭。
- 当前没有遗留待合并的旧分支：#33 的 B/C 与 #34 的分支均已合并；活跃工作以 GitHub 上的 Issue 与 PR 实际状态为准，本页不逐条列举。
- CI 工作流当前跑七项静态检查，产品测试不在 CI 内；main 的 CI 结果不写死，最近核对（2026-12-06 05:26，UTC+8）时 `main` 最新一次推送 CI 为 success（run `47570221431`，@ `ab807a2`）。
- `main` 保护对象存在，但必需状态检查未启用；按 `REVIEW.md` 的 CI 过渡规则与人工 head 核对口径执行。
- **快照同步规则**：本页不写死 main HEAD / CI run，只写「最近核对时间」与核对时看到的状态（Issue/PR 清单仍保留具体编号与状态）；冷启动时以 GitHub 上实际的 main、Issue、PR 状态为准，本页只作导航，暂不做自动生成器。PR 合并后不必为了追一格快照单开一次同步——下次任何人核对该页时顺手刷新「核对时间」和清单即可。
- 2026-12-02 的“仅剩 push 待确认”和 2026-12-04 的“G2-02 等待一审、Issue #16 进行中”均已过期，不要再作为当前状态引用。

<details>
<summary>历史坑位（2026-12-02 迁移期，已归档）</summary>

1. **`git bundle verify` 的 stderr**：成功提示写在 stderr，PowerShell 5.1 会当致命错误 → 必须 stdout/stderr 分文件重定向，且用退出码判定。
2. **恢复副本 `git status` 变多**：Robocopy 刷新时间戳导致索引缓存失效，会误报大量 `M`；跑一次 `git diff` 刷新索引即恢复真实结果（真差异只有 `docs/README.md`）。真回退要用「快照覆盖原仓库」，不要在新仓库 checkout。
3. **目录名含中文**（如 `docs/evidence/t4-08`）：路径一律用 `-LiteralPath`，脚本内避免依赖 `-Path` 的通配解析。
4. **常驻服务**：本机有 uvicorn 服务占着 cmd 窗口，**不要在它里面敲命令**；另开 PowerShell 窗口操作。
5. **迁移后的依赖目录**：`services/cloud/node_modules`、`apps/user-web/node_modules` 原是指向旧 `刀` 的 junction；退役前已复制为真实目录。以后若再搬仓库，先把 junction 实体化，否则 `npm test` 会报 `jest` / `vitest` 找不到。

### 2026-12-03 状态快照（历史）

- 收尾项已全部执行：归档、AI 契约归属、空目录清理、测试账号清理均于 2026-12-02 完成。
- 仓库主目录迁移已完成：`moyuai` 现在是独立仓库，`.git` 是自己的目录；旧工作区 `刀` 已退役（送入回收站）。
- 本地资产已统一收进 `local/`：备份、证据、保留构建均在 `local/` 下；Git 只跟踪 `local/README.md`，`release-keys` 仍在项目外。
- `t4-09-dist` 旧构建已送回收站；回收站未清空前仍占磁盘，清空与否由技术负责人决定。
- 当时 `main` 本地领先 `origin/main` 10 个 P0 文档提交、尚未 push（2026-12-06 已随本分支并入，工作树 main 对齐 `b5af344`）；完整回归 21/21 PASS（日志 `artifacts/test-runs/20261202-205142`）。
- P0 任务卡、决策记录 D1 v3、POC 报告均已出，状态 DRAFT；D4 建议自研最小 AI 用量账本；D1 数值参数待签收；签收前不写业务代码。

</details>
