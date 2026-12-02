param(
    # 2026-12-02 目录迁移后指向新路径（M-005：src/Moyu.AdobeCep → clients/adobe-cep）
    [string]$SourcePath = (Join-Path $PSScriptRoot '..\clients\adobe-cep'),
    [string]$TargetRoot = (Join-Path $env:APPDATA 'Adobe\CEP\extensions\com.moyu.cep'),
    [string]$CsxsVersion = '12',
    [switch]$SkipDebugMode,
    [switch]$Uninstall
)

$ErrorActionPreference = 'Stop'

$markerName = '.moyu-cep-owned'
$markerPath = Join-Path $TargetRoot $markerName

function Write-Step([string]$Message) {
    Write-Output "[adobe-cep] $Message"
}

if ($Uninstall) {
    if (-not (Test-Path -LiteralPath $TargetRoot)) {
        Write-Step "target not found: $TargetRoot"
        exit 0
    }
    if (-not (Test-Path -LiteralPath $markerPath)) {
        throw "Refusing to remove an unowned CEP extension: $TargetRoot"
    }
    Remove-Item -LiteralPath $TargetRoot -Recurse -Force
    Write-Step "removed: $TargetRoot"
    Write-Step "PlayerDebugMode was left unchanged; remove it manually if this was the only development extension."
    exit 0
}

if (-not (Test-Path -LiteralPath $SourcePath)) {
    throw "Source path not found: $SourcePath"
}

if (Test-Path -LiteralPath $TargetRoot) {
    if (-not (Test-Path -LiteralPath $markerPath)) {
        throw "Target exists and is not owned by 墨鱼 AI: $TargetRoot"
    }
    Remove-Item -LiteralPath $TargetRoot -Recurse -Force
    Write-Step "replaced previous owned extension"
}

New-Item -ItemType Directory -Path $TargetRoot -Force | Out-Null

$items = @('CSXS', 'js', 'jsx', 'keys', 'index.html', 'styles.css')
foreach ($item in $items) {
    $source = Join-Path $SourcePath $item
    if (-not (Test-Path -LiteralPath $source)) {
        throw "Missing source item: $source"
    }
    Copy-Item -LiteralPath $source -Destination $TargetRoot -Recurse -Force
}

$manifestPath = Join-Path $TargetRoot 'CSXS\manifest.xml'
[xml]$manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8
if ($manifest.ExtensionManifest.ExtensionBundleId -ne 'com.moyu.cep') {
    throw "Unexpected ExtensionBundleId in $manifestPath"
}

$files = Get-ChildItem -LiteralPath $TargetRoot -Recurse -File | Sort-Object FullName
$hashes = foreach ($file in $files) {
    [pscustomobject]@{
        Path = $file.FullName.Substring($TargetRoot.Length + 1)
        Bytes = $file.Length
        Sha256 = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    }
}

$marker = [pscustomobject]@{
    owner = '墨鱼 AI'
    version = '0.1.0'
    installedAt = (Get-Date).ToString('o')
    targetRoot = $TargetRoot
}
$marker | ConvertTo-Json | Set-Content -LiteralPath $markerPath -Encoding UTF8

if (-not $SkipDebugMode) {
    $csxsKey = "HKCU:\Software\Adobe\CSXS.$CsxsVersion"
    New-Item -Path $csxsKey -Force | Out-Null
    New-ItemProperty -Path $csxsKey -Name 'PlayerDebugMode' -Value '1' -PropertyType String -Force | Out-Null
    Write-Step "set HKCU:\Software\Adobe\CSXS.$CsxsVersion\PlayerDebugMode=1"
}

Write-Step "installed: $TargetRoot"
Write-Step ("files: {0}, bytes: {1}" -f $files.Count, (($files | Measure-Object -Property Length -Sum).Sum))
$hashes | Format-Table -AutoSize
