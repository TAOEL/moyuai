# 用 Tabbit 原生 page.screenshot 生成页面 PNG
# 为什么优先 Tabbit：它的 CLI 直接跑 Playwright，screenshot 返回真实 PNG artifact，
# 不受 ego lite 隐藏/后台 Space 的 CDP 截图超时影响；ego 仍由 Capture-Page.ps1 做兜底。
param(
    [Parameter(Mandatory = $true)]
    [string]$Url,

    [Parameter(Mandatory = $true)]
    [string]$OutputPath,

    [string]$TaskName = "tabbit screenshot",

    [switch]$FullPage,

    [string]$WaitSelector,

    [switch]$ClearInputs,

    [int]$WaitMs = 500,

    [int]$TimeoutMs = 30000,

    [string]$TabbitCliPath
)

$ErrorActionPreference = 'Stop'

$resolvedOutput = [IO.Path]::GetFullPath($OutputPath)
if ([IO.Path]::GetExtension($resolvedOutput).ToLowerInvariant() -ne '.png') {
    throw "OutputPath 必须是 .png 文件: $resolvedOutput"
}
$outputDir = [IO.Path]::GetDirectoryName($resolvedOutput)
if (-not (Test-Path -LiteralPath $outputDir)) {
    New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
}

$tempDir = Join-Path $env:TEMP ("tabbit-capture-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempDir -Force | Out-Null
$taskScript = Join-Path $tempDir 'capture.js'

$urlJson = ConvertTo-Json -InputObject $Url -Compress
$waitSelectorJson = if ([string]::IsNullOrWhiteSpace($WaitSelector)) { 'null' } else { ConvertTo-Json -InputObject $WaitSelector -Compress }
$fullPageJson = if ($FullPage) { 'true' } else { 'false' }
$waitMs = [Math]::Max(0, $WaitMs)

$waitSelectorLine = if ($waitSelectorJson -ne 'null') {
    "await page.waitForSelector($waitSelectorJson, { state: 'visible', timeout: 10000 });"
}
else {
    ''
}

$clearInputsBlock = if ($ClearInputs) {
    @'
await page.evaluate(() => {
  const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set;
  for (const input of document.querySelectorAll('input')) {
    const type = (input.getAttribute('type') || 'text').toLowerCase();
    if (['text', 'password', 'email', 'tel', 'url', 'search', 'number'].includes(type)) {
      setter.call(input, '');
      input.dispatchEvent(new Event('input', { bubbles: true }));
      input.dispatchEvent(new Event('change', { bubbles: true }));
    }
  }
});
'@
}
else {
    ''
}

$taskScriptText = @"
await page.goto($urlJson, { waitUntil: 'load', timeout: 20000 });
$waitSelectorLine
$clearInputsBlock
await page.waitForTimeout($waitMs);
const info = await page.evaluate(() => ({
  title: document.title,
  url: location.href,
  width: window.innerWidth,
  height: window.innerHeight,
  dpr: window.devicePixelRatio,
}));
const screenshot = await page.screenshot({ fullPage: $fullPageJson });
return { info, screenshot };
"@

[IO.File]::WriteAllText($taskScript, $taskScriptText, [Text.UTF8Encoding]::new($false))

$actualTaskName = "$TaskName-" + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 6)

try {
    $jsonText = & (Join-Path $PSScriptRoot 'Invoke-TabbitBrowser.ps1') `
        -ScriptPath $taskScript `
        -TaskName $actualTaskName `
        -TimeoutMs $TimeoutMs `
        -Finish -Discard `
        -TabbitCliPath $TabbitCliPath

    if ($null -eq $jsonText -or [string]::IsNullOrWhiteSpace(($jsonText -join "`n"))) {
        throw 'Tabbit 没有返回截图结果。'
    }

    $data = ($jsonText -join "`n") | ConvertFrom-Json
    if ($data.status -ne 'succeeded') {
        throw "Tabbit 截图未成功，status=$($data.status)。"
    }

    $value = $data.result.value
    $screenshot = $value.screenshot
    $info = $value.info
    if (-not $screenshot) {
        throw 'Tabbit 返回的结果里没有 screenshot。'
    }
    if ($FullPage -and $screenshot.capturedFullPage -ne $true) {
        throw '请求了全页截图，但 Tabbit 返回 capturedFullPage=false。'
    }

    $sourcePath = $screenshot.path
    if (-not $sourcePath) { $sourcePath = $data.result.nextAction.path }
    if (-not $sourcePath -or -not (Test-Path -LiteralPath $sourcePath)) {
        throw "Tabbit 截图文件不存在: $sourcePath"
    }

    Copy-Item -LiteralPath $sourcePath -Destination $resolvedOutput -Force
    $item = Get-Item -LiteralPath $resolvedOutput
    $sha256 = (Get-FileHash -LiteralPath $resolvedOutput -Algorithm SHA256).Hash

    [pscustomobject]@{
        Engine = 'tabbit-native'
        TaskName = $actualTaskName
        Url = $info.url
        Title = $info.title
        Width = $info.width
        Height = $info.height
        FullPage = [bool]$screenshot.capturedFullPage
        Bytes = $item.Length
        Path = $item.FullName
        Sha256 = $sha256
    }
}
finally {
    # 只清理本次创建的临时脚本，不碰用户已有文件；不使用递归强制删除。
    if (Test-Path -LiteralPath $taskScript) {
        Remove-Item -LiteralPath $taskScript -ErrorAction SilentlyContinue
    }
    if (Test-Path -LiteralPath $tempDir) {
        Remove-Item -LiteralPath $tempDir -ErrorAction SilentlyContinue
    }
}
