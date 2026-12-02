# 批量导出命名标签拖拽预览修复

## Symptom

批量导出面板中，`文件命名参数` 标签拖放排序时，拖拽过程源标签视觉上消失，没有像启动台工具卡片那样出现跟随鼠标的拖拽预览。

## Root Cause

`BatchExportPanel` 已经存在 `_namingDragPopup` / `_namingDragGhost`，但预览层使用 `PlacementMode.Absolute` 和 WinForms 屏幕坐标直接定位。在 CorelDRAW 宿主 + WPF 原生参数窗口组合里，这类未绑定宿主窗口的 Popup 容易不显示、层级不稳定或位置不可预期。

启动台拖拽预览可正常工作的原因是 Popup 明确绑定当前窗口作为 `PlacementTarget`，并使用窗口内相对坐标更新。

## Fix

- 将命名标签拖拽 ghost 的 Popup 改为 `PlacementMode.Relative`。
- 增加 `GetNamingDragPlacementTarget()`，优先绑定当前参数窗口，兜底绑定命名标签面板。
- 使用 `placementTarget.PointFromScreen(...)` 把鼠标屏幕坐标转换为窗口相对坐标后更新 `HorizontalOffset / VerticalOffset`。
- 后续复测发现拖拽未松开时后方标签和鼠标指针抖动。补充根因是插入线作为新子元素动态插入 `StackPanel.Children`，会改变标签行布局并触发命中测试来回切换。
- 将插入线改为复用目标标签内部已有的左 / 右内嵌线，不再动态插入占位元素，拖拽过程不改变标签布局。

## Evidence

已执行：

```powershell
dotnet build QiTuCDR.sln --no-restore
dotnet test QiTuCDR.sln --no-build
```

后续真实宿主验收重点：拖动 `客户 / 工艺 / 规格 / 数量 / 日期 / 序号` 标签时，鼠标旁应持续显示 72x28 的预览标签，源标签不应出现“对象消失”的视觉断层；悬停目标标签前后位置时，后方标签不应跳动，鼠标指针不应来回闪跳。

## Status

DONE_WITH_CONCERNS

真实 CorelDRAW 宿主视觉需要用户复测确认。
