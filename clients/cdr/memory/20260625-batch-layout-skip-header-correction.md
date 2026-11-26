# 批量排版跳过首行语义更正

## 最终口径

`跳过首行` 的首行指导入源中的表头行。导入后第一行默认作为表头；是否让这个表头行参与排版，由用户勾选状态决定。

- 勾选 `跳过首行`：payload 跳过表头行，模板本体使用第一条数据行。
- 未勾选 `跳过首行`：payload 在数据行前补入表头行，模板本体使用表头行。
- Core 执行阶段不再自行解释 `skipFirstRow`，只按 WPF 传入的 `rows` 排版。
- 模板本体是第一个排版槽位；第二个槽位起复制模板范围并使用后续 payload 行。

## 本次修正

- `BatchLayoutService` 不再根据 `skipFirstRow` 裁剪 `Rows`。
- `DetectToolRuntimeService` 不再根据 `skipFirstRow` 扣减 `rowCount`。
- `BatchLayoutPanel` 导入文件和多行粘贴时固定把首行作为表头，并在 `CreateRowsPayload()` 中按 `跳过首行` 决定是否把表头行补入 payload。
- 文档同步 `CHANGELOG.md`、`docs/BRIDGE_API_CONTRACT.md`、`docs/features/batch-layout/CONTRACT.md`、`docs/features/batch-layout/FLOW.md`、`docs/UI_IMPLEMENTATION_LOG.md`。
