param(
    [string]$Version,
    [string]$Configuration = "Release",
    [string]$SourcePath,
    [string]$BootstrapPayloadDirectory,
    [string]$TrustDirectory,
    [string]$OutputDirectory,
    [string]$Timestamp,
    [switch]$SkipPrerequisites,
    [switch]$NoZip
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..\..")

function Assert-ChildPath {
    param(
        [string]$Root,
        [string]$Path
    )

    $rootFull = [System.IO.Path]::GetFullPath($Root).TrimEnd('\') + '\'
    $pathFull = [System.IO.Path]::GetFullPath($Path).TrimEnd('\') + '\'

    if (-not $pathFull.StartsWith($rootFull, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to modify path outside root: $Path"
    }
}

function Copy-DirectoryContents {
    param(
        [string]$From,
        [string]$To
    )

    New-Item -ItemType Directory -Force -Path $To | Out-Null
    Get-ChildItem -LiteralPath $From -Force | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $To -Recurse -Force
    }
}

function Copy-FileIfExists {
    param(
        [string]$From,
        [string]$To
    )

    if (Test-Path -LiteralPath $From) {
        $directory = Split-Path -Parent $To
        if (-not [string]::IsNullOrWhiteSpace($directory)) {
            New-Item -ItemType Directory -Force -Path $directory | Out-Null
        }

        Copy-Item -LiteralPath $From -Destination $To -Force
    }
}

function Get-PackageVersion {
    param([string]$ExplicitVersion)

    if (-not [string]::IsNullOrWhiteSpace($ExplicitVersion)) {
        return $ExplicitVersion.Trim()
    }

    $versionFile = Join-Path $repoRoot "VERSION"
    if (-not (Test-Path -LiteralPath $versionFile)) {
        throw "VERSION file is missing and -Version was not provided."
    }

    $fileVersion = (Get-Content -LiteralPath $versionFile -Raw -Encoding UTF8).Trim()
    if ([string]::IsNullOrWhiteSpace($fileVersion)) {
        throw "VERSION file is empty."
    }

    return $fileVersion
}

$Version = Get-PackageVersion $Version

if ([string]::IsNullOrWhiteSpace($SourcePath)) {
    $SourcePath = Join-Path $repoRoot "src\Host\bin\$Configuration\net48"
}

if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $repoRoot "artifacts\release"
}

$sourceFull = [System.IO.Path]::GetFullPath($SourcePath)
$outputFull = [System.IO.Path]::GetFullPath($OutputDirectory)
$timestamp = if ([string]::IsNullOrWhiteSpace($Timestamp)) { Get-Date -Format "yyyyMMdd-HHmmss" } else { $Timestamp.Trim() }
if ($timestamp -notmatch '^\d{8}-\d{6}$') {
    throw "Timestamp must use yyyyMMdd-HHmmss."
}

$packageId = "moyu-cdr-v$Version-$timestamp"
$stageRoot = Join-Path $outputFull $packageId
$appStage = Join-Path $stageRoot "App"
$installerStage = Join-Path $stageRoot "installer"
$toolsStage = Join-Path $stageRoot "tools"
$docsStage = Join-Path $stageRoot "docs"
$payloadStage = Join-Path $stageRoot "Payload\module"
$trustStage = Join-Path $stageRoot "Trust"
$manifestPath = Join-Path $stageRoot "package-manifest.json"
$checksumPath = Join-Path $stageRoot "SHA256SUMS.txt"
$zipPath = Join-Path $outputFull "$packageId.zip"

$hostDll = Join-Path $sourceFull "Moyu.Cdr.Host.dll"
$webUiIndex = Join-Path $sourceFull "WebUI\index.html"
$shellSource = Join-Path $repoRoot "src\AddonShell\bin\$Configuration\net48"
$shellDll = Join-Path $shellSource "Moyu.Cdr.AddonShell.dll"

if (-not $SkipPrerequisites) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repoRoot "installer\Test-MoyuInstallPrerequisites.ps1") -SourcePath $sourceFull -ShellSourcePath $shellSource -Configuration $Configuration -FailOnError | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "Install prerequisites failed with exit code $LASTEXITCODE."
    }
}

if (-not (Test-Path -LiteralPath $hostDll)) {
    throw "Moyu.Cdr.Host.dll is missing: $hostDll"
}

if (-not (Test-Path -LiteralPath $webUiIndex)) {
    throw "WebUI index is missing: $webUiIndex"
}

if (-not (Test-Path -LiteralPath $shellDll)) {
    throw "Moyu.Cdr.AddonShell.dll is missing: $shellDll"
}

if ([string]::IsNullOrWhiteSpace($BootstrapPayloadDirectory)) {
    throw "BootstrapPayloadDirectory is required: first click needs a signed bootstrap module."
}
$bootstrapPayloadFull = [System.IO.Path]::GetFullPath($BootstrapPayloadDirectory)
foreach ($required in @("module.manifest.json", "package.zip")) {
    if (-not (Test-Path -LiteralPath (Join-Path $bootstrapPayloadFull $required))) {
        throw "Bootstrap payload is missing $required`: $bootstrapPayloadFull"
    }
}

if ([string]::IsNullOrWhiteSpace($TrustDirectory)) {
    throw "TrustDirectory is required: first click needs keyring, cache and root public keys."
}
$trustFull = [System.IO.Path]::GetFullPath($TrustDirectory)
foreach ($required in @("keyring.json", "keyring-cache.json", "root-keys.json")) {
    if (-not (Test-Path -LiteralPath (Join-Path $trustFull $required))) {
        throw "Trust directory is missing $required`: $trustFull"
    }
}

New-Item -ItemType Directory -Force -Path $outputFull | Out-Null
if (Test-Path -LiteralPath $stageRoot) {
    Assert-ChildPath $outputFull $stageRoot
    Remove-Item -LiteralPath $stageRoot -Recurse -Force
}

New-Item -ItemType Directory -Force -Path $stageRoot, $docsStage | Out-Null
Copy-DirectoryContents $sourceFull $appStage
# 首装模块与 keyring 必须随包分发，且留在 App 外，避免 -Force 替换 App 时丢失。
Copy-DirectoryContents $bootstrapPayloadFull $payloadStage
# Trust 只分发公钥清单、keyring 与本地缓存；私钥（*.pem）绝不能进入客户包。
New-Item -ItemType Directory -Force -Path $trustStage | Out-Null
foreach ($trustFile in @("keyring.json", "keyring-cache.json", "root-keys.json")) {
    Copy-Item -LiteralPath (Join-Path $trustFull $trustFile) -Destination (Join-Path $trustStage $trustFile) -Force
}
# CorelDRAW 的注册入口改为 AddonShell；Host 仍由 Shell 在门禁通过后动态加载。
Copy-DirectoryContents $shellSource $appStage
Copy-DirectoryContents (Join-Path $repoRoot "installer") $installerStage
Copy-DirectoryContents (Join-Path $repoRoot "tools") $toolsStage

Copy-FileIfExists (Join-Path $repoRoot "README.md") (Join-Path $stageRoot "README.md")
Copy-FileIfExists (Join-Path $repoRoot "VERSION") (Join-Path $stageRoot "VERSION")
Copy-FileIfExists (Join-Path $repoRoot "CHANGELOG.md") (Join-Path $stageRoot "CHANGELOG.md")
Copy-FileIfExists (Join-Path $repoRoot "PRD.md") (Join-Path $stageRoot "PRD.md")
Copy-FileIfExists (Join-Path $repoRoot "AGENTS.md") (Join-Path $stageRoot "AGENTS.md")
Copy-DirectoryContents (Join-Path $repoRoot "docs") $docsStage

$files = Get-ChildItem -LiteralPath $stageRoot -Recurse -File | Sort-Object FullName
$checksumLines = New-Object "System.Collections.Generic.List[string]"
$manifestFiles = foreach ($file in $files) {
    $relative = $file.FullName.Substring($stageRoot.Length).TrimStart('\')
    $hash = Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256
    $checksumLines.Add("$($hash.Hash.ToLowerInvariant())  $relative")

    [pscustomobject]@{
        Path = $relative
        Length = $file.Length
        Sha256 = $hash.Hash.ToLowerInvariant()
    }
}

$checksumLines | Set-Content -LiteralPath $checksumPath -Encoding UTF8

$manifest = [ordered]@{
    Product = "Moyu.Cdr"
    PackageId = $packageId
    Version = $Version
    Configuration = $Configuration
    CreatedAt = (Get-Date).ToString("o")
    SourcePath = $sourceFull
    StageRoot = $stageRoot
    HostAssembly = "App\Moyu.Cdr.Host.dll"
    WebUiIndex = "App\WebUI\index.html"
    Installer = "installer\Install-Moyu.Cdr.ps1"
    Uninstaller = "installer\Uninstall-Moyu.Cdr.ps1"
    BootstrapManifest = "Payload\module\module.manifest.json"
    BootstrapPackage = "Payload\module\package.zip"
    TrustKeyring = "Trust\keyring.json"
    TrustKeyringCache = "Trust\keyring-cache.json"
    TrustRootKeys = "Trust\root-keys.json"
    ValidationRecordGenerator = "tools\validation\New-MoyuRealHostValidationRecord.ps1"
    RuntimeSafety = [ordered]@{
        DefaultDockHostMode = "Debug"
        CorelDockerStatus = "PlaceholderFallbackRequired"
        SingleWebViewRequired = $true
        RealCorelDrawValidationRequired = $true
        OfficialCorelDockerAdapterDefaultEnabled = $false
    }
    FileCount = @($manifestFiles).Count
    Files = @($manifestFiles)
}

$manifest | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $manifestPath -Encoding UTF8

if (-not $NoZip) {
    if (Test-Path -LiteralPath $zipPath) {
        Assert-ChildPath $outputFull $zipPath
        Remove-Item -LiteralPath $zipPath -Force
    }

    Compress-Archive -Path (Join-Path $stageRoot "*") -DestinationPath $zipPath -Force
}

Write-Host "Moyu.Cdr package completed." -ForegroundColor Green
Write-Host "StageRoot: $stageRoot"
Write-Host "Manifest: $manifestPath"
Write-Host "Checksums: $checksumPath"
if (-not $NoZip) {
    Write-Host "Zip: $zipPath"
}
