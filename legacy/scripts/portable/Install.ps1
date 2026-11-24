param(
    [string]$TargetRoot = ''
)

$ErrorActionPreference = 'Stop'
$version = '{{VERSION}}'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$payload = Join-Path $here 'payload'
$defaultTarget = 'C:\Program Files\Corel\CorelDRAW Graphics Suite\25\Programs64\Addons\DesignStudioPoc'
$target = if ($TargetRoot) { [IO.Path]::GetFullPath($TargetRoot) } else { $defaultTarget }
$cdrPath = 'C:\Program Files\Corel\CorelDRAW Graphics Suite\25\Programs64\CorelDRW.exe'
$ownershipMarker = Join-Path $target '.designstudio-poc-owned'

if (-not (Test-Path -LiteralPath (Join-Path $payload 'DesignStudio.Cdr2024.dll') -PathType Leaf)) {
    throw "payload 不完整：缺少 DesignStudio.Cdr2024.dll"
}
if (-not (Test-Path -LiteralPath $cdrPath -PathType Leaf)) {
    throw "未找到 CorelDRAW 2024：$cdrPath"
}
$running = Get-Process -Name CorelDRW -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $cdrPath }
if ($running) {
    throw "CorelDRAW 2024 正在运行，请先保存并退出后再安装。"
}

$isAdmin = ([Security.Principal.WindowsPrincipal] [Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin -and $target.StartsWith($env:ProgramFiles, [StringComparison]::OrdinalIgnoreCase)) {
    throw '需要管理员权限。请右键 Install.cmd，选择“以管理员身份运行”。'
}

if (Test-Path -LiteralPath $target) {
    if (-not (Test-Path -LiteralPath $ownershipMarker -PathType Leaf)) {
        throw "目标目录不是 DESIGN STUDIO 所有，拒绝覆盖：$target"
    }
} else {
    New-Item -ItemType Directory -Path $target | Out-Null
    [IO.File]::WriteAllText($ownershipMarker, "DESIGN STUDIO $version`n", [Text.UTF8Encoding]::new($false))
}

$payloadFiles = @(
    'DesignStudio.Cdr2024.dll',
    'Microsoft.Web.WebView2.Core.dll',
    'Microsoft.Web.WebView2.WinForms.dll',
    'Microsoft.Web.WebView2.Wpf.dll',
    'AppUI.xslt',
    'UserUI.xslt',
    'CorelDrw.addon',
    'WebView2Loader.dll',
    # C3-B 修复：公钥信任集必须随包安装，否则客户端无法验签、激活会失败
    'license-keys.json'
)
foreach ($fileName in $payloadFiles) {
    $sourceFile = Join-Path $payload $fileName
    if (-not (Test-Path -LiteralPath $sourceFile -PathType Leaf)) {
        throw "payload 不完整：缺少 $fileName"
    }
    Copy-Item -LiteralPath $sourceFile -Destination (Join-Path $target $fileName) -Force
}

$uiSource = Join-Path $payload 'UI'
$uiTarget = Join-Path $target 'UI'
if (-not (Test-Path -LiteralPath (Join-Path $uiSource 'index.html') -PathType Leaf)) {
    throw "payload 不完整：缺少 UI\index.html"
}
if (Test-Path -LiteralPath $uiTarget) {
    Remove-Item -LiteralPath $uiTarget -Recurse -Force
}
New-Item -ItemType Directory -Path $uiTarget | Out-Null
Get-ChildItem -LiteralPath $uiSource -File | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $uiTarget $_.Name) -Force
}

$runtimesSource = Join-Path $payload 'runtimes'
$runtimesTarget = Join-Path $target 'runtimes'
if (Test-Path -LiteralPath $runtimesTarget) {
    Remove-Item -LiteralPath $runtimesTarget -Recurse -Force
}
if (Test-Path -LiteralPath $runtimesSource) {
    New-Item -ItemType Directory -Path $runtimesTarget | Out-Null
    Get-ChildItem -LiteralPath $runtimesSource -Force | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $runtimesTarget -Recurse -Force
    }
}

$stale = Get-ChildItem -LiteralPath $target -File | Where-Object {
    $_.Name -like 'workspace-*' -or $_.Extension -eq '.pdb'
}
if ($stale) {
    $quarantine = Join-Path $env:TEMP ('DesignStudio-quarantine-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
    New-Item -ItemType Directory -Path $quarantine | Out-Null
    foreach ($item in $stale) {
        Move-Item -LiteralPath $item.FullName -Destination (Join-Path $quarantine $item.Name)
    }
    Write-Host "旧版残留已移动到：$quarantine"
}

$manifestPath = Join-Path $target 'designstudio-poc-install-manifest.json'
if (Test-Path -LiteralPath $manifestPath) {
    Remove-Item -LiteralPath $manifestPath -Force
}
$files = Get-ChildItem -LiteralPath $target -Recurse -File | Sort-Object FullName | ForEach-Object {
    [ordered]@{
        path = $_.FullName.Substring($target.Length).TrimStart('\')
        bytes = $_.Length
        sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    }
}
$manifest = [ordered]@{
    product = 'DESIGN STUDIO'
    version = $version
    host = 'CorelDRAW 2024'
    targetFramework = 'net48'
    platform = 'x64'
    installedAt = [DateTimeOffset]::Now.ToString('o')
    files = @($files)
}
[IO.File]::WriteAllText((Join-Path $target 'designstudio-poc-install-manifest.json'), ($manifest | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))

Write-Host "DESIGN STUDIO $version 已安装到：$target"
Write-Host '请在 CorelDRAW 2024 的“窗口 > 泊坞窗”中打开 DESIGN STUDIO 0.1.0。'
