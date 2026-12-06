param(
    [string]$InstallRoot,
    [switch]$RemoveConfig,
    [switch]$RemoveLogs,
    [switch]$UnregisterCorelDrawAddIn,
    [string]$CorelDrawAddInRegistryPath,
    [string]$CorelDrawRegistrationManifestPath,
    [switch]$AllowDirectRegistryPathForTesting
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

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
        throw "Refusing to remove path outside install root: $Path"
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

function Remove-PathWithRetry {
    param([string]$Path)

    for ($attempt = 1; $attempt -le 3; $attempt++) {
        try {
            if (-not (Test-Path -LiteralPath $Path)) {
                return
            }

            Remove-Item -LiteralPath $Path -Recurse -Force -ErrorAction Stop
            return
        }
        catch {
            if ($attempt -eq 3) {
                throw
            }

            Start-Sleep -Milliseconds (150 * $attempt)
        }
    }
}

function Get-RegistrationPathsFromManifest {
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
        throw "Registration manifest Status must be CONFIRMED before registry cleanup is allowed."
    }

    $registryPaths = @()
    $seenRegistryPaths = @{}
    foreach ($target in @($manifest.Targets | Where-Object { [bool]$_.Enabled })) {
        if ([string]::IsNullOrWhiteSpace([string]$target.ConfirmedBy)) {
            throw "Enabled registration target is missing ConfirmedBy."
        }

        if ([string]::IsNullOrWhiteSpace([string]$target.ConfirmationSource)) {
            throw "Enabled registration target is missing ConfirmationSource."
        }

        $registryPath = [string]$target.RegistryPath
        Assert-SafeCorelRegistryPath $registryPath
        $key = $registryPath.ToLowerInvariant()
        if ($seenRegistryPaths.ContainsKey($key)) {
            throw "Duplicate enabled registration RegistryPath: $registryPath"
        }

        $seenRegistryPaths[$key] = $true
        $registryPaths += $registryPath
    }

    return $registryPaths
}

function Get-CorelVersionIdentifierFromPath {
    param([string]$Path)

    if ($Path -match "Graphics Suite\\(\d+)\\Programs64") {
        return $Matches[1]
    }

    return ""
}

function Get-RegistrationVersionsFromManifest {
    param([string]$Path)

    $manifest = Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json
    return @($manifest.Targets | Where-Object { [bool]$_.Enabled } | ForEach-Object { [string]$_.CorelVersionIdentifier } | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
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
        throw "Target CorelDRAW process is running. Close the target CorelDRAW version before registration cleanup: $($targetProcesses -join '; ')"
    }
}

function Test-CorelVersionRunning {
    param([string]$ProgramsDirectory)

    if ([string]::IsNullOrWhiteSpace($ProgramsDirectory)) { return $false }
    $prefix = [System.IO.Path]::GetFullPath($ProgramsDirectory).TrimEnd('\') + '\'
    $running = @(Get-Process CorelDRW -ErrorAction SilentlyContinue | Where-Object {
        $path = ""
        try { $path = [string]$_.Path } catch { $path = "" }
        if ([string]::IsNullOrWhiteSpace($path)) { return $false }
        [System.IO.Path]::GetFullPath($path).StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)
    })
    return ($running.Count -gt 0)
}

function Remove-CorelDrawAddon {
    param(
        $Entry,
        [System.Collections.Generic.List[string]]$Removed,
        [System.Collections.Generic.List[string]]$Warnings
    )

    # T4-09：安装器会把插件目录部署到 Programs64\Addons\Moyu.Cdr，
    # 卸载时必须一并清掉，否则用户会看到"卸载了入口还在，点开就报错"。
    if (-not $Entry -or [string]$Entry.Status -ne "DEPLOYED") { return }

    $target = [string]$Entry.TargetDirectory
    if ([string]::IsNullOrWhiteSpace($target)) { return }
    if (-not (Test-Path -LiteralPath $target)) { return }

    if (Test-CorelVersionRunning ([string]$Entry.ProgramsDirectory)) {
        $Warnings.Add("CorelDRAW 正在运行，未移除插件目录：$target") | Out-Null
        return
    }

    # 只删自己部署的目录：认插件清单里的 Product，避免误删用户手工放的版本。
    $addonManifestPath = Join-Path $target "moyu-cdr-addon-install-manifest.json"
    if (-not (Test-Path -LiteralPath $addonManifestPath)) {
        $Warnings.Add("缺少插件清单，保留目录：$target") | Out-Null
        return
    }
    try {
        $addonManifest = Get-Content -LiteralPath $addonManifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    }
    catch {
        $Warnings.Add("插件清单无法解析，保留目录：$target") | Out-Null
        return
    }
    if ([string]$addonManifest.Product -ne "Moyu.Cdr") {
        $Warnings.Add("插件目录 Product 不匹配，保留：$target") | Out-Null
        return
    }

    Remove-PathWithRetry $target
    $Removed.Add($target) | Out-Null

    # 卸载必须真的把插件从 Addons 里拿掉。安装/升级备份只用于失败回滚，
    # 不能在这里搬回来，否则用户卸载后会看到旧版本插件又被恢复。
}

if ([string]::IsNullOrWhiteSpace($InstallRoot)) {
    $InstallRoot = Get-DefaultInstallRoot
}

$installRootFull = [System.IO.Path]::GetFullPath($InstallRoot)
$appDirectory = Join-Path $installRootFull "App"
$configDirectory = Join-Path $installRootFull "Config"
$logDirectory = Join-Path $installRootFull "Logs"
$manifestPath = Join-Path $installRootFull "install-manifest.json"
# 安装根下也有一份模块目录；它不在宿主 Addons 里，但卸载后若留下空壳，
# 验收时仍会被当成“Moyu.Cdr 插件目录未清理”。只清本产品自己的子目录，不动 Addons 容器和其他内容。
$moduleDirectory = Join-Path $installRootFull "Addons\Moyu.Cdr"

if ($UnregisterCorelDrawAddIn -and -not [string]::IsNullOrWhiteSpace($CorelDrawRegistrationManifestPath)) {
    Assert-NoTargetCorelDrawProcess @(Get-RegistrationVersionsFromManifest $CorelDrawRegistrationManifestPath)
}

$removedCorelAddons = New-Object "System.Collections.Generic.List[string]"
$corelAddonWarnings = New-Object "System.Collections.Generic.List[string]"
if (Test-Path -LiteralPath $manifestPath) {
    # 先读安装清单再删：清插件目录要靠里面的 CorelDrawAddons 记录。
    try {
        $installManifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
        foreach ($entry in @($installManifest.CorelDrawAddons)) {
            Remove-CorelDrawAddon -Entry $entry -Removed $removedCorelAddons -Warnings $corelAddonWarnings
        }
    }
    catch {
        $corelAddonWarnings.Add("读取安装清单失败，未清理宿主插件目录：$($_.Exception.Message)") | Out-Null
    }
}

foreach ($path in @($appDirectory, $manifestPath, $moduleDirectory)) {
    if (Test-Path -LiteralPath $path) {
        Assert-ChildPath $installRootFull $path
        Remove-PathWithRetry $path
    }
}

if ($RemoveConfig -and (Test-Path -LiteralPath $configDirectory)) {
    Assert-ChildPath $installRootFull $configDirectory
    Remove-PathWithRetry $configDirectory
}

if ($RemoveLogs -and (Test-Path -LiteralPath $logDirectory)) {
    Assert-ChildPath $installRootFull $logDirectory
    Remove-PathWithRetry $logDirectory
}

if ($UnregisterCorelDrawAddIn) {
    $registryPaths = @()
    $removedRegistryPaths = New-Object "System.Collections.Generic.List[string]"
    $missingRegistryPaths = New-Object "System.Collections.Generic.List[string]"
    if (-not [string]::IsNullOrWhiteSpace($CorelDrawRegistrationManifestPath)) {
        $registryPaths = @(Get-RegistrationPathsFromManifest $CorelDrawRegistrationManifestPath)
    }
    elseif (-not [string]::IsNullOrWhiteSpace($CorelDrawAddInRegistryPath)) {
        if (-not $AllowDirectRegistryPathForTesting) {
            throw "CorelDrawRegistrationManifestPath is required for registry cleanup. Use -AllowDirectRegistryPathForTesting only for controlled tests."
        }

        $registryPaths = @($CorelDrawAddInRegistryPath)
    }
    else {
        throw "CorelDrawAddInRegistryPath or CorelDrawRegistrationManifestPath is required when UnregisterCorelDrawAddIn is set."
    }

    foreach ($registryPath in $registryPaths) {
        Assert-SafeCorelRegistryPath $registryPath
        if (Test-Path -Path $registryPath) {
            Remove-Item -Path $registryPath -Recurse -Force
            $removedRegistryPaths.Add($registryPath) | Out-Null
        }
        else {
            $missingRegistryPaths.Add($registryPath) | Out-Null
        }
    }
}

Write-Host "Moyu.Cdr uninstall completed." -ForegroundColor Green
Write-Host "InstallRoot: $installRootFull"
Write-Host "ConfigRemoved: $RemoveConfig"
Write-Host "LogsRemoved: $RemoveLogs"
if ($removedCorelAddons.Count -gt 0) {
    Write-Host "RemovedCorelAddons:"
    foreach ($path in $removedCorelAddons.ToArray()) {
        Write-Host "  - $path"
    }
}

if ($corelAddonWarnings.Count -gt 0) {
    Write-Host "CorelAddonWarnings:" -ForegroundColor Yellow
    foreach ($warning in $corelAddonWarnings.ToArray()) {
        Write-Host "  - $warning" -ForegroundColor Yellow
    }
}
if ($UnregisterCorelDrawAddIn) {
    Write-Host "UnregisteredPaths:"
    foreach ($path in $removedRegistryPaths.ToArray()) {
        Write-Host "  - $path"
    }

    if ($missingRegistryPaths.Count -gt 0) {
        Write-Host "MissingRegistryPaths:"
        foreach ($path in $missingRegistryPaths.ToArray()) {
            Write-Host "  - $path"
        }
    }
}
