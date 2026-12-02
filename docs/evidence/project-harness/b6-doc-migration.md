# B6 文档分类治理——执行与验证（T-117）

- 执行时间：2026-12-02
- 批准：用户回复“搬”，批准 `.spec-flow/active/moyu-project-harness/document-map.json` 的 155 条映射
- 范围：`docs/` 下历史文档与附件，以及全仓库对旧路径的引用

## 一、搬了什么

| 动作 | 数量 | 说明 |
| :-- | --: | :-- |
| `.md` 文档搬迁 | 151 | 155 条映射中 153 条为“建议移动”，其中 2 条是你未提交的 `docs/phase4/T4-08-billing-*.md`，**未动**（见第四节） |
| 历史附件搬迁 | 243 | 映射只覆盖 `.md`，9 个历史目录里还有 52+29 张截图、日志与 JSON；按同一相对路径搬进 `docs/archive/<目录>/`，保证 md 里的 `evidence/xxx.png` 相对链接不断 |
| 引用改写 | 517 处 / 144 个文件 | 覆盖 md、json、mjs、ps1、ts、cs；含 `package.json` 之外的契约校验脚本、治理脚本、README、AGENTS/DESIGN/BRAND |
| `docs/README.md` 裸路径修正 | 81 处 | 该文件用 `` `m1/STATUS.md` `` 这类裸写法，另写单趟替换脚本修，避免二次命中 |

最终结构：`docs/{product,architecture,decisions,work,acceptance,runbooks,archive,evidence,memory,prototypes}` + `README.md` + `DOC-MIGRATION-MAP.md`。

## 二、验证（全部真实执行）

| 检查 | 命令 | 结果 |
| :-- | :-- | :-- |
| 结构检查 | `node scripts/governance/check-project.mjs` | 通过，0 警告 |
| 秘密扫描 | `node scripts/governance/check-memory-secrets.mjs` | 通过 |
| 治理用例 | `npm run test:governance` | 14/14 |
| Markdown 断链扫描 | 自写脚本遍历全部受跟踪 `.md`，逐个解析 Markdown 链接目标 | 2 处，均为既有问题：`clients/cdr/docs/.../README.md` 指向仓库外的 `file:///C:/...`（早就失效）；`tasks.md` 的 `./evidence/backup-restore.md` |
| 契约校验 | `npm run test:contracts` | 见 `npm run` 输出，`validate-platform-matrix.mjs` 已改指 `docs/architecture/19_PLATFORM_API_MATRIX.md` |
| 旧路径残留 | `git grep` 正则扫 `docs/(m0..m3|stage3|stage4|admin-refine|user-web|phase4|编号文档)` | 26 处，全部是历史文档里提到的**从未入库或已归档文件**的描述，和 `docs/AI执行契约.md`（待裁决项） |

## 三、判定规则（歧义处理）

`docs/user-web/`（文档）与 `apps/user-web/`（应用）在历史文档里都写成 `user-web/...`，所以：

- 带 `docs/` 前缀的一律按文档改到 `docs/archive/user-web/`；
- 裸写的按前缀判断：`T-WEB-*`、`T-ADMIN-*`、`evidence/` 算文档；`src/`、`/market` 算应用；
- `docs/README.md` 里“阶段 2 新增工程：`user-web/`”这句明确指应用，已手工改成 `apps/user-web/`。

## 四、刻意没动

1. **`docs/phase4/T4-08-billing-module-audit.md`、`T4-08-billing-product-definition-v1.1.md`**：你的未跟踪工作稿，不属于底座整理对象，留在原处，是否入库由你决定。
2. **`docs/AI执行契约.md`**：映射里唯一“待裁决”项。它是一份贴进对话的契约全文，不算项目文档；要不要搬、搬去哪，等你一句话。
3. **9 个空目录**（`docs/m0`、`m1`、`m2`、`m3`、`stage3`、`stage4`、`admin-refine`、`user-web`）：内容已全部搬空，目录壳还在。按红线“不擅自删目录”，留给你确认。

## 五、回退

任何一步要退，用 `git revert` 对应提交即可；要整体退回整理前，用备份 `方案C-迁移前-r2` 覆盖原仓库（口径见 `docs/evidence/project-harness/backup-restore.md`）。本次只做文件移动与引用替换，没有改业务代码逻辑。
