param(
    [Parameter(Mandatory = $true)][string]$StagingRoot,
    [Parameter(Mandatory = $true)][string]$InstallerPath,
    [Parameter(Mandatory = $true)][string]$KeyDirectory,
    [Parameter(Mandatory = $true)][string]$MetadataKeyId,
    [Parameter(Mandatory = $true)][string]$EvidenceKeyId,
    [Parameter(Mandatory = $true)][int]$ReleaseSequence,
    [Parameter(Mandatory = $true)][string]$AuthenticodeThumbprints,

    [ValidateSet("stable", "beta")][string]$Channel = "stable",
    [string]$Version,
    [string]$ProductId = "prod_moyu",
    [string]$OutputDirectory,
    [string]$MinHostVersion = "0.0.0",
    [string]$MinBridgeVersion = "0.0.0",
    [string]$MinClientVersion = "0.0.0",
    [string]$PublishedAt,
    [string]$ExpiresAt,
    [string]$SignedAt
)

$ErrorActionPreference = "Stop"
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..\..")
$serverRoot = Join-Path $repoRoot "services\cloud"
if ([string]::IsNullOrWhiteSpace($Version)) {
    $Version = (Get-Content -LiteralPath (Join-Path $repoRoot "clients\cdr\VERSION") -Raw -Encoding UTF8).Trim()
}
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $repoRoot "artifacts\release\t4-07"
}
$OutputDirectory = [System.IO.Path]::GetFullPath($OutputDirectory)
$StagingRoot = [System.IO.Path]::GetFullPath($StagingRoot)
$InstallerPath = [System.IO.Path]::GetFullPath($InstallerPath)
$manifestPath = Join-Path $StagingRoot "release-package-manifest.json"

foreach ($item in @(
    @{ Name = "staging root"; Path = $StagingRoot },
    @{ Name = "signed package manifest"; Path = $manifestPath },
    @{ Name = "installer"; Path = $InstallerPath },
    @{ Name = "key directory"; Path = $KeyDirectory },
    @{ Name = "metadata private key"; Path = (Join-Path $KeyDirectory "metadata-private.pem") },
    @{ Name = "metadata public key"; Path = (Join-Path $KeyDirectory "metadata-public.pem") },
    @{ Name = "manifest public key"; Path = (Join-Path $KeyDirectory "manifest-public.pem") },
    @{ Name = "Authenticode evidence private key"; Path = (Join-Path $KeyDirectory "authenticode-private.pem") },
    @{ Name = "Authenticode evidence public key"; Path = (Join-Path $KeyDirectory "authenticode-public.pem") },
    @{ Name = "release keyring"; Path = (Join-Path $KeyDirectory "release-keyring.json") },
    @{ Name = "release root trust"; Path = (Join-Path $KeyDirectory "root-trust.json") }
)) {
    if (-not (Test-Path -LiteralPath $item.Path)) { throw "Missing $($item.Name): $($item.Path)" }
}
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Version must be x.y.z: $Version" }
if ($ReleaseSequence -lt 1) { throw "ReleaseSequence must be positive" }
if ([string]::IsNullOrWhiteSpace($AuthenticodeThumbprints)) {
    throw "AuthenticodeThumbprints must list the expected publisher certificate SHA-1 thumbprints"
}
# 安装包必须晚于签名清单生成，否则 NSIS 包内很可能没有这份真正被元数据引用的清单。
$manifestTime = (Get-Item -LiteralPath $manifestPath).LastWriteTimeUtc
$installerTime = (Get-Item -LiteralPath $InstallerPath).LastWriteTimeUtc
if ($installerTime -lt $manifestTime) {
    throw "Installer is older than release-package-manifest.json; rebuild the NSIS installer after signing the manifest"
}

New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$metadataPath = Join-Path $OutputDirectory "release-metadata.json"
$authenticodePath = Join-Path $OutputDirectory "release-authenticode.json"
$summaryPath = Join-Path $OutputDirectory "release-bundle.json"
$npx = (Get-Command npx.cmd).Source

Push-Location $serverRoot
try {
    $metadataArgs = @(
        "ts-node", "--project", "tsconfig.json", "--transpile-only", "scripts/release-sign-metadata.ts",
        "--package", $InstallerPath,
        "--manifest", $manifestPath,
        "--output", $metadataPath,
        "--product", $ProductId,
        "--channel", $Channel,
        "--version", $Version,
        "--sequence", $ReleaseSequence,
        "--key-id", $MetadataKeyId,
        "--private-key", (Join-Path $KeyDirectory "metadata-private.pem"),
        "--public-key", (Join-Path $KeyDirectory "metadata-public.pem"),
        "--manifest-public-key", (Join-Path $KeyDirectory "manifest-public.pem"),
        "--min-host-version", $MinHostVersion,
        "--min-bridge-version", $MinBridgeVersion,
        "--min-client-version", $MinClientVersion
    )
    if (-not [string]::IsNullOrWhiteSpace($PublishedAt)) { $metadataArgs += @("--published-at", $PublishedAt) }
    if (-not [string]::IsNullOrWhiteSpace($ExpiresAt)) { $metadataArgs += @("--expires-at", $ExpiresAt) }
    if (-not [string]::IsNullOrWhiteSpace($SignedAt)) { $metadataArgs += @("--signed-at", $SignedAt) }
    & $npx @metadataArgs
    if ($LASTEXITCODE -ne 0) { throw "release-sign-metadata failed with exit code $LASTEXITCODE" }

    $signature = Get-AuthenticodeSignature -LiteralPath $InstallerPath
    if ($signature.Status -ne [System.Management.Automation.SignatureStatus]::Valid) {
        throw "Installer Authenticode status is not Valid: $($signature.Status)"
    }
    if ($null -eq $signature.SignerCertificate) { throw "Installer has no signer certificate" }
    $allowedThumbprints = $AuthenticodeThumbprints.Split(",").Trim().ToUpperInvariant()
    $actualThumbprint = $signature.SignerCertificate.Thumbprint.ToUpperInvariant()
    if ($allowedThumbprints -notcontains $actualThumbprint) {
        throw "Installer signer thumbprint is not in AuthenticodeThumbprints"
    }

    # 外层保留一次预检查，便于尽早失败；但真正的安全门禁在
    # release-sign-authenticode.ts 内部，脚本会重新调用 Windows 验证，
    # 不接受调用者传入 status/thumbprint/subject/timestamped。
    $evidenceArgs = @(
        "ts-node", "--project", "tsconfig.json", "--transpile-only", "scripts/release-sign-authenticode.ts",
        "--package", $InstallerPath,
        "--output", $authenticodePath,
        "--key-id", $EvidenceKeyId,
        "--keyring", (Join-Path $KeyDirectory "release-keyring.json"),
        "--root-trust", (Join-Path $KeyDirectory "root-trust.json"),
        "--private-key", (Join-Path $KeyDirectory "authenticode-private.pem"),
        "--public-key", (Join-Path $KeyDirectory "authenticode-public.pem")
    )
    $previousTrustMode = $env:RELEASE_TRUST_MODE
    $previousTestThumbprints = $env:RELEASE_AUTHENTICODE_TEST_THUMBPRINTS
    try {
        $env:RELEASE_TRUST_MODE = "test"
        $env:RELEASE_AUTHENTICODE_TEST_THUMBPRINTS = $AuthenticodeThumbprints
        & $npx @evidenceArgs
        if ($LASTEXITCODE -ne 0) { throw "release-sign-authenticode failed with exit code $LASTEXITCODE" }
    }
    finally {
        if ($null -eq $previousTrustMode) { Remove-Item Env:RELEASE_TRUST_MODE -ErrorAction SilentlyContinue }
        else { $env:RELEASE_TRUST_MODE = $previousTrustMode }
        if ($null -eq $previousTestThumbprints) { Remove-Item Env:RELEASE_AUTHENTICODE_TEST_THUMBPRINTS -ErrorAction SilentlyContinue }
        else { $env:RELEASE_AUTHENTICODE_TEST_THUMBPRINTS = $previousTestThumbprints }
    }

    $verifyArgs = @(
        "ts-node", "--project", "tsconfig.json", "--transpile-only", "scripts/release-verify.ts",
        "--metadata", $metadataPath,
        "--manifest", $manifestPath,
        "--package", $InstallerPath,
        "--keyring", (Join-Path $KeyDirectory "release-keyring.json"),
        "--root-trust", (Join-Path $KeyDirectory "root-trust.json"),
        "--staging-root", $StagingRoot,
        "--authenticode", $authenticodePath,
        "--test-thumbprints", $AuthenticodeThumbprints,
        "--mode", "test"
    )
    & $npx @verifyArgs
    if ($LASTEXITCODE -ne 0) { throw "release-verify failed with exit code $LASTEXITCODE" }
}
finally {
    Pop-Location
}

$metadata = Get-Content -LiteralPath $metadataPath -Raw -Encoding UTF8 | ConvertFrom-Json
$actualHash = (Get-FileHash -LiteralPath $InstallerPath -Algorithm SHA256).Hash.ToLowerInvariant()
$actualSize = (Get-Item -LiteralPath $InstallerPath).Length
if ($metadata.packageSha256 -ne $actualHash) { throw "metadata packageSha256 does not match installer" }
if ([long]$metadata.packageSize -ne [long]$actualSize) { throw "metadata packageSize does not match installer" }

$evidence = Get-Content -LiteralPath $authenticodePath -Raw -Encoding UTF8 | ConvertFrom-Json
if ($evidence.packageSha256 -ne $actualHash) { throw "Authenticode evidence packageSha256 does not match installer" }
if ([long]$evidence.packageSize -ne [long]$actualSize) { throw "Authenticode evidence packageSize does not match installer" }

$manifestHash = (Get-FileHash -LiteralPath $manifestPath -Algorithm SHA256).Hash.ToLowerInvariant()
$summary = [ordered]@{
    schema = "moyu.release.bundle.v1"
    testOnly = $true
    productId = $ProductId
    channel = $Channel
    version = $Version
    releaseSequence = $ReleaseSequence
    installer = $InstallerPath
    installerSha256 = $actualHash
    installerSize = $actualSize
    metadata = $metadataPath
    packageManifest = $manifestPath
    packageManifestSha256 = $metadata.packageManifestSha256
    packageManifestFileSha256 = $manifestHash
    authenticode = $authenticodePath
    authenticodeEvidenceKeyId = $evidence.keyId
    authenticodeEvidenceSha256 = (Get-FileHash -LiteralPath $authenticodePath -Algorithm SHA256).Hash.ToLowerInvariant()
    generatedAt = (Get-Date).ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'")
}
$summary | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $summaryPath -Encoding UTF8

Write-Host "T4-07 release bundle prepared." -ForegroundColor Green
Write-Host "Metadata: $metadataPath"
Write-Host "PackageManifest: $manifestPath"
Write-Host "Authenticode: $authenticodePath"
Write-Host "Bundle: $summaryPath"

