# CDR 多版本自测冒烟：一条命令跑完「部署 → 启动 → 等结果 → 判定 → 归档」
#
# 为什么写这个：之前每跑一次都要手工部署、手工启动、截图找按钮、看面板文字判结果，
# 一次十几分钟。现在把重复动作全收进脚本，只留「打开插件面板」这一下必须 GUI
# （由 scripts\smoke\open_ds_panel.py 用固定坐标完成，不再截图识别）。
#
# 用法：
#   pwsh -File scripts\Invoke-CdrVersionSmoke.ps1 -SuiteVersion 27
#   pwsh -File scripts\Invoke-CdrVersionSmoke.ps1 -SuiteVersion 25 -SkipDeploy -NoLaunch
#
# 注意：脚本只关闭自己启动的那一个宿主进程；已在你桌面打开的 CDR 一律不碰。

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][ValidateSet('25', '26', '27')][string]$SuiteVersion,
    [int]$TimeoutSeconds = 180,
    [switch]$SkipDeploy,
    [switch]$NoLaunch,
    [switch]$KeepHostRunning
)

$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))

# 版本 → 目录名 / 证据目录 / 显示名，集中一处，避免散落硬编码。
$versions = @{
    '25' = @{ Evidence = 'cdr2024'; Display = 'CorelDRAW 2024'; Build = '25.0.0.230' }
    '26' = @{ Evidence = 'cdr2025'; Display = 'CorelDRAW 2025'; Build = '26.2.0.170' }
    '27' = @{ Evidence = 'cdr2026'; Display = 'CorelDRAW 2026'; Build = '27.0.0.121' }
}

$suite = $SuiteVersion.Trim()
$info = $versions[$suite]
$suiteRoot = "C:\Program Files\Corel\CorelDRAW Graphics Suite\$suite\Programs64"
$exe = Join-Path $suiteRoot 'CorelDRW.exe'
$addonDir = Join-Path $suiteRoot 'Addons\DesignStudioPoc'
$resultFile = Join-Path $addonDir 'selftest-result.json'
$flagFile = Join-Path $addonDir 'selftest.flag'
$logFile = Join-Path $env:LOCALAPPDATA 'DesignStudio\Logs\cdr2024-poc.log'
$evidenceDir = Join-Path $repo ('docs\m1\evidence\version-smoke\' + $info.Evidence)
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'

Write-Host "[1/6] 预检：$($info.Display)" -ForegroundColor Cyan
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw "找不到宿主：$exe" }

# 只挡「这个版本已经在跑」的情况，绝不杀用户进程。
$running = @()
try { $running = @(Get-Process -Name CorelDRW -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }) }
catch { $running = @() }
if ($running.Count -gt 0) {
    throw "$($info.Display) 正在运行（pid $($running.Id -join ',')）。请先手动关闭该实例；脚本不会杀你正在用的窗口。"
}

if (-not $SkipDeploy) {
    Write-Host "[2/6] 部署自测版到 suite $suite" -ForegroundColor Cyan
    & (Join-Path $PSScriptRoot 'Install-Cdr2024Poc.ps1') -SuiteVersion $suite -IncludeTestAssets -SkipHostProcessCheck | Out-Null
} else {
    Write-Host "[2/6] 跳过部署（-SkipDeploy）" -ForegroundColor DarkGray
}

# 自测通道开关 + 清掉上一轮结果，避免读到旧文件误判 PASS。
if (-not (Test-Path -LiteralPath $flagFile -PathType Leaf)) {
    [IO.File]::WriteAllText($flagFile, "selftest=1`n", [Text.UTF8Encoding]::new($false))
}
if (Test-Path -LiteralPath $resultFile -PathType Leaf) { Remove-Item -LiteralPath $resultFile -Force }

# 记录日志偏移，跑完后只截本轮新增段作为证据。
$logOffset = 0
if (Test-Path -LiteralPath $logFile -PathType Leaf) { $logOffset = (Get-Item -LiteralPath $logFile).Length }

$hostProcess = $null
if (-not $NoLaunch) {
    Write-Host "[3/6] 启动宿主（RunAsDate 已不需要：当前日期 2026-11-22 满足令牌有效期）" -ForegroundColor Cyan
    $hostProcess = Start-Process -FilePath $exe -PassThru
    Write-Host "      宿主 pid = $($hostProcess.Id)"
} else {
    Write-Host "[3/6] 不启动（-NoLaunch），等你手动启动后我会等结果文件" -ForegroundColor DarkGray
}

Write-Host "[4/6] 等待自测结果文件：$resultFile（最长 $TimeoutSeconds 秒）" -ForegroundColor Cyan
Write-Host "      提示：若面板还没打开，运行 scripts\smoke\open_ds_panel.py 用固定坐标打开" -ForegroundColor DarkGray
$deadline = (Get-Date).AddSeconds($TimeoutSeconds)
$summary = $null
while ((Get-Date) -lt $deadline) {
    if (Test-Path -LiteralPath $resultFile -PathType Leaf) {
        Start-Sleep -Milliseconds 500
        try { $summary = Get-Content -LiteralPath $resultFile -Raw -Encoding UTF8 | ConvertFrom-Json } catch { $summary = $null }
        if ($summary) { break }
    }
    Start-Sleep -Seconds 2
}

if (-not $summary) {
    # 没等到结果：保留现状，不杀进程，交给人工判断。
    Write-Host "[FAIL] 未在 $TimeoutSeconds 秒内拿到自测结果" -ForegroundColor Red
    if ($hostProcess -and -not $KeepHostRunning) {
        # 只结束本轮自己启动的进程，避免留后台残留。
        try { Stop-Process -Id $hostProcess.Id -ErrorAction Stop; Write-Host "      已结束本轮宿主动进程 pid=$($hostProcess.Id)" } catch { Write-Host "      宿主未能结束：$_" }
    }
    exit 1
}

$total = [int]$summary.total
$failed = [int]$summary.failed
$failedNames = ($summary.failedNames -join '、')

Write-Host "[5/6] 结果：total=$total failed=$failed hostBuild=$($summary.hostBuild)" -ForegroundColor Cyan
if ($failedNames) { Write-Host "      失败用例：$failedNames" -ForegroundColor Red }

# 归档证据：结果 json + 本轮日志新增段。
New-Item -ItemType Directory -Path $evidenceDir -Force | Out-Null
$resultCopy = Join-Path $evidenceDir ("$($info.Evidence)-selftest-$stamp.json")
Copy-Item -LiteralPath $resultFile -Destination $resultCopy -Force
if ((Test-Path -LiteralPath $logFile -PathType Leaf) -and $logOffset -gt 0) {
    $fs = [IO.File]::Open($logFile, 'Open', 'Read', 'ReadWrite')
    try {
        $fs.Seek($logOffset, 'Begin') | Out-Null
        $reader = New-Object IO.StreamReader($fs, [Text.UTF8Encoding]::new($false))
        $segment = $reader.ReadToEnd()
    } finally { $fs.Dispose() }
    if ($segment.Trim()) {
        [IO.File]::WriteAllText(
            (Join-Path $evidenceDir ("$($info.Evidence)-smoke-$stamp.log")),
            $segment,
            [Text.UTF8Encoding]::new($false))
    }
}

Write-Host "[6/6] 证据已归档：$evidenceDir" -ForegroundColor Cyan

if ($hostProcess -and -not $KeepHostRunning) {
    # 测试跑完就收尾，避免占着 DLL 影响下一轮部署。
    try { Stop-Process -Id $hostProcess.Id -ErrorAction Stop; Write-Host "      已结束宿主 pid=$($hostProcess.Id)" } catch { Write-Host "      宿主未能结束：$_" }
}

if ($failed -eq 0) {
    Write-Host "PASS  $($info.Display) · $total/$total" -ForegroundColor Green
    exit 0
} else {
    Write-Host "FAIL  $($info.Display) · $($total - $failed)/$total" -ForegroundColor Red
    exit 2
}
