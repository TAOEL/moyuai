# Dock Top And Bottom Snap Fix

## Symptom

Dragging the Dock toolbar to the left or right Windows desktop edge snapped correctly, but dragging it up or down did not reliably snap to the top or bottom edge.

## Root Cause

The old logic selected the snap edge only from the Dock window edge distance to the raw `Screen.WorkingArea` bounds. During dragging, `MoveDockWindow` first clamps the window into the work area with `DockEdgeMargin`, so the actual top and bottom target positions differ from the raw screen edge. For top and bottom drag gestures, the user's intent is also better represented by the mouse pointer being near the Windows work-area edge.

## Fix

- Added the pure helper `ResolveDockSnapEdge`.
- On drag release, snap edge resolution now first checks pointer proximity to the Windows work-area edge.
- If the pointer is not near an edge, it falls back to window distance from the margin-adjusted target positions.
- Dock remains horizontal only.

## Evidence

- `dotnet build QiTuCDR.sln --no-restore` passed.
- `dotnet test QiTuCDR.sln --no-build` passed, 196 tests.
- `dotnet build QiTuCDR.sln -c Release --no-restore` passed.
- `dotnet test QiTuCDR.sln -c Release --no-build` passed, 196 tests.
- Added regression test `DockSnapEdgeUsesPointerNearTopEdge`.
- Added regression test `DockSnapEdgeUsesWindowNearBottomTarget`.
- Deployed to the CDRv26 Addons directory with autoload enabled.
- Follow-up host screenshot showed the Dock still stopped before reaching the top edge. The remaining cause was `MoveDockWindow` clamping top/bottom with `DockEdgeMargin` while the Dock window also has a 4px transparent vertical frame margin.
- Added `DockFrameOuterVerticalMargin` and changed top/bottom movement and snap targets so the visible Dock frame can touch the Windows work-area edge.
- Added regression tests `DockTopTargetAllowsVisibleFrameToTouchWorkArea` and `DockBottomTargetAllowsVisibleFrameToTouchWorkArea`.
- Follow-up validation passed Debug / Release build and Debug / Release tests, 198 tests.
- Deployed the follow-up fix to CDRv25 and CDRv26 Addons directories with autoload enabled.
- A later comparison screenshot showed the reference toolbar visible near the top edge and fully above the taskbar, while the QiTuCDR Dock started lower and was partly hidden by the taskbar at the bottom.
- Updated the Dock to behave as an independent desktop tool window instead of a CorelDRAW owned window. Only the Dock uses Topmost; WebView2 panels and native tool panels keep their owner relationship.
- Added taskbar-aware work-area correction using `Shell_TrayWnd` and `Shell_SecondaryTrayWnd`, then kept a 6px visible desktop edge gap.
- Validation passed Debug / Release build and tests, 198 tests, and the fix was deployed to CDRv25 and CDRv26.

## Status

DONE_WITH_CONCERNS

Manual host validation is still needed in CorelDRAW: drag the Dock up, down, left, and right on the Windows desktop and confirm it snaps to the matching work-area edge without jumping.
