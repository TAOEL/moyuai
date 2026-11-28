param(
    [string]$PackagePath,
    [string]$OutputDirectory,
    [string]$Timestamp
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..\..")
$tempRoot = $null
if (-not (Test-Path -LiteralPath (Join-Path $repoRoot "artifacts\installer-assets"))) {
    New-Item -ItemType Directory -Force -Path (Join-Path $repoRoot "artifacts\installer-assets") | Out-Null
}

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

function Get-DefaultPackagePath {
    $releaseRoot = Join-Path $repoRoot "artifacts\release"
    if (-not (Test-Path -LiteralPath $releaseRoot)) {
        return $null
    }

    $package = Get-ChildItem -LiteralPath $releaseRoot -Filter "moyu-cdr-v*" -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1

    if ($package) {
        return $package.FullName
    }

    return $null
}

function Resolve-PackageRoot {
    param([string]$Path)

    $fullPath = [System.IO.Path]::GetFullPath($Path)
    if (-not (Test-Path -LiteralPath $fullPath)) {
        throw "Package path does not exist: $fullPath"
    }

    $item = Get-Item -LiteralPath $fullPath
    if ($item.PSIsContainer) {
        return $item.FullName
    }

    if ($item.Extension -ne ".zip") {
        throw "Package path must be a release directory or .zip file: $fullPath"
    }

    $script:tempRoot = Join-Path $env:TEMP ("moyu-cdr-nsis-" + [Guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Force -Path $script:tempRoot | Out-Null
    Expand-Archive -LiteralPath $item.FullName -DestinationPath $script:tempRoot -Force
    return $script:tempRoot
}

function Ensure-7ZipTools {
    $toolDir = Join-Path $repoRoot "artifacts\installer-tools\7zip"
    $exePath = Join-Path $toolDir "7z.exe"
    $dllPath = Join-Path $toolDir "7z.dll"
    if ((Test-Path -LiteralPath $exePath) -and (Test-Path -LiteralPath $dllPath)) {
        return $toolDir
    }

    New-Item -ItemType Directory -Force -Path $toolDir | Out-Null
    $base = "https://raw.githubusercontent.com/leeqia/nsNiuniuSkin/main"
    Invoke-WebRequest -Uri "$base/7z.exe" -Headers @{ 'User-Agent' = 'Codex' } -OutFile $exePath
    Invoke-WebRequest -Uri "$base/7z.dll" -Headers @{ 'User-Agent' = 'Codex' } -OutFile $dllPath
    return $toolDir
}

if ([string]::IsNullOrWhiteSpace($PackagePath)) {
    $PackagePath = Get-DefaultPackagePath
}

if ([string]::IsNullOrWhiteSpace($PackagePath)) {
    throw "PackagePath was not provided and no release package was found."
}

if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $repoRoot "artifacts\installer"
}

$timestampValue = if ([string]::IsNullOrWhiteSpace($Timestamp)) { Get-Date -Format "yyyyMMdd-HHmmss" } else { $Timestamp.Trim() }
if ($timestampValue -notmatch '^\d{8}-\d{6}$') {
    throw "Timestamp must use yyyyMMdd-HHmmss."
}

$makensis = Get-Command makensis -ErrorAction SilentlyContinue
if (-not $makensis) {
    throw "makensis.exe was not found. Install NSIS first."
}

try {
    $packageRoot = Resolve-PackageRoot $PackagePath
    $manifestPath = Join-Path $packageRoot "package-manifest.json"
    if (-not (Test-Path -LiteralPath $manifestPath)) {
        throw "package-manifest.json is missing: $manifestPath"
    }

    $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $version = [string]$manifest.Version
    if ([string]::IsNullOrWhiteSpace($version)) {
        throw "Package manifest Version is empty."
    }

    foreach ($required in @(
        "App\Moyu.Cdr.Host.dll",
        "App\Moyu.Cdr.AddonShell.dll",
        "App\WebUI\index.html",
        "installer\Install-Moyu.Cdr.ps1",
        "installer\Uninstall-Moyu.Cdr.ps1",
        "docs\README.md",
        "tools\validation\Test-MoyuRealHostReadiness.ps1"
    )) {
        $path = Join-Path $packageRoot $required
        if (-not (Test-Path -LiteralPath $path)) {
            throw "Required package file is missing: $required"
        }
    }

    $skinBuilder = Join-Path $repoRoot "build\scripts\New-MoyuNsisSkin.ps1"
    $assetRoot = Join-Path $repoRoot "artifacts\installer-assets\moyu-cdr-nsis"
    $skinZip = & powershell -NoProfile -ExecutionPolicy Bypass -File $skinBuilder -OutputDirectory $assetRoot

    New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
    $outputFull = [System.IO.Path]::GetFullPath($OutputDirectory)
    $installerPath = Join-Path $outputFull "Moyu.Cdr-Setup-v$version-$timestampValue.exe"
    $nsiPath = Join-Path $repoRoot "installer\nsis\Moyu.Cdr.nsi"
    $toolDir = Ensure-7ZipTools
    $app7z = Join-Path $assetRoot "app.7z"
    if (Test-Path -LiteralPath $app7z) {
        Remove-Item -LiteralPath $app7z -Force
    }

    & (Join-Path $toolDir "7z.exe") a -t7z -mx=9 -m0=lzma2 $app7z (Join-Path $packageRoot "*") | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "7z packaging failed with exit code $LASTEXITCODE."
    }

    & $makensis.Source `
        "/INPUTCHARSET" `
        "UTF8" `
        "/DPRODUCT_VERSION=$version" `
        "/DSOURCE_DIR=$packageRoot" `
        "/DSKIN_ZIP_PATH=$skinZip" `
        "/DAPP_7Z_PATH=$app7z" `
        "/DOUT_FILE=$installerPath" `
        $nsiPath | Out-Host

    if ($LASTEXITCODE -ne 0) {
        throw "makensis failed with exit code $LASTEXITCODE."
    }

    if (-not (Test-Path -LiteralPath $installerPath)) {
        throw "NSIS installer was not created: $installerPath"
    }

    Write-Host "Moyu.Cdr NSIS installer completed." -ForegroundColor Green
    Write-Host "Installer: $installerPath"
    Write-Host "PackageRoot: $packageRoot"
}
finally {
    if ($tempRoot -and (Test-Path -LiteralPath $tempRoot)) {
        Assert-ChildPath $env:TEMP $tempRoot
        Remove-Item -LiteralPath $tempRoot -Recurse -Force
    }
}
