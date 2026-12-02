# {{PROJECT_NAME}}

{{PROJECT_PURPOSE}}

## 我该先看哪个文件

| 我想知道 | 看这个 |
| :-- | :-- |
| 项目长什么样、每个目录干嘛用 | [`PROJECT_MAP.md`](./PROJECT_MAP.md) |
| 现在做到哪一步、下次从哪继续 | [`HANDOFF.md`](./HANDOFF.md) |
| 跟我（AI 或人）协作的规矩 | [`AGENTS.md`](./AGENTS.md) |
| 文档总索引 | [`docs/README.md`](./docs/README.md) |
| 任务总账 | [`.spec-flow/tasks.md`](./.spec-flow/tasks.md) |

## 快速上手

```powershell
# 按项目实际技术栈替换下面命令；没有的段落就删掉
<安装依赖的命令>
<跑测试的命令>
<构建的命令>
```

所有验证命令都以**退出码**判断成败，不看日志里有没有 “OK”。

## 环境要求

| 组件 | 版本基线 | 说明 |
| :-- | :-- | :-- |
| Windows + PowerShell 7 | 7.x | `.ps1` 统一 UTF-8 无 BOM，用 5.1 跑会报编码假错误 |
| Node / npm | 按项目填写 | |
| 其它 | 按项目填写 | |

## 两条不能踩的线

1. 不擅自 `commit` / `push` / `reset` / `rebase` / 删分支，需要时先说明。
2. 不删文件、不装依赖、不连生产库、不停别人正在用的服务；要动先问。

## 当前阶段

见 [`HANDOFF.md`](./HANDOFF.md) 第二节。**没验证过的事一律写“未验证”，不写“已完成”。**
