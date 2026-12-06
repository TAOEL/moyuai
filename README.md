# 墨鱼 AI（Moyu Design Studio）

面向 CorelDRAW / Adobe 的设计辅助产品：**一套产品、一套业务契约、一套 UI 规范、多套宿主适配层**。仓库里同时有云端服务、用户端网页、管理后台、CDR 桌面插件和 Adobe CEP 面板。

## 我该先看哪个文件

| 我想知道 | 看这个 |
| :--- | :--- |
| 项目现在长什么样、每个目录干嘛用、以后要搬到哪 | [`PROJECT_MAP.md`](./PROJECT_MAP.md) |
| 现在做到哪一步了、下次从哪继续 | [`HANDOFF.md`](./HANDOFF.md) |
| 跟我（AI 或人）协作的规矩 | [`AGENTS.md`](./AGENTS.md) |
| 角色、账号、职责分工与治理阶段 | [`TEAM_ROLES.md`](./TEAM_ROLES.md) |
| PR 审查流程、证据与人类决定边界 | [`REVIEW.md`](./REVIEW.md) |
| 工作空间、Issue→PR 工作流与权限边界 | [`WORKSPACE.md`](./WORKSPACE.md) |
| 视觉、配色、排版规范 | [`DESIGN.md`](./DESIGN.md) |
| 文档总索引（历史设计包） | [`docs/README.md`](./docs/README.md) |

## 快速上手

在仓库根目录，用 **PowerShell 7**（`pwsh`）打开终端：

```powershell
npm install                      # 根目录装公共依赖（首次）
npm --prefix services/cloud install      # 云端依赖
npm --prefix apps/user-web install    # 用户端依赖
npm --prefix apps/admin-web install   # 管理端依赖
```

常用验证命令（根目录执行，均以退出码判断成败）：

```powershell
npm run test:contracts        # 跨端契约 + 设计令牌
npm run test:design-tokens    # 只跑设计令牌
npm run test:server           # 云端单测
npm --prefix services/cloud run build # 云端构建
npm run test:user-web         # 用户端测试
npm run build:user-web        # 用户端构建
npm run test:admin-web        # 管理端测试
npm run build:admin-web       # 管理端构建
dotnet test packages/platform-sdk/Moyu.Platform.Sdk.sln
dotnet test clients/cdr/Moyu.Cdr.sln
npm run test:process-ownership    # 隔离进程所有权（假进程表，不碰真实进程）
npm run test:process-lifecycle    # 隔离启停链路（独立端口/独立 pids）
npm run check:project             # 目录结构、迁移状态、入口文档链接
npm run check:secrets             # 文档类文件秘密扫描（只报位置，不回显原文）
npm run check:docs                # 全仓 Markdown 相对链接（断链则退出码 1）
```

## 环境要求（缺一样就会报奇怪的错）

| 组件 | 版本基线 | 说明 |
| :--- | :--- | :--- |
| Windows + PowerShell 7 | 7.7.0 实测 | **必须 `pwsh`**。`test:health`、`test:process-*`、`test:phase4` 都写死用 `pwsh`；仓库里的 `.ps1` 是 UTF-8 无 BOM，用 5.1 跑会报「字符串缺少终止符」，那是编码假象，不是脚本坏了 |
| Node / npm | Node 22.x（CI 固定 22；开发机 2026-12-04 实测 v22.23.2 / npm 10.9.8） | 前端与云端共用；Node 25 不是当前基线 |
| .NET SDK | 9.0.313 | SDK 与 CDR 插件测试 |
| Git | 2.53.0 | 本仓库根 `.git` 是完整 Git 目录（2026-12-02 从旧工作区 `刀` 迁入），不再依赖外部 worktree |
| Robocopy | 系统自带 | 备份脚本使用 |

## 两条不能踩的线

1. **不擅自 `commit` / `push` / `reset` / `rebase` / 删分支**，需要时先说明。
2. **不删文件、不装依赖、不连生产库、不停用户常驻服务**；要动先问。

## 当前阶段

「项目底座整理（方案 C）」**四阶段均已执行完**：

1. **Setup**：真实备份（`local\backups\pre-migration-r2`，原 `..\刀-t4-08-backup\方案C-迁移前-r2`）+ 隔离恢复演练（1639 文件哈希一致）+ 迁移前测试基线。
2. **Implementation**：目录已收成 `apps / services / packages / clients` + `scripts / docs / contracts / tests / legacy`；文档按用途分类进 `docs/`，历史阶段记录整体进 `docs/archive/`。
3. **Testing**：契约 52、令牌 52、云端 142、用户端 40、管理端 41、SDK 7、CDR 464、进程 33+90 全部通过；全仓文档断链 0。
4. **Documentation**：入口文档定稿、ADR 体系（当时六份，后续增补至八份）、底座模板 15/15、最终验收报告（22 条 AC：通过 22、部分 0、未验证 0）。

2026-12-02 收尾实跑：三端口（3000/3001/5173）起栈健康检查 5/5；修复 `.env` 加载顺序导致的启动崩溃；两端登录页用真实账号走通；AC-004 单批回退演练通过（回退后工作树哈希与批次前一致）；管理端入口包 890 KB → 480 KB。

2026-12-02 晚：仓库主目录已迁到 `moyuai`，旧工作区 `刀` 已退役（送入回收站）；迁移前 `.git` 与全引用 bundle 备份在 `local\backups\git-20261202-194145`（原 `..\moyuai-git-backup-20261202-194145`）。

**还没验证的事**（别当成已经跑过）：真实数据库 e2e、宿主内实跑（CDR v27 已做，PS/AI 仍待验证）、真实签名与发布（G3-04 已补齐发布链与信任公钥，生产信任根仍待验证）、登录后页面的人工细看。逐项状态见 [`HANDOFF.md`](./HANDOFF.md) 与 `docs/acceptance/`。
