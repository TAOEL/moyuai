# 2026-07-09 Dock / 面板宿主边界回归修复

## Symptom

用户反馈 Dock 工具条以及启动台、AI、品牌面板等插件窗口会显示到 Windows 桌面视窗范围中，而不是限制在当前使用的 CorelDRAW 进程主窗口内。

## Root Cause

此前根据“Windows 视窗 / 桌面边缘”这类口语需求优化 Dock 贴边时，`AddonDockPanelHost` 将正常定位边界改成了 `Screen.WorkingArea` / `GetDesktopWorkArea`，并让 Dock 窗口使用 `Topmost = true`。这使 Dock 表现得像独立 Windows 桌面工具条，而不是 CorelDRAW 宿主内插件窗口。

错误口径还被写入了 `CHANGELOG.md` 和 `docs/UI_IMPLEMENTATION_LOG.md`，存在后续再次按旧记录误改的风险。

## Fix

- `src/Host/Addons/AddonDockPanelHost.cs`
  - Dock 窗口 `Topmost` 改回 `false`。
  - Dock 也调用 `TryAttachToCorelOwner(_dockWindow)`，作为当前 CorelDRAW 进程的 owned window。
  - 新增 `GetCorelHostWorkArea` / `TryGetCurrentCorelHostBounds`。
  - Dock、主面板、品牌面板、启动台、AI 工作台等定位统一使用当前进程 `Process.GetCurrentProcess().MainWindowHandle` 的窗口矩形。
  - `GetDesktopWorkArea` 仅保留为宿主句柄不可用时的 fallback。

- `tests/Unit/QiTuCDR.Tests/AddonHostWindowBoundaryContractTests.cs`
  - 锁定 Dock 不能回到全局 Topmost。
  - 锁定 Dock 必须挂 Corel owner。
  - 锁定浮动窗口默认使用 `GetCorelHostWorkArea`，不能直接使用桌面工作区。
  - 锁定 Corel 宿主边界来自当前进程 MainWindowHandle。

- 文档
  - 修正 `CHANGELOG.md` 和 `docs/UI_IMPLEMENTATION_LOG.md` 中“Windows 桌面工作区 / 独立桌面工具窗”的错误口径。

## Verification

- `dotnet build QiTuCDR.sln --no-restore` passed.
- `dotnet test QiTuCDR.sln --no-build` passed: 207/207.
- `dotnet build QiTuCDR.sln -c Release --no-restore` passed.
- `dotnet test QiTuCDR.sln -c Release --no-build` passed: 207/207.

## Status

DONE. 仍需真实 CDRv25 / CDRv26 宿主人工确认 Dock 和各面板不会越出当前 CDR 主窗口。
