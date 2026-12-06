# G3-02 阻塞 3 的自动化回归：
# 覆盖“先装旧版 -> 升级新版 -> 回滚旧版 -> 卸载”的最终卸载阶段，
# 只验证卸载不会把备份里的旧 Moyu.Cdr 插件恢复回 Addons，并且重复卸载幂等。
param(
    [string]$WorkRoot
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$uninstallScript = Join-Path $repoRoot "installer\Uninstall-Moyu.Cdr.ps1"
if (-not (Test-Path -LiteralPath $uninstallScript)) {
    throw "找不到卸载脚本：$uninstallScript"
}

$ownedTemp = $false
if ([string]::IsNullOrWhiteSpace($WorkRoot)) {
    $WorkRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("moyu-uninstall-test-" + [Guid]::NewGuid().ToString("N"))
    $ownedTemp = $true
}

function Assert-True {
    param([bool]$Condition, [string]$Message)
    if (-not $Condition) {
        throw "ASSERT_FAILED: $Message"
    }
}

try {
    $installRoot = Join-Path $WorkRoot "InstallRoot"
    $programs = Join-Path $WorkRoot "Corel\Programs64"
    $addons = Join-Path $programs "Addons"
    $target = Join-Path $addons "Moyu.Cdr"
    $otherPlugin = Join-Path $addons "OtherPlugin"
    # 模拟升级时留下的旧插件备份；卸载如果错误恢复它，就会重新出现 Moyu.Cdr 目录。
    $pluginBackup = Join-Path $programs "Moyu.Cdr.backup-20261205000000"
    # 安装根里也有一份模块目录；卸载后必须一起清掉，不能只剩一个同名空壳。
    $localModule = Join-Path $installRoot "Addons\Moyu.Cdr"
    $userDocument = Join-Path $WorkRoot "UserDocument.cdr"

    New-Item -ItemType Directory -Force -Path $target, $otherPlugin, $pluginBackup, $localModule, (Join-Path $installRoot "App"), (Join-Path $installRoot "Config"), (Join-Path $installRoot "Logs") | Out-Null
    Set-Content -LiteralPath (Join-Path $target "Moyu.Cdr.Host.dll") -Value "new-version" -Encoding UTF8
    Set-Content -LiteralPath (Join-Path $localModule "Moyu.Cdr.Host.dll") -Value "local-module" -Encoding UTF8
    Set-Content -LiteralPath (Join-Path $pluginBackup "Moyu.Cdr.Host.dll") -Value "old-version" -Encoding UTF8
    Set-Content -LiteralPath (Join-Path $otherPlugin "keep.txt") -Value "other-plugin" -Encoding UTF8
    Set-Content -LiteralPath $userDocument -Value "user-document" -Encoding UTF8

    $addonManifest = [ordered]@{
        Product = "Moyu.Cdr"
        Version = "0.1.5"
    }
    $addonManifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $target "moyu-cdr-addon-install-manifest.json") -Encoding UTF8

    $installManifest = [ordered]@{
        Product = "Moyu.Cdr"
        InstallRoot = $installRoot
        AppDirectory = (Join-Path $installRoot "App")
        ConfigDirectory = (Join-Path $installRoot "Config")
        LogDirectory = (Join-Path $installRoot "Logs")
        CorelDrawAddons = @(
            [ordered]@{
                Status = "DEPLOYED"
                TargetDirectory = $target
                ProgramsDirectory = $programs
                BackupDirectory = $pluginBackup
            }
        )
    }
    $installManifest | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $installRoot "install-manifest.json") -Encoding UTF8

    & $uninstallScript -InstallRoot $installRoot
    Assert-True (-not (Test-Path -LiteralPath $target)) "卸载后 Addons 下不应再存在 Moyu.Cdr 插件目录。"
    Assert-True (-not (Test-Path -LiteralPath $localModule)) "卸载后安装根 Addons 下不应留下 Moyu.Cdr 空壳目录。"
    Assert-True (Test-Path -LiteralPath (Join-Path $pluginBackup "Moyu.Cdr.Host.dll")) "卸载不应删除或搬走升级备份本身。"
    Assert-True (Test-Path -LiteralPath (Join-Path $otherPlugin "keep.txt")) "卸载不能影响其他插件。"
    Assert-True (Test-Path -LiteralPath $userDocument) "卸载不能影响用户文档。"
    Assert-True (Test-Path -LiteralPath (Join-Path $installRoot "Config")) "默认卸载应保留配置目录。"
    Assert-True (Test-Path -LiteralPath (Join-Path $installRoot "Logs")) "默认卸载应保留日志目录。"

    # 重复卸载必须幂等：清单已删，脚本仍应正常结束且不恢复任何插件。
    & $uninstallScript -InstallRoot $installRoot
    Assert-True (-not (Test-Path -LiteralPath $target)) "第二次卸载后 Moyu.Cdr 插件目录仍不应存在。"

    Write-Host "PASS: 卸载不会恢复旧插件，且重复卸载幂等。" -ForegroundColor Green
}
finally {
    if ($ownedTemp -and (Test-Path -LiteralPath $WorkRoot) -and $env:MOYU_KEEP_TEST_ARTIFACTS -ne "1") {
        Remove-Item -LiteralPath $WorkRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}
