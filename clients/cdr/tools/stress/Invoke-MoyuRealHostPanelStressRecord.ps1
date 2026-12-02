param(
    [string]$CorelProgramsDirectory = "C:\Program Files\Corel\CorelDRAW Graphics Suite\26\Programs64",
    [string]$AddonName = "Moyu.Cdr",
    [int]$Iterations = 100,
    [string]$OutputDirectory,
    [switch]$WaitForManualRun,
    [switch]$AllowNotRunning
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..\..")

if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $repoRoot "artifacts\stress"
}

if ($Iterations -le 0) {
    throw "Iterations must be greater than 0."
}

function Get-TargetCorelProcesses {
    param([string]$ProgramsDirectory)

    $programsFull = [System.IO.Path]::GetFullPath($ProgramsDirectory).TrimEnd('\')
    return @(Get-Process CorelDRW -ErrorAction SilentlyContinue | Where-Object {
        $_.Path -and [System.IO.Path]::GetFullPath($_.Path).StartsWith($programsFull, [System.StringComparison]::OrdinalIgnoreCase)
    })
}

function Get-ChildProcessTree {
    param([int[]]$ParentIds)

    if ($ParentIds.Count -eq 0) {
        return @()
    }

    $all = @(Get-CimInstance Win32_Process -ErrorAction SilentlyContinue)
    $seen = @{}
    $queue = New-Object System.Collections.Generic.Queue[int]
    foreach ($id in $ParentIds) {
        $queue.Enqueue($id)
        $seen[$id] = $true
    }

    $children = New-Object System.Collections.Generic.List[object]
    while ($queue.Count -gt 0) {
        $parent = $queue.Dequeue()
        foreach ($item in @($all | Where-Object { $_.ParentProcessId -eq $parent })) {
            if ($seen.ContainsKey([int]$item.ProcessId)) {
                continue
            }

            $seen[[int]$item.ProcessId] = $true
            $children.Add($item) | Out-Null
            $queue.Enqueue([int]$item.ProcessId)
        }
    }

    return @($children.ToArray())
}

function Get-LatestAddonEntryLogLine {
    param([string]$Prefix)

    $logPath = Join-Path ([Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData)) "Moyu.Cdr\Logs\coreldraw-addon-entry.log"
    if (-not (Test-Path -LiteralPath $logPath)) {
        return [pscustomobject]@{
            Path = $logPath
            Line = ""
        }
    }

    $line = Get-Content -LiteralPath $logPath -Encoding UTF8 -Tail 300 -ErrorAction SilentlyContinue |
        Where-Object { $_ -like "* $Prefix*" } |
        Select-Object -Last 1

    return [pscustomobject]@{
        Path = $logPath
        Line = [string]$line
    }
}

function Parse-StabilityLine {
    param([string]$Line)

    $result = @{}
    if ([string]::IsNullOrWhiteSpace($Line)) {
        return $result
    }

    $index = $Line.IndexOf("show-stability:", [System.StringComparison]::Ordinal)
    if ($index -lt 0) {
        return $result
    }

    $tail = $Line.Substring($index + "show-stability:".Length)
    foreach ($part in $tail.Split(';')) {
        $separator = $part.IndexOf('=')
        if ($separator -gt 0) {
            $key = $part.Substring(0, $separator)
            $value = $part.Substring($separator + 1)
            $result[$key] = $value
        }
    }

    return $result
}

function New-Snapshot {
    param(
        [string]$Name,
        [string]$ProgramsDirectory
    )

    $corel = Get-TargetCorelProcesses $ProgramsDirectory
    $children = Get-ChildProcessTree @($corel | ForEach-Object { [int]$_.Id })
    $webViewChildren = @($children | Where-Object { $_.Name -like "*WebView2*" -or $_.Name -like "msedgewebview2*" })
    $stability = Get-LatestAddonEntryLogLine "show-stability:"
    $parsed = Parse-StabilityLine $stability.Line

    return [pscustomobject]@{
        Name = $Name
        CapturedAt = (Get-Date).ToString("O")
        CorelProcessCount = $corel.Count
        CorelProcessIds = ($corel | ForEach-Object { $_.Id }) -join ", "
        CorelPrivateMemoryMB = [Math]::Round((($corel | Measure-Object PrivateMemorySize64 -Sum).Sum / 1MB), 2)
        CorelWorkingSetMB = [Math]::Round((($corel | Measure-Object WorkingSet64 -Sum).Sum / 1MB), 2)
        WebView2ChildProcessCount = $webViewChildren.Count
        WebView2ChildProcessIds = ($webViewChildren | ForEach-Object { $_.ProcessId }) -join ", "
        AddonEntryLogPath = $stability.Path
        LatestStabilityLine = $stability.Line
        State = $parsed["State"]
        ActiveDockPanelHostType = $parsed["ActiveDockPanelHostType"]
        ActiveDockPanelHostKind = $parsed["ActiveDockPanelHostKind"]
        IsPanelVisible = $parsed["IsPanelVisible"]
        IsWebViewInitialized = $parsed["IsWebViewInitialized"]
        WebViewCreateCount = $parsed["WebViewCreateCount"]
        WebViewAttachCallCount = $parsed["WebViewAttachCallCount"]
        DockHostFallbackCount = $parsed["DockHostFallbackCount"]
        BrowserRecoveryCount = $parsed["BrowserRecoveryCount"]
    }
}

function Add-SnapshotSection {
    param(
        [System.Collections.Generic.List[string]]$Lines,
        [object]$Snapshot
    )

    $Lines.Add("## $($Snapshot.Name)") | Out-Null
    $Lines.Add("") | Out-Null
    $Lines.Add("- CapturedAt: $($Snapshot.CapturedAt)") | Out-Null
    $Lines.Add("- CorelProcessCount: $($Snapshot.CorelProcessCount)") | Out-Null
    $Lines.Add("- CorelProcessIds: $($Snapshot.CorelProcessIds)") | Out-Null
    $Lines.Add("- CorelPrivateMemoryMB: $($Snapshot.CorelPrivateMemoryMB)") | Out-Null
    $Lines.Add("- CorelWorkingSetMB: $($Snapshot.CorelWorkingSetMB)") | Out-Null
    $Lines.Add("- WebView2ChildProcessCount: $($Snapshot.WebView2ChildProcessCount)") | Out-Null
    $Lines.Add("- WebView2ChildProcessIds: $($Snapshot.WebView2ChildProcessIds)") | Out-Null
    $Lines.Add("- State: $($Snapshot.State)") | Out-Null
    $Lines.Add("- ActiveDockPanelHostType: $($Snapshot.ActiveDockPanelHostType)") | Out-Null
    $Lines.Add("- ActiveDockPanelHostKind: $($Snapshot.ActiveDockPanelHostKind)") | Out-Null
    $Lines.Add("- IsPanelVisible: $($Snapshot.IsPanelVisible)") | Out-Null
    $Lines.Add("- IsWebViewInitialized: $($Snapshot.IsWebViewInitialized)") | Out-Null
    $Lines.Add("- WebViewCreateCount: $($Snapshot.WebViewCreateCount)") | Out-Null
    $Lines.Add("- WebViewAttachCallCount: $($Snapshot.WebViewAttachCallCount)") | Out-Null
    $Lines.Add("- DockHostFallbackCount: $($Snapshot.DockHostFallbackCount)") | Out-Null
    $Lines.Add("- BrowserRecoveryCount: $($Snapshot.BrowserRecoveryCount)") | Out-Null
    $Lines.Add("- AddonEntryLogPath: $($Snapshot.AddonEntryLogPath)") | Out-Null
    if (-not [string]::IsNullOrWhiteSpace($Snapshot.LatestStabilityLine)) {
        $Lines.Add("- LatestStabilityLine: $($Snapshot.LatestStabilityLine)") | Out-Null
    }
    else {
        $Lines.Add("- LatestStabilityLine: Pending; open Moyu.Cdr panel once to write show-stability.") | Out-Null
    }

    $Lines.Add("") | Out-Null
}

function Format-Snapshot {
    param([object]$Snapshot)

    $latestLine = $Snapshot.LatestStabilityLine
    if ([string]::IsNullOrWhiteSpace($latestLine)) {
        $latestLine = "Pending; open Moyu.Cdr panel once to write show-stability."
    }

    return @"
## $($Snapshot.Name)

- CapturedAt: $($Snapshot.CapturedAt)
- CorelProcessCount: $($Snapshot.CorelProcessCount)
- CorelProcessIds: $($Snapshot.CorelProcessIds)
- CorelPrivateMemoryMB: $($Snapshot.CorelPrivateMemoryMB)
- CorelWorkingSetMB: $($Snapshot.CorelWorkingSetMB)
- WebView2ChildProcessCount: $($Snapshot.WebView2ChildProcessCount)
- WebView2ChildProcessIds: $($Snapshot.WebView2ChildProcessIds)
- State: $($Snapshot.State)
- ActiveDockPanelHostType: $($Snapshot.ActiveDockPanelHostType)
- ActiveDockPanelHostKind: $($Snapshot.ActiveDockPanelHostKind)
- IsPanelVisible: $($Snapshot.IsPanelVisible)
- IsWebViewInitialized: $($Snapshot.IsWebViewInitialized)
- WebViewCreateCount: $($Snapshot.WebViewCreateCount)
- WebViewAttachCallCount: $($Snapshot.WebViewAttachCallCount)
- DockHostFallbackCount: $($Snapshot.DockHostFallbackCount)
- BrowserRecoveryCount: $($Snapshot.BrowserRecoveryCount)
- AddonEntryLogPath: $($Snapshot.AddonEntryLogPath)
- LatestStabilityLine: $latestLine
"@
}

function Resolve-Result {
    param([object]$After)

    if ($After.CorelProcessCount -eq 0) {
        return "BLOCKED: CorelDRAW 26 target process was not running."
    }

    if ([string]::IsNullOrWhiteSpace($After.WebViewCreateCount)) {
        return "PENDING: No show-stability snapshot was found. Open Moyu.Cdr panel and rerun."
    }

    $createCount = 999999
    if (-not [int]::TryParse([string]$After.WebViewCreateCount, [ref]$createCount)) {
        return "PENDING: WebViewCreateCount could not be parsed."
    }

    if ($createCount -le 1 -and [string]$After.State -eq "Ready" -and [string]$After.BrowserRecoveryCount -eq "0") {
        return "PASSED"
    }

    return "REVIEW: Inspect snapshot before marking M8-02 as passed."
}

New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$timestamp = Get-Date -Format "yyyyMMdd-HHmmss"
$reportPath = Join-Path $OutputDirectory "moyu-cdr-real-host-panel-stress-$timestamp.md"

$before = New-Snapshot "Before" $CorelProgramsDirectory
if ($before.CorelProcessCount -eq 0 -and -not $AllowNotRunning) {
    throw "CorelDRAW target version is not running: $CorelProgramsDirectory. Start CDRv26 or use -AllowNotRunning to create a blocked record."
}

if ($WaitForManualRun) {
    Write-Host "Manual M8-02 step:" -ForegroundColor Cyan
    Write-Host "1. In CorelDRAW 26, click Moyu.Cdr icon to open the main panel." -ForegroundColor Cyan
    Write-Host "2. Close/hide and reopen the panel $Iterations times. Switch My / Tools / AI during part of the run." -ForegroundColor Cyan
    Write-Host "3. Ensure no black blank panel, no crash, no 'server busy' dialog." -ForegroundColor Cyan
    Read-Host "Press Enter after finishing the manual panel stress run"
}

$after = New-Snapshot "After" $CorelProgramsDirectory
$result = Resolve-Result $after

$beforeText = Format-Snapshot $before
$afterText = Format-Snapshot $after

$report = @"
# Moyu.Cdr Real Host Panel Stress Record

- Scenario: M8-02 real-host high-frequency panel open/close
- CorelProgramsDirectory: $CorelProgramsDirectory
- AddonName: $AddonName
- ExpectedIterations: $Iterations
- WaitForManualRun: $WaitForManualRun
- Result: $result

## Manual Steps

1. Start CorelDRAW 26 only; do not use CorelDRAW 27 for this validation.
2. Click Moyu.Cdr icon, open the main panel, then close/hide and reopen it $Iterations times.
3. During the run, switch My / Tools / AI several times.
4. Pass only if no black blank panel, no crash, no repeated server-busy dialog, and WebViewCreateCount <= 1.

$beforeText

$afterText

## Acceptance

| Item | Target | Status | Notes |
| --- | --- | --- | --- |
| WebViewCreateCount | <= 1 |  | Fill after manual review. |
| Final State | Ready |  | Fill after manual review. |
| BrowserRecoveryCount | 0 unless recovery was intentionally tested |  | Fill after manual review. |
| Visual Stability | No black blank panel |  | Fill after manual review. |
| Host Stability | No crash / no server-busy loop |  | Fill after manual review. |
"@

$report | Set-Content -LiteralPath $reportPath -Encoding UTF8

Write-Host "Moyu.Cdr real host panel stress record" -ForegroundColor Cyan
Write-Host "Result: $result"
Write-Host "Report: $reportPath"
