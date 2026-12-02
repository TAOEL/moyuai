# 墨鱼 AI 项目底座与目录重构 - 执行清单

> **状态**：四阶段全部执行完毕；最终验收报告待你确认（按 T-305 要求未提交）  
> **设计文档**：[design.md](./design.md)  
> **需求文档**：[requirements.md](./requirements.md)  
> **开始日期**：2026-12-01  
> **目标完成日期**：待定  
> **总任务数**：39  
> **当前执行任务**：无（全部收口）；下一步：你审 `docs/acceptance/project-harness-final.md`，再决定是否入库

## 执行模式（AI Agent 必读）

| 模式 | 用户指令 | 行为 |
|---|---|---|
| 单步模式（默认） | `开始执行` | 只执行一个任务，验证并更新状态后等待确认 |
| 阶段模式 | `执行第一阶段` | 只执行指定阶段，任一失败即停，阶段末等待确认 |
| 批量模式 | `全部执行` | 连续执行，但仍受备份、人工映射和高危确认门禁约束 |

通用规则：严格按顺序；开始前读取本清单和 `design.md`；完成一个任务立即勾选并记录证据；T-101 创建 HANDOFF 后同步更新 HANDOFF；失败立即停止；不得跳过备份、恢复、文档逐文件映射确认、服务停止确认或 Git 高危确认。

**顺序校准**：`scripts/release` 在 B2 迁移时只修正脚本自身仓库根推导；其中 `serverRoot` 必须在 B4 与 Cloud 同批切换，不能提前指向尚不存在的 `services/cloud`。

## 概览

| 阶段 | 任务数 | 已完成 | 进度 |
|---|---:|---:|---:|
| Setup：基线、备份与恢复 | 11 | 11 | 100% |
| Implementation：治理与实体迁移 | 17 | 17 | 100% |
| Testing：全量回归与安全核验 | 6 | 6 | 100% |
| Documentation：交接与复用 | 5 | 5 | 100% |
| **合计** | **39** | **39** | **100%** |

## 第一阶段：Setup（基线、备份与恢复）

- [x] **T-001**：重新记录 Git、worktree 和当前工作区基线
  - **复杂度**：低
  - **文件**：`.spec-flow/active/moyu-project-harness/evidence/baseline-git.md`（新建）
  - **依赖**：无
  - **验收**：记录当前分支、HEAD、`.git` 指向、已修改和未跟踪路径；不读取秘密文件内容，不沿用旧快照冒充当前状态。

- [x] **T-002**：检查备份/恢复目录、磁盘空间和工具可用性
  - **复杂度**：低
  - **文件**：`.spec-flow/active/moyu-project-harness/evidence/preflight.md`（新建）
  - **依赖**：T-001
  - **验收**：设计中的两个目标目录均不存在；Git、Node、PowerShell、复制工具可用；空间不足或目录冲突则停止。

- [x] **T-003**：实现可重复执行的本地备份脚本
  - **复杂度**：中
  - **文件**：`scripts/maintenance/Backup-MoyuProject.ps1`（新建）
  - **依赖**：T-002
  - **验收**：只写获批备份目录；目标存在即失败；包含工作区快照、Git bundle、范围/排除清单和哈希；不使用删除或镜像清理参数。
  - **证据**：`scripts/maintenance/Backup-MoyuProject.ps1`；三轮兼容性修复后通过真实备份验证（stdout/stderr 分文件、局部放宽错误偏好但以退出码判定、逐项累加字节数）。默认目录 `方案C-迁移前-r2`。

- [x] **T-004**：实现备份校验与隔离恢复脚本
  - **复杂度**：中
  - **文件**：`scripts/maintenance/Test-MoyuProjectBackup.ps1`（新建）
  - **依赖**：T-003
  - **验收**：能校验数量、大小、SHA-256 和 Git bundle；只在获批恢复目录操作；失败返回非零退出码且不回显秘密。

- [x] **T-005**：用合成样本验证备份门禁与回退动作
  - **复杂度**：中
  - **文件**：`scripts/maintenance/test-fixtures/README.md`、`docs/evidence/project-harness/backup-rollback-negative-test.md`（新建）
  - **依赖**：T-004
  - **验收**：独立的缺文件/坏哈希假样本被拦截，正常样本通过；合成目录能按清单反向恢复；不修改真实项目或真实备份。

- [x] **T-006**：执行真实工作区快照与 Git 历史备份
  - **复杂度**：中
  - **文件**：获批的 `刀-t4-08-backup/方案C-迁移前/`（本机备份，不作为普通交付物）
  - **依赖**：T-005
  - **验收**：复制与 bundle 命令成功；当前已修改/未跟踪工作被覆盖；敏感内容不上传、不打印；输出范围、排除项、文件数和哈希摘要。
  - **证据**：`刀-t4-08-backup/方案C-迁移前-r2`，1640 文件 / 980,083,767 字节，`manifest/summary.json` 清单哈希 `853f0854…008f691`；控制台输出见 `evidence/real-backup-output-r2.txt`。首次失败目录 `方案C-迁移前` 保留现场未删除。
  - **注意**：Task 描述中的目录名 `方案C-迁移前` 因首次失败现场占用，经说明后改用 `方案C-迁移前-r2`，未删除任何既有文件。

- [x] **T-007**：执行独立恢复演练并保存证据
  - **复杂度**：中
  - **文件**：获批的 `刀-t4-08-restore-check/方案C-迁移前/`、`docs/evidence/project-harness/backup-restore.md`
  - **依赖**：T-006
  - **验收**：恢复副本可识别 Git 历史，清单与哈希一致，未提交文档和抽样源码可读取；原仓库未改变。失败则后续全部停止。
  - **证据**：`docs/evidence/project-harness/backup-restore.md`；恢复副本 1639 文件哈希一致、HEAD `efc0bb9…` 一致、337 提交、已跟踪文件删除数 0；状态条目差异已定性为索引 stat 缓存噪声，刷新后真实内容差异仅 `docs/README.md`（与原仓库未提交修改一致）。

- [x] **T-008**：记录契约与设计令牌的迁移前基线
  - **复杂度**：低
  - **文件**：`docs/evidence/project-harness/baseline-contracts-design.md`
  - **依赖**：T-007
  - **验收**：运行 `npm run test:contracts` 和 `npm run test:design-tokens`，记录命令、退出码和已有失败。
  - **证据**：两条命令退出码均 0；设计令牌 52 项通过 / 0 失败，耗时 9,679 ms。

- [x] **T-009**：记录 Cloud 的迁移前测试与构建基线
  - **复杂度**：低
  - **文件**：`docs/evidence/project-harness/baseline-server.md`
  - **依赖**：T-007
  - **验收**：运行现有 Server 单测和构建；不连接生产，不执行会修改业务数据的 e2e。
  - **证据**：`npm run test:server`=0、`npm --prefix server run build`=0；e2e 与 test:health 按设计不执行。

- [x] **T-010**：记录用户端与管理端的迁移前基线
  - **复杂度**：中
  - **文件**：`docs/evidence/project-harness/baseline-web.md`
  - **依赖**：T-007
  - **验收**：分别运行两端测试和构建，记录各项结果，不把已有失败写成通过。
  - **证据**：user-web test/build、admin-web test/build 四条均退出码 0，无既有失败。

- [x] **T-011**：记录 .NET、PowerShell 与隔离进程测试基线
  - **复杂度**：中
  - **文件**：`docs/evidence/project-harness/baseline-host-tools.md`
  - **依赖**：T-007
  - **验收**：确认 SDK/CDR 可用测试命令，解析发布脚本语法，运行隔离 fixture 的进程测试；宿主不可用时标未验证。
  - **环境补齐**：经确认后安装 PowerShell 7.7.0（`winget install Microsoft.PowerShell`），未改动任何脚本代码。
  - **证据**：SDK/CDR `dotnet test` 均 0；pwsh 7 下 17 个 `.ps1` 解析 0 错误（5.1 的 11 个报错确认为 UTF-8 无 BOM 编码假象）；`test:process-ownership`=0、`test:process-lifecycle`=0（90 项断言，未改 `artifacts/run/pids.json`，四端服务 PID 未变）。

## 第二阶段：Implementation（治理与实体迁移）

- [x] **T-101**：建立三个人类/AI 入口和当前交接
  - **复杂度**：中
  - **文件**：`README.md`、`PROJECT_MAP.md`、`HANDOFF.md`（新建）
  - **依赖**：T-008、T-009、T-010、T-011
  - **验收**：说明当前旧路径、目标路径和当前批次；不能把尚未迁移的目标目录写成已经存在。
  - **证据**：三份文件已建；`PROJECT_MAP.md` 中 M-001～M-017 全部标注真实状态（move 项均为「未迁移」），并写明 contracts/tests/legacy 三个例外及 B0～B6 批次。

- [x] **T-102**：统一规则入口、文档状态和经验收件箱
  - **复杂度**：中
  - **文件**：`AGENTS.md`、`clients/cdr/AGENTS.md`、`docs/README.md`、`docs/memory/inbox/README.md`
  - **依赖**：T-101
  - **验收**：根规则唯一；CDR 旧 memory 标为历史参考；经验未经批准不得进入正式规则；保留现有有效规则。
  - **证据**：`AGENTS.md` 新增「十一、入口文档与经验收件箱」，明确唯一规则入口与上升路径；`clients/cdr/AGENTS.md` 顶部新增 2026-12-02 记忆边界；新建 `docs/memory/inbox/README.md`；`docs/README.md` 顶部加导航补充。原有章节未删改。

- [x] **T-103**：建立实体迁移清单与路径/Markdown 检查器
  - **复杂度**：中
  - **文件**：`migration-map.json`、`scripts/governance/check-project.mjs`、`scripts/governance/check-project.test.mjs`
  - **依赖**：T-101
  - **验收**：覆盖 M-001～M-017 的当前状态；检查目标存在性、旧路径登记和相对链接；正常/坏样本结果符合预期。
  - **证据**：清单 17 条；检查器含四类判定（源/目标存在性、提前切换、`--prefix` 目录真实性、入口文档相对链接）；6 个用例通过，真实仓库 `npm run check:project` 退出码 0。

- [x] **T-104**：建立 AI 入口与经验收件箱的秘密负向检查
  - **复杂度**：中
  - **文件**：`scripts/governance/check-memory-secrets.mjs`、`scripts/governance/check-memory-secrets.test.mjs`
  - **依赖**：T-102
  - **验收**：合成假秘密被拦截且日志不回显，正常文本通过；不读取 `.env`、密钥或原始敏感证据。
  - **证据**：5 类规则（AWS Key / 私钥块 / JWT / 键值凭据 / 中文口令）；命中只报文件、行号、规则名与长度，不输出原文；8 个用例通过；`.env`、`*.key`、`刀-t4-08-verify` 在扫描面之外；真实仓库 `npm run check:secrets` 退出码 0（7 个文件）。

- [x] **T-105**：迁移共享 SDK 到 `packages/platform-sdk`
  - **复杂度**：低
  - **文件**：`src/Moyu.Platform.Sdk/`、`packages/platform-sdk/`、`migration-map.json`
  - **依赖**：T-103、T-104
  - **验收**：目标不存在才移动；移动后相对解决方案引用完整；源目录无未经登记的残留；更新清单。
  - **证据**：2026-12-02 `git mv` 整体迁移 15 个跟踪文件（Git 识别为 14 个纯重命名 + README 重命名带修改）；移动前确认 `packages/` 不存在。全仓库 26 处 `ProjectReference` 无一指向 SDK，`package.json` 与 `scripts/` 也无旧路径，故无跨工程引用需改。按用户批准的 A 方案删除 3 个工程的 `bin/obj`（136 个被忽略的编译产物），旧路径整体消失。`dotnet test packages/platform-sdk/Moyu.Platform.Sdk.sln` 7 项通过、退出码 0；`npm run check:project` 退出码 0（17 条一致、0 警告）；`npm run test:governance` 14 项通过。残留旧路径仅存在于历史文档（`docs/archive/stage3/`、`docs/archive/17_PHASE3_PLAN.md`、`docs/README.md` 阶段 3 段落）与清单 `from` 字段，按设计不改写历史证据。

- [x] **T-106**：迁移 Adobe CEP 并修复其静态检查与安装/构建路径
  - **复杂度**：中
  - **文件**：`src/Moyu.AdobeCep/`、`clients/adobe-cep/`、`contracts/test-adobe-cep.mjs`、`scripts/Build-AdobeCepRelease.ps1`、`scripts/Install-AdobeCepPoc.ps1`
  - **依赖**：T-105
  - **验收**：静态检查读取新目录；PowerShell 语法有效；不执行真实安装或签名。
  - **证据**：2026-12-02 `git mv` 迁移 13 个文件（全部识别为重命名），源目录无 bin/obj 残留，`src/` 已空。修正 4 处写死路径：`contracts/test-adobe-cep.mjs` 的 `resolve("clients/adobe-cep")`、两个 `.ps1` 的 `$SourcePath`、`clients/adobe-cep/README.md` 说明；另同步 `DESIGN.md` 运行时矩阵与 `user-web/src/lib/web-api.ts` 的注释引用。验证：`node contracts/test-adobe-cep.mjs` 通过（13 文件、manifest 主机 PHSP/PHXS/ILST）；`npm run test:contracts` 52 项通过、退出码 0；两个 `.ps1` 用 Parser 解析 0 错误且默认 `$SourcePath` 指向真实目录；`npm run check:project` 0 错误 0 警告；`npm run test:governance` 14 项通过。**未执行真实安装、未签名**。

- [x] **T-107**：迁移发布工具到 `scripts/release`
  - **复杂度**：中
  - **文件**：`tools/release/`、`scripts/release/`、`migration-map.json`
  - **依赖**：T-106
  - **验收**：脚本仓库根推导正确；本批仍保持当前 Cloud 路径，不提前切换；不执行发布；`tools` 有残留则停止。
  - **证据**：2026-12-02 `git mv tools/release scripts/release`，4 个 `.ps1` 全部识别为重命名，`tools/` 已无残留（只剩空目录，未删）。三个脚本用 `Join-Path $PSScriptRoot "..\.."` 推仓库根，`tools\release` 与 `scripts\release` 层级相同，故**无需改内容**；复算结果等于仓库根（`is_repo_root=True`），`serverRoot` 指向的 `server/` 存在，`services/cloud` 不存在（确认未提前切换）。`Publish-Release.ps1` 全部路径由参数传入，与仓库结构无关。4 个脚本 Parser 解析 0 错误。**未执行任何发布命令**。

- [x] **T-108**：验证 B2 的 SDK、CEP 与发布脚本
  - **复杂度**：中
  - **文件**：`docs/evidence/project-harness/b2-verification.md`
  - **依赖**：T-107
  - **证据**：2026-12-02 六项全绿——SDK `dotnet test` 7 通过 0 失败；`contracts/test-adobe-cep.mjs` PASS（13 文件、PHSP/PHXS/ILST）；全仓 86 个 `.ps1` 解析错误 0；`check:project` 0 错误 0 警告；秘密扫描 7 文件无命中；治理用例 14/14。另确认 `services/cloud`、`apps/` 均不存在（未提前切换），`serverRoot` 仍指 `server/`。明细见 `docs/evidence/project-harness/b2-verification.md`。
  - **验收**：运行 SDK 可用测试/构建、CEP 静态检查、PowerShell 解析和项目路径检查；无新增失败才进入 B3。

- [x] **T-109**：迁移用户端与管理端到 `apps`
  - **复杂度**：中
  - **文件**：`user-web/`、`admin-web/`、`apps/user-web/`、`apps/admin-web/`
  - **依赖**：T-108
  - **验收**：目标不存在才移动；本地配置随工程保留；发现锁定或用户新改动则停止并增补备份。
  - **证据**：2026-12-02 两个目录各自由 `git mv` 整体搬入 `apps/`，user-web 84 个、admin-web 51 个跟踪文件全部识别为重命名，内部结构未变。

- [x] **T-110**：修复应用迁移后的根命令、启动、页面注册表和设计令牌路径
  - **复杂度**：高，限定为路径修改，不拆业务代码
  - **文件**：`package.json`、`scripts/dev/Start-MoyuStack.ps1`、`scripts/design/`、`apps/user-web/scripts/export-page-registry.mjs`
  - **依赖**：T-109
  - **验收**：所有已确认引用指向新路径；设计令牌测试 fixture 与期望文本同步；无无关逻辑变化。
  - **证据**：`package.json`、`scripts/design` 四个脚本、`scripts/dev/Start-MoyuStack.ps1`、`scripts/test/Run-MoyuPhase4Regression.ps1`、两份契约 JSON、`server/src/main.ts` 共 60 余处路径已同步；只改路径与解析方式，未改业务逻辑。

- [x] **T-111**：验证 B3 两端测试、构建和启动脚本
  - **复杂度**：中
  - **文件**：`docs/evidence/project-harness/b3-verification.md`
  - **依赖**：T-110
  - **验收**：两端测试/构建、设计令牌、页面注册表和 PowerShell 解析均无新增失败；不占用主窗口。
  - **证据**：user-web 40 项、admin-web 41 项、设计令牌 52 项、跨端契约 52 项、server 142 项全部通过；两端构建成功；86 个 `.ps1` 零解析错误。明细见 `docs/evidence/project-harness/b3-verification.md`。

- [x] **T-112**：迁移 Cloud 到 `services/cloud`
  - **复杂度**：中
  - **文件**：`server/`、`services/cloud/`、`migration-map.json`
  - **依赖**：T-111
  - **证据**：2026-12-02 `git mv server services/cloud`，275 个跟踪文件全部识别为重命名；NestJS 模块、Prisma schema 与迁移、test、public 原样保留；常驻 3000 端口服务未停止。
  - **验收**：先检查常驻服务和目录锁定；未经批准不停止服务；目标不存在才移动；Prisma、本地配置和未跟踪工作文件完整随迁移保留。

- [x] **T-113**：修复 Cloud 迁移后的根命令、启动、发布和测试路径
  - **复杂度**：高，限定为路径修改
  - **文件**：`package.json`、`scripts/dev/`、`scripts/test/`、`scripts/release/`、已确认的引用文件
  - **依赖**：T-112
  - **证据**：`scripts/release` 三个脚本的 `serverRoot` 与本批同批切到 `services/cloud`；`package.json` 3 条 `--prefix`、启停栈 3 处工作目录、阶段 4 回归 2 步、三份契约校验脚本、platform-sdk 的 39 条源码路径、legacy 打包脚本 3 处、README 与 user-web 说明均已同步；未改业务规则与数据库内容。
  - **验收**：同一批完成路径切换；发布脚本此时才改用 `services/cloud`；不修改业务规则或数据库内容。

- [x] **T-114**：验证 B4 Cloud 测试、构建和进程守卫
  - **复杂度**：中
  - **文件**：`docs/evidence/project-harness/b4-verification.md`
  - **依赖**：T-113
  - **验收**：单测、构建、端口守卫和隔离进程测试无新增失败；涉及业务数据的 e2e 标未验证，除非另行获批。
  - **证据**：契约 52 项、云端单测 142 项、进程所有权 33 项、进程生命周期 90 项全部通过；`nest build` 成功；结构检查 0 警告；98 个 `.ps1` 零解析错误。真实数据库 e2e 未运行，按要求标“未验证”。明细见 `docs/evidence/project-harness/b4-verification.md`。

- [x] **T-115**：分离历史证据、新运行输出并迁移原型
  - **复杂度**：中
  - **文件**：`刀-t4-08-verify/`、`docs/evidence/t4-08/`、`demo/`、`docs/prototypes/admin/`、`services/cloud/scripts/dev-e2e-subscription.mjs`
  - **依赖**：T-114
  - **验收**：原证据内容不变；未来输出指向 `artifacts/verification/subscription/`；用静态测试验证路径，不默认运行真实订阅流程。
  - **证据**：`demo` 10 个文件进 `docs/prototypes/admin`，`刀-t4-08-verify` 17 个文件进 `docs/evidence/t4-08`，原始证据内容零改写（批量替换误改的一处已还原）。`dev-e2e-subscription.mjs` 改为从脚本位置推仓库根，新输出落 `artifacts/verification/subscription/`，`node --check` 通过、路径复算等于真实仓库根；秘密扫描排除路径同步覆盖新目录。

- [x] **T-116**：生成全部文档的逐文件迁移与状态映射，并等待人工批准
  - **复杂度**：高
  - **文件**：`.spec-flow/active/moyu-project-harness/document-map.json`、`document-map-review.md`
  - **依赖**：T-115
  - **证据**：生成 `.spec-flow/active/moyu-project-harness/document-map.json`（155 条：153 条建议移动、1 条保留、1 条待裁决）与 `document-map-review.md`，另出人读版 `docs/DOC-MIGRATION-MAP.md`。按任务要求**停在这里**，等用户批准映射后再执行 T-117。
  - **验收**：每份待移动文档有原路径、新路径、状态、替代关系和链接影响；不确定项单列。**本任务完成清单生成后即停止，用户批准映射才可执行 T-117。**

- [x] **T-117**：按批准映射迁移文档并更新索引与相对链接
  - **复杂度**：高，按已批准清单分组执行
  - **文件**：`docs/`、已批准 `document-map.json` 中列出的引用文件
  - **依赖**：T-116 + 用户明确批准文档映射
  - **验收**：只移动清单内文档；不删除原文；所有相对链接和替代关系通过检查；未决文档留原处并登记。
  - **证据**：2026-12-02 按批准映射执行——151 份 `.md` + 243 份历史附件搬迁（附件按同相对路径进 `docs/archive/`，保证图片链接不断），517 处引用改写（144 个文件），`docs/README.md` 裸路径另修 81 处。结构检查 0 警告、治理 14/14、契约 52/52；Markdown 断链仅剩 1 处仓库外旧链接（用户既有文档指向桌面外路径）。2 份未提交计费稿与 `docs/AI执行契约.md` 按约定留原处并登记。明细见 `docs/evidence/project-harness/b6-doc-migration.md`。

## 第三阶段：Testing（全量回归与安全核验）

- [x] **T-201**：复跑契约、设计令牌和文档路径检查
  - **复杂度**：中
  - **文件**：`docs/evidence/project-harness/final-contracts-design-docs.md`
  - **依赖**：T-117
  - **验收**：对应命令退出码和结果完整记录；无未登记旧路径、失效相对链接或状态冲突。
  - **证据**：契约 52/52、令牌 52/52、`check:project` 0 警告、秘密扫描干净；新增 `npm run check:docs`（292 个 Markdown / 151 个相对链接 / 断链 0）。明细见 `final-contracts-design-docs.md`。

- [x] **T-202**：复跑 Cloud 全部适用静态检查、单测和构建
  - **复杂度**：中
  - **文件**：`docs/evidence/project-harness/final-server.md`
  - **依赖**：T-201
  - **验收**：与迁移前基线相比无新增失败；数据库 e2e 单独标注。
  - **证据**：24 个套件 / 142 个用例通过，`nest build` 与 `tsc --noEmit` 均 0 错误；真实数据库 e2e 与整套启动标“未验证”。明细见 `final-server.md`。

- [x] **T-203**：复跑用户端与管理端全部适用测试和构建
  - **复杂度**：中
  - **文件**：`docs/evidence/project-harness/final-web.md`
  - **依赖**：T-201
  - **验收**：与基线相比无新增失败，启动文档中的路径真实存在。
  - **证据**：用户端 40/40 + 构建成功；管理端 41/41 + 构建成功；启动文档提到的 6 个脚本全部存在。

- [x] **T-204**：复跑 SDK、CDR、CEP 和发布脚本可用检查
  - **复杂度**：中
  - **文件**：`docs/evidence/project-harness/final-clients-release.md`
  - **依赖**：T-201
  - **验收**：无悬空项目引用；宿主/签名不可用项明确标未验证，不宣称宿主内通过。
  - **证据**：SDK 7/7（net8.0）、CDR 464/464（net48）、CEP 静态 PASS（13 文件）、91 个 `.ps1` 零解析错误；宿主内运行、真实签名、真实发布标“未验证”。

- [x] **T-205**：复跑隔离进程归属与生命周期测试
  - **复杂度**：中
  - **文件**：`docs/evidence/project-harness/final-process.md`
  - **依赖**：T-202、T-203
  - **验收**：仅使用合成 fixture 或获批隔离环境；常驻服务状态不被擅自改变；不运行真实发布。
  - **证据**：进程所有权 33 项、生命周期 90 项全部通过；四端受保护服务 PID 未变化、日常 pids 未改写。

- [x] **T-206**：执行秘密负向测试、Git 范围和最终差异审计
  - **复杂度**：中
  - **文件**：`docs/evidence/project-harness/final-safety-diff.md`
  - **依赖**：T-201～T-205
  - **验收**：假秘密被拦截且不回显；只存在获批改动；无未授权删除、提交、推送、业务重写或系统设置变化。
  - **证据**：假口令与假私钥均被拦截且不回显（退出码 1），真实仓库扫描干净；20 个本地提交、净删除 0、未 push、无系统设置变更。

## 第四阶段：Documentation（交接与复用）

- [x] **T-301**：把根入口、项目地图和 HANDOFF 更新为最终真实状态
  - **复杂度**：中
  - **文件**：`README.md`、`PROJECT_MAP.md`、`HANDOFF.md`、`docs/README.md`
  - **依赖**：T-206
  - **验收**：地图与实物一致；备份位置、最后验证、未测项和唯一下一步真实；不残留“计划”冒充“完成”。
  - **证据**：`README.md` 增加 `check:project/check:secrets/check:docs` 三条命令与“当前阶段/未验证”两段；`PROJECT_MAP.md` 补 `docs` 分类、`docs/archive` 与 M-013 完成状态；`HANDOFF.md` 增第三阶段行；`docs/README.md` 增目录导航表。`check:project` 0 警告、`check:docs` 断链 0。

- [x] **T-302**：沉淀六项关键架构决策记录
  - **复杂度**：中
  - **文件**：`docs/decisions/ADR-001`～`ADR-006` 对应文档
  - **依赖**：T-301
  - **验收**：每项包含背景、选项、决定、理由、影响、验证和回退限制；内容与设计及实际结果一致。
  - **证据**：`docs/decisions/ADR-001`～`ADR-006` 六份 + `README.md` 索引；每份七段齐全，内容取自 `design.md` 第 322～331 行与实际执行结果（含两次真实故障）。

- [x] **T-303**：制作通用项目底座模板并做合成项目套版测试
  - **复杂度**：中
  - **文件**：`docs/templates/project-base/`、`artifacts/project-base-smoke/`（本地生成物）
  - **依赖**：T-301
  - **验收**：模板不含墨鱼业务代码和秘密；合成示例能生成入口、地图、交接、任务和收件箱；检查结果保存。
  - **证据**：`npm run test:project-base` 生成合成项目并跑 15 项断言，15/15 通过：7 个入口齐全、无占位符残留、无业务标签、秘密扫描 exit=0；结果写在 `artifacts/project-base-smoke/<时间戳>/verification.json`。

- [x] **T-304**：执行无历史上下文的冷启动交接验收
  - **复杂度**：中
  - **文件**：`docs/acceptance/project-harness-cold-start.md`
  - **依赖**：T-301
  - **验收**：由无历史聊天的新 Agent 或用户按三入口独立回答并打开真实文件；若未实际进行，必须标“未验证”，不得由当前 Agent 自称无记忆。
  - **证据**：`docs/acceptance/project-harness-cold-start.md` 已备好 6 题、判定标准与记录模板；**实际未执行，状态标“未验证”**，未由当前 Agent 自证。

- [x] **T-305**：形成最终验收报告并交付，不自动提交
  - **复杂度**：中
  - **文件**：`docs/acceptance/project-harness-final.md`、`HANDOFF.md`
  - **依赖**：T-302、T-303、T-304
  - **验收**：逐项映射 AC-001～AC-053；列出通过、失败、未验证和不适用；只有获批且实际完成的项目才标完成；不 commit、不 push。
  - **证据**：`docs/acceptance/project-harness-final.md` 逐条映射 22 条 AC（通过 18、部分或无法判定 2、未验证 2），含未验证项的复验步骤；按任务要求**未提交**。

## 进度追踪

| 阶段 | 状态 | 当前任务 | 证据 |
|---|---|---|---|
| Setup | 完成 | 无（待确认进入 Implementation） | [基线](./evidence/baseline-git.md)、[预检](./evidence/preflight.md)、[失败记录](./evidence/backup-failure.md)、[备份恢复](/docs/evidence/project-harness/backup-restore.md)、[契约令牌](/docs/evidence/project-harness/baseline-contracts-design.md)、[Cloud](/docs/evidence/project-harness/baseline-server.md)、[两端](/docs/evidence/project-harness/baseline-web.md)、[宿主工具](/docs/evidence/project-harness/baseline-host-tools.md) |
| Implementation | 完成 | 无（17/17，2026-12-02） | [项目地图](/PROJECT_MAP.md)、[交接](/HANDOFF.md)、[迁移清单](/migration-map.json)、[检查器](/scripts/governance/check-project.mjs)、[秘密扫描](/scripts/governance/check-memory-secrets.mjs)、[B2 验证证据](/docs/evidence/project-harness/b2-verification.md)、[B3 验证证据](/docs/evidence/project-harness/b3-verification.md)、[B4 验证证据](/docs/evidence/project-harness/b4-verification.md)、[文档映射](/docs/DOC-MIGRATION-MAP.md)、[B6 迁移证据](/docs/evidence/project-harness/b6-doc-migration.md) |
| Testing | 完成 | 无（6/6，2026-12-02） | [契约/令牌/文档](/docs/evidence/project-harness/final-contracts-design-docs.md)、[Cloud](/docs/evidence/project-harness/final-server.md)、[两端](/docs/evidence/project-harness/final-web.md)、[客户端与发布脚本](/docs/evidence/project-harness/final-clients-release.md)、[进程](/docs/evidence/project-harness/final-process.md)、[安全与差异](/docs/evidence/project-harness/final-safety-diff.md) |
| Documentation | 完成 | 无（5/5，2026-12-02） | [冷启动验收](/docs/acceptance/project-harness-cold-start.md)、[最终验收报告](/docs/acceptance/project-harness-final.md)、[ADR 索引](/docs/decisions/README.md)、[底座模板](/docs/templates/README.md) |

状态只使用：`待办 / 进行中 / 受阻 / 完成`。每次开始或结束任务必须同步本表和对应证据；T-101 创建 HANDOFF 后再同步 HANDOFF。

## 依赖关系

```mermaid
flowchart LR
    T001[T-001 基线] --> T002[T-002 预检]
    T002 --> T003[T-003 备份脚本]
    T003 --> T004[T-004 校验脚本]
    T004 --> T005[T-005 合成负测]
    T005 --> T006[T-006 真实备份]
    T006 --> T007[T-007 恢复演练]
    T007 --> T008[T-008～T-011 验证基线]
    T008 --> T101[T-101～T-104 治理骨架]
    T101 --> T105[T-105～T-108 SDK/CEP/Release]
    T105 --> T109[T-109～T-111 Apps]
    T109 --> T112[T-112～T-114 Cloud]
    T112 --> T115[T-115 证据与原型]
    T115 --> T116[T-116 文档映射]
    T116 -->|人工批准| T117[T-117 文档迁移]
    T117 --> T201[T-201～T-206 全量核验]
    T201 --> T301[T-301～T-305 交接与复用]
```

## 阻塞记录

| 阻塞 | 影响任务 | 提出日期 | 负责人 | 状态 | 解决方式 |
|---|---|---|---|---|---|
| PowerShell 5.1 将 `git bundle verify` 的成功 stderr 消息当作终止错误，真实备份未完成；部分备份目录已保留 | T-003、T-006；T-007～T-011 暂停 | 2026-12-01 | 技术负责人 | 已解决 | 保留失败现场，改用 `方案C-迁移前-r2`；脚本改为 stdout/stderr 分文件并按退出码判定，真实备份与恢复演练均已通过 |
| 本机未安装 PowerShell 7（`pwsh`），`test:process-ownership`、`test:process-lifecycle` 无法执行；`.ps1` 为 UTF-8 无 BOM，5.1 解析报「字符串缺少终止符」 | T-011 的进程基线；T-101 之后的迁移验证 | 2026-12-02 | 技术负责人 | 已解决 | 经确认选 A：`winget install Microsoft.PowerShell` 安装 7.7.0；两条进程测试退出码 0，pwsh 7 下 17 个脚本 0 解析错误。环境依赖已登记进 T-011 证据 |

## 变更记录

| 日期 | 变更 | 原因 |
|---|---|---|
| 2026-12-01 | 初版 39 项任务 | 将已批准的路线 C 设计拆成可验证、可回退的小步骤 |
| 2026-12-01 | Cloud 路径切换调整到 B4 | 避免发布脚本在中间批次指向不存在的目录 |

## 完成门禁

只有同时满足以下条件才可归档本规格：

- [ ] 所有适用任务已完成，受阻/未验证项已明确列出并由技术负责人确认。
- [ ] 备份、隔离恢复和至少一次回退证据链完整。
- [ ] 所有适用测试通过；已有失败与新增失败清楚区分。
- [ ] 文档、地图、HANDOFF、ADR 和真实文件一致。
- [ ] 冷启动和模板复用已真实执行，或明确标未验证。
- [ ] 最终差异审计通过，无未授权删除、提交、推送或生产操作。
- [ ] 技术负责人明确同意归档后，才移动到 `.spec-flow/archive/moyu-project-harness/`。

## 本阶段停止点

任务清单已建立，等待技术负责人确认执行模式。确认前不执行 T-001，不创建备份，不移动目录。
