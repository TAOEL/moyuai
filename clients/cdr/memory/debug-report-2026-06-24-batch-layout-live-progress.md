# 批量排版状态栏实时进度调试报告

## Symptom

- 用户反馈底部状态栏进度条没有实时展示进度，而是批量排版任务完成后才出现。
- 现有状态栏文案、细进度条和主按钮两态视觉已达标，但进度渲染时机不正确。

## Root Cause

- 批量排版 adapter 每行完成后已经发布 `BatchLayoutProgress`。
- Core 服务也会把它转换为 `task.progress` 事件。
- WPF `NativeToolWindow` 收到事件后通过 `Dispatcher.BeginInvoke` 更新状态栏。
- 但批量排版 COM 循环在同一个 WPF Dispatcher 线程上执行，长循环期间 UI 更新只能排队，直到 COM 循环结束后才渲染，因此用户看到进度条“完成后才出现”。

## Fix

- 在 `DynamicCorelDocumentAdapter` 和 `TypedCorelDocumentAdapter` 中，每行排版完成、发布 `BatchLayoutProgress` 后调用 `FlushDispatcherForBatchLayoutProgress()`。
- 该方法只在当前 WPF Dispatcher 上用一个轻量 `DispatcherFrame` 处理已排队的 UI 消息，让状态栏进度能在行边界刷新。
- 没有把 CorelDRAW COM 调用移动到后台线程，也没有重新引入暂停 / 继续 / 取消 UI。

## Evidence

- `dotnet build QiTuCDR.sln --no-restore` 通过，0 警告 0 错误。
- `dotnet test QiTuCDR.sln --no-build` 通过，128 个测试全部通过。
- `dotnet build QiTuCDR.sln -c Release --no-restore` 通过，0 警告 0 错误。
- `dotnet test QiTuCDR.sln -c Release --no-build` 通过，128 个测试全部通过。

## Regression Test

- 当前问题依赖真实 WPF Dispatcher 与 CorelDRAW COM 长循环时序，现有单元测试只能覆盖主按钮执行态、状态栏结构和事件契约，不能完全证明真实宿主渲染时机。
- 已更新批量排版验收清单，部署到 CDRv26 后需人工验证：执行 50/200 行排版时，底部状态栏进度条应随行数实时推进。

## Status

DONE_WITH_CONCERNS：根因已定位并修复，自动化验证通过；实时渲染仍需 CDRv26 真实宿主人工复验确认。
