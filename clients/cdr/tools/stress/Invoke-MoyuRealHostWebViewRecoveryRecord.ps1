param(
    [string]$CorelProgramsDirectory = "C:\Program Files\Corel\CorelDRAW Graphics Suite\26\Programs64",
    [string]$AddonName = "Moyu.Cdr",
    [int]$Iterations = 1,
    [int]$PostTriggerDelaySeconds = 3,
    [string]$OutputDirectory,
    [switch]$KillWebView2Child,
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

if ($PostTriggerDelaySeconds -lt 0) {
    throw "PostTriggerDelaySeconds must be greater than or equal to 0."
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

function Get-WebView2Children {
    param([object[]]$CorelProcesses)

    $children = Get-ChildProcessTree @($CorelProcesses | ForEach-Object { [int]$_.Id })
    return @($children | Where-Object { $_.Name -like "*WebView2*" -or $_.Name -like "msedgewebview2*" })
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

function Get-LatestRuntimeLogLine {
    param([string]$Pattern)

    $logRoot = Join-Path ([Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData)) "Moyu.Cdr\Logs"
    $logPath = Join-Path $logRoot ((Get-Date).ToUniversalTime().ToString("yyyyMMdd") + ".log")
    if (-not (Test-Path -LiteralPath $logPath)) {
        return [pscustomobject]@{
            Path = $logPath
            Line = ""
        }
    }

    $line = Get-Content -LiteralPath $logPath -Encoding UTF8 -Tail 500 -ErrorAction SilentlyContinue |
        Where-Object { $_ -like "*$Pattern*" } |
        Select-Object -Last 1

    return [pscustomobject]@{
        Path = $logPath
        Line = [string]$line
    }
}

function Parse-RecoveryLine {
    param([string]$Line)

    $result = @{
        Count = ""
        State = ""
    }

    if ([string]::IsNullOrWhiteSpace($Line)) {
        return $result
    }

    $countMatch = [regex]::Match($Line, "BrowserRecoveryCount=(\d+)")
    if ($countMatch.Success) {
        $result.Count = $countMatch.Groups[1].Value
    }

    $stateMatch = [regex]::Match($Line, ";State=([A-Za-z]+)")
    if ($stateMatch.Success) {
        $result.State = $stateMatch.Groups[1].Value
    }

    return $result
}

function New-Snapshot {
    param(
        [string]$Name,
        [string]$ProgramsDirectory
    )

    $corel = Get-TargetCorelProcesses $ProgramsDirectory
    $webViewChildren = Get-WebView2Children $corel
    $stability = Get-LatestAddonEntryLogLine "show-stability:"
    $parsed = Parse-StabilityLine $stability.Line
    $recovery = Get-LatestRuntimeLogLine "Browser recovery completed:"
    $recoveryParsed = Parse-RecoveryLine $recovery.Line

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
        RuntimeLogPath = $recovery.Path
        LatestStabilityLine = $stability.Line
        LatestRecoveryLine = $recovery.Line
        State = $parsed["State"]
        IsPanelVisible = $parsed["IsPanelVisible"]
        IsWebViewInitialized = $parsed["IsWebViewInitialized"]
        WebViewCreateCount = $parsed["WebViewCreateCount"]
        WebViewAttachCallCount = $parsed["WebViewAttachCallCount"]
        StabilityBrowserRecoveryCount = $parsed["BrowserRecoveryCount"]
        RuntimeBrowserRecoveryCount = $recoveryParsed.Count
        RuntimeRecoveryState = $recoveryParsed.State
    }
}

function Format-Snapshot {
    param([object]$Snapshot)

    $latestStability = $Snapshot.LatestStabilityLine
    if ([string]::IsNullOrWhiteSpace($latestStability)) {
        $latestStability = "Pending; open Moyu.Cdr panel once to write show-stability."
    }

    $latestRecovery = $Snapshot.LatestRecoveryLine
    if ([string]::IsNullOrWhiteSpace($latestRecovery)) {
        $latestRecovery = "Pending; trigger WebView2 recovery after deploying recovery logging."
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
- IsPanelVisible: $($Snapshot.IsPanelVisible)
- IsWebViewInitialized: $($Snapshot.IsWebViewInitialized)
- WebViewCreateCount: $($Snapshot.WebViewCreateCount)
- WebViewAttachCallCount: $($Snapshot.WebViewAttachCallCount)
- StabilityBrowserRecoveryCount: $($Snapshot.StabilityBrowserRecoveryCount)
- RuntimeBrowserRecoveryCount: $($Snapshot.RuntimeBrowserRecoveryCount)
- RuntimeRecoveryState: $($Snapshot.RuntimeRecoveryState)
- AddonEntryLogPath: $($Snapshot.AddonEntryLogPath)
- RuntimeLogPath: $($Snapshot.RuntimeLogPath)
- LatestStabilityLine: $latestStability
- LatestRecoveryLine: $latestRecovery
"@
}

function Convert-ToIntOrZero {
    param([string]$Value)

    $number = 0
    if ([int]::TryParse($Value, [ref]$number)) {
        return $number
    }

    return 0
}

function Stop-OneWebView2Child {
    param([object[]]$CorelProcesses)

    $children = @(Get-WebView2Children $CorelProcesses | Sort-Object WorkingSetSize -Descending)
    if ($children.Count -eq 0) {
        return ""
    }

    $target = $children[0]
    Stop-Process -Id ([int]$target.ProcessId) -Force
    return [string]$target.ProcessId
}

function Resolve-Result {
    param(
        [object]$Before,
        [object]$After,
        [string[]]$KilledProcessIds
    )

    if ($After.CorelProcessCount -eq 0) {
        return "BLOCKED: CorelDRAW 26 target process was not running."
    }

    if (-not $KillWebView2Child -and -not $WaitForManualRun) {
        return "PENDING: No recovery trigger requested; rerun with -KillWebView2Child or -WaitForManualRun."
    }

    $beforeRuntime = Convert-ToIntOrZero $Before.RuntimeBrowserRecoveryCount
    $afterRuntime = Convert-ToIntOrZero $After.RuntimeBrowserRecoveryCount
    $beforeStability = Convert-ToIntOrZero $Before.StabilityBrowserRecoveryCount
    $afterStability = Convert-ToIntOrZero $After.StabilityBrowserRecoveryCount
    $runtimeRecovered = $afterRuntime -gt $beforeRuntime -and [string]$After.RuntimeRecoveryState -eq "Ready"
    $stabilityRecovered = $afterStability -gt $beforeStability -and [string]$After.State -eq "Ready"

    if (($runtimeRecovered -or $stabilityRecovered) -and $After.CorelProcessCount -gt 0) {
        return "PASSED"
    }

    if ($KilledProcessIds.Count -gt 0) {
        return "REVIEW: Recovery trigger ran, but recovery count did not advance in logs."
    }

    return "PENDING: Manual recovery run has not been confirmed."
}

New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$timestamp = Get-Date -Format "yyyyMMdd-HHmmss"
$reportPath = Join-Path $OutputDirectory "moyu-cdr-real-host-webview-recovery-$timestamp.md"

$before = New-Snapshot "Before" $CorelProgramsDirectory
if ($before.CorelProcessCount -eq 0 -and -not $AllowNotRunning) {
    throw "CorelDRAW target version is not running: $CorelProgramsDirectory. Start CDRv26 or use -AllowNotRunning to create a blocked record."
}

$killed = New-Object System.Collections.Generic.List[string]

if ($KillWebView2Child) {
    for ($i = 0; $i -lt $Iterations; $i++) {
        $corel = Get-TargetCorelProcesses $CorelProgramsDirectory
        $killedPid = Stop-OneWebView2Child $corel
        if (-not [string]::IsNullOrWhiteSpace($killedPid)) {
            $killed.Add($killedPid) | Out-Null
        }

        Start-Sleep -Seconds $PostTriggerDelaySeconds
    }
}

if ($WaitForManualRun) {
    Write-Host "Manual M8-03 step:" -ForegroundColor Cyan
    Write-Host "1. In CorelDRAW 26, keep the Moyu.Cdr panel open." -ForegroundColor Cyan
    Write-Host "2. Trigger WebView2 failure manually, then bring Moyu.Cdr panel back." -ForegroundColor Cyan
    Write-Host "3. Pass only if CorelDRAW stays alive and Moyu.Cdr recovers to a usable panel." -ForegroundColor Cyan
    Read-Host "Press Enter after finishing the manual recovery run"
}

$after = New-Snapshot "After" $CorelProgramsDirectory
$result = Resolve-Result $before $after @($killed.ToArray())

$beforeText = Format-Snapshot $before
$afterText = Format-Snapshot $after
$killedText = if ($killed.Count -gt 0) { ($killed.ToArray() -join ", ") } else { "None" }

$report = @"
# Moyu.Cdr Real Host WebView2 Recovery Record

- Scenario: M8-03 real-host WebView2 recovery
- CorelProgramsDirectory: $CorelProgramsDirectory
- AddonName: $AddonName
- Iterations: $Iterations
- KillWebView2Child: $KillWebView2Child
- WaitForManualRun: $WaitForManualRun
- PostTriggerDelaySeconds: $PostTriggerDelaySeconds
- KilledWebView2ProcessIds: $killedText
- Result: $result

## Expected

1. Target only CorelDRAW 26 under the configured Programs64 directory.
2. WebView2 failure should not crash CorelDRAW.
3. Lifecycle should record browser recovery and return to Ready.
4. Moyu.Cdr panel should be usable after reopening or recovery.

$beforeText

$afterText
"@

$report | Set-Content -LiteralPath $reportPath -Encoding UTF8

Write-Host "Moyu.Cdr real host WebView2 recovery record" -ForegroundColor Cyan
Write-Host "Result: $result"
Write-Host "Report: $reportPath"
