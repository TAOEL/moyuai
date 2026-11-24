param(
    [string]$TargetRoot = ''
)

$ErrorActionPreference = 'Stop'
$version = '{{VERSION}}'
$defaultTarget = 'C:\Program Files\Corel\CorelDRAW Graphics Suite\25\Programs64\Addons\DesignStudioPoc'
$target = if ($TargetRoot) { [IO.Path]::GetFullPath($TargetRoot) } else { $defaultTarget }
$cdrPath = 'C:\Program Files\Corel\CorelDRAW Graphics Suite\25\Programs64\CorelDRW.exe'
$ownershipMarker = Join-Path $target '.designstudio-poc-owned'

if (-not (Test-Path -LiteralPath $target)) {
    Write-Host "未找到安装目录，可能已经卸载：$target"
    return
}
if (-not (Test-Path -LiteralPath $ownershipMarker -PathType Leaf)) {
    throw "目标目录不是 DESIGN STUDIO 所有，拒绝删除：$target"
}
$running = Get-Process -Name CorelDRW -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $cdrPath }
if ($running) {
    throw "CorelDRAW 2024 正在运行，请先保存并退出后再卸载。"
}

$isAdmin = ([Security.Principal.WindowsPrincipal] [Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin -and $target.StartsWith($env:ProgramFiles, [StringComparison]::OrdinalIgnoreCase)) {
    throw '需要管理员权限。请右键 Uninstall.cmd，选择“以管理员身份运行”。'
}

Remove-Item -LiteralPath $target -Recurse -Force
Write-Host "DESIGN STUDIO $version 已卸载：$target"
