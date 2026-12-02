# 墨鱼 AI 项目底座与目录重构 - 技术设计

> **状态**：In Review  
> **需求**：[requirements.md](./requirements.md)  
> **提案**：[proposal.md](./proposal.md)  
> **最后更新**：2026-12-01  
> **当前阶段**：Phase 3 / Design  
> **边界**：本设计尚未获实施批准；当前未执行备份、迁移、删除、提交或全量测试。

## 概览

采用“**角色化顶层目录 + 双层本地备份 + 分批实体迁移 + 每批真实验证**”的路线 C 落地方式。

这里的“一次性改成新架构”指最终不再长期保留 `server / user-web / admin-web / src` 双轨结构；**不等于一次命令搬完所有内容**。实施仍按依赖关系分批，每批都可单独验证和回退。

不引入 pnpm workspace、Turborepo、微服务或新的包管理器。现有 npm、PowerShell、.NET 和 Next/Vite/Nest 工具链保持不变。

## 架构总览

```mermaid
flowchart TD
    A[记录当前基线] --> B[本地工作区快照]
    A --> C[Git 历史 bundle]
    B --> D[哈希与范围校验]
    C --> D
    D --> E[隔离恢复演练]
    E -->|失败| X[停止，保持原目录]
    E -->|通过| F[按批准清单分批迁移]
    F --> G[同批修复代码/脚本/文档路径]
    G --> H[运行该批验证]
    H -->|失败| I[按清单回退并保留证据]
    H -->|通过| J[更新任务总账与 HANDOFF]
    J --> K{还有批次?}
    K -->|是| F
    K -->|否| L[全量回归与冷启动验收]
```

## 最终目录与逐路径映射

### 目标结构

```text
刀-t4-08/
  README.md
  AGENTS.md
  PROJECT_MAP.md
  HANDOFF.md
  DESIGN.md
  BRAND.md
  package.json
  .gitignore

  apps/
    user-web/
    admin-web/

  services/
    cloud/

  packages/
    platform-sdk/

  clients/
    cdr/
    adobe-cep/

  contracts/
  scripts/
    design/
    dev/
    test/
    probes/
    release/
  tests/
    fixtures/

  docs/
    README.md
    product/
    architecture/
    decisions/
    work/
    acceptance/
    evidence/
      t4-08/
    runbooks/
    memory/
    prototypes/
      admin/
    archive/

  legacy/                    明确保留的退役旧 CDR 供体
  artifacts/                 本地生成物，继续由 Git 忽略
  .spec-flow/
```

### 实体目录最终映射

| 编号 | 当前路径 | 最终路径 | 动作与理由 |
|---|---|---|---|
| M-001 | `server/` | `services/cloud/` | 整体移动；保留 NestJS/Prisma 工程内部结构 |
| M-002 | `user-web/` | `apps/user-web/` | 整体移动；保留 Next.js 工程内部结构 |
| M-003 | `admin-web/` | `apps/admin-web/` | 整体移动；保留 Vite 工程内部结构 |
| M-004 | `src/Moyu.Platform.Sdk/` | `packages/platform-sdk/` | 整体移动；解决方案和项目内部相对引用不变 |
| M-005 | `src/Moyu.AdobeCep/` | `clients/adobe-cep/` | 整体移动；与 CDR 同属宿主客户端 |
| M-006 | `clients/cdr/` | 原位置 | 不搬；其解决方案内部引用完整，避免无收益风险 |
| M-007 | `contracts/` | 原位置 | 不搬；它是跨端事实源，不是可发布 npm 包 |
| M-008 | `tests/` | 原位置 | 不搬；继续保存跨工程公共 fixture |
| M-009 | `tools/release/` | `scripts/release/` | 整体移动；消除 `tools` 与 `scripts` 双入口 |
| M-010 | `demo/` | `docs/prototypes/admin/` | 整体移动；内容为 HTML/PNG 原型，不作为现役应用 |
| M-011 | `刀-t4-08-verify/` | `docs/evidence/t4-08/` | 原始证据只移动、不改写；更新引用 |
| M-012 | `legacy/` | 原位置 | 明确例外；历史契约和解决方案仍依赖其内部结构 |
| M-013 | `docs/` | 分类治理 | 不按文件名批量乱分；先生成逐文件映射，人工确认后移动 |
| M-014 | `clients/cdr/docs/` | 原位置 | 模块文档留在模块旁，由根文档索引统一登记 |
| M-015 | `clients/cdr/memory/` | 原位置，标历史 | 不作为冷启动入口；新经验只进根 `docs/memory/` 收件箱 |
| M-016 | `src/` | 不再保留业务内容 | 两个子工程迁走后应为空；不擅自删除任何残留或空目录 |
| M-017 | `tools/` | 不再保留业务内容 | `release` 迁走后应为空；有残留则停止并登记 |

### 文档分类规则

文档状态统一为：`当前有效 / 草稿 / 已取代 / 历史归档`。任务状态统一为：`待办 / 进行中 / 受阻 / 完成`。验证状态统一为：`通过 / 失败 / 未验证 / 不适用`。

1. 产品口径、商业规则进入 `docs/product/`。
2. 当前系统结构和模块边界进入 `docs/architecture/`。
3. 重要取舍进入 `docs/decisions/`，采用 ADR（架构决策记录，意思是“把为什么这样定留下来”）。
4. 当前任务卡和阶段计划进入 `docs/work/`；根任务总账只保留状态和链接。
5. 人工验收结论进入 `docs/acceptance/`，命令原始输出和测试证据进入 `docs/evidence/`。
6. 启动、测试、发布、排障步骤进入 `docs/runbooks/`。
7. 未审核经验进入 `docs/memory/inbox/`；正式规则不在这里自动更新。
8. 已取代或仅供追溯的文档进入 `docs/archive/`，原文保留并标明当前替代版本。
9. `docs/phase4 / m3 / stage3` 不整目录一刀切归档；逐文件依据内容、引用和当前任务状态决定目标。
10. 每份被移动的文档必须出现在迁移清单中，包含原路径、新路径、状态和替代关系；无法判断的留在原处并请求裁决。

## 备份与恢复设计

### 拟批准的位置

以下均为**本机新目录**，实施前若已存在则停止，绝不覆盖：

- 备份根：`C:\Users\Administrator\Desktop\DEo\doubao\刀-t4-08-backup\方案C-迁移前`
- 恢复演练根：`C:\Users\Administrator\Desktop\DEo\doubao\刀-t4-08-restore-check\方案C-迁移前`

这两个位置在当前仓库之外，**必须在本次设计审批中明确同意后才会创建**；不上传、不公开分享、不自动清理。

### 双层备份

```text
方案C-迁移前/
  worktree/                 工作区文件快照
  git/
    history.bundle          已提交 Git 历史
    branch.txt              当前分支与 HEAD，不含秘密
    status.txt              工作区文件状态，不读取文件内容
  manifest/
    files.json              相对路径、大小、SHA-256
    excluded.json           排除项与理由
    summary.json            数量、大小、时间、结果
  restore-report.md         隔离恢复结果
```

- **第一层：工作区快照**。保护当前已修改和未跟踪文件，解决“只记 HEAD 救不了未提交工作”的问题。
- **第二层：Git bundle**。它是把 Git 历史打包成单个本地文件，即使原 worktree 元数据不可用，也能恢复提交历史。

### 快照范围

纳入：源码、文档、契约、脚本、隐藏配置、`.git` 指针文件、未提交文档、未跟踪的 `.tmp.js` 工作文件、原始验证证据，以及恢复所需的本地配置和密钥文件。

排除的仅限可重建内容：`node_modules/`、`dist/`、`.next/`、`bin/`、`obj/`、`coverage/`、`.vs/`、`artifacts/`、日志和 `*.tsbuildinfo`。所有排除项写入清单。

敏感文件只允许备份工具在本机复制和计算哈希；**不读取进 AI 上下文、不打印内容、不进入交付文件、不提交 Git**。

### 备份步骤

1. 重新读取分支、HEAD、工作区状态和 `.git` worktree 指向；与此前基线不同则记录新基线，不沿用旧数字。
2. 检查备份与恢复目录均不存在，检查可用磁盘空间至少覆盖“快照 + 恢复副本 + 合理余量”。
3. 使用本机复制工具创建 `worktree/`；禁止镜像删除参数，禁止覆盖已有备份。
4. 创建 `history.bundle`，保存分支、HEAD 和状态清单。
5. 对快照内文件计算 SHA-256，记录相对路径和大小；终端只输出汇总，不输出敏感路径内容。
6. 校验快照文件数量、大小和哈希；任何缺失或不一致都判失败。
7. 在恢复演练根中从 `history.bundle` 建立独立 Git 检查副本，再覆盖工作区快照；不改动原仓库和原 worktree 元数据。
8. 验证恢复副本的关键入口、当前未提交文档、抽样源码、快照清单与 Git 历史。
9. 用一个独立的合成小样本模拟“缺文件/哈希错误”，确认校验器确实会失败；不破坏真实备份。
10. 全部通过后才把备份门禁标为“通过”。任何一步失败都保持原目录不变并停止。

### 每批迁移前的漂移检查

如果备份后某个待搬文件又发生变化，先为该批次做增补备份并重新校验；不得拿旧备份覆盖用户的新工作。

## 迁移批次与引用修复

### B0：基线、备份、恢复与验证基线

- 记录当前 Git 和文件状态，执行上述备份与恢复。
- 运行不涉及生产数据、不占用主窗口的现有静态检查、单元测试和构建基线。
- 已有失败单独登记，后续只要求“不新增失败”，不把历史失败伪造成本次通过。
- 若常驻服务锁定待搬目录或依赖原路径，停止相关批次并单独请示，不擅自停止服务。

### B1：治理骨架与检查器

- 新建根 `README.md / PROJECT_MAP.md / HANDOFF.md`，更新根 `AGENTS.md` 为唯一入口。
- 建立文档状态、任务状态、迁移清单和证据模板。
- 新增基于现有 Node.js 的轻量检查：路径存在性、Markdown 相对链接、任务状态一致性、入口敏感信息负向测试。
- 本批只加治理能力，不移动业务目录；先让检查器在现有结构上跑通。

### B2：共享 SDK、Adobe CEP 与发布脚本

- 执行 M-004、M-005、M-009。
- 更新 `contracts/test-adobe-cep.mjs` 的 CEP 根路径。
- 更新 `scripts/Build-AdobeCepRelease.ps1`、`scripts/Install-AdobeCepPoc.ps1` 的源码路径。
- 更新发布脚本的仓库根推导及 `serverRoot`，由旧 `server` 改为 `services/cloud`；移动后目录层级变化必须一起修正。
- SDK 解决方案内部项目引用保持不变；更新仓内指向旧 `src/Moyu.Platform.Sdk` 的文档与脚本。
- 验证 CEP 静态检查、PowerShell 语法解析和 SDK 测试/构建。

### B3：用户端与管理端应用

- 执行 M-002、M-003。
- 根 `package.json` 的 `npm --prefix` 改为新应用路径。
- `scripts/dev/Start-MoyuStack.ps1` 的 web/admin 工作目录改为新路径。
- `apps/user-web/scripts/export-page-registry.mjs` 到 `contracts` 的相对路径由向上一层改为向两层。
- 更新 `scripts/design/` 中的应用路径注册表、测试 fixture 路径和期望错误文本；不能仅改生产代码而留下测试查旧址。
- 更新相关 README、runbook 和测试命令。
- 分别运行两端测试、构建及设计令牌检查。

### B4：Cloud 服务

- 执行 M-001。
- 根 `package.json` 的 server 测试/e2e/guard 路径改为 `services/cloud`。
- `Start-MoyuStack.ps1` 的 server/verify 工作目录改为新路径。
- 发布工具、进程归属测试、阶段回归脚本和文档中的 server 路径同步修改。
- Prisma 配置仍以其工程目录为根；不得把数据库迁移、种子或本地配置遗留在旧目录。
- 运行 Server 单测、构建和端口守卫；涉及数据库的 e2e 仅在隔离本地环境单独批准后运行。

### B5：证据、原型与文档治理

- 执行 M-010、M-011、M-013。
- `dev-e2e-subscription.mjs` 不再把新输出写入历史证据目录；未来输出改到 `artifacts/verification/subscription/`，仓库根从脚本位置推导，避免依赖调用者当前目录。
- 原 `docs/evidence/t4-08/` 保持原字节，不覆盖、不脱敏改写；另外建立不含秘密的索引。
- `demo/` 只搬入原型区，不改变 HTML/PNG 内容。
- 文档按批准的逐文件映射移动，更新相对链接、索引和替代关系。
- 运行路径/链接检查、契约检查和证据路径静态测试；真实订阅 e2e 不默认执行。

### B6：全量回归、冷启动与复用模板

- 更新所有根入口、项目地图、任务总账和 HANDOFF。
- 执行适用全量回归，保存每条命令和结果。
- 用无历史聊天的 Agent 或隔离人工演练完成冷启动问答，并真实打开其声称的文件。
- 在一个独立合成示例目录套用通用模板，不复制墨鱼 AI 业务代码或秘密。
- 核对最终 Git 状态和文件差异；未经批准不 commit、不 push。

## 数据与清单格式

### 迁移清单 `migration-map.json`

```json
{
  "batch": "B3",
  "source": "user-web",
  "destination": "apps/user-web",
  "references": ["package.json", "scripts/dev/Start-MoyuStack.ps1"],
  "verify": ["npm run test:user-web", "npm run build:user-web"],
  "rollback": "apps/user-web -> user-web",
  "status": "待办",
  "evidence": ""
}
```

实际文件还须记录本批源文件哈希、目标存在性检查和回退证据；路径均使用仓库相对路径。

### 交接文件固定字段

```text
当前目标 / 当前批次 / 当前任务
迁移前基线 / 备份位置 / 恢复演练结论
已完成 / 未完成 / 阻塞
最后执行的命令与结果
唯一下一步 / 需要用户确认的事项
```

## 批次状态机

```mermaid
stateDiagram-v2
    [*] --> 待办
    待办 --> 备份检查: 请求开始
    备份检查 --> 进行中: 备份与恢复通过
    备份检查 --> 受阻: 任一检查失败
    进行中 --> 验证中: 移动与引用修复完成
    验证中 --> 完成: 本批检查通过
    验证中 --> 待回退: 出现新增失败
    待回退 --> 受阻: 回退完成并保存证据
    受阻 --> 待办: 用户批准修正方案
    完成 --> [*]
```

任何批次处于“受阻、待回退、验证失败”时，不得开始依赖它的后续批次。

## 错误处理与停止条件

| 代码 | 触发条件 | 系统动作 | 用户能看到什么 |
|---|---|---|---|
| `BACKUP_EXISTS` | 备份目录已存在 | 停止，不覆盖 | 已存在的路径和更换名称建议 |
| `BASELINE_DRIFT` | 备份后源文件发生变化 | 停止本批，要求增补备份 | 变化文件范围，不输出秘密内容 |
| `BACKUP_MISMATCH` | 数量、大小或哈希不一致 | 禁止迁移 | 失败数量和本地清单位置 |
| `RESTORE_FAILED` | 恢复副本无法识别历史或文件 | 禁止迁移 | 失败步骤与复验方法 |
| `DEST_EXISTS` | 新路径已经存在 | 停止该移动 | 冲突路径，禁止强制覆盖 |
| `PATH_LOCK` | 常驻进程占用待搬目录 | 停止该批 | 需要用户决定是否暂停服务 |
| `OLD_PATH_REFERENCE` | 迁移后仍发现未登记旧路径 | 本批不通过 | 引用文件清单与建议修复 |
| `TEST_FAILED` | 出现迁移前没有的新失败 | 停止后续批次，准备回退 | 原基线与本次结果对比 |
| `SECRET_DETECTED` | 新入口/记忆检出秘密 | 阻止交付 | 只报类型和位置，不回显秘密 |
| `HOST_UNAVAILABLE` | Corel/Adobe 等宿主不可用 | 标未验证 | 未测项与复验命令 |

## 安全设计

- 备份与恢复只使用获批本机目录，不上传，不创建公开链接。
- 不把 `.env`、密钥、口令、Token 或原始报告内容复制到规格、HANDOFF、AI 记忆或聊天。
- 秘密扫描报告只保存文件路径、规则编号和数量，不保存匹配原文。
- 历史证据只搬不改；敏感信息清洗另开任务并单独授权。
- 不连接生产数据库，不执行真实支付、真实发布或真实签名。
- 测试使用隔离终端、虚拟窗口或合成 fixture；不占用主窗口。
- 所有复制和移动均先检查目标不存在；不使用镜像删除、强制清空或批量删除命令。

## 关键架构决策（实施后分别落 ADR）

| ADR | 决策 | 收益 | 代价/限制 |
|---|---|---|---|
| ADR-001 | 使用 apps/services/packages/clients 角色化目录 | 新人能按职责定位代码 | 需要一次性修复大量路径 |
| ADR-002 | 工作区快照 + Git bundle 双备份 | 同时保护未提交工作与提交历史 | 占用额外磁盘，必须做恢复演练 |
| ADR-003 | 模块文档留在模块旁，根索引统一管理 | 文档离代码近，减少重复搬迁 | 必须维护索引和状态一致性 |
| ADR-004 | 历史证据与未来运行输出分离 | 保护原始证据，不再混入新产物 | 需要修改证据脚本输出路径 |
| ADR-005 | 不引入新的 monorepo 包管理工具 | 改动小、无需安装新依赖 | 仍需维护根 npm 脚本 |
| ADR-006 | `legacy` 与 `contracts` 作为登记例外保留 | 避免无收益破坏历史验证 | 顶层仍有例外，必须在地图中说明 |

## 测试策略与命令矩阵

以下为设计命令，**尚未在本轮执行**；实施时先记录迁移前基线，再在新路径复跑。

| 范围 | 迁移后命令（仓库根执行） | 通过条件 |
|---|---|---|
| 契约 | `npm run test:contracts` | 退出码 0，无新增失败 |
| 设计令牌 | `npm run test:design-tokens` | 退出码 0，路径测试使用新目录 |
| Server 单测 | `npm run test:server` | 与基线相比无新增失败 |
| Server 构建 | `npm --prefix services/cloud run build` | 退出码 0 |
| 用户端测试 | `npm run test:user-web` | 退出码 0，无新增失败 |
| 用户端构建 | `npm run build:user-web` | 退出码 0 |
| 管理端测试 | `npm run test:admin-web` | 退出码 0，无新增失败 |
| 管理端构建 | `npm run build:admin-web` | 退出码 0 |
| SDK | `dotnet test packages/platform-sdk/Moyu.Platform.Sdk.sln` | 工具可用时退出码 0；否则标未验证 |
| CDR | `dotnet test clients/cdr/Moyu.Cdr.sln` | 工具/框架可用时无新增失败；否则标未验证 |
| 进程归属 | `npm run test:process-ownership` | 在隔离 fixture 中通过 |
| 生命周期 | `npm run test:process-lifecycle` | 在隔离 fixture 中通过，不碰常驻服务 |
| 发布脚本 | PowerShell 解析器检查 `scripts/release/*.ps1` | 无语法错误，不执行发布 |
| 文档与路径 | 本批新增的 Node 检查器 | 无失效链接、未登记旧路径和状态冲突 |
| 秘密负向测试 | 合成假秘密样本 + 正常样本 | 假秘密被拦截且不回显，正常样本通过 |
| 冷启动 | 三入口问答 + 真实路径打开 | 回答与实物一致 |
| 模板复用 | 合成示例项目套版 | 不依赖墨鱼业务路径即可接手 |

`test:health`、真实订阅 e2e、CDR 宿主内验证、Adobe 实际安装、真实签名和发布不默认自动执行；只有满足隔离条件并获单独确认才运行，否则在最终报告标“未验证”。

## 回退方案

1. 立即停止后续批次，保存当前失败日志和 Git 状态。
2. 对当前现场再做一次增补保护，避免回退本身覆盖新证据。
3. 按当前批次 `migration-map.json` 反向移动；仅当原路径不存在时执行，存在冲突则停止。
4. 对本批修改过的引用文件，从已验证快照恢复并复核哈希；不回退其他批次和用户新改动。
5. 对迁移中新生成且不在清单内的文件，只登记和隔离，不擅自删除。
6. 重新运行该批次基线检查，确认回到改动前状态。
7. 在 HANDOFF 写明失败原因、已恢复范围和下一步建议，等待用户决定，不连续盲目重试。

## 需求覆盖检查

- 备份、恢复、漂移和回退：覆盖 FR-006、FR-021、FR-027、FR-041～042、NFR-040～043。
- 实体目录与同批引用修复：覆盖 FR-005、FR-022～023、NFR-005。
- 文档、任务、交接和经验审核：覆盖 FR-001～010、FR-020、FR-024～028、FR-040、FR-043～044。
- 安全与禁止行为：覆盖 FR-060～067、NFR-020～022。
- 真实验证和未测项：覆盖 AC-010～017、AC-050～053。
- 冷启动和新项目复用：覆盖 AC-030、AC-052。
- 可选定时能力默认关闭：覆盖 FR-080～082。

## 待本次审批的实施边界

- [ ] 同意使用上述两个本机备份/恢复目录；目录存在即停止，不覆盖。
- [ ] 同意按 M-001～M-017 的最终映射实施，包括保留 `contracts / legacy / clients/cdr` 的例外。
- [ ] 同意路线 C 分 B0～B6 执行，每批验证；不是一条命令全搬。
- [ ] 同意默认不执行生产、真实发布、真实签名、主窗口测试或未经批准的 Git 操作。

## 本阶段停止点

技术设计已建立，等待技术负责人审阅。只有收到“继续/可以/下一步”等明确确认，才进入 Phase 4 Tasks；任务清单获批后才进入实际备份和迁移。
