# 尺寸规整验收

## UI 验收

- 启动台和 Dock 快捷入口可以打开 `尺寸规整` 原生参数窗口。
- 面板显示 `宽度`、`高度`、`描边宽度` 和 `等比例锁定`。
- 默认宽度为 `100`，高度为 `100`，描边宽度为 `0.2`，等比例锁定开启。
- 修改任一参数会刷新运行时状态。
- 无文档或无选区时主按钮不可执行。
- 成功后页脚状态显示规整完成。
- 工具参数会保存；重置后恢复默认值。

## 功能验收

- 只填写 `outlineWidth` 时允许执行。
- `width <= 0` 或 `height <= 0` 时不调用 adapter。
- `outlineWidth < 0` 时不调用 adapter。
- 三个规整参数都缺失时不调用 adapter。
- 空选区不调用 adapter。
- 选区快照无法解析时不调用 adapter。
- 成功返回 `normalized` 数量。
- 任务取消时发布 `task.failed`。

## 自动化验收

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Test-MoyuFeatureDocs.ps1 -FailOnError
dotnet build Moyu.Cdr.sln --no-restore
dotnet test Moyu.Cdr.sln --no-build
```

关键测试覆盖：

- `NormalizeSizeAllowsOutlineOnlyAndPublishesCompletedEvent`
- `NormalizeSizeRejectsInvalidNumericPayloadBeforeAdapterWork`
- `NormalizeSizeReturnsEmptySelectionWhenSnapshotCannotResolve`
- `NormalizeSizePublishesFailedEventWhenCancelled`
- `DetectToolRuntimeRejectsNormalizeWithoutAnySize`
