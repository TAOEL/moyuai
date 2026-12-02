# ADR-001：使用 apps / services / packages / clients 角色化目录

- 状态：已采纳（2026-12-02）
- 相关：M-001～M-005、M-009、`PROJECT_MAP.md`

## 背景

整理前顶层同时存在 `server/`、`user-web/`、`admin-web/`、`src/`（.NET 工程）、`tools/`、`demo/`、`刀-t4-08-verify/` 等目录，命名按“当时是什么”而非“在系统里承担什么角色”。新人（或新接手的 AI）无法从目录判断哪是服务、哪是应用、哪是共享包。

## 选项

| 选项 | 做法 | 结果 |
| :-- | :-- | :-- |
| A | 保持原样，只补 README 说明 | 零改动，但歧义不解决，长期继续劣化 |
| B | 只搬最痛的 `server/` | 改动小，但仍是半套结构，后续还要再搬一次 |
| C | 一次形成 `apps / services / packages / clients` 四层 | 一次性支付路径修复成本，之后稳定 |

## 决定

采用方案 C（用户 2026-12-01 明确选择，并要求先做真实备份）。

- `apps/`：面向最终用户的界面应用（`user-web`、`admin-web`）
- `services/`：后端服务（`cloud`）
- `packages/`：可复用的库（`platform-sdk`）
- `clients/`：宿主内运行的客户端（`cdr` 原位、`adobe-cep`）

## 理由

目录名直接表达职责，新人靠名字就能定位；同时把“改一处坏一片”的路径耦合一次性暴露并修完。

## 影响

- 需要同步修 `package.json` 的 `--prefix`、启停栈工作目录、发布脚本的 `serverRoot`、契约里的源码路径、测试里的根目录推导。
- 迁移过程中出现过两类真实故障：一是测试里写死“向上 1 层就是仓库根”，搬深一层后失败；二是 `git add -A` 误带用户临时文件。两者都已修复并写入 `docs/evidence/project-harness/b2~b4`。

## 验证

`npm run check:project`（迁移清单与实物一致）、契约 52、令牌 52、云端 142、用户端 40、管理端 41、SDK 7、CDR 464、进程 33+90 全部通过。证据见 `docs/evidence/project-harness/final-*.md`。

## 回退限制

整体回退用备份 `方案C-迁移前-r2` 覆盖原仓库（见 ADR-002）；单批回退用 `git revert` 对应 `refactor` 提交。**不能**只回退目录不回退引用，否则会出现悬空路径。
