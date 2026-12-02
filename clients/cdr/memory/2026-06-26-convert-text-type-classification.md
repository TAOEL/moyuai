# 2026-06-26 批量转曲处理类型串线根因手记

## Symptom

用户在批量转曲中只勾选 `轮廓` 后点击主按钮，文本对象也被执行了转曲。

## Root Cause

WPF 参数窗口发送的 payload 正确包含 `includeText`、`includeOutline`、`includeShape`。问题在 Host adapter 分类层：旧逻辑把 `轮廓` 近似理解为“可 Ctrl+Q 的对象集合”，该集合包含文字和预设形状，导致 `includeOutline=true` 时误命中文字。

## Fix

`DynamicCorelDocumentAdapter` 与 `TypedCorelDocumentAdapter` 的批量转曲执行路径改为先生成互斥分类：

- `文字`：仅 `type=6`
- `轮廓`：非文本对象且 `Outline.Width > 0.001`，带描边对象优先归入轮廓
- `形状`：无有效描边的预设形状 `1/2/4/19/21/26`

勾选 `轮廓` 不再处理文字；勾选 `形状` 不再处理带描边轮廓对象。

真实宿主二次测试后补充修复：

- PowerClip 图文框转曲同时处理内部对象和容器框架。
- 锁定对象改为单对象临时解锁执行，并在成功或失败后尽量恢复锁定。

## Regression Tests

新增 `DynamicCorelDocumentAdapterTraversalTests` 覆盖：

- 文本对象不应被当作轮廓。
- 预设形状不应被当作轮廓。
- 带描边曲线应被当作轮廓。

## Verification

已通过：

```powershell
dotnet test tests\Unit\QiTuCDR.Tests\QiTuCDR.Tests.csproj --filter DynamicCorelDocumentAdapterTraversalTests --no-build
```

结果：15/15 通过。

后续还需完整 Debug / Release 构建与测试，并在 CDRv26 关闭后部署验证。
