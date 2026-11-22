[CmdletBinding()]
param(
    [string]$SourcePath = (Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))) 'artifacts\cdr2024-poc'),
    # 25 = CorelDRAW 2024（开发基线），26 = 2025，27 = 2026。跨版本冒烟必须走参数，禁止手工拷贝。
    [string]$SuiteVersion = '25',
    [string]$TargetRoot = '',
    [string]$Version = '0.1.0',
    [switch]$IncludeTestAssets,
    [switch]$SkipHostProcessCheck
)

$ErrorActionPreference = 'Stop'
$suite = $SuiteVersion.Trim()
$suiteRoot = "C:\Program Files\Corel\CorelDRAW Graphics Suite\$suite"
$hostNames = @{ '25' = 'CorelDRAW 2024'; '26' = 'CorelDRAW 2025'; '27' = 'CorelDRAW 2026' }
if (-not $hostNames.ContainsKey($suite)) { throw "Unknown SuiteVersion '$SuiteVersion' (expected 25/26/27)" }
if (-not (Test-Path -LiteralPath (Join-Path $suiteRoot 'Programs64\CorelDRW.exe') -PathType Leaf)) {
    throw "CorelDRAW suite $suite not found at: $suiteRoot"
}
# 未显式给 TargetRoot 时按版本推导，保证 2025/2026 与 2024 各自独立目录，绝不共用。
if (-not $TargetRoot) { $TargetRoot = Join-Path $suiteRoot 'Programs64\Addons\DesignStudioPoc' }

$source = [IO.Path]::GetFullPath($SourcePath)
$target = [IO.Path]::GetFullPath($TargetRoot)
$ownershipMarker = Join-Path $target '.designstudio-poc-owned'
$cdrPath = Join-Path $suiteRoot 'Programs64\CorelDRW.exe'
$version = $Version
$hostBuild = (Get-Item -LiteralPath $cdrPath).VersionInfo.FileVersion

$running = Get-Process -Name CorelDRW -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $cdrPath }
if ($running -and -not $SkipHostProcessCheck) {
    throw "$($hostNames[$suite]) is running. Close this task-owned CDR instance before deployment."
}
if (-not (Test-Path -LiteralPath (Join-Path $source 'DesignStudio.Cdr2024.dll') -PathType Leaf)) {
    throw "Invalid build directory: $source"
}
if (Test-Path -LiteralPath $target) {
    if (-not (Test-Path -LiteralPath $ownershipMarker -PathType Leaf)) {
        throw "Refusing to overwrite an unowned Add-ons directory: $target"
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
    'license-keys.json'
)
foreach ($fileName in $payloadFiles) {
    $payloadPath = Join-Path $source $fileName
    if (-not (Test-Path -LiteralPath $payloadPath -PathType Leaf)) {
        throw "Missing payload file: $payloadPath"
    }
    Copy-Item -LiteralPath $payloadPath -Destination (Join-Path $target $fileName) -Force
}

$deployFiles = @('AppUI.xslt', 'UserUI.xslt', 'CorelDrw.addon')
foreach ($fileName in $deployFiles) {
    $deployPath = Join-Path (Join-Path $source 'Deploy') $fileName
    if (-not (Test-Path -LiteralPath $deployPath -PathType Leaf)) {
        throw "Missing deploy file: $deployPath"
    }
    Copy-Item -LiteralPath $deployPath -Destination (Join-Path $target $fileName) -Force
}

$uiSource = Join-Path $source 'UI'
$uiTarget = Join-Path $target 'UI'
if (-not (Test-Path -LiteralPath (Join-Path $uiSource 'index.html') -PathType Leaf)) {
    throw "Invalid UI source: $uiSource"
}
if (Test-Path -LiteralPath $uiTarget) {
    Remove-Item -LiteralPath $uiTarget -Recurse -Force
}
New-Item -ItemType Directory -Path $uiTarget | Out-Null
Get-ChildItem -LiteralPath $uiSource -File | Where-Object {
    $IncludeTestAssets -or ($_.Name -notlike 'security-resource-test.*')
} | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $uiTarget $_.Name) -Force
}

$runtimesSource = Join-Path $source 'runtimes'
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

$loader = Join-Path $target 'runtimes\win-x64\native\WebView2Loader.dll'
if ((Test-Path -LiteralPath $loader -PathType Leaf) -and -not (Test-Path -LiteralPath (Join-Path $target 'WebView2Loader.dll'))) {
    Copy-Item -LiteralPath $loader -Destination (Join-Path $target 'WebView2Loader.dll')
}

# Remove build/test leftovers that older installers copied into the owned Add-ons directory.
$stale = Get-ChildItem -LiteralPath $target -File | Where-Object {
    $_.Name -like 'workspace-*' -or $_.Extension -eq '.pdb'
}
if ($stale) {
    $quarantine = Join-Path $env:TEMP ('DesignStudioPoc-quarantine-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
    New-Item -ItemType Directory -Path $quarantine | Out-Null
    foreach ($item in $stale) {
        Move-Item -LiteralPath $item.FullName -Destination (Join-Path $quarantine $item.Name)
    }
    Write-Host "Stale deployment files moved to: $quarantine"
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
    host = $hostNames[$suite]
    hostBuild = $hostBuild
    suiteVersion = $suite
    targetFramework = 'net48'
    platform = 'x64'
    installedAt = [DateTimeOffset]::Now.ToString('o')
    files = @($files)
}
[IO.File]::WriteAllText((Join-Path $target 'designstudio-poc-install-manifest.json'), ($manifest | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
Write-Host "DESIGN STUDIO $version deployed to: $target ($($hostNames[$suite]) $hostBuild)"
