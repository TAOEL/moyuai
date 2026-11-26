# 冗余清理验收

## UI 验收

- 启动台和 Dock 快捷入口可以打开 `冗余清理` 原生参数窗口。
- 面板显示 `我确认要执行冗余清理` 复选框。
- 默认未勾选确认项。
- 未勾选确认项时主按钮不可执行。
- 勾选确认项后，且运行时状态允许时，主按钮可执行。
- 关闭并重新打开面板后确认项仍为未勾选。
- 成功后页脚状态显示清理完成。

## 功能验收

- `confirmed=false` 或缺失时不调用 adapter。
- 未打开文档时不调用 adapter。
- `confirmed=true` 且文档可用时调用 `CleanupRedundantAsync`。
- 成功返回 `removed` 数量。
- 任务取消时发布 `task.failed`。
- CorelDRAW 操作失败时返回 `COM_EXCEPTION`。

## 自动化验收

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\validation\Test-MoyuFeatureDocs.ps1 -FailOnError
dotnet build Moyu.Cdr.sln --no-restore
dotnet test Moyu.Cdr.sln --no-build
```

关键测试覆盖：

- `CleanupRedundantRequiresConfirmationBeforeAdapterWork`
- `CleanupRedundantPublishesCompletedEvent`
- `CleanupRedundantPublishesFailedEventWhenCancelled`
- `CleanupRedundantPublishesFailedEventWhenComFails`
