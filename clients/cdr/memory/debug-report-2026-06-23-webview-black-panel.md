# Debug Report: WebView Black Panel After Reopen

- Symptom: After the floating panel was closed and opened again, the panel sometimes displayed as a black rectangle with no Web UI content.
- Root cause hypothesis confirmed: Logs showed host panel navigation URLs were issued with the correct theme, but no `WebView2 navigation completed` event followed. The hidden panel reused the same initialized WebView2 control, so if the renderer/control became stale while hidden, `AttachOrCreate()` returned the old instance and `EnsureInitializedAsync()` skipped recovery because `_initialized` was still true.
- Fix: Added `WebView2Manager.ResetBrowserForRecovery()` to dispose the current WebView2 control, clear initialization state, and preserve host navigation/theme state. `QiTuDockPanel` now exposes `ReleaseWebViewForHiddenPanel()`. `AddonDockPanelHost` calls it when the floating panel is closed/hidden or switched back to dock mode. WebView2 process failure now also resets the stale instance.
- Evidence: `dotnet build QiTuCDR.sln --no-restore`, `dotnet test QiTuCDR.sln --no-build`, `dotnet build QiTuCDR.sln -c Release --no-restore`, and `dotnet test QiTuCDR.sln -c Release --no-build` all passed.
- Deployment: Installed to CorelDRAW v26 add-on directory. `QiTuCDR.Host.dll` timestamp: 2026-06-23 16:19:35.
- Status: DONE_WITH_CONCERNS. Code and deployment completed; final confirmation requires user to reopen CDR and manually verify close/reopen panel behavior.
