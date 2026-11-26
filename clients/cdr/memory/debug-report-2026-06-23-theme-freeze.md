# Debug Report: Theme Navigation Freeze

- Symptom: After opening any tool page or native parameter panel, switching theme from navigation My -> Appearance could make CorelDRAW unresponsive. Setting light theme first was also lost after opening another page or panel.
- Root cause: WebView2Manager kept an internal host theme value of `dark`. Web-originated `syncTheme` messages updated the floating dock host, but did not update the WebView2 navigation theme cache. Later host navigation generated URLs with `theme=dark`, causing the Web app to sync dark mode back to WPF. Native WPF theme refresh also inserted a theme resource dictionary into every child element during recursive traversal, which was expensive on large native panels.
- Fix: Added `WebView2Manager.SetHostTheme` and updated `PluginLifecycleManager` to sync it on `syncTheme`. Updated `NativePanelResourceLoader.RefreshThemeTree` to refresh only elements that already own native theme dictionaries, with reference-identity visited tracking.
- Evidence: `dotnet build QiTuCDR.sln --no-restore`, `dotnet test QiTuCDR.sln --no-build`, `dotnet build QiTuCDR.sln -c Release --no-restore`, and `dotnet test QiTuCDR.sln -c Release --no-build` all passed.
- Regression tests: Added tests for WebView2 host theme cache syncing and native theme refresh not adding dictionaries to plain child controls.
- Status: DONE_WITH_CONCERNS. Code is fixed and verified by tests; CDRv26 deployment is blocked because CorelDRW v26 PID 52360 is still running and not responding.
