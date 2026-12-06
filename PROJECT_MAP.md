# 项目地图（PROJECT_MAP）

> 这份文件回答三件事：**现在每个目录是干嘛的**、**它以后要搬到哪**、**搬了没有**。
> 规则：只写真发生的事。标记为「未迁移」的目录，就是还在老位置，不要按新路径去找。

**最后核对**：2026-12-06｜分支 `main`｜HEAD `25dfe3891846afea22aefc4825531a5f8e9f4510`（PR #38 合并提交）
**当前状态**：方案 C 的 Setup / Implementation / Testing 三阶段已完成，第四阶段文档与验收已完成；G1/G2 已完成，G3-01～G3-04 已交付并合并；**业务目录已全部按第三节映射搬迁到位，空目录也已清理**。**2026-12-02 收尾：仓库主目录已从旧工作区 `刀` 迁到 `moyuai`，`.git` 已是本仓库自己的 Git 目录，`刀` 已退役。**

## 一、现在的目录（真实存在）

| 目录 / 文件 | 干什么用 | 属于哪一层 |
| :--- | :--- | :--- |
| `services/cloud/` | 云端 API（NestJS + Prisma 模块化单体） | 服务端 |
| `apps/user-web/` | 用户端网站（Next.js） | 应用 |
| `apps/admin-web/` | 管理后台（Vite + React） | 应用 |
| `clients/cdr/` | CorelDRAW 插件（C# / .NET Framework + WPF + WebView2） | 宿主客户端 |
| `packages/platform-sdk/` | 共享 SDK（C#）；仓库内暂无其它工程以 ProjectReference 引用，CDR 走自己的 Cloud 层 | 共享包 |
| `clients/adobe-cep/` | Adobe CEP 面板（ExtendScript/JSX）；由 `clients/cdr` 之外的独立目录承载 | 宿主客户端 |
| `contracts/` | 跨端契约 JSON + 校验脚本（跨端事实源） | 共享契约 |
| `tests/` | 跨工程公共 fixture | 测试 |
| `scripts/release/` | 发布相关工具脚本（原 `tools/release/`） | 工具 |
| `scripts/` | `dev`（启停栈）、`design`（设计令牌）、`test`（门禁脚本）、`maintenance`（备份/恢复/底座生成）、`release`（发布）、`governance`（结构/秘密检查）、`probes` | 工具 |
| `docs/` | 文档总目录，按用途分类（见下行） | 文档 |
| `docs/README.md` | 历史设计包索引（1.8 基线，路径已按新分类改写） | 文档 |
| `TEAM_ROLES.md` | 三 Agent 角色、账号、G0～G5 阶段与权限边界 | 文档 |
| `REVIEW.md` | 两轮审查、风险分档、CI 过渡规则、人类授权边界 | 文档 |
| `WORKSPACE.md` | 工作空间、Issue 状态机、交接表、发布/回滚流程 | 文档 |
| `AGENTS.md` | 唯一正式规则入口 | 文档 |
| `HANDOFF.md` | 交接断点/冷启动 | 文档 |
| `README.md` | 项目介绍与快速上手 | 文档 |
| `DESIGN.md` | 设计系统规范 | 文档 |
| `BRAND.md` | 品牌与文案规范 | 文档 |
| `docs/decisions/ADR-007-agent-roles-and-governance-phases.md` | 角色映射与 G0–G5 治理阶段编号 | 决策 |
| `docs/decisions/ADR-008-claude-review-skeleton-fixes.md` | 审查独立性、ADR 批准要求、人类授权边界 | 决策 |
| `docs/reports/` | G2 盘点报告（G2-01 主分支/交接、G2-02 产品现状） | 文档 |
| `docs/product/`、`docs/architecture/`、`docs/decisions/`、`docs/work/`、`docs/acceptance/`、`docs/runbooks/` | 编号文档按用途分类：产品、架构、决策、工作计划、验收、运行手册 | 文档 |
| `docs/runbooks/21_ADMIN_ENTRY.md` | 管理员入口运行手册：首次初始化、演示模式、SSO 交接、Cookie/反代、迁移与回滚 | 文档 |
| `docs/templates/project-base/` | 新项目底座模板（无业务代码、无秘密），配套 `New-ProjectBase.ps1` 与 15 项套版断言 | 模板 |
| `docs/archive/` | 已完成阶段的全部历史记录（m0/m1/m2/m3、stage3/stage4、phase4、admin-refine、user-web）与旧编号文档（10/13/15/17），数量随归档增长，精确以 `git ls-files docs/archive` 为准；含历史截图与日志 | 归档 |
| `docs/prototypes/admin/` | 管理后台 HTML/PNG 原型（非现役应用，原 `demo/`） | 原型 |
| `docs/evidence/t4-08/` | T4-08 验证原始证据（含敏感内容，只登记不外传；原 `刀-t4-08-verify/`；旧原件现收在 `local\evidence\t4-08-legacy/`） | 证据 |
| `local/` | 本地资产总入口：`backups/`、`evidence/`、`releases/`；除 `README.md` 外全部 Git 忽略，不入库 | 本地资产 |
| `legacy/` | 历史契约与旧解决方案 | 历史 |
| `artifacts/` | 运行期产物：`run/`（pids）、`test-runs/`（隔离测试输出） | 运行产物（不入库） |
| `.spec-flow/archive/moyu-project-harness/` | 本次整理的提案、需求、设计、任务清单与证据 | 过程记录 |
| `.github/` | GitHub Actions CI 与仓库协作配置（当前 CI 跑七项静态检查） | 治理 |
| `.git` | 本仓库自己的 Git 元数据目录（2026-12-02 从旧工作区 `刀` 迁入） | 版本控制 |

> 注：`node_modules/`、`dist/`、`.next/`、`bin/`、`obj/`、`coverage/`、`.vs/` 属可重建产物，不进备份清单。

## 二、目标结构（方案 C）

```
apps/        user-web、admin-web
services/    cloud
packages/    platform-sdk
clients/     cdr（原位）、adobe-cep
contracts/   （原位，例外）
tests/       （原位，例外）
legacy/      （原位，例外）
scripts/     dev / design / test / maintenance / release
docs/        README（索引）/ product / architecture / decisions / work / acceptance / runbooks / archive / memory / evidence / prototypes
```

## 三、迁移映射与状态（M-001 ～ M-017）

| 编号 | 现状路径 | 目标路径 | 处理方式 | 状态 |
| :--- | :--- | :--- | :--- | :--- |
| M-001 | `server/` | `services/cloud/` | 整体移动，内部结构不变 | ✅ 已迁移（2026-12-02） |
| M-002 | `user-web/` | `apps/user-web/` | 整体移动 | ✅ 已迁移（2026-12-02） |
| M-003 | `admin-web/` | `apps/admin-web/` | 整体移动 | ✅ 已迁移（2026-12-02） |
| M-004 | `src/Moyu.Platform.Sdk/` | `packages/platform-sdk/` | 整体移动，内部相对引用不变 | ✅ 已迁移（2026-12-02） |
| M-005 | `src/Moyu.AdobeCep/` | `clients/adobe-cep/` | 整体移动 | ✅ 已迁移（2026-12-02） |
| M-006 | `clients/cdr/` | 原位置 | 不搬（解决方案内部引用完整） | 保持原位 |
| M-007 | `contracts/` | 原位置 | 不搬（跨端事实源，非 npm 包） | 保持原位 |
| M-008 | `tests/` | 原位置 | 不搬（公共 fixture） | 保持原位 |
| M-009 | `tools/release/` | `scripts/release/` | 整体移动 | ✅ 已迁移（2026-12-02） |
| M-010 | `demo/` | `docs/prototypes/admin/` | 整体移动 | ✅ 已迁移（2026-12-02） |
| M-011 | `刀-t4-08-verify/` | `docs/evidence/t4-08/` | 只移动，不改写原始证据；旧目录原件另收在 `local\evidence\t4-08-legacy/` | ✅ 已迁移（2026-12-02） |
| M-012 | `legacy/` | 原位置 | 明确例外 | 保持原位 |
| M-013 | `docs/` | 分类治理 | 逐文件映射（155 条）经人工批准后执行：151 份 .md + 243 份附件搬迁，引用改写 517 处 | ✅ 已迁移（2026-12-02） |
| M-014 | `clients/cdr/docs/` | 原位置 | 模块文档留在模块旁 | 保持原位 |
| M-015 | `clients/cdr/memory/` | 原位置，标历史 | 不再作为冷启动入口 | ✅ 已标注（2026-12-02，`memory/README.md`） |
| M-016 | `src/` | 不再保留业务内容 | 两个子工程迁走后应为空；**不擅自删残留** | ✅ 已复核 0 文件并移除（2026-12-02） |
| M-017 | `tools/` | 不再保留业务内容 | `release` 迁走后应为空；有残留即停止登记 | ✅ 已复核 0 文件并移除（2026-12-02） |

**为什么留三个例外（contracts / tests / legacy）**：它们是「跨端共用的事实来源」，不是可独立发布的包，搬走只会让引用变多、收益为零。

## 四、迁移批次（执行顺序固定，不跳步）

| 批次 | 内容 | 对应任务 |
| :--- | :--- | :--- |
| B0 | 治理骨架：入口文档、规则统一、迁移清单与检查器、秘密负向检查 | T-101 ～ T-104（本阶段，不动业务目录） |
| B1 | 共享 SDK、Adobe CEP、发布工具 | T-105 ～ T-108 |
| B2 | 用户端、管理端 + 路径修复 + 验证 | T-109 ～ T-111 |
| B3 | Cloud + 路径修复 + 验证 | T-112 ～ T-114 |
| B4 | 历史证据、运行产物、原型归位 | T-115 |
| B5 | 文档逐文件映射（需人工批准） | T-116 |
| B6 | 文档实际搬迁（批准后才执行） | T-117 |

## 五、改目录时必须同时改的东西

搬一个目录，至少检查四处，缺一处就会出现「本地能跑、别人拉下来跑不起来」：

1. 根 `package.json` 的 `--prefix` 路径；
2. `scripts/dev/Start-MoyuStack.ps1`、`scripts/test/` 里的路径推导；
3. `scripts/design/` 的设计令牌校验目标路径；
4. `.sln` / `.csproj` 里的相对引用，以及 `contracts/*.mjs` 的读取路径。

其中 `scripts/release` 里的 `serverRoot` 必须与 Cloud 同批切换，**不能提前**指向还不存在的 `services/cloud`。
