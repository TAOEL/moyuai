# ADR-004：历史证据与未来运行输出分离

- 状态：已采纳（2026-12-02）
- 相关：M-011、`docs/evidence/t4-08/`、`artifacts/verification/`

## 背景

原 `刀-t4-08-verify/` 里是已归档的验证原始证据（含截图与敏感内容），而脚本每次运行又会往同一类目录写新产物。混在一起会导致：原始证据被覆盖、无法证明“当时到底跑出了什么”。

## 选项

| 选项 | 做法 | 缺点 |
| :-- | :-- | :-- |
| A | 都留在 `刀-t4-08-verify/` | 新输出不断污染历史证据 |
| B | 历史证据进 `docs/evidence/`，新输出进 `artifacts/` | 需要改脚本输出路径与排除规则 |
| C | 全部删掉重跑 | 破坏历史证据，不可接受 |

## 决定

采用 B：历史证据整体搬入 `docs/evidence/t4-08/`（17 份，内容零改写）；新运行输出统一进 `artifacts/`（如 `artifacts/verification/subscription/`、`artifacts/final-regression/`），`artifacts/` 不入库。

## 理由

证据的价值在于“可追溯到当时”，一旦被覆盖就等于没有。把不可变的历史与可再生的输出分开，成本最低、收益明确。

## 影响

- `services/cloud/scripts/dev-e2e-subscription.mjs` 改为从脚本位置向上找 `migration-map.json` 推仓库根，输出落 `artifacts/verification/subscription/`。
- 秘密扫描的排除路径同步覆盖 `docs/evidence/t4-08`，避免把历史敏感证据当成“泄漏”。
- 迁移时批量替换曾误改一份原始证据，已用 `git checkout` 还原——**改动历史证据必须逐字核对**。

## 验证

`node --check services/cloud/scripts/dev-e2e-subscription.mjs` 通过；路径复算等于真实仓库根；原始证据与原文件逐字一致（`git diff` 无内容变化，仅路径重命名）。

## 回退限制

`docs/evidence/t4-08/` 属只读性质，不允许“为了跑通”而修改其中内容；若必须更正，只能新增说明文件，不改原文。
