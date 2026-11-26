# CDRv25 hidden CorelDRW lifecycle residue

## Symptom

User restarted and closed CorelDRAW v25 after opening QiTuCDR Dock, main panel and parameter panels, but a hidden `CorelDRW.exe` process remained.

Observed state before fix:

```text
PID 69064
Path: C:\Program Files\Corel\CorelDRAW Graphics Suite\25\Programs64\CorelDRW.exe
MainWindowHandle: 0
HasExited: False
LoadedAddonModuleCount: 12
WebView2ChildProcessCount: 0
```

## Root cause

The visible CorelDRAW main window could disappear before the process entered `ProcessExit`.

Existing lifecycle cleanup depended on `ProcessExit`, `Application.Exit`, `Unloaded`, or normal owned-window close paths. In this hidden-process state, `ProcessExit` did not fire because the process was still alive, while `MainWindowHandle` was already `0`, so the static `AddonEntry` lifecycle kept holding QiTuCDR modules.

## Fix

- Added an `AddonEntry` host main-window watchdog.
- The watchdog starts with the static lifecycle, checks `Process.GetCurrentProcess().MainWindowHandle` every second, and only arms after a non-zero main window has been observed.
- If the main window is then missing for two consecutive ticks, it calls `StopLifecycleCore("host-main-window-lost")`.
- Stopping lifecycle now always stops the watchdog.
- Multi-CorelDRAW isolation is mandatory: the watchdog observes only `Process.GetCurrentProcess()` and must not enumerate, close, kill, or message any other `CorelDRW.exe` process.
- COM fallback isolation is mandatory: `CorelApplicationResolver` may only accept a candidate application when its `MainWindowHandle` maps back to `Process.GetCurrentProcess().Id`; version-only, ProgID-only, ROT-name-only, or application-name-only matches are not enough.
- Added contract coverage in `AddonHostWindowBoundaryContractTests`.
- Updated `docs/HOST_WINDOW_BOUNDARY_RULES.md`, `docs/UI_IMPLEMENTATION_LOG.md`, and `CHANGELOG.md`.

## Verification

```text
dotnet build QiTuCDR.sln --no-restore
Result: pass, 0 warnings, 0 errors

dotnet test QiTuCDR.sln --no-build
Result: pass, 213/213

dotnet build QiTuCDR.sln -c Release --no-restore
Result: pass, 0 warnings, 0 errors

dotnet test QiTuCDR.sln -c Release --no-build
Result: pass, 213/213
```

Deployment to v25:

```text
Install-QiTuCorelDrawAddon.ps1 -CorelProgramsDirectory "C:\Program Files\Corel\CorelDRAW Graphics Suite\25\Programs64" -Force -EnableAutoLoad
Status: OK
```

Post-deploy no-residue state:

```text
ProcessCount: 0
LoadedAddonModuleCount: 0
WebView2ChildProcessCount: 0
```

## Follow-up manual acceptance

Open CorelDRAW v25, open QiTuCDR Dock, main panel and at least one WPF native parameter panel, then close CorelDRAW v25 directly.

Expected:

```text
ProcessCount = 0
LoadedAddonModuleCount = 0
WebView2ChildProcessCount = 0
```

If CorelDRAW briefly enters the hidden-window state before exiting, logs should include:

```text
host-main-window-lost
lifecycle-stopping:host-main-window-lost
lifecycle-stopped:host-main-window-lost
```
