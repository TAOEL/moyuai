# 批量转曲验收

## UI 验收

- 启动台和 Dock 快捷入口可以打开 `批量转曲` 原生参数窗口。
- 面板显示 `处理范围` 下拉：`仅选中`、`当前页`、`全文档`。
- 面板显示 `处理类型`：`文字`、`轮廓`、`形状`。
- 默认勾选 `文字` 和 `轮廓`，不默认勾选 `形状`。
- 三个处理类型都取消时，主按钮不可执行。
- 点击主按钮发送 `convertText`，不发送 `detectConvertText` 实时扫描请求。
- 成功后页脚状态显示 `转曲完成`。
- 未打开文档时显示 `未打开文档`。
- 当前文档为空时显示 `当前文档为空`。

## 功能验收

- `Selection` 范围只处理当前选区。
- `CurrentPage` 范围处理当前页面对象。
- `Document` 范围处理全文档对象，不访问 CorelDRAW 不存在的 `Document.Shapes`。
- 文字对象只在 `includeText=true` 时处理。
- 带有效描边的非文本对象只在 `includeOutline=true` 时处理。
- 无有效描边的预设形状只在 `includeShape=true` 时处理。
- 选区快照无法解析时，选区范围可回退到当前实时选区。
- 执行后可通过 CorelDRAW 撤销本次命令组。

## 性能与交互边界

- 主 UI 不提前遍历大文档对象树。
- 无目标对象、跳过对象、锁定对象和耗时细节写日志，不额外弹窗。
- 执行中拒绝重复业务请求。
- 取消任务时发布 `task.failed`，状态回到可再次执行。

## 自动化验收

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Test-MoyuFeatureDocs.ps1 -FailOnError
dotnet build Moyu.Cdr.sln --no-restore
dotnet test Moyu.Cdr.sln --no-build
```

关键测试覆盖：

- `ConvertTextUsesDocumentAdapterAndReturnsCounts`
- `ConvertTextPassesDocumentRangeToAdapter`
- `ConvertTextReturnsNoDocumentBeforeCallingAdapterWork`
- `ConvertTextFallsBackToLiveSelectionWhenSnapshotCannotResolve`
- `ConvertTextRejectsWhenAllConvertTypesDisabled`
- `ConvertTextReturnsEmptyDocumentWhenAdapterProcessesNoObjects`
- `ConvertTextPublishesProgressAndCompletedEvents`
- `ConvertTextPublishesFailedEventWhenCancelled`
- `ConvertTextProgressTrackerTests`
