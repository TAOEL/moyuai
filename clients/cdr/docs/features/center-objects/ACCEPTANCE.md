# 一键居中验收

## UI 验收

- 启动台和 Dock 快捷入口可以打开 `一键居中` 原生参数窗口。
- 面板显示 `居中模式` 下拉：`多对象整体居中`、`多对象独立居中`、`单对象页面居中`。
- 默认选择 `多对象整体居中`。
- 无文档或无选区时主按钮不可执行。
- 切换居中模式后会刷新运行时状态。
- 多选对象时选择 `单对象页面居中`，主按钮不可执行或返回明确错误。
- 成功后页脚状态显示居中完成。

## 功能验收

- `group` 模式将多对象作为整体居中。
- `individual` 模式将多对象分别居中。
- `page` 模式只允许 1 个对象，并将该对象居中到页面。
- 非法 `mode` 不调用 adapter。
- 未打开文档不调用 adapter。
- 空选区不调用 adapter。
- 选区快照无法解析时不调用 adapter。
- 任务取消时发布 `task.failed`。

## 自动化验收

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Test-MoyuFeatureDocs.ps1 -FailOnError
dotnet build Moyu.Cdr.sln --no-restore
dotnet test Moyu.Cdr.sln --no-build
```

关键测试覆盖：

- `CenterObjectsPublishesCompletedEvent`
- `CenterObjectsAcceptsPageModeForSingleShape`
- `CenterObjectsRejectsPageModeForMultipleShapesBeforeAdapterWork`
- `CenterObjectsRejectsInvalidModeBeforeAdapterWork`
- `CenterObjectsReturnsEmptySelectionWhenSnapshotCannotResolve`
- `CenterObjectsPublishesFailedEventWhenCancelled`
- `DetectToolRuntimeRejectsPageCenterWithMultipleSelection`
