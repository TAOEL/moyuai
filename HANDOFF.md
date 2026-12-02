# 交接断点（HANDOFF）

> 给「新接手的 AI 或人」看的。**看完这页就能接着干**，不用翻历史聊天。
> 更新时间：2026-12-02｜执行者：AI（技术负责人授权）

## 一、项目在做什么

「墨鱼 AI」仓库底座整理，路线为**方案 C**：把混乱的多套目录，收敛成
`apps / services / packages / clients` 四层，并让任何新接手的 AI 能在 10 分钟内接手。

- 提案 / 需求 / 设计 / 任务清单：`.spec-flow/active/moyu-project-harness/`
- 目录现状与目标：`PROJECT_MAP.md`
- 项目规矩（唯一）：`AGENTS.md`

## 二、现在到哪一步了

| 阶段 | 状态 | 说明 |
| :--- | :--- | :--- |
| 第一阶段 Setup（T-001～T-011） | ✅ **完成** | 基线、备份脚本、负向测试、真实备份、隔离恢复、四组迁移前基线全部通过 |
| 第二阶段 Implementation（T-101～T-117） | ✅ **B2 收口，待进 B3** | B0 治理骨架完成；**B1+B2 全部完成（T-105～T-108）**：SDK → `packages/platform-sdk`、Adobe CEP → `clients/adobe-cep`、发布工具 → `scripts/release`，并完成 B2 总验证（SDK 7 通过、CEP 契约 PASS、86 个 `.ps1` 0 解析错误、结构检查 0 警告），证据见 `docs/evidence/project-harness/b2-verification.md`。`src/` 与 `tools/` 都只剩空目录（未删）。`user-web` / `admin-web` / `server` 仍全部在原位 |

**当前分支**：`feat/web-v2-delivery`｜**HEAD**：`48bcee7` 之前的迁移提交见 `git log`（B0 五个提交 + 文档索引一个提交；**均未 push**）

### 第一阶段留下的东西（别重复做）

| 产物 | 位置 | 用途 |
| :--- | :--- | :--- |
| 有效备份 | `..\刀-t4-08-backup\方案C-迁移前-r2` | 1640 文件 / 980,083,767 字节；含工作区快照 + `git/history.bundle` |
| 恢复演练副本 | `..\刀-t4-08-restore-check\方案C-迁移前-r2\repository` | 1639 文件哈希一致、HEAD 一致、337 提交；仅作验证，**不要当工作区用** |
| 备份/恢复脚本 | `scripts/maintenance/Backup-MoyuProject.ps1`、`Test-MoyuProjectBackup.ps1` | 以退出码判定；目标已存在即失败；不删不改既有备份 |
| 证据 | `docs/evidence/project-harness/*.md` + `.spec-flow/.../evidence/*` | 备份恢复、契约令牌、Cloud、两端、宿主工具 |

**回退方法（一句话）**：把 r2 的 `worktree/` 覆盖回仓库（保留原 `.git`），Git 历史用 `history.bundle`；已验证逐文件哈希一致。

## 三、下一步做什么（按顺序，不要跳）

**已完成，别重复做**：T-105（SDK → `packages/platform-sdk`）、T-106（Adobe CEP → `clients/adobe-cep`）、T-107（发布工具 → `scripts/release`）、T-108（B2 验证，证据 `docs/evidence/project-harness/b2-verification.md`），均 2026-12-02。

1. **B3（T-109～T-111）**：`user-web`、`admin-web` → `apps/`，先 `git mv`，再改所有写死路径与 `ProjectReference`/`package.json --prefix`/脚本，最后跑两端测试与构建。一次只搬一个，搬完即验证。
2. **B4（T-112～T-114）**：Cloud 迁 `services/cloud`，**同时**把 `scripts/release/*.ps1` 里的 `serverRoot` 从 `server` 改成 `services/cloud`（必须同批，不能提前）。
3. **B5 / B6**：证据与原型归位 → 文档逐文件映射（**必须人工批准**）→ 文档搬迁。
4. **待你拍板**：`src/`、`tools/` 两个空目录现在留还是删；`docs/` 逐文件映射要不要先看一版清单。

每一步的验收标准写在 `.spec-flow/active/moyu-project-harness/tasks.md` 对应任务里，照做即可。

## 四、接手时必须知道的硬约束

| 约束 | 具体要求 |
| :--- | :--- |
| 语言 | 全程简体中文，对零基础用户说人话（专业词第一次出现要打比方） |
| 先确认 | 用户说「可以 / 开始 / 同意 / 执行第 N 阶段」之前，**不新建不修改不删除文件**；只读动作可以直接做 |
| 失败即停 | 任一验证失败立刻停，汇报现场，不带着错误继续、不重试覆盖 |
| 两次熔断 | 同一问题连续修 2 次没好，必须停下汇报并给取舍方案 |
| 不删文件 | 除用户明确点名的目录，不执行任何批量删除 |
| 不装东西 | 装软件/依赖前必须说明并获批（本轮已获批安装 PowerShell 7.7.0） |
| Git | 未经明确同意，不 `commit` / `push` / `reset` / `rebase` / `clean -fd` / 删分支 |
| 生产 | 不连生产库、不改生产配置、不停用户常驻服务 |
| 界面 | 浏览器测试只用隔离窗口，不占用主窗口 |
| 终端 | 命令给 PowerShell 写法；`.ps1` 必须用 `pwsh` 跑（5.1 会因 UTF-8 无 BOM 误报语法错） |

## 五、容易踩的坑（都实测过）

1. **`git bundle verify` 的 stderr**：成功提示写在 stderr，PowerShell 5.1 会当致命错误 → 必须 stdout/stderr 分文件重定向，且用退出码判定。
2. **恢复副本 `git status` 变多**：Robocopy 刷新时间戳导致索引缓存失效，会误报大量 `M`；跑一次 `git diff` 刷新索引即恢复真实结果（真差异只有 `docs/README.md`）。真回退要用「快照覆盖原仓库」，不要在新仓库 checkout。
3. **目录名含中文**（如 `刀-t4-08-verify`）：路径一律用 `-LiteralPath`，脚本内避免依赖 `-Path` 的通配解析。
4. **常驻服务**：本机有 uvicorn 服务占着 cmd 窗口，**不要在它里面敲命令**；另开 PowerShell 窗口操作。

## 六、当前未决 / 待用户决定

- `docs/` 的逐文件映射（T-116）必须由用户逐条批准，未批准前不动任何文档位置。
- Commit 口径：B0 与 T-105 的改动已获用户同意后按类型分批提交（中文信息、不 push）；后续每批迁移同样**先问再提交**。
- 迁移时的删除口径：只删「已获批的目录」和「可再生的编译产物（bin/obj）」，两者都要在汇报里写明数量。
