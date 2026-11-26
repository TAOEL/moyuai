# 2026-07-10 Brand Main Panel Top Drag

## Symptom

用户反馈独立主面板顶部仍不能拖动，只有点击标题栏局部区域才能移动窗口。

## Root Cause

主面板拖动入口主要挂在内容 Grid / 标题 Grid 上。CorelDRAW 宿主中点击标题上方 padding、标题右侧空白或窗口外框命中路径时，事件不一定稳定落到这些局部元素，导致顶部视觉区域与实际可拖动区域不一致。

## Fix

- 在 `EnsureBrandPanelWindow()` 的 Window 级 `PreviewMouseLeftButtonDown` 增加顶部热区判断。
- 保留 `TryDragBrandPanelFromTopArea()` 统一豁免逻辑：标题下拉切换器、按钮、输入框、选择器、滚动条等交互控件不触发拖动。
- `AddonHostWindowBoundaryContractTests.BrandMainPanelCollapsedTitleSwitcherUsesOwnedDropdownWindow` 增加 Window 级顶部热区契约断言。

## Verification

- `dotnet build QiTuCDR.sln --no-restore` 通过。
- `dotnet test QiTuCDR.sln --no-build` 通过，217/217。
- `dotnet build QiTuCDR.sln -c Release --no-restore` 通过。
- `dotnet test QiTuCDR.sln -c Release --no-build` 通过，217/217。
