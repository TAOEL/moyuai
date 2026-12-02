param(
    [Parameter(Mandatory = $true)][string]$ApiBaseUrl,
    [Parameter(Mandatory = $true)][string]$MetadataPath,
    [Parameter(Mandatory = $true)][string]$PackageManifestPath,
    [Parameter(Mandatory = $true)][string]$PackagePath,
    [Parameter(Mandatory = $true)][string]$AuthenticodePath,
    [Parameter(Mandatory = $true)][string]$LocalStorageRoot,
    [Parameter(Mandatory = $true)][string]$Reason,
    [string]$AdminTokenEnvironmentVariable = "MOYU_ADMIN_TOKEN"
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$token = [Environment]::GetEnvironmentVariable($AdminTokenEnvironmentVariable)
if ([string]::IsNullOrWhiteSpace($token) -or $token.Length -lt 32) {
    throw "Admin token environment variable $AdminTokenEnvironmentVariable is missing or too short"
}
foreach ($item in @($MetadataPath, $PackageManifestPath, $PackagePath, $AuthenticodePath)) {
    if (-not (Test-Path -LiteralPath $item)) { throw "Missing release input: $item" }
}
$LocalStorageRoot = [System.IO.Path]::GetFullPath($LocalStorageRoot)
if (-not (Test-Path -LiteralPath $LocalStorageRoot)) {
    throw "LocalStorageRoot does not exist: $LocalStorageRoot"
}
if ($ApiBaseUrl -notmatch '^https?://') { throw "ApiBaseUrl must start with http:// or https://" }

$metadata = Get-Content -LiteralPath $MetadataPath -Raw -Encoding UTF8 | ConvertFrom-Json
$packageHash = (Get-FileHash -LiteralPath $PackagePath -Algorithm SHA256).Hash.ToLowerInvariant()
$packageSize = (Get-Item -LiteralPath $PackagePath).Length
if ($metadata.packageSha256 -ne $packageHash -or [long]$metadata.packageSize -ne [long]$packageSize) {
    throw "Package does not match metadata hash or size"
}
if ($metadata.packageFileName -ne (Split-Path -Leaf $PackagePath)) {
    throw "Package file name does not match metadata"
}

# 本地开发存储：按 content-addressed key 落位，已存在则只校验，不覆盖。
$storageKey = "sha256\{0}\{1}" -f $packageHash, $metadata.packageFileName
$targetPath = Join-Path $LocalStorageRoot $storageKey
$targetDirectory = Split-Path -Parent $targetPath
New-Item -ItemType Directory -Force -Path $targetDirectory | Out-Null
if (Test-Path -LiteralPath $targetPath) {
    $existingHash = (Get-FileHash -LiteralPath $targetPath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($existingHash -ne $packageHash) { throw "Existing local artifact has different bytes: $targetPath" }
}
else {
    Copy-Item -LiteralPath $PackagePath -Destination $targetPath
}

$body = [ordered]@{
    reason = $Reason
    metadataJson = (Get-Content -LiteralPath $MetadataPath -Raw -Encoding UTF8)
    packageManifestJson = (Get-Content -LiteralPath $PackageManifestPath -Raw -Encoding UTF8)
    authenticode = (Get-Content -LiteralPath $AuthenticodePath -Raw -Encoding UTF8 | ConvertFrom-Json)
}
$json = $body | ConvertTo-Json -Depth 6
$headers = @{ Authorization = "Bearer $token" }
$response = Invoke-RestMethod -Method Post -Uri ($ApiBaseUrl.TrimEnd('/') + "/admin/package-releases") -Headers $headers -ContentType "application/json; charset=utf-8" -Body $json
$response | ConvertTo-Json -Depth 6
