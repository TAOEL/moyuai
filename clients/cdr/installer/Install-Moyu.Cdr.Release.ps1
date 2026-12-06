[CmdletBinding()]
param(
    # 解压后的发布包根目录（内含 App\）。双击 install.cmd 时默认就是脚本所在目录。
    [string]$PackageRoot,
    # 安装根目录。默认 %LOCALAPPDATA%\Moyu.Cdr，与 EXE 安装器默认值一致。
    [string]$InstallRoot,
    # 覆盖已有安装。不给时，检测到旧版本会直接拒绝，避免误覆盖。
    [switch]$Force,
    # 安装前检查 CorelDRAW 是否在运行。仅测试场景才允许跳过。
    [switch]$SkipProcessCheck,
    # 保留几份历史备份（默认 1 份）。备份用于本次安装失败回滚，以及下次升级的兜底。
    [int]$KeepBackups = 1,
    # 仅用于测试回滚：在"新版本已就位、清单还没写"的位置强制失败。
    [switch]$TestFailAfterSwap,
    # T4-09：CorelDRAW 只从 Programs64\Addons\<名字>\ 加载插件，装到
    # %LOCALAPPDATA% 的 App 不会被宿主看到。这里指定要部署的 CorelDRAW
    # Programs64 目录；不指定时自动探测本机所有已安装版本。
    [string[]]$CorelProgramsDirectories,
    # 只装 App、不动 CorelDRAW 安装目录（排查问题或非 Windows 环境用）。
    [switch]$SkipCorelAddonDeploy
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

# 退出码约定：0 成功 / 2 发布包不完整 / 3 CorelDRAW 正在运行 / 4 权限不足 / 1 其他失败
$script:ExitOk = 0
$script:ExitPackageInvalid = 2
$script:ExitCorelRunning = 3
$script:ExitPermission = 4
$script:ExitFailed = 1

function Write-Step {
    param([string]$Message)
    Write-Host "[Moyu.Cdr] $Message"
}

function Write-FailLine {
    param([string]$Message)
    Write-Host "[Moyu.Cdr] 失败：$Message" -ForegroundColor Red
}

function Assert-ChildPath {
    param(
        [string]$Root,
        [string]$Path
    )

    # 所有会被删除/改名的路径都必须落在 InstallRoot 之内，防止参数写错波及用户其他目录。
    $rootFull = [System.IO.Path]::GetFullPath($Root).TrimEnd('\') + '\'
    $pathFull = [System.IO.Path]::GetFullPath($Path).TrimEnd('\') + '\'

    if (-not $pathFull.StartsWith($rootFull, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to modify path outside install root: $Path"
    }
}

function Get-DefaultInstallRoot {
    $localAppData = [Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData)
    return Join-Path $localAppData "Moyu.Cdr"
}

function New-DefaultConfig {
    # 与 Install-Moyu.Cdr.ps1 保持完全一致：两条安装路线写出的配置必须能被同一个 Host 读取。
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
        # 配置坏了就备份后重建，不直接删用户文件。
        $backupPath = $Path + ".bad." + (Get-Date).ToUniversalTime().ToString("yyyyMMddHHmmss")
        Copy-Item -LiteralPath $Path -Destination $backupPath -Force
        New-DefaultConfig | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $Path -Encoding UTF8
    }
}

function Assert-NoCorelDrawProcess {
    # 覆盖安装最怕文件被占用：CorelDRAW 运行时会锁住已加载的插件 DLL，
    # 一旦锁住，改名/替换都会失败，所以这里提前中止并让用户自己关闭。
    $running = @(Get-Process CorelDRW -ErrorAction SilentlyContinue | ForEach-Object {
        $path = ""
        try { $path = [string]$_.Path } catch { $path = "路径不可读" }
        "PID $($_.Id) / $path"
    })

    if ($running.Count -gt 0) {
        throw "CORELDRAW_RUNNING: $($running -join '; ')"
    }
}

function Expand-SafeZip {
    param(
        [string]$ZipPath,
        [string]$Destination
    )

    Add-Type -AssemblyName System.IO.Compression.FileSystem

    $zipFull = [System.IO.Path]::GetFullPath($ZipPath)
    $destFull = [System.IO.Path]::GetFullPath($Destination)
    New-Item -ItemType Directory -Force -Path $destFull | Out-Null

    $archive = [System.IO.Compression.ZipFile]::OpenRead($zipFull)
    try {
        if ($archive.Entries.Count -eq 0) {
            throw "ZIP_EMPTY: 压缩包内没有任何文件"
        }
        if ($archive.Entries.Count -gt 20000) {
            throw "ZIP_TOO_MANY_ENTRIES: 压缩包文件数超过上限"
        }

        $totalLength = [long]0
        foreach ($entry in $archive.Entries) {
            $relative = $entry.FullName.Replace('\', '/')
            # 目录条目（以 / 结尾）跳过路径检查，只处理真实文件。
            if ([string]::IsNullOrEmpty($entry.Name)) { continue }

            # 绝对路径、..\ 上跳、盘符注入都是典型 zip-slip，一律拒绝。
            if ($relative.StartsWith("/") -or $relative.Contains("../") -or $relative.Contains(":/") -or $relative.Length -gt 512) {
                throw "ZIP_UNSAFE_PATH: 压缩包包含越界路径 $relative"
            }

            $totalLength += $entry.Length
            if ($totalLength -gt 4GB) {
                throw "ZIP_TOO_LARGE: 解压总大小超过 4GB"
            }

            $target = [System.IO.Path]::GetFullPath((Join-Path $destFull $relative))
            if (-not $target.StartsWith($destFull.TrimEnd('\') + '\', [System.StringComparison]::OrdinalIgnoreCase)) {
                throw "ZIP_ESCAPES_DESTINATION: 压缩包条目逃出了目标目录 $relative"
            }

            $parent = Split-Path -Parent $target
            if (-not [string]::IsNullOrWhiteSpace($parent)) {
                New-Item -ItemType Directory -Force -Path $parent | Out-Null
            }

            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $target, $true)
        }
    }
    finally {
        $archive.Dispose()
    }
}

function Test-RequiredPackageFiles {
    param([string]$AppSource)

    # 这三个文件是"装完能跑"的最低要求；缺任何一个都算发布包损坏，不做半套安装。
    $required = @(
        "Moyu.Cdr.Host.dll",
        "Moyu.Cdr.AddonShell.dll",
        "WebUI\index.html"
    )

    $missing = @()
    foreach ($item in $required) {
        $path = Join-Path $AppSource $item
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
            $missing += $item
            continue
        }
        if ((Get-Item -LiteralPath $path).Length -le 0) {
            $missing += "$item（大小为 0）"
        }
    }

    return $missing
}

function Copy-ModuleTrustContent {
    param(
        [string]$PackageRootFull,
        [string]$InstallRootFull
    )

    # 首装模块必须落到 ModuleLayout 约定的位置：Addons\Moyu.Cdr\bootstrap\module。
    # 信任材料落到 InstallRoot\Trust，keyring-cache.json 也随包预置，避免首次启动
    # 因为没有离线缓存直接失败。只复制公钥/签名文件，发现 PRIVATE KEY 立即中止。
    $bootstrapSource = Join-Path $PackageRootFull "Payload\module"
    $trustSource = Join-Path $PackageRootFull "Trust"
    if (-not (Test-Path -LiteralPath $bootstrapSource -PathType Container) -and
        -not (Test-Path -LiteralPath $trustSource -PathType Container)) {
        Write-Step "发布包不含首装模块/信任材料，跳过（兼容旧包）。"
        return
    }

    if (Test-Path -LiteralPath $bootstrapSource -PathType Container) {
        foreach ($required in @("module.manifest.json", "package.zip")) {
            if (-not (Test-Path -LiteralPath (Join-Path $bootstrapSource $required) -PathType Leaf)) {
                throw "PACKAGE_INCOMPLETE: 首装模块缺少 $required"
            }
        }
        $bootstrapTarget = Join-Path (Join-Path $InstallRootFull "Addons\Moyu.Cdr") "bootstrap\module"
        New-Item -ItemType Directory -Force -Path $bootstrapTarget | Out-Null
        foreach ($required in @("module.manifest.json", "package.zip")) {
            Copy-Item -LiteralPath (Join-Path $bootstrapSource $required) -Destination (Join-Path $bootstrapTarget $required) -Force
        }
        Write-Step "已部署首装模块：$bootstrapTarget"
    }

    if (Test-Path -LiteralPath $trustSource -PathType Container) {
        $trustTarget = Join-Path $InstallRootFull "Trust"
        New-Item -ItemType Directory -Force -Path $trustTarget | Out-Null
        foreach ($trustFile in @("keyring.json", "keyring-cache.json", "root-keys.json")) {
            $source = Join-Path $trustSource $trustFile
            if (-not (Test-Path -LiteralPath $source -PathType Leaf)) {
                throw "PACKAGE_INCOMPLETE: 信任目录缺少 $trustFile"
            }
            $text = Get-Content -LiteralPath $source -Raw -Encoding UTF8
            if ($text -match "PRIVATE KEY") {
                throw "PACKAGE_INVALID: 信任文件包含私钥材料 $trustFile"
            }
            Copy-Item -LiteralPath $source -Destination (Join-Path $trustTarget $trustFile) -Force
        }
        Write-Step "已部署信任材料：$trustTarget"
    }
}

function Copy-SideContent {
    param(
        [string]$PackageRootFull,
        [string]$InstallRootFull
    )

    # App 之外的内容（卸载脚本、工具、文档）不属于热路径，直接覆盖复制即可；
    # 删除动作只允许发生在 InstallRoot 内部，且这里没有删除动作。
    $pairs = @(
        @{ Name = "installer"; Target = (Join-Path $InstallRootFull "installer") },
        @{ Name = "tools"; Target = (Join-Path $InstallRootFull "tools") },
        @{ Name = "docs"; Target = (Join-Path $InstallRootFull "docs") }
    )

    foreach ($pair in $pairs) {
        $source = Join-Path $PackageRootFull $pair.Name
        if (-not (Test-Path -LiteralPath $source -PathType Container)) { continue }

        New-Item -ItemType Directory -Force -Path $pair.Target | Out-Null
        # LiteralPath 不展开通配符，这里必须逐项复制。
        Get-ChildItem -LiteralPath $source -Force | ForEach-Object {
            Copy-Item -LiteralPath $_.FullName -Destination $pair.Target -Recurse -Force
        }
    }

    foreach ($file in @("README.md", "VERSION", "CHANGELOG.md", "PRD.md")) {
        $source = Join-Path $PackageRootFull $file
        if (Test-Path -LiteralPath $source -PathType Leaf) {
            Copy-Item -LiteralPath $source -Destination (Join-Path $InstallRootFull $file) -Force
        }
    }
}

function Get-DefaultCorelProgramsDirectories {
    # 只认 "CorelDRAW Graphics Suite\<数字>\Programs64"，且目录里真有 CorelDRW.exe。
    # 这样不会把 Corel 其它产品（Painter 等）误当宿主，也不会碰用户没装的版本。
    $results = New-Object "System.Collections.Generic.List[string]"
    $roots = @(
        (Join-Path ([Environment]::GetFolderPath("ProgramFiles")) "Corel\CorelDRAW Graphics Suite")
    )
    $programFilesX86 = [Environment]::GetFolderPath("ProgramFilesX86")
    if (-not [string]::IsNullOrWhiteSpace($programFilesX86)) {
        $roots += (Join-Path $programFilesX86 "Corel\CorelDRAW Graphics Suite")
    }

    foreach ($root in $roots) {
        if ([string]::IsNullOrWhiteSpace($root) -or -not (Test-Path -LiteralPath $root)) { continue }
        Get-ChildItem -LiteralPath $root -Directory -ErrorAction SilentlyContinue | Sort-Object Name | ForEach-Object {
            if ($_.Name -notmatch '^\d+$') { return }
            $programs = Join-Path $_.FullName "Programs64"
            if (Test-Path -LiteralPath (Join-Path $programs "CorelDRW.exe")) {
                $results.Add($programs) | Out-Null
            }
        }
    }

    return @($results)
}

function Test-CorelVersionRunning {
    param([string]$ProgramsDirectory)

    # 逐个版本判断，而不是"有 CDR 在跑就全跳过"：升级 26 时用户开着 27 不应阻止安装。
    $prefix = [System.IO.Path]::GetFullPath($ProgramsDirectory).TrimEnd('\') + '\'
    $running = @(Get-Process CorelDRW -ErrorAction SilentlyContinue | Where-Object {
        $path = ""
        try { $path = [string]$_.Path } catch { $path = "" }
        if ([string]::IsNullOrWhiteSpace($path)) { return $false }
        [System.IO.Path]::GetFullPath($path).StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)
    })
    return ($running.Count -gt 0)
}

function New-CorelAddonUiFiles {
    param([string]$AddonName)

    # 两块 XSLT 是 CorelDRAW 识别插件入口的唯一方式：AppUI 声明 wpfhost 条目，
    # UserUI 把它挂到标准工具栏末尾。GUID 必须与客户端 AddonShell 里的图标项一致。
    $itemGuid = "733cfe74-d453-42b8-8d35-cd85c9a2a3c1"
    $legacyToolbarGuid = "9ed84d98-2f9a-48cd-a3f4-c12772e2c424"
    $standardToolbarGuid = "c2b44f69-6dec-444e-a37e-5dbf7ff43dae"
    $hostedType = "Addons\$AddonName\Moyu.Cdr.AddonShell.dll,Moyu.Cdr.AddonShell.Addons.AddonEntry"

    $appUi = @"
<?xml version="1.0" encoding="UTF-8" ?>
<xsl:stylesheet version="1.0"
                xmlns:xsl="http://www.w3.org/1999/XSL/Transform"
                xmlns:frmwrk="Corel Framework Data">
  <xsl:output method="xml" encoding="UTF-8" indent="yes"/>
  <frmwrk:uiconfig>
    <frmwrk:applicationInfo userConfiguration="true" />
  </frmwrk:uiconfig>
  <xsl:template match="node()|@*">
    <xsl:copy>
      <xsl:apply-templates select="node()|@*"/>
    </xsl:copy>
  </xsl:template>
  <xsl:template match="uiConfig/items">
    <xsl:copy>
      <xsl:apply-templates select="node()|@*"/>
      <itemData guid="$itemGuid"
                type="wpfhost"
                hostedType="$hostedType"
                enable="true">
      </itemData>
    </xsl:copy>
  </xsl:template>
  <xsl:template match="uiConfig/commandBars/commandBarData[@guid='$standardToolbarGuid']/toolbar[not(item[@guidRef='$itemGuid'])]">
    <xsl:copy>
      <xsl:apply-templates select="@*|node()"/>
      <item guidRef="$itemGuid"/>
    </xsl:copy>
  </xsl:template>
  <xsl:template match="uiConfig/commandBars/commandBarData[@guid='$legacyToolbarGuid']"/>
  <xsl:template match="uiConfig/containers//toolbar[@guidRef='$legacyToolbarGuid']"/>
</xsl:stylesheet>
"@
    $userUi = @"
<?xml version="1.0" encoding="UTF-8" ?>
<xsl:stylesheet version="1.0"
                xmlns:xsl="http://www.w3.org/1999/XSL/Transform"
                xmlns:frmwrk="Corel Framework Data"
                exclude-result-prefixes="frmwrk">
  <xsl:output method="xml" encoding="UTF-8" indent="yes"/>
  <frmwrk:uiconfig>
    <frmwrk:compositeNode xPath="/uiConfig/commandBars/commandBarData[@guid='$standardToolbarGuid']"/>
    <frmwrk:compositeNode xPath="/uiConfig/commandBars/commandBarData[@guid='$legacyToolbarGuid']"/>
  </frmwrk:uiconfig>
  <xsl:template match="node()|@*">
    <xsl:copy>
      <xsl:apply-templates select="node()|@*"/>
    </xsl:copy>
  </xsl:template>
  <xsl:template match="uiConfig/commandBars/commandBarData[@guid='$standardToolbarGuid']/toolbar[not(item[@guidRef='$itemGuid'])]">
    <xsl:copy>
      <xsl:apply-templates select="@*|node()"/>
      <item guidRef="$itemGuid"/>
    </xsl:copy>
  </xsl:template>
  <xsl:template match="uiConfig/commandBars/commandBarData[@guid='$legacyToolbarGuid']"/>
  <xsl:template match="uiConfig/containers//toolbar[@guidRef='$legacyToolbarGuid']"/>
</xsl:stylesheet>
"@

    return [ordered]@{
        AppUi = $appUi
        UserUi = $userUi
        HostedType = $hostedType
        StandardToolbarGuid = $standardToolbarGuid
        LegacyToolbarGuid = $legacyToolbarGuid
    }
}

function Deploy-CorelDrawAddon {
    param(
        [string]$ProgramsDirectory,
        [string]$AppSource,
        [string]$AddonName = "Moyu.Cdr"
    )

    $programsFull = [System.IO.Path]::GetFullPath($ProgramsDirectory)
    $addonsRoot = Join-Path $programsFull "Addons"
    if (-not (Test-Path -LiteralPath $addonsRoot -PathType Container)) {
        throw "COREL_ADDONS_MISSING: 找不到 CorelDRAW 的 Addons 目录：$addonsRoot"
    }

    $target = Join-Path $addonsRoot $AddonName
    $backup = $null

    # 备份必须放在 Addons 之外。CorelDRAW 会把 Addons 下任何带 CorelDrw.addon
    # 标记的目录都当插件加载，备份留在里面就会出现“新旧两套同时加载”。
    if (Test-Path -LiteralPath $target) {
        $stamp = (Get-Date).ToUniversalTime().ToString("yyyyMMddHHmmss")
        $backup = Join-Path $programsFull ("Moyu.Cdr.backup-" + $stamp)
        [System.IO.Directory]::Move($target, $backup)
    }

    try {
        New-Item -ItemType Directory -Force -Path $target | Out-Null
        Get-ChildItem -LiteralPath $AppSource -Force | ForEach-Object {
            Copy-Item -LiteralPath $_.FullName -Destination $target -Recurse -Force
        }

        $ui = New-CorelAddonUiFiles -AddonName $AddonName
        $ui.AppUi | Set-Content -LiteralPath (Join-Path $target "AppUI.xslt") -Encoding UTF8
        $ui.UserUi | Set-Content -LiteralPath (Join-Path $target "UserUI.xslt") -Encoding UTF8
        # 0 字节标记文件是 CorelDRAW 判断"这个目录是插件"的依据。
        New-Item -ItemType File -Force -Path (Join-Path $target "CorelDrw.addon") | Out-Null

        $addonManifest = [ordered]@{
            Product = "Moyu.Cdr"
            InstalledAt = (Get-Date).ToString("o")
            CorelProgramsDirectory = $programsFull
            AddonsRoot = $addonsRoot
            AddonName = $AddonName
            TargetDirectory = $target
            SourcePath = $AppSource
            HostedType = $ui.HostedType
            ToolbarMount = "StandardToolbarEnd"
            StandardToolbarGuid = $ui.StandardToolbarGuid
            LegacyToolbarGuid = $ui.LegacyToolbarGuid
            Marker = "CorelDrw.addon"
            AutoLoadEnabled = $true
            DeployedBy = "Moyu.Cdr installer (release-script)"
        }
        $addonManifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $target "moyu-cdr-addon-install-manifest.json") -Encoding UTF8
    }
    catch {
        # 半成品必须清掉并把旧版本搬回来，否则宿主里会留下一个打不开的插件。
        if (Test-Path -LiteralPath $target) {
            Remove-Item -LiteralPath $target -Recurse -Force -ErrorAction SilentlyContinue
        }
        if ($backup -and (Test-Path -LiteralPath $backup)) {
            [System.IO.Directory]::Move($backup, $target)
            $backup = $null
        }
        throw
    }

    return [pscustomobject]@{
        ProgramsDirectory = $programsFull
        TargetDirectory = $target
        BackupDirectory = $(if ($backup) { $backup } else { "" })
        Status = "DEPLOYED"
    }
}

# ---------------- 主流程 ----------------

if ([string]::IsNullOrWhiteSpace($PackageRoot)) {
    $PackageRoot = $PSScriptRoot
}

$tempExtractRoot = $null
$stagingRoot = $null
$appBackupPath = $null
$appDeployed = $false
$appBackedUp = $false
$exitCode = $script:ExitOk
# 已部署到 CorelDRAW 宿主目录的插件记录，失败回滚时要逐个清掉并恢复旧版本。
$script:deployedCorelAddons = @()

try {
    $packageFull = [System.IO.Path]::GetFullPath($PackageRoot)
    if (-not (Test-Path -LiteralPath $packageFull)) {
        throw "PACKAGE_NOT_FOUND: 找不到发布包目录 $packageFull"
    }

    # 允许直接把 zip 拖给脚本：先解压到临时目录再走同一套逻辑。
    if ((Get-Item -LiteralPath $packageFull).PSIsContainer -eq $false) {
        if ([System.IO.Path]::GetExtension($packageFull) -ne ".zip") {
            throw "PACKAGE_INVALID: 只支持解压目录或 .zip 发布包"
        }

        $tempExtractRoot = Join-Path $env:TEMP ("moyu-cdr-zip-" + [Guid]::NewGuid().ToString("N"))
        Write-Step "正在解压发布包..."
        Expand-SafeZip -ZipPath $packageFull -Destination $tempExtractRoot
        $packageFull = $tempExtractRoot
    }

    $appSource = Join-Path $packageFull "App"
    if (-not (Test-Path -LiteralPath $appSource -PathType Container)) {
        $exitCode = $script:ExitPackageInvalid
        throw "PACKAGE_INCOMPLETE: 发布包缺少 App 目录"
    }

    $missing = @(Test-RequiredPackageFiles $appSource)
    if ($missing.Count -gt 0) {
        $exitCode = $script:ExitPackageInvalid
        throw "PACKAGE_INCOMPLETE: 关键文件缺失或为空 -> $($missing -join ', ')"
    }

    if ([string]::IsNullOrWhiteSpace($InstallRoot)) {
        $InstallRoot = Get-DefaultInstallRoot
    }
    $installRootFull = [System.IO.Path]::GetFullPath($InstallRoot)

    Write-Step "安装根目录：$installRootFull"
    Write-Step "发布包目录：$packageFull"

    if (-not $SkipProcessCheck) {
        try {
            Assert-NoCorelDrawProcess
        }
        catch {
            $exitCode = $script:ExitCorelRunning
            throw
        }
    }
    else {
        Write-Step "已跳过 CorelDRAW 进程检查（仅测试用）。"
    }

    $appDirectory = Join-Path $installRootFull "App"
    $addonsDirectory = Join-Path $installRootFull "Addons"
    $moduleDirectory = Join-Path $addonsDirectory "Moyu.Cdr"
    $trustDirectory = Join-Path $installRootFull "Trust"
    $configDirectory = Join-Path $installRootFull "Config"
    $logDirectory = Join-Path $installRootFull "Logs"
    $configPath = Join-Path $configDirectory "config.json"
    $manifestPath = Join-Path $installRootFull "install-manifest.json"
    $backupRoot = Join-Path $installRootFull ".backup"

    New-Item -ItemType Directory -Force -Path $installRootFull, $addonsDirectory, $moduleDirectory, $trustDirectory, $configDirectory, $logDirectory | Out-Null

    if (Test-Path -LiteralPath $appDirectory) {
        if (-not $Force) {
            $exitCode = $script:ExitFailed
            throw "APP_EXISTS: 已存在安装目录 $appDirectory；覆盖安装请使用 -Force"
        }
    }

    # 1) 先把新版本完整复制到 staging，任何复制失败都还没碰到旧版本。
    $stagingRoot = Join-Path $installRootFull (".staging-" + [Guid]::NewGuid().ToString("N"))
    $stagingApp = Join-Path $stagingRoot "App"
    New-Item -ItemType Directory -Force -Path $stagingApp | Out-Null

    Write-Step "正在准备新版本文件（staging）..."
    Get-ChildItem -LiteralPath $appSource -Force | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $stagingApp -Recurse -Force
    }

    $stagedMissing = @(Test-RequiredPackageFiles $stagingApp)
    if ($stagedMissing.Count -gt 0) {
        throw "STAGING_INCOMPLETE: 复制后关键文件缺失 -> $($stagedMissing -join ', ')"
    }

    # 2) 非 App 内容先落盘：失败也不影响旧版本，因为它们不覆盖 App。
    Copy-SideContent -PackageRootFull $packageFull -InstallRootFull $installRootFull
    Copy-ModuleTrustContent -PackageRootFull $packageFull -InstallRootFull $installRootFull
    Initialize-Config -Path $configPath

    # 3) 旧版本改名成备份（同盘 rename，秒级、可回滚），再让 staging 顶上。
    if (Test-Path -LiteralPath $appDirectory) {
        Assert-ChildPath $installRootFull $appDirectory
        $backupStamp = (Get-Date).ToUniversalTime().ToString("yyyyMMddHHmmss")
        $backupDirectory = Join-Path $backupRoot $backupStamp
        New-Item -ItemType Directory -Force -Path $backupDirectory | Out-Null
        $appBackupPath = Join-Path $backupDirectory "App"

        Write-Step "正在备份现有版本到 $appBackupPath ..."
        [System.IO.Directory]::Move($appDirectory, $appBackupPath)
        $appBackedUp = $true
    }

    Write-Step "正在替换为新版本..."
    [System.IO.Directory]::Move($stagingApp, $appDirectory)
    $appDeployed = $true

    # 3.5) 部署宿主插件目录。CorelDRAW 只从 Programs64\Addons\<名字>\ 加载插件，
    # 只把 DLL 装进 App 目录宿主是看不到的——这一步才是"装完菜单里真有入口"的关键。
    $corelAddonResults = @()
    if (-not $SkipCorelAddonDeploy) {
        $corelTargets = if ($CorelProgramsDirectories) { @($CorelProgramsDirectories) } else { @(Get-DefaultCorelProgramsDirectories) }
        if ($corelTargets.Count -eq 0) {
            Write-Step "未检测到已安装的 CorelDRAW，跳过宿主插件部署（App 已安装，但宿主看不到入口）。"
        }
        foreach ($corelTarget in $corelTargets) {
            if (Test-CorelVersionRunning $corelTarget) {
                Write-Step "跳过 $corelTarget：该版本 CorelDRAW 正在运行，关闭后重跑安装即可。"
                $corelAddonResults += [pscustomobject]@{
                    ProgramsDirectory = [System.IO.Path]::GetFullPath($corelTarget)
                    TargetDirectory = (Join-Path (Join-Path $corelTarget "Addons") "Moyu.Cdr")
                    BackupDirectory = ""
                    Status = "SKIPPED_CORELDRAW_RUNNING"
                }
                continue
            }

            $deployedAddon = Deploy-CorelDrawAddon -ProgramsDirectory $corelTarget -AppSource $appDirectory
            $corelAddonResults += $deployedAddon
            $script:deployedCorelAddons += $deployedAddon
            Write-Step "已部署宿主插件：$($deployedAddon.TargetDirectory)"
        }
    }
    else {
        Write-Step "已跳过宿主插件部署（-SkipCorelAddonDeploy）。"
    }

    if ($TestFailAfterSwap) {
        throw "TEST_INJECTED_FAILURE: 回滚测试注入（新版本已就位、清单未写）"
    }

    # 4) 写安装清单：字段与旧脚本保持一致，卸载脚本靠它找目录。
    $installManifest = [ordered]@{
        Product = "Moyu.Cdr"
        InstalledAt = (Get-Date).ToString("o")
        SourcePath = $packageFull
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
        RegisterCorelDrawAddIn = $false
        CorelDrawAddInRegistryPath = ""
        CorelDrawRegistrationManifestPath = ""
        AllowDirectRegistryPathForTesting = $false
        PackageFormat = "zip"
        InstallMode = "release-script"
        BackupDirectory = $(if ($appBackupPath) { $appBackupPath } else { "" })
        # 卸载脚本靠这一节找到并清理 Programs64 下的插件目录。
        CorelDrawAddons = @($corelAddonResults)
        CorelDrawAddonDeployedCount = @($corelAddonResults | Where-Object { $_.Status -eq "DEPLOYED" }).Count
    }
    $installManifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifestPath -Encoding UTF8

    # 5) 装完再查一遍关键文件：只有真的到位的文件才算安装成功。
    $finalMissing = @(Test-RequiredPackageFiles $appDirectory)
    if ($finalMissing.Count -gt 0) {
        throw "POST_CHECK_FAILED: 安装后关键文件缺失 -> $($finalMissing -join ', ')"
    }

    # 6) 清理 staging，并只保留最近 N 份备份。
    if ($stagingRoot -and (Test-Path -LiteralPath $stagingRoot)) {
        Assert-ChildPath $installRootFull $stagingRoot
        Remove-Item -LiteralPath $stagingRoot -Recurse -Force
    }

    if (Test-Path -LiteralPath $backupRoot) {
        $backups = @(Get-ChildItem -LiteralPath $backupRoot -Directory | Sort-Object Name -Descending)
        if ($backups.Count -gt [Math]::Max(0, $KeepBackups)) {
            $backups | Select-Object -Skip ([Math]::Max(0, $KeepBackups)) | ForEach-Object {
                Assert-ChildPath $installRootFull $_.FullName
                Remove-Item -LiteralPath $_.FullName -Recurse -Force
            }
        }
    }

    Write-Host ""
    Write-Host "[Moyu.Cdr] 安装完成。" -ForegroundColor Green
    Write-Host "  安装目录：$installRootFull"
    Write-Host "  主程序：  $(Join-Path $appDirectory 'Moyu.Cdr.Host.dll')"
    Write-Host "  插件入口：$(Join-Path $appDirectory 'Moyu.Cdr.AddonShell.dll')"
    if ($appBackupPath) {
        Write-Host "  旧版本备份：$appBackupPath"
    }
    $deployedCorel = @($corelAddonResults | Where-Object { $_.Status -eq "DEPLOYED" })
    foreach ($addon in $deployedCorel) {
        Write-Host "  已注册宿主：$($addon.TargetDirectory)"
    }
    if (-not $SkipCorelAddonDeploy -and $deployedCorel.Count -eq 0) {
        Write-Host "  未注册宿主插件：没有可用 CorelDRAW，或有版本正在运行被跳过。" -ForegroundColor Yellow
    }
    Write-Host ""
    Write-Host "提示：当前版本未做数字签名，Windows 可能提示未知发布者，属预期现象。" -ForegroundColor Yellow
    $exitCode = $script:ExitOk
}
catch {
    $message = $_.Exception.Message

    if ($_.Exception -is [System.UnauthorizedAccessException] -or $message -match "Access to the path|拒绝访问|not have sufficient permission") {
        $exitCode = $script:ExitPermission
    }
    elseif ($exitCode -eq $script:ExitOk) {
        $exitCode = $script:ExitFailed
    }

    Write-FailLine $message

    # 回滚：把半成品挪走，再把备份原样搬回 App。绝不留在"既没新版本也没旧版本"的状态。
    try {
        # 先撤掉已部署到 CorelDRAW 的插件：App 都要回滚了，插件留着只会指向错误内容。
        foreach ($addon in @($script:deployedCorelAddons)) {
            if (-not $addon) { continue }
            if ($addon.TargetDirectory -and (Test-Path -LiteralPath $addon.TargetDirectory)) {
                Remove-Item -LiteralPath $addon.TargetDirectory -Recurse -Force -ErrorAction SilentlyContinue
            }
            if ($addon.BackupDirectory -and (Test-Path -LiteralPath $addon.BackupDirectory)) {
                [System.IO.Directory]::Move($addon.BackupDirectory, $addon.TargetDirectory)
                Write-Step "已恢复 CorelDRAW 插件旧版本：$($addon.TargetDirectory)"
            }
        }

        if ($appDeployed -and (Test-Path -LiteralPath $appDirectory)) {
            $failedRoot = Join-Path $installRootFull (".failed-" + (Get-Date).ToUniversalTime().ToString("yyyyMMddHHmmss"))
            New-Item -ItemType Directory -Force -Path $failedRoot | Out-Null
            Assert-ChildPath $installRootFull $appDirectory
            [System.IO.Directory]::Move($appDirectory, (Join-Path $failedRoot "App"))
            Write-Step "已将未完成的安装移到 $failedRoot 便于排查。"
        }

        if ($appBackedUp -and $appBackupPath -and (Test-Path -LiteralPath $appBackupPath)) {
            if (-not (Test-Path -LiteralPath (Join-Path $installRootFull "App"))) {
                [System.IO.Directory]::Move($appBackupPath, (Join-Path $installRootFull "App"))
                Write-Step "已恢复安装前的版本。"
            }
        }

        if ($stagingRoot -and (Test-Path -LiteralPath $stagingRoot)) {
            Assert-ChildPath $installRootFull $stagingRoot
            Remove-Item -LiteralPath $stagingRoot -Recurse -Force
        }
    }
    catch {
        Write-FailLine "回滚过程中再次出错：$($_.Exception.Message)"
    }

    if ($exitCode -eq $script:ExitCorelRunning) {
        Write-Host "请先完全退出 CorelDRAW（包含后台进程），然后重新运行安装。" -ForegroundColor Yellow
    }
    Write-Host "安装未完成，当前版本保持可回滚状态。" -ForegroundColor Yellow
}
finally {
    if ($tempExtractRoot -and (Test-Path -LiteralPath $tempExtractRoot)) {
        Remove-Item -LiteralPath $tempExtractRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}

exit $exitCode
