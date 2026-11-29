[CmdletBinding()]
param(
    # 要测试的 ZIP 发布包（Invoke-MoyuPackage.ps1 的产物）
    [string]$ZipPath,
    # 测试工作区，全部临时目录都在这里，测试结束可整目录删除
    [string]$WorkRoot
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

# 五个必须存在的"装完能跑"文件，和安装脚本内部的判定保持一致
$requiredFiles = @(
    "App\Moyu.Cdr.Host.dll",
    "App\Moyu.Cdr.AddonShell.dll",
    "App\WebUI\index.html",
    "Config\config.json",
    "install-manifest.json"
)

$script:results = New-Object "System.Collections.Generic.List[object]"

function Add-Result {
    param(
        [string]$Name,
        [bool]$Passed,
        [string]$Detail
    )

    $script:results.Add([pscustomobject]@{ Name = $Name; Passed = $Passed; Detail = $Detail })
    $tag = if ($Passed) { "[PASS]" } else { "[FAIL]" }
    $color = if ($Passed) { "Green" } else { "Red" }
    Write-Host "$tag $Name -> $Detail" -ForegroundColor $color
}

function Invoke-Installer {
    param(
        [string]$PackageRoot,
        [string]$InstallRoot,
        [string[]]$ExtraArgs = @()
    )

    $script = Join-Path $PackageRoot "Install-Moyu.Cdr.Release.ps1"
    $invokeArgs = @(
        "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $script,
        "-PackageRoot", $PackageRoot, "-InstallRoot", $InstallRoot, "-Force"
    ) + $ExtraArgs

    $output = & powershell @invokeArgs 2>&1
    $code = $LASTEXITCODE
    return [pscustomobject]@{ Code = $code; Output = ($output -join "`n") }
}

function Test-Installed {
    param([string]$InstallRoot)

    $missing = @()
    foreach ($file in $requiredFiles) {
        $path = Join-Path $InstallRoot $file
        if (-not (Test-Path -LiteralPath $path)) { $missing += $file; continue }
        if ((Get-Item -LiteralPath $path).Length -le 0) { $missing += "$file（0 字节）" }
    }
    return $missing
}

if ([string]::IsNullOrWhiteSpace($ZipPath)) {
    throw "-ZipPath is required."
}

$zipFull = [System.IO.Path]::GetFullPath($ZipPath)
if (-not (Test-Path -LiteralPath $zipFull)) {
    throw "Zip not found: $zipFull"
}

if ([string]::IsNullOrWhiteSpace($WorkRoot)) {
    # 故意带中文和空格：客户机器上的常见路径形态
    $WorkRoot = Join-Path $env:TEMP ("moyu-zip-测试 目录-" + [Guid]::NewGuid().ToString("N"))
}

$workFull = [System.IO.Path]::GetFullPath($WorkRoot)
New-Item -ItemType Directory -Force -Path $workFull | Out-Null

$packageRoot = Join-Path $workFull "发布包 目录"
Expand-Archive -LiteralPath $zipFull -DestinationPath $packageRoot -Force

Write-Host "测试工作区：$workFull"
Write-Host ""

# --- 场景 1：正常安装 ---
$installRoot = Join-Path $workFull "安装目录 1"
$r1 = Invoke-Installer -PackageRoot $packageRoot -InstallRoot $installRoot
$missing1 = @(Test-Installed $installRoot)
Add-Result -Name "ZIP-1 正常安装" -Passed (($r1.Code -eq 0) -and ($missing1.Count -eq 0)) -Detail ("退出码 {0}，缺失 {1}" -f $r1.Code, ($missing1 -join ','))

# --- 场景 2：覆盖安装（已有旧版本） ---
$manifestBefore = Join-Path $installRoot "install-manifest.json"
$installedAtBefore = (Get-Content -LiteralPath $manifestBefore -Raw -Encoding UTF8 | ConvertFrom-Json).InstalledAt
Start-Sleep -Seconds 1
$r2 = Invoke-Installer -PackageRoot $packageRoot -InstallRoot $installRoot
$missing2 = @(Test-Installed $installRoot)
$backupRoot = Join-Path $installRoot ".backup"
$backupCount = 0
if (Test-Path -LiteralPath $backupRoot) {
    $backupCount = @(Get-ChildItem -LiteralPath $backupRoot -Directory).Count
}
$installedAtAfter = (Get-Content -LiteralPath $manifestBefore -Raw -Encoding UTF8 | ConvertFrom-Json).InstalledAt
Add-Result -Name "ZIP-2 覆盖安装并保留备份" -Passed (($r2.Code -eq 0) -and ($missing2.Count -eq 0) -and ($backupCount -ge 1) -and ($installedAtAfter -ne $installedAtBefore)) -Detail ("退出码 {0}，备份 {1} 份，清单已更新 {2}" -f $r2.Code, $backupCount, ($installedAtAfter -ne $installedAtBefore))

# --- 场景 3：缺少关键文件（AddonShell.dll 被删） ---
$brokenPackage = Join-Path $workFull "残缺 发布包"
Copy-Item -LiteralPath $packageRoot -Destination $brokenPackage -Recurse -Force
Remove-Item -LiteralPath (Join-Path $brokenPackage "App\Moyu.Cdr.AddonShell.dll") -Force
$installRoot3 = $installRoot
$hostBefore = (Get-Item -LiteralPath (Join-Path $installRoot3 "App\Moyu.Cdr.Host.dll")).LastWriteTimeUtc
$r3 = Invoke-Installer -PackageRoot $brokenPackage -InstallRoot $installRoot3
$missing3 = @(Test-Installed $installRoot3)
$hostAfter = (Get-Item -LiteralPath (Join-Path $installRoot3 "App\Moyu.Cdr.Host.dll")).LastWriteTimeUtc
Add-Result -Name "ZIP-3 缺关键文件被拒且不动旧版本" -Passed (($r3.Code -eq 2) -and ($missing3.Count -eq 0) -and ($hostBefore -eq $hostAfter)) -Detail ("退出码 {0}，旧版本保持完好 {1}" -f $r3.Code, ($missing3.Count -eq 0))

# --- 场景 4：CorelDRAW 正在运行 ---
# 用改名后的 notepad 冒充 CorelDRW 进程，只验证"检测到进程就中止"，不碰真实 CorelDRAW
$fakeCorel = Join-Path $workFull "CorelDRW.exe"
Copy-Item -LiteralPath (Join-Path $env:WINDIR "System32\WindowsPowerShell\v1.0\powershell.exe") -Destination $fakeCorel -Force
$fakeProcess = Start-Process -FilePath $fakeCorel -ArgumentList @("-NoProfile", "-Command", "Start-Sleep -Seconds 120") -PassThru -WindowStyle Hidden
Start-Sleep -Seconds 1
try {
    $hostBefore4 = (Get-Item -LiteralPath (Join-Path $installRoot3 "App\Moyu.Cdr.Host.dll")).LastWriteTimeUtc
    $r4 = Invoke-Installer -PackageRoot $packageRoot -InstallRoot $installRoot3
    $hostAfter4 = (Get-Item -LiteralPath (Join-Path $installRoot3 "App\Moyu.Cdr.Host.dll")).LastWriteTimeUtc
    $missing4 = @(Test-Installed $installRoot3)
    Add-Result -Name "ZIP-4 CorelDRAW 运行中拒绝安装" -Passed (($r4.Code -eq 3) -and ($hostBefore4 -eq $hostAfter4) -and ($missing4.Count -eq 0)) -Detail ("退出码 {0}，旧版本未被改动 {1}" -f $r4.Code, ($hostBefore4 -eq $hostAfter4))
}
finally {
    if ($fakeProcess -and -not $fakeProcess.HasExited) {
        Stop-Process -Id $fakeProcess.Id -Force -ErrorAction SilentlyContinue
    }
}

# --- 场景 5：目标目录权限不足 ---
$deniedRoot = Join-Path $workFull "只读 安装目录"
New-Item -ItemType Directory -Force -Path $deniedRoot | Out-Null
$denied = Join-Path $deniedRoot "Moyu.Cdr"
$user = "$env:USERDOMAIN\$env:USERNAME"
$icaclsApplied = $false
try {
    & icacls $deniedRoot /deny "$($user):(OI)(CI)(W)" | Out-Null
    $icaclsApplied = $true
    $r5 = Invoke-Installer -PackageRoot $packageRoot -InstallRoot $denied
    Add-Result -Name "ZIP-5 目标目录权限不足被拒" -Passed ($r5.Code -eq 4) -Detail ("退出码 {0}" -f $r5.Code)
}
finally {
    if ($icaclsApplied) {
        & icacls $deniedRoot /remove:d $user | Out-Null
    }
}

# --- 场景 6：安装中途失败后的回滚 ---
$rollbackRoot = Join-Path $workFull "回滚 安装目录"
$r6a = Invoke-Installer -PackageRoot $packageRoot -InstallRoot $rollbackRoot
$marker = Join-Path $rollbackRoot "App\_rollback-marker.txt"
"旧版本标记" | Set-Content -LiteralPath $marker -Encoding UTF8
$r6 = Invoke-Installer -PackageRoot $packageRoot -InstallRoot $rollbackRoot -ExtraArgs @("-TestFailAfterSwap")
$markerExists = Test-Path -LiteralPath $marker
$missing6 = @(Test-Installed $rollbackRoot)
$failedDirs = @(Get-ChildItem -LiteralPath $rollbackRoot -Directory -Filter ".failed-*" -ErrorAction SilentlyContinue).Count
Add-Result -Name "ZIP-6 安装失败后回滚旧版本" -Passed (($r6.Code -ne 0) -and $markerExists -and ($missing6.Count -eq 0) -and ($failedDirs -ge 1)) -Detail ("退出码 {0}，旧版本标记存在 {1}，半成品目录 {2} 个" -f $r6.Code, $markerExists, $failedDirs)

# --- 场景 7：双击入口 install.cmd 全链路 ---
$cmdRoot = Join-Path $workFull "cmd 入口 安装目录"
$installCmd = Join-Path $packageRoot "install.cmd"
$cmdOut = "echo." | & cmd.exe /c "`"$installCmd`" -InstallRoot `"$cmdRoot`"" 2>&1
$cmdCode = $LASTEXITCODE
$missing7 = @(Test-Installed $cmdRoot)
Add-Result -Name "ZIP-7 install.cmd 入口可用" -Passed (($cmdCode -eq 0) -and ($missing7.Count -eq 0)) -Detail ("退出码 {0}，缺失 {1}" -f $cmdCode, ($missing7 -join ','))

# --- 汇总 ---
$failed = @($script:results | Where-Object { -not $_.Passed })
Write-Host ""
Write-Host ("测试完成：{0} 项，通过 {1} 项，失败 {2} 项" -f $script:results.Count, ($script:results.Count - $failed.Count), $failed.Count)

if ($failed.Count -gt 0) {
    exit 1
}
exit 0
