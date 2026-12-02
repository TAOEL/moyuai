# 最终回归：契约、设计令牌与文档路径（T-201）

- 执行时间：2026-12-02｜分支 `feat/web-v2-delivery`
- 原始输出：`artifacts/final-regression/t201-*.txt`（本地，不入库）

## 结果

| 检查 | 命令 | 结果 | 退出码 | 迁移前基线 |
| :-- | :-- | :-- | --: | :-- |
| 契约 | `npm run test:contracts` | 52/52 | 0 | 52/52 |
| 设计令牌 | `npm run test:design-tokens` | 52/52 | 0 | 52/52 |
| 结构检查 | `npm run check:project` | 通过，0 警告 | 0 | 通过 |
| 秘密扫描 | `npm run check:secrets` | 7 个文件，无命中 | 0 | 通过 |
| 文档链接 | `npm run check:docs` | 292 个 Markdown、151 个相对链接、断链 0 | 0 | — |

## 本次新增的能力

`scripts/governance/check-doc-links.mjs` + `npm run check:docs`：遍历全部受跟踪 Markdown，逐个验证相对链接与图片目标是否存在；代码块内的示例文本先剔除，避免误判；`http/mailto/file/#` 不参与检查。

为什么加它：文档搬迁（B6）最容易坏的就是相对链接，而这类断链不会让任何代码测试变红。阶段二最后是靠一次性临时脚本查的，固化成脚本后每次改动都能复跑。

## 边界

- `check:project` 只覆盖入口文档（README/PROJECT_MAP/HANDOFF/AGENTS/docs/README），不做全量链接；全量由 `check:docs` 承担，两者互补。
- `docs/evidence/t4-08/` 的原始证据按约定不纳入秘密扫描面。
