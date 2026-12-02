[CmdletBinding()]
param(
    [string]$Version = '0.1.0',
    [string]$SourcePath = (Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))) 'artifacts\cdr2024-poc'),
    [string]$OutputRoot = (Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))) 'artifacts\releases')
)

$ErrorActionPreference = 'Stop'
$source = [IO.Path]::GetFullPath($SourcePath)
$outputRoot = [IO.Path]::GetFullPath($OutputRoot)
$staging = Join-Path $outputRoot ("DesignStudio-$Version-portable")
$payload = Join-Path $staging 'payload'
$zipPath = Join-Path $outputRoot ("DesignStudio-$Version-portable.zip")
$templateRoot = Join-Path $PSScriptRoot 'portable'

if (-not (Test-Path -LiteralPath (Join-Path $source 'DesignStudio.Cdr2024.dll') -PathType Leaf)) {
    throw "缺少构建产物：$source"
}
if (-not (Test-Path -LiteralPath $templateRoot -PathType Container)) {
    throw "缺少便携包模板：$templateRoot"
}

# C3-B: refresh the read-only public trust set from the server configuration
# before packaging. The trust file is a required payload; a package without it
# would fail closed on every business command.
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$exportScript = Join-Path $repoRoot 'services\cloud\scripts\export-license-keys.mjs'
$serverEnv = Join-Path $repoRoot 'services\cloud\.env'
if ((Test-Path -LiteralPath $exportScript -PathType Leaf) -and (Test-Path -LiteralPath $serverEnv -PathType Leaf)) {
    & node $exportScript --out (Join-Path $source 'license-keys.json')
    if ($LASTEXITCODE -ne 0) { throw "导出 LicenseToken 公钥信任集失败。" }
}
if (-not (Test-Path -LiteralPath (Join-Path $source 'license-keys.json') -PathType Leaf)) {
    throw "缺少 license-keys.json；请先运行 services/cloud/scripts/export-license-keys.mjs。"
}
if (Test-Path -LiteralPath $staging) {
    Remove-Item -LiteralPath $staging -Recurse -Force
}
New-Item -ItemType Directory -Path $payload -Force | Out-Null

function Copy-RequiredFile([string]$relativePath, [string]$destinationRoot) {
    $sourceFile = Join-Path $source $relativePath
    if (-not (Test-Path -LiteralPath $sourceFile -PathType Leaf)) {
        throw "缺少发布载荷：$sourceFile"
    }
    Copy-Item -LiteralPath $sourceFile -Destination (Join-Path $destinationRoot ([IO.Path]::GetFileName($relativePath))) -Force
}

$rootPayload = @(
    'DesignStudio.Cdr2024.dll',
    'Microsoft.Web.WebView2.Core.dll',
    'Microsoft.Web.WebView2.WinForms.dll',
    'Microsoft.Web.WebView2.Wpf.dll',
    'license-keys.json'
)
foreach ($name in $rootPayload) {
    Copy-RequiredFile $name $payload
}

foreach ($name in @('AppUI.xslt', 'UserUI.xslt', 'CorelDrw.addon')) {
    Copy-RequiredFile (Join-Path 'Deploy' $name) $payload
}

$uiSource = Join-Path $source 'UI'
$uiTarget = Join-Path $payload 'UI'
New-Item -ItemType Directory -Path $uiTarget | Out-Null
Get-ChildItem -LiteralPath $uiSource -File | Where-Object {
    $_.Name -notlike 'security-resource-test.*'
} | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $uiTarget $_.Name) -Force
}

$runtimesSource = Join-Path $source 'runtimes'
if (Test-Path -LiteralPath $runtimesSource -PathType Container) {
    $runtimesTarget = Join-Path $payload 'runtimes'
    New-Item -ItemType Directory -Path $runtimesTarget | Out-Null
    Get-ChildItem -LiteralPath $runtimesSource -Force | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $runtimesTarget -Recurse -Force
    }
}

$loader = Join-Path $payload 'WebView2Loader.dll'
if (-not (Test-Path -LiteralPath $loader -PathType Leaf)) {
    $runtimeLoader = Join-Path $payload 'runtimes\win-x64\native\WebView2Loader.dll'
    if (Test-Path -LiteralPath $runtimeLoader -PathType Leaf) {
        Copy-Item -LiteralPath $runtimeLoader -Destination $loader
    } else {
        throw "缺少 WebView2Loader.dll"
    }
}

function Copy-Template([string]$name, [string]$targetPath) {
    $templatePath = Join-Path $templateRoot $name
    if (-not (Test-Path -LiteralPath $templatePath -PathType Leaf)) {
        throw "缺少模板：$templatePath"
    }
    $text = Get-Content -LiteralPath $templatePath -Raw -Encoding utf8
    $text = $text.Replace('{{VERSION}}', $Version)
    $encoding = if ($name -like '*.ps1') { [Text.UTF8Encoding]::new($true) } else { [Text.UTF8Encoding]::new($false) }
    [IO.File]::WriteAllText($targetPath, $text, $encoding)
}

Copy-Template 'Install.ps1' (Join-Path $staging 'Install.ps1')
Copy-Template 'Uninstall.ps1' (Join-Path $staging 'Uninstall.ps1')
Copy-Template 'Install.cmd' (Join-Path $staging 'Install.cmd')
Copy-Template 'Uninstall.cmd' (Join-Path $staging 'Uninstall.cmd')
Copy-Template 'README.txt' (Join-Path $staging 'README.txt')

$forbidden = Get-ChildItem -LiteralPath $payload -Recurse -File | Where-Object {
    $_.Name -like 'workspace-*' -or $_.Extension -eq '.pdb' -or $_.Name -like 'security-resource-test.*'
}
if ($forbidden) {
    throw "发布载荷包含禁止文件：$($forbidden.FullName -join ', ')"
}

$payloadFiles = Get-ChildItem -LiteralPath $payload -Recurse -File | Sort-Object FullName | ForEach-Object {
    [ordered]@{
        path = $_.FullName.Substring($payload.Length).TrimStart('\')
        bytes = $_.Length
        sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    }
}
$payloadManifest = [ordered]@{
    product = 'DESIGN STUDIO'
    version = $Version
    host = 'CorelDRAW 2024'
    platform = 'x64'
    targetFramework = 'net48'
    createdAt = [DateTimeOffset]::Now.ToString('o')
    excludes = @('workspace-*', '*.pdb', 'security-resource-test.*')
    files = @($payloadFiles)
}
[IO.File]::WriteAllText((Join-Path $staging 'payload-manifest.json'), ($payloadManifest | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))

if (Test-Path -LiteralPath $zipPath) {
    Remove-Item -LiteralPath $zipPath -Force
}
Compress-Archive -Path $staging -DestinationPath $zipPath -CompressionLevel Optimal
$zipHash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
$hashFile = "$zipPath.sha256"
[IO.File]::WriteAllText($hashFile, "$zipHash  $([IO.Path]::GetFileName($zipPath))`n", [Text.UTF8Encoding]::new($false))

Write-Host "Portable package: $zipPath"
Write-Host "SHA-256: $zipHash"
Write-Host "Payload files: $($payloadFiles.Count)"
