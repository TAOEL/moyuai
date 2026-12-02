param(
    # 2026-12-02 目录迁移后指向新路径（M-005：src/Moyu.AdobeCep → clients/adobe-cep）
    [string]$SourcePath = (Join-Path $PSScriptRoot '..\clients\adobe-cep'),
    [string]$OutputRoot = (Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))) 'artifacts\releases'),
    [string]$BundleVersion = '0.1.0',
    # 面板要连的服务端地址。默认本机回环；出正式部署包时传 https 地址即可，不再改源码。
    [string]$ApiBaseUrl = 'http://127.0.0.1:3000',
    # 面板上报给服务端的版本号。留空时跟随 BundleVersion，保证 manifest / zip 名 / 上报版本三者一致。
    [string]$AppVersion = ''
)

if (-not $AppVersion) { $AppVersion = $BundleVersion }

$ErrorActionPreference = 'Stop'

function Write-Step([string]$Message) {
    Write-Output "[cep-release] $Message"
}

if (-not (Test-Path -LiteralPath $SourcePath)) {
    throw "Source path not found: $SourcePath"
}

$stagingRoot = Join-Path ([IO.Path]::GetTempPath()) ('ds-cep-release-' + [Guid]::NewGuid().ToString('N'))
$bundleDir = Join-Path $stagingRoot 'com.moyu.cep'
New-Item -ItemType Directory -Path $bundleDir -Force | Out-Null

# 只复制对外需要的内容；diag.js 属取证工具，单独排除，避免误打包。
$items = @('CSXS', 'js', 'jsx', 'keys', 'index.html', 'styles.css')
foreach ($item in $items) {
    $source = Join-Path $SourcePath $item
    if (-not (Test-Path -LiteralPath $source)) {
        throw "Missing source item: $source"
    }
    Copy-Item -LiteralPath $source -Destination $bundleDir -Recurse -Force
}
$diagPath = Join-Path $bundleDir 'js\diag.js'
if (Test-Path -LiteralPath $diagPath) {
    Remove-Item -LiteralPath $diagPath -Force
    Write-Step 'removed js/diag.js'
} else {
    # 源码里没有 diag.js 时不该报错；但 js 目录本身必须在，否则说明复制没生效。
    if (-not (Test-Path -LiteralPath (Join-Path $bundleDir 'js\app.js'))) {
        throw "staging js copy failed: $bundleDir\js\app.js missing"
    }
    Write-Step 'js/diag.js not present in source (already clean)'
}

# 0) JSX 的取证段（DS_DIAG_*/DS_READ_TEXT，会读写用户数据目录）整段剥离：
#    正式包不需要任何文件读写能力，留着就是多余攻击面。
$jsxPath = Join-Path $bundleDir 'jsx\MoyuBridge.jsx'
$jsx = [System.IO.File]::ReadAllText($jsxPath, [System.Text.Encoding]::UTF8)
$jsx = [regex]::Replace($jsx, '(?s)\s*// DEV-TOOLS-BEGIN.*?// DEV-TOOLS-END', '')
[System.IO.File]::WriteAllText($jsxPath, $jsx, (New-Object System.Text.UTF8Encoding($false)))
if ($jsx -match 'File\(' -or $jsx -match 'Socket') { throw 'release JSX still has File/Socket access' }
if ($jsx -match 'DEV-TOOLS-BEGIN') { throw 'release JSX dev-tools marker still present' }
Write-Step 'jsx: dev-tools region stripped'

# 1) 关掉取证形态：devBootstrap 自动登录 + selftest 自动三步都读这个开关。
$productModePath = Join-Path $bundleDir 'js\product-mode.js'
$productMode = @'
/*
 * 运行形态开关：true = 正式包形态（关闭 devBootstrap 自动登录与 selftest 自动三步）。
 * 该文件由 scripts/Build-AdobeCepRelease.ps1 生成，请勿手改打包产物。
 */
window.__DS_PRODUCT_MODE = true;
'@
[System.IO.File]::WriteAllText($productModePath, $productMode, (New-Object System.Text.UTF8Encoding($false)))
Write-Step '__DS_PRODUCT_MODE=true'

# 1b) 按发布环境写运行时配置：地址与上报版本都从这里来，源码不写死业务地址。
$runtimeConfigPath = Join-Path $bundleDir 'js\runtime-config.js'
$runtimeConfig = @"
/*
 * 运行时配置：服务端地址与上报版本。本文件由 scripts/Build-AdobeCepRelease.ps1 生成，请勿手改打包产物。
 */
window.__DS_CLOUD_BASE_URL = "$($ApiBaseUrl.TrimEnd('/'))";
window.__DS_APP_VERSION = "$AppVersion";
"@
[System.IO.File]::WriteAllText($runtimeConfigPath, $runtimeConfig, (New-Object System.Text.UTF8Encoding($false)))
Write-Step ("runtime-config: baseUrl={0} appVersion={1}" -f $ApiBaseUrl.TrimEnd('/'), $AppVersion)

# 2) index.html 去掉 diag.js 引用（文件已删，留着会 404 并污染控制台）。
$indexPath = Join-Path $bundleDir 'index.html'
$indexHtml = [System.IO.File]::ReadAllText($indexPath, [System.Text.Encoding]::UTF8)
$indexHtml = [regex]::Replace($indexHtml, '\s*<script src="js/diag\.js"></script>', '')
[System.IO.File]::WriteAllText($indexPath, $indexHtml, (New-Object System.Text.UTF8Encoding($false)))
if ($indexHtml -match 'js/diag\.js') { throw 'index.html still references js/diag.js' }
Write-Step 'index.html: diag.js reference removed'

# 3) manifest 移除 CEFCommandLine：--enable-nodejs / --mixed-context 只为取证落盘，正式包不得携带。
$manifestPath = Join-Path $bundleDir 'CSXS\manifest.xml'
$manifestText = [System.IO.File]::ReadAllText($manifestPath, [System.Text.Encoding]::UTF8)
# 开发期注释（"仅 PoC/开发期…正式包必须移除"）不该出现在对外包里，先删注释再解析。
$manifestText = [regex]::Replace($manifestText, '\s*<!--[^>]*(PoC|开发期)[^>]*-->', '')
[xml]$manifest = $manifestText
$execution = $manifest.ExtensionManifest.ExecutionEnvironment
if ($execution.CEFCommandLine) {
    [void]$execution.RemoveChild($execution.CEFCommandLine)
    Write-Step 'manifest: CEFCommandLine removed'
} else {
    Write-Step 'manifest: CEFCommandLine already absent'
}
$manifest.ExtensionManifest.SetAttribute('ExtensionBundleVersion', $BundleVersion)
$manifest.ExtensionManifest.GetElementsByTagName('Extension')[0].SetAttribute('Version', $BundleVersion)
$settings = New-Object System.Xml.XmlWriterSettings
$settings.Indent = $true
$settings.Encoding = New-Object System.Text.UTF8Encoding($false)
$writer = [System.Xml.XmlWriter]::Create($manifestPath, $settings)
$manifest.Save($writer)
$writer.Dispose()

# 4) 打包前硬校验：任何一项残留都直接失败，不产出"看着像正式包"的东西。
[xml]$check = [System.IO.File]::ReadAllText($manifestPath, [System.Text.Encoding]::UTF8)
if ($check.ExtensionManifest.ExecutionEnvironment.CEFCommandLine) { throw 'manifest still has CEFCommandLine' }
if (Test-Path -LiteralPath (Join-Path $bundleDir 'js\diag.js')) { throw 'js/diag.js still present' }
if ((Get-Content -LiteralPath $productModePath -Raw -Encoding UTF8) -notmatch '__DS_PRODUCT_MODE = true') { throw 'product mode not enabled in package' }
# 版本口径硬约束：manifest、zip 名、面板上报必须同源，否则服务端按版本统计会错乱。
if ($AppVersion -ne $BundleVersion) { throw "version mismatch: AppVersion=$AppVersion BundleVersion=$BundleVersion" }
if (-not (Test-Path -LiteralPath $runtimeConfigPath)) { throw 'js/runtime-config.js missing in package' }
$runtimeText = Get-Content -LiteralPath $runtimeConfigPath -Raw -Encoding UTF8
if ($runtimeText -notmatch [regex]::Escape('window.__DS_CLOUD_BASE_URL = "' + $ApiBaseUrl.TrimEnd('/') + '";')) { throw 'runtime-config base url not written as requested' }
if ($runtimeText -notmatch [regex]::Escape('window.__DS_APP_VERSION = "' + $AppVersion + '";')) { throw 'runtime-config app version not written as requested' }
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
& node (Join-Path $repoRoot 'contracts\test-adobe-cep-release.mjs') $bundleDir $ApiBaseUrl
if ($LASTEXITCODE -ne 0) { throw 'release package contract checks failed' }
Write-Step 'release checks PASS'

if (-not (Test-Path -LiteralPath $OutputRoot)) {
    New-Item -ItemType Directory -Path $OutputRoot -Force | Out-Null
}
$zipPath = Join-Path $OutputRoot ("Moyu-CEP-{0}.zip" -f $BundleVersion)
if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
# 关键：includeBaseDirectory=$false。用 Compress-Archive 打包 bundleDir 会把
# "com.moyu.cep" 当成一层目录写进 zip，解压到扩展目录后就多套一层，
# CEP 找不到 CSXS/manifest.xml，面板直接不加载（已真实踩过）。zip 内必须是
# CSXS/、js/、index.html 这些文件的根级路径。
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($bundleDir, $zipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)

# 打包后回读 zip 条目，确认根级路径正确（这是上次面板不加载的根因，必须机器校验）。
$zipCheck = [System.IO.Compression.ZipFile]::OpenRead($zipPath)
$entryNames = $zipCheck.Entries | ForEach-Object { $_.FullName }
$zipCheck.Dispose()
if ($entryNames -match '^com\.designstudio\.cep/') { throw 'zip has an extra com.moyu.cep top-level folder' }
foreach ($required in @('index.html', 'CSXS/manifest.xml', 'js/app.js', 'jsx/MoyuBridge.jsx')) {
    if ($entryNames -notcontains $required) { throw "zip missing root entry: $required" }
}
Write-Step ("zip entries: {0}" -f $entryNames.Count)
$hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash
Set-Content -LiteralPath "$zipPath.sha256" -Value ("{0}  {1}" -f $hash.ToLower(), (Split-Path -Leaf $zipPath)) -Encoding UTF8

Write-Step ("zip: {0}" -f $zipPath)
Write-Step ("sha256: {0}" -f $hash.ToLower())
Write-Step ("size: {0} bytes" -f (Get-Item -LiteralPath $zipPath).Length)
Write-Step 'done'
