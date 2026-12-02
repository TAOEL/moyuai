# 文档映射评审（T-116）

- 生成时间：2026-12-02｜共 155 条，其中建议移动 153 条、保留原位 2 条。
- 机器可读清单：`.spec-flow/active/moyu-project-harness/document-map.json`
- 人读版：`docs/DOC-MIGRATION-MAP.md`

## 需要你确认的三件事

1. **9 个历史阶段目录整体进 `docs/archive/`**（m0/m1/m2/m3/stage3/stage4/phase4/admin-refine/user-web，共 135 份）。它们是已完成阶段的记录，按规则第 8 条归档。
2. **根目录 20 份编号文档的去向**：产品/架构/决策/验收/运行手册分别进对应目录；`README.md` 留在原地做索引。
3. **一个必须先定口径的歧义**：`docs/user-web/` 是文档目录，`apps/user-web/` 是应用目录。历史文档里有大量裸写 `user-web/src/...`（指应用）和 `user-web/T-WEB-...`（指文档），**不能全局替换**。执行时我会按“`T-`/`M3_`/`evidence` 开头算文档、`src/` 开头算应用”的规则逐条判断，并在提交信息里列明。

## 不动的部分

- `docs/evidence/`（当前证据区，含 B0～B4 验证与 t4-08 原始证据）
- `docs/memory/`（经验收件箱）
- `docs/prototypes/`（原型区）

确认后回复“搬”，我按这份清单执行 T-117；任何一条你不同意，直接说编号，我改表后再动。
