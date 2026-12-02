param(
    [Parameter(Mandatory = $true)][string]$StagingRoot,
    [Parameter(Mandatory = $true)][string]$KeyDirectory,
    [Parameter(Mandatory = $true)][string]$ManifestKeyId,
    [Parameter(Mandatory = $true)][string[]]$RequiredFiles,
    [string]$Version,
    [string]$ProductId = "prod_moyu"
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..\..")
$serverRoot = Join-Path $repoRoot "services\cloud"
$StagingRoot = [System.IO.Path]::GetFullPath($StagingRoot)
if ([string]::IsNullOrWhiteSpace($Version)) {
    $Version = (Get-Content -LiteralPath (Join-Path $repoRoot "clients\cdr\VERSION") -Raw -Encoding UTF8).Trim()
}
if (-not (Test-Path -LiteralPath $StagingRoot)) { throw "Missing staging root: $StagingRoot" }
foreach ($item in @(
    @{ Name = "manifest private key"; Path = (Join-Path $KeyDirectory "manifest-private.pem") },
    @{ Name = "manifest public key"; Path = (Join-Path $KeyDirectory "manifest-public.pem") }
)) {
    if (-not (Test-Path -LiteralPath $item.Path)) { throw "Missing $($item.Name): $($item.Path)" }
}
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Version must be x.y.z: $Version" }

$manifestPath = Join-Path $StagingRoot "release-package-manifest.json"
$npx = (Get-Command npx.cmd).Source
$requiredCsv = ($RequiredFiles -join ",")
Push-Location $serverRoot
try {
    $manifestArgs = @(
        "ts-node", "--project", "tsconfig.json", "--transpile-only", "scripts/release-manifest.ts",
        "--root", $StagingRoot,
        "--output", $manifestPath,
        "--product", $ProductId,
        "--version", $Version,
        "--key-id", $ManifestKeyId,
        "--private-key", (Join-Path $KeyDirectory "manifest-private.pem"),
        "--public-key", (Join-Path $KeyDirectory "manifest-public.pem"),
        "--required=$requiredCsv"
    )
    & $npx @manifestArgs
    if ($LASTEXITCODE -ne 0) { throw "release-manifest failed with exit code $LASTEXITCODE" }
}
finally {
    Pop-Location
}

Write-Host "T4-07 signed package manifest prepared." -ForegroundColor Green
Write-Host "PackageManifest: $manifestPath"
Write-Host "Next: build the NSIS installer from this staging root, then run New-ReleaseBundle.ps1."

