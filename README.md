# 墨鱼 AI（Moyu Design Studio）

面向 CorelDRAW / Adobe 的设计辅助产品：**一套产品、一套业务契约、一套 UI 规范、多套宿主适配层**。仓库里同时有云端服务、用户端网页、管理后台、CDR 桌面插件和 Adobe CEP 面板。

## 我该先看哪个文件

| 我想知道 | 看这个 |
| :--- | :--- |
| 项目现在长什么样、每个目录干嘛用、以后要搬到哪 | [`PROJECT_MAP.md`](./PROJECT_MAP.md) |
| 现在做到哪一步了、下次从哪继续 | [`HANDOFF.md`](./HANDOFF.md) |
| 跟我（AI 或人）协作的规矩 | [`AGENTS.md`](./AGENTS.md) |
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
```

## 环境要求（缺一样就会报奇怪的错）

| 组件 | 版本基线 | 说明 |
| :--- | :--- | :--- |
| Windows + PowerShell 7 | 7.7.0 实测 | **必须 `pwsh`**。`test:health`、`test:process-*`、`test:phase4` 都写死用 `pwsh`；仓库里的 `.ps1` 是 UTF-8 无 BOM，用 5.1 跑会报「字符串缺少终止符」，那是编码假象，不是脚本坏了 |
| Node / npm | v25.9.0 / 11.12.1 | 前端与云端共用 |
| .NET SDK | 9.0.313 | SDK 与 CDR 插件测试 |
| Git | 2.53.0 | 本仓库根 `.git` 是 **worktree 指针文件**，真身在同级 `刀/.git/worktrees/刀-t4-08` |
| Robocopy | 系统自带 | 备份脚本使用 |

## 两条不能踩的线

1. **不擅自 `commit` / `push` / `reset` / `rebase` / 删分支**，需要时先说明。
2. **不删文件、不装依赖、不连生产库、不停用户常驻服务**；要动先问。

## 当前阶段

正在进行「项目底座整理（方案 C）」：把目录统一成 `apps / services / packages / clients`。
已完成第一阶段（基线、备份、隔离恢复演练、迁移前测试基线）；
**当前仍在原目录，尚未搬迁任何业务目录**——具体进度见 [`HANDOFF.md`](./HANDOFF.md)。
