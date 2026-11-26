# 批量导出流程

## 主链路

```text
WPF BatchExportPanel
  -> batchExport payload
  -> BatchExportCommand
  -> BatchExportService
  -> SelectionSnapshotService（选中模式）
  -> ICorelDocumentAdapter.BatchExportAsync
  -> IComDispatcher
  -> CorelDRAW Export / ExportEx / PublishToPDF
  -> task.progress / task.completed / task.failed
```

## 文档信息读取

```text
WPF 获取 / 取值按钮
  -> batchExportReadDocumentInfo
  -> BatchExportService.ReadDocumentInfoAsync
  -> ICorelDocumentAdapter.GetBatchExportDocumentInfoAsync
  -> documentName / documentNameWithoutExtension / documentDirectory / pageCount
```

页面模式点击“全部”时，WPF 使用 `pageCount` 写入页范围 `1-pageCount`；读不到页数时只回退到 `1-1`，不写固定假页数。

## 导出目标语义

| 模式 | 策略 | 导出目标 |
| --- | --- | --- |
| 选中 | 整体 | 当前选区作为一个文件 |
| 选中 | 群组 | 当前选区中的顶层群组 |
| 选中 | 所有 | 当前选区中的顶层对象，群组不递归拆分 |
| 页面 | 整体 | 指定页范围内每页一个文件 |
| 页面 | 群组 | 指定页范围内每页顶层群组 |
| 页面 | 所有 | 指定页范围内每页顶层对象，群组不递归拆分 |

## COM 生命周期

- 选中模式先捕获 `SelectionShapeIds`，后续按 ShapeId 重新解析。
- 导出每个目标时临时解析、临时选择、立即导出、立即释放。
- 不长期持有 Shape、Page、Document、ShapeRange 等 COM 对象。
