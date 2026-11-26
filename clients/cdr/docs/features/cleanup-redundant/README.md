# 冗余清理

`冗余清理` 是 WPF 原生工具，用于清理 CorelDRAW 文档中的页面辅助线、隐藏空图层、空文本框等冗余内容。该工具带有强制二次确认，避免误删。

## 当前能力

- 执行前必须勾选 `我确认要执行冗余清理`。
- 二次确认状态不保存，每次打开默认未勾选。
- 未打开文档时阻止执行。
- 执行通过 `ICorelDocumentAdapter.CleanupRedundantAsync` 进入 Host adapter。
- 完成、失败和取消通过统一 task event 发布。
- 单项清理细节由 Host adapter 和日志处理，Core 只负责契约和状态边界。

## 设计边界

- 不支持跳过二次确认。
- 不持久化确认勾选状态。
- 不在 Core 服务层直接访问 `dynamic` 或 CorelDRAW COM。
- 不在 UI 层保存 Document、Layer、Shape 等宿主对象。

## 文档

- [流程](FLOW.md)
- [契约](CONTRACT.md)
- [验收](ACCEPTANCE.md)
