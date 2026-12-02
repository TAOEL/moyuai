# 批量排版进度暂停调试报告

## Symptom

- 批量排版执行中点击暂停图标无明显响应。
- 执行中按钮显示为绿色实心圆，缺少外圈进度环效果。
- 底部状态栏文字被居中显示，不符合此前靠边状态栏口径。

## Root Cause

- 暂停按钮虽然绑定到 `CancelRequested`，但批量排版 COM 循环在 WPF Dispatcher 所在线程执行，长任务期间点击事件无法及时进入消息队列处理，导致用户看到“点了没反应”。
- 执行中按钮继续复用 `QiTuPrimaryButton`，所以按钮背景来自绿色主按钮样式；之前没有真正绘制进度环，只是把按钮做成圆形并放入暂停符号。
- `NativeToolWindow.CreateStatusBar` 中把状态文字设置为 `HorizontalAlignment.Center` 和 `TextAlignment.Center`，导致状态栏文本居中。

## Fix

- `BatchLayoutPanel` 执行中按钮改用透明 `QiTuProgressRingButton`，内容由 `Grid + Ellipse + Path + TextBlock` 组成，外圈 `Path` 根据进度绘制环形弧线。
- `NativeToolWindow` 状态栏文字恢复左对齐。
- dynamic / typed CorelDRAW adapter 在每行排版完成并发布进度后执行一次轻量 Dispatcher pump，让 WPF 输入事件有机会进入；暂停请求会触发 `TaskCancellationHub`，然后在下一次 `token.ThrowIfCancellationRequested()` 处停止。

## Evidence

- `dotnet build QiTuCDR.sln --no-restore` 通过，0 warning / 0 error。
- `dotnet test QiTuCDR.sln --no-build` 通过，128 个测试全部通过。
- `dotnet build QiTuCDR.sln -c Release --no-restore` 通过，0 warning / 0 error。
- `dotnet test QiTuCDR.sln -c Release --no-build` 通过，128 个测试全部通过。

## Regression Test

- `tests/Unit/QiTuCDR.Tests/NativePanelVisualTests.cs`
  - 验证默认按钮为 `批量排版`。
  - 验证执行中按钮内容为 `Grid` 进度环结构，尺寸为 `36 x 36`。
  - 验证结束后恢复为主按钮尺寸。

## Boundary

- 当前暂停语义是“行间暂停/取消”：正在处理的一行会先完成，随后响应暂停请求。
- 不是断点续排；若后续要“继续排版”从当前行恢复，需要把批量排版拆成持久化可恢复任务，保存下一行索引和已生成对象状态。

## Status

SUPERSEDED：该三态方案已按 2026-06-24 后续确认撤回。当前实现恢复为一态主按钮 `批量排版`，执行中仅禁用按钮；进度反馈保留在底部状态栏，暂停 / 继续 / 按钮进度环不作为当前产品口径。
