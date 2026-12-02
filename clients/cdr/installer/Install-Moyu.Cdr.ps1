param(
    [string]$SourcePath,
    [string]$InstallRoot,
    [switch]$Force,
    [switch]$RegisterCorelDrawAddIn,
    [string]$CorelDrawAddInRegistryPath,
    [string]$CorelDrawRegistrationManifestPath,
    [switch]$PreviewCorelDrawRegistration,
    [switch]$AllowDirectRegistryPathForTesting
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")

function Get-DefaultInstallRoot {
    $localAppData = [Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData)
    return Join-Path $localAppData "Moyu.Cdr"
}

function Assert-ChildPath {
    param(
        [string]$Root,
        [string]$Path
    )

    $rootFull = [System.IO.Path]::GetFullPath($Root).TrimEnd('\') + '\'
    $pathFull = [System.IO.Path]::GetFullPath($Path).TrimEnd('\') + '\'

    if (-not $pathFull.StartsWith($rootFull, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to modify path outside install root: $Path"
    }
}

function New-DefaultConfig {
    return [ordered]@{
        WebViewPreheatDelayMs = 4000
        BatchSize = 50
        TaskTimeoutMs = 120000
        PreferTypedCorelInterop = $false
        AllowOfficialCorelDockerAdapter = $false
        DockHostMode = "Debug"
        FloatingDock = [ordered]@{
            DisplayMode = "IconText"
            Orientation = "Horizontal"
            ThemeMode = "Dark"
        }
        NativePanel = [ordered]@{
            WindowTopmost = $false
            SaveWindowPosition = $true
            SaveToolSettings = $true
            AutoBackupOriginalFile = $false
            ShowTaskCompletedToast = $false
            ToolWindowPositions = @{}
            PopupWindowPositions = @{}
            ToolSettings = @{}
        }
    }
}

function Initialize-Config {
    param([string]$Path)

    $directory = Split-Path -Parent $Path
    if (-not [string]::IsNullOrWhiteSpace($directory)) {
        New-Item -ItemType Directory -Force -Path $directory | Out-Null
    }

    if (-not (Test-Path -LiteralPath $Path)) {
        New-DefaultConfig | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $Path -Encoding UTF8
        return
    }

    try {
        Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json | Out-Null
    }
    catch {
        $backupPath = $Path + ".bad." + (Get-Date).ToUniversalTime().ToString("yyyyMMddHHmmss")
        Copy-Item -LiteralPath $Path -Destination $backupPath -Force
        New-DefaultConfig | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $Path -Encoding UTF8
    }
}

function Assert-SafeCorelRegistryPath {
    param([string]$Path)

    if ([string]::IsNullOrWhiteSpace($Path)) {
        throw "CorelDRAW registry path is empty."
    }

    if ($Path -notmatch "^HK(CU|LM):\\Software\\(WOW6432Node\\)?Corel\\") {
        throw "CorelDRAW registry path must be under HKCU/HKLM Software Corel: $Path"
    }
}

function Get-RegistrationTargetsFromManifest {
    param([string]$Path)

    if (-not (Test-Path -LiteralPath $Path)) {
        throw "CorelDrawRegistrationManifestPath does not exist: $Path"
    }

    $manifest = Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($manifest.Product -ne "Moyu.Cdr") {
        throw "Registration manifest Product must be Moyu.Cdr."
    }

    if ($manifest.SchemaVersion -ne "1.0") {
        throw "Registration manifest SchemaVersion must be 1.0."
    }

    if (([string]$manifest.Status).Trim().ToUpperInvariant() -ne "CONFIRMED") {
        throw "Registration manifest Status must be CONFIRMED before registry writes are allowed."
    }

    $targets = @($manifest.Targets | Where-Object { [bool]$_.Enabled })
    if ($targets.Count -eq 0) {
        throw "Registration manifest has no enabled targets."
    }

    $seenRegistryPaths = @{}
    foreach ($target in $targets) {
        if ([string]::IsNullOrWhiteSpace([string]$target.ProductLabel)) {
            throw "Enabled registration target is missing ProductLabel."
        }

        $registrationKind = [string]$target.RegistrationKind
        if ($registrationKind -ne "AddIn" -and $registrationKind -ne "Docker") {
            throw "Enabled registration target RegistrationKind must be AddIn or Docker."
        }

        if ([string]::IsNullOrWhiteSpace([string]$target.ConfirmationSource)) {
            throw "Enabled registration target is missing ConfirmationSource."
        }

        if ([string]::IsNullOrWhiteSpace([string]$target.ConfirmedBy)) {
            throw "Enabled registration target is missing ConfirmedBy."
        }

        $confirmedAt = [DateTimeOffset]::MinValue
        if (-not [DateTimeOffset]::TryParse([string]$target.ConfirmedAt, [ref]$confirmedAt)) {
            throw "Enabled registration target ConfirmedAt must be a valid date/time."
        }

        $registryPath = [string]$target.RegistryPath
        Assert-SafeCorelRegistryPath $registryPath
        $key = $registryPath.ToLowerInvariant()
        if ($seenRegistryPaths.ContainsKey($key)) {
            throw "Duplicate enabled registration RegistryPath: $registryPath"
        }

        $seenRegistryPaths[$key] = $true
    }

    return $targets
}

function Get-CorelVersionIdentifierFromPath {
    param([string]$Path)

    if ($Path -match "Graphics Suite\\(\d+)\\Programs64") {
        return $Matches[1]
    }

    return ""
}

function Assert-NoTargetCorelDrawProcess {
    param([string[]]$TargetVersionIdentifiers)

    $targetProcesses = @(Get-Process CorelDRW -ErrorAction SilentlyContinue | Where-Object {
        $version = Get-CorelVersionIdentifierFromPath ([string]$_.Path)
        -not [string]::IsNullOrWhiteSpace($version) -and @($TargetVersionIdentifiers) -contains $version
    } | ForEach-Object {
        $version = Get-CorelVersionIdentifierFromPath ([string]$_.Path)
        "PID $($_.Id) / CorelDRAW $version / $($_.Path)"
    })

    if ($targetProcesses.Count -gt 0) {
        throw "Target CorelDRAW process is running. Close the target CorelDRAW version before registration writes: $($targetProcesses -join '; ')"
    }
}

function Write-CorelRegistration {
    param(
        [string]$RegistryPath,
        [string]$AssemblyPath,
        [object]$Target
    )

    Assert-SafeCorelRegistryPath $RegistryPath
    $installedAt = (Get-Date).ToString("o")
    $corelVersionIdentifier = ""
    $registrationKind = ""
    if ($Target -ne $null) {
        $corelVersionIdentifier = [string]$Target.CorelVersionIdentifier
        $registrationKind = [string]$Target.RegistrationKind
    }

    New-Item -Path $RegistryPath -Force | Out-Null
    New-ItemProperty -Path $RegistryPath -Name "Name" -Value "Moyu.Cdr" -PropertyType String -Force | Out-Null
    New-ItemProperty -Path $RegistryPath -Name "AssemblyPath" -Value $AssemblyPath -PropertyType String -Force | Out-Null
    New-ItemProperty -Path $RegistryPath -Name "InstalledAt" -Value $installedAt -PropertyType String -Force | Out-Null

    if ($Target -ne $null) {
        New-ItemProperty -Path $RegistryPath -Name "CorelVersionIdentifier" -Value $corelVersionIdentifier -PropertyType String -Force | Out-Null
        New-ItemProperty -Path $RegistryPath -Name "RegistrationKind" -Value $registrationKind -PropertyType String -Force | Out-Null
    }

    return [pscustomobject]@{
        RegistryPath = $RegistryPath
        Name = "Moyu.Cdr"
        AssemblyPath = $AssemblyPath
        InstalledAt = $installedAt
        CorelVersionIdentifier = $corelVersionIdentifier
        RegistrationKind = $registrationKind
    }
}

if ([string]::IsNullOrWhiteSpace($SourcePath)) {
    $SourcePath = Join-Path $repoRoot "src\Host\bin\Debug\net48"
}

if ([string]::IsNullOrWhiteSpace($InstallRoot)) {
    $InstallRoot = Get-DefaultInstallRoot
}

$sourceFull = [System.IO.Path]::GetFullPath($SourcePath)
$installRootFull = [System.IO.Path]::GetFullPath($InstallRoot)
$appDirectory = Join-Path $installRootFull "App"
$addonsDirectory = Join-Path $installRootFull "Addons"
$moduleDirectory = Join-Path $addonsDirectory "Moyu.Cdr"
$trustDirectory = Join-Path $installRootFull "Trust"
$configDirectory = Join-Path $installRootFull "Config"
$logDirectory = Join-Path $installRootFull "Logs"
$settingsPath = Join-Path $configDirectory "settings.json"
$manifestPath = Join-Path $installRootFull "install-manifest.json"

$hostDll = Join-Path $sourceFull "Moyu.Cdr.Host.dll"
$shellDll = Join-Path $sourceFull "Moyu.Cdr.AddonShell.dll"
$webUiIndex = Join-Path $sourceFull "WebUI\index.html"

if (-not (Test-Path -LiteralPath $hostDll)) {
    throw "Moyu.Cdr.Host.dll is missing: $hostDll"
}

if (-not (Test-Path -LiteralPath $shellDll)) {
    throw "Moyu.Cdr.AddonShell.dll is missing: $shellDll"
}

if (-not (Test-Path -LiteralPath $webUiIndex)) {
    throw "WebUI index is missing: $webUiIndex"
}

if ($PreviewCorelDrawRegistration) {
    if ([string]::IsNullOrWhiteSpace($CorelDrawRegistrationManifestPath)) {
        throw "CorelDrawRegistrationManifestPath is required when PreviewCorelDrawRegistration is set."
    }

    $previewScript = Join-Path $PSScriptRoot "Get-MoyuCorelRegistrationPreview.ps1"
    & powershell -NoProfile -ExecutionPolicy Bypass -File $previewScript `
        -ManifestPath $CorelDrawRegistrationManifestPath `
        -InstallRoot $installRootFull `
        -AssemblyPath (Join-Path $appDirectory "Moyu.Cdr.AddonShell.dll") `
        -FailOnError | Out-Host

    if ($LASTEXITCODE -ne 0) {
        throw "CorelDRAW registration preview failed with exit code $LASTEXITCODE."
    }

    Write-Host "Preview only. No files or registry entries were changed." -ForegroundColor Yellow
    return
}

$registrationTargets = @()
if ($RegisterCorelDrawAddIn -and -not [string]::IsNullOrWhiteSpace($CorelDrawRegistrationManifestPath)) {
    $registrationTargets = @(Get-RegistrationTargetsFromManifest $CorelDrawRegistrationManifestPath)
    Assert-NoTargetCorelDrawProcess @($registrationTargets | ForEach-Object { [string]$_.CorelVersionIdentifier })
}

New-Item -ItemType Directory -Force -Path $installRootFull, $addonsDirectory, $moduleDirectory, $trustDirectory, $configDirectory, $logDirectory | Out-Null

# 试用包安装器把 app.7z 直接解压到 InstallRoot，此时 SourcePath 与 AppDirectory 是同一个目录。
# 如果仍按“先删 App 再复制”执行，会把唯一的一份程序文件删空；因此同路径时只校验、不搬移。
$sourceIsAppDirectory = [System.IO.Path]::GetFullPath($sourceFull).TrimEnd('\') -eq [System.IO.Path]::GetFullPath($appDirectory).TrimEnd('\')

if ($sourceIsAppDirectory) {
    if (-not (Test-Path -LiteralPath (Join-Path $appDirectory "Moyu.Cdr.Host.dll"))) {
        throw "App archive was not extracted correctly; Moyu.Cdr.Host.dll is missing: $appDirectory"
    }
}
else {
    if (Test-Path -LiteralPath $appDirectory) {
        if (-not $Force) {
            throw "App directory already exists. Use -Force to replace it: $appDirectory"
        }

        Assert-ChildPath $installRootFull $appDirectory
        Remove-Item -LiteralPath $appDirectory -Recurse -Force
    }

    New-Item -ItemType Directory -Force -Path $appDirectory | Out-Null
    Get-ChildItem -LiteralPath $sourceFull -Force | ForEach-Object {
        # Addons/Trust 在 App 外，-Force 只替换 App，不会删掉已安装版本或 keyring 缓存。
        Copy-Item -LiteralPath $_.FullName -Destination $appDirectory -Recurse -Force
    }
}

# 随包清单只在缓存缺失时落盘；升级不得覆盖用户已有的 fetchedAt/keyring 缓存。
$sourceRoot = Split-Path -Parent $sourceFull
$sourceTrust = Join-Path $sourceRoot "Trust"
if (-not (Test-Path -LiteralPath $sourceTrust)) {
    $sourceTrust = Join-Path $sourceFull "Trust"
}
if (Test-Path -LiteralPath $sourceTrust) {
    Get-ChildItem -LiteralPath $sourceTrust -File -Force | ForEach-Object {
        $target = Join-Path $trustDirectory $_.Name
        if (-not (Test-Path -LiteralPath $target)) {
            Copy-Item -LiteralPath $_.FullName -Destination $target -Force
        }
    }
}

# 首装载荷放在 App 外；没有载荷时安装仍可完成，但首次点击会明确报缺包。
$sourcePayload = Join-Path $sourceRoot "Payload\module"
if (-not (Test-Path -LiteralPath $sourcePayload)) {
    $sourcePayload = Join-Path $sourceFull "Payload\module"
}
$bootstrapModuleDirectory = Join-Path $moduleDirectory "bootstrap\module"
if (Test-Path -LiteralPath $sourcePayload) {
    New-Item -ItemType Directory -Force -Path $bootstrapModuleDirectory | Out-Null
    Get-ChildItem -LiteralPath $sourcePayload -File -Force | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $bootstrapModuleDirectory -Force
    }
}

Initialize-Config $settingsPath

$registryWritten = $false
$registeredPaths = New-Object "System.Collections.Generic.List[string]"
$registeredEntries = New-Object "System.Collections.Generic.List[object]"
if ($RegisterCorelDrawAddIn) {
    $assemblyPath = Join-Path $appDirectory "Moyu.Cdr.AddonShell.dll"

    if (-not [string]::IsNullOrWhiteSpace($CorelDrawRegistrationManifestPath)) {
        $targets = $registrationTargets
        foreach ($target in $targets) {
            $registryPath = [string]$target.RegistryPath
            $entry = Write-CorelRegistration $registryPath $assemblyPath $target
            $registeredPaths.Add($registryPath) | Out-Null
            $registeredEntries.Add($entry) | Out-Null
        }

        $registryWritten = $true
    }
    else {
        if (-not $AllowDirectRegistryPathForTesting) {
            throw "CorelDrawRegistrationManifestPath is required for registration writes. Use -AllowDirectRegistryPathForTesting only for controlled tests."
        }

        if ([string]::IsNullOrWhiteSpace($CorelDrawAddInRegistryPath)) {
            throw "CorelDrawAddInRegistryPath is required when AllowDirectRegistryPathForTesting is set."
        }

        $entry = Write-CorelRegistration $CorelDrawAddInRegistryPath $assemblyPath $null
        $registeredPaths.Add($CorelDrawAddInRegistryPath) | Out-Null
        $registeredEntries.Add($entry) | Out-Null
        $registryWritten = $true
    }
}

$manifest = [ordered]@{
    Product = "Moyu.Cdr"
    InstalledAt = (Get-Date).ToString("o")
    SourcePath = $sourceFull
    InstallRoot = $installRootFull
    AppDirectory = $appDirectory
    AddonsDirectory = $addonsDirectory
    ModuleDirectory = $moduleDirectory
    TrustDirectory = $trustDirectory
    ConfigDirectory = $configDirectory
    LogDirectory = $logDirectory
    HostAssembly = (Join-Path $appDirectory "Moyu.Cdr.Host.dll")
    ShellAssembly = (Join-Path $appDirectory "Moyu.Cdr.AddonShell.dll")
    WebUiIndex = (Join-Path $appDirectory "WebUI\index.html")
    RegisterCorelDrawAddIn = [bool]$RegisterCorelDrawAddIn
    CorelDrawAddInRegistryPath = $CorelDrawAddInRegistryPath
    CorelDrawRegistrationManifestPath = $CorelDrawRegistrationManifestPath
    AllowDirectRegistryPathForTesting = [bool]$AllowDirectRegistryPathForTesting
    RegisteredCorelDrawAddInRegistryPaths = @($registeredPaths.ToArray())
    RegisteredCorelDrawAddInEntries = @($registeredEntries.ToArray())
    RegistryWritten = $registryWritten
}

$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifestPath -Encoding UTF8

Write-Host "Moyu.Cdr install completed." -ForegroundColor Green
Write-Host "InstallRoot: $installRootFull"
Write-Host "AppDirectory: $appDirectory"
Write-Host "Manifest: $manifestPath"
Write-Host "RegistryWritten: $registryWritten"
if ($registryWritten) {
    Write-Host "RegisteredPaths:"
    foreach ($path in $registeredPaths.ToArray()) {
        Write-Host "  - $path"
    }
}
