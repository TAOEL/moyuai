<#
.SYNOPSIS
    把 Release 构建产物同步到 CorelDRAW 27 的 Addons 目录（开发机快速验证用）。

.DESCRIPTION
    正式安装仍走 clients\cdr\installer\Install-Moyu.Cdr.ps1；本脚本只解决“编译完想立刻试一下”。
    目标 dll 正被 CorelDRAW 加载时无法覆盖，这是 Windows 的规则，不是脚本 bug。
    本脚本**不会**结束 CorelDRAW 进程：正在编辑的稿件可能没保存，杀进程等于让用户丢活。

.PARAMETER SourceDir
    构建输出目录，默认 Release\net48。

.PARAMETER TargetDir
    CorelDRAW 插件目录，默认 27 版。

.EXAMPLE
    .\deploy-addons-dev.ps1
#>
[CmdletBinding()]
param(
    [string]$SourceDir = (Join-Path $PSScriptRoot "..\src\Host\bin\Release\net48"),
    [string]$TargetDir = "C:\Program Files\Corel\CorelDRAW Graphics Suite\27\Programs64\Addons\Moyu.Cdr"
)

$ErrorActionPreference = "Stop"

$SourceDir = [System.IO.Path]::GetFullPath($SourceDir)
if (-not (Test-Path -LiteralPath $SourceDir)) {
    throw "构建产物目录不存在：$SourceDir（先执行 dotnet build -c Release）"
}
if (-not (Test-Path -LiteralPath $TargetDir)) {
    throw "插件目录不存在：$TargetDir"
}

# 先看进程，给出人能看懂的前置条件，而不是让 Copy-Item 抛一堆“另一个进程占用”。
# 只拦“目标版本”自己的进程：本机同时装了 25/26/27，27 开着时仍然可以部署到 26 做验证。
$versionRoot = Split-Path (Split-Path $TargetDir -Parent) -Parent
$running = Get-Process -Name CorelDRW -ErrorAction SilentlyContinue
$blocking = @($running | Where-Object {
        # 取不到 Path（权限受限）时按“可能占用”处理，宁可拦住也不写坏文件。
        -not $_.Path -or $_.Path.StartsWith($versionRoot, [System.StringComparison]::OrdinalIgnoreCase)
    })
if ($blocking.Count -gt 0) {
    $detail = ($blocking | ForEach-Object { "  pid $($_.Id) — $($_.MainWindowTitle)" }) -join [Environment]::NewLine
    throw ("目标版本 CorelDRAW 正在运行（{0}），插件 dll 被占用，无法替换。`n" -f $versionRoot +
        "请先在该版本里保存稿件并彻底退出，再重新运行本脚本：`n" + $detail)
}

$copied = @()
$skipped = @()
Get-ChildItem -Path $SourceDir -Filter "Moyu*.dll" | ForEach-Object {
    $target = Join-Path $TargetDir $_.Name
    Copy-Item -LiteralPath $_.FullName -Destination $target -Force
    $copied += $_.Name
}

# 运行时依赖（WPF-UI、System.Buffers 等）缺了插件会在宿主里白屏，这里一并补齐。
foreach ($name in @("Wpf.Ui.dll", "Wpf.Ui.Abstractions.dll", "System.Buffers.dll",
        "System.Memory.dll", "System.Numerics.Vectors.dll",
        "System.Runtime.CompilerServices.Unsafe.dll")) {
    $source = Join-Path $SourceDir $name
    if (Test-Path -LiteralPath $source) {
        Copy-Item -LiteralPath $source -Destination (Join-Path $TargetDir $name) -Force
        $copied += $name
    }
    else {
        $skipped += $name
    }
}

# 逐个比对哈希：复制成功不等于内容一致（杀毒软件、权限问题都会让文件变成旧版）。
$mismatch = @()
foreach ($name in $copied) {
    $a = (Get-FileHash -LiteralPath (Join-Path $SourceDir $name) -Algorithm SHA256).Hash
    $b = (Get-FileHash -LiteralPath (Join-Path $TargetDir $name) -Algorithm SHA256).Hash
    if ($a -ne $b) {
        $mismatch += $name
    }
}

Write-Host ("已同步 {0} 个文件到 {1}" -f $copied.Count, $TargetDir)
if ($skipped.Count -gt 0) {
    Write-Host ("这些依赖在输出目录里没有，已跳过：{0}" -f ($skipped -join ", "))
}
if ($mismatch.Count -gt 0) {
    Write-Host ("哈希不一致，复制可能被拦截：{0}" -f ($mismatch -join ", "))
    exit 1
}

Write-Host "哈希全部一致，可以启动 CorelDRAW 验证。"
