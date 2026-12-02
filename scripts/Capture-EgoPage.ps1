# 用 printToPDF + Ghostscript 生成页面图片
# 为什么这样做：ego lite 0.6.3.17 在 Windows 下，当 agent Space 窗口隐藏/后台化时，
# Page.captureScreenshot 会一直等到 15 秒超时；printToPDF 不受这个窗口状态影响。
# 这不是像素级交互截图，但能把当前视口的静态画面稳定落成 PNG，适合后台验收和留证。
param(
    [Parameter(Mandatory = $true)]
    [string]$Url,

    [Parameter(Mandatory = $true)]
    [string]$OutputPath,

    [string]$TaskName = "ego screenshot",

    [switch]$ClearInputs,

    [string]$GhostscriptPath
)

$ErrorActionPreference = 'Stop'

$resolvedOutput = [IO.Path]::GetFullPath($OutputPath)
$outputDir = [IO.Path]::GetDirectoryName($resolvedOutput)
if (-not (Test-Path -LiteralPath $outputDir)) {
    New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
}

if (-not $GhostscriptPath) {
    $ghostscriptRoot = 'C:\Program Files\gs'
    $versions = Get-ChildItem -LiteralPath $ghostscriptRoot -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '^gs\d' } |
        Sort-Object Name -Descending
    if (-not $versions) {
        throw '没有找到 Ghostscript。请用 -GhostscriptPath 指定 gswin64c.exe。'
    }
    $GhostscriptPath = Join-Path $versions[0].FullName 'bin\gswin64c.exe'
}
if (-not (Test-Path -LiteralPath $GhostscriptPath)) {
    throw "Ghostscript 不存在: $GhostscriptPath"
}

$tempDir = Join-Path $env:TEMP ("ego-capture-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempDir -Force | Out-Null
$pdfPath = Join-Path $tempDir 'page.pdf'
$taskScript = Join-Path $tempDir 'capture.mjs'

# 用 JSON 字符串字面量注入脚本，避免 URL/任务名里的引号破坏 JS，也避免 Windows 反斜杠被当作转义。
$taskNameJson = ConvertTo-Json -InputObject $TaskName -Compress
$urlJson = ConvertTo-Json -InputObject $Url -Compress
$pdfPathJson = ConvertTo-Json -InputObject ($pdfPath.Replace('\', '/')) -Compress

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
const task = await taskSpace($taskNameJson);
const page = task.page('p1');
await page.goto($urlJson, { timeout: 30000, waitUntil: 'load' });
await page.waitForTimeout(500);
$clearInputsBlock
const info = await page.info();
const widthIn = info.w / 96;
const heightIn = info.h / 96;
const result = await page.cdp('Page.printToPDF', {
  printBackground: true,
  paperWidth: widthIn,
  paperHeight: heightIn,
  marginTop: 0,
  marginBottom: 0,
  marginLeft: 0,
  marginRight: 0,
  preferCSSPageSize: false,
}, { timeout: 20000 });
if (!result?.data) throw new Error('printToPDF 没有返回数据');
const fs = await import('node:fs/promises');
await fs.writeFile($pdfPathJson, Buffer.from(result.data, 'base64'));
await task.finish({ keep: [] });
"@

[IO.File]::WriteAllText($taskScript, $taskScriptText, [Text.UTF8Encoding]::new($false))

try {
    & (Join-Path $PSScriptRoot 'Invoke-EgoBrowser.ps1') -ScriptPath $taskScript -Quiet | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "ego-browser 任务失败，退出码 $LASTEXITCODE" }

    if (-not (Test-Path -LiteralPath $pdfPath)) { throw "PDF 未生成: $pdfPath" }

    $args = @(
        '-dSAFER',
        '-dBATCH',
        '-dNOPAUSE',
        '-sDEVICE=png16m',
        '-r96',
        '-dTextAlphaBits=4',
        '-dGraphicsAlphaBits=4',
        '-dFirstPage=1',
        '-dLastPage=1',
        "-sOutputFile=$resolvedOutput",
        $pdfPath
    )
    $gsOutput = & $GhostscriptPath @args 2>&1 | Out-String
    $gsExit = $LASTEXITCODE
    if ($gsExit -ne 0) { throw "Ghostscript 转 PNG 失败，退出码 $gsExit`n$gsOutput" }
    if (-not (Test-Path -LiteralPath $resolvedOutput)) { throw "PNG 未生成: $resolvedOutput" }

    Get-Item -LiteralPath $resolvedOutput | Select-Object FullName, Length
}
finally {
    # 只清理本次创建的临时文件，不碰用户已有文件；不使用递归强制删除。
    foreach ($file in @($pdfPath, $taskScript)) {
        if (Test-Path -LiteralPath $file) {
            Remove-Item -LiteralPath $file -ErrorAction SilentlyContinue
        }
    }
    if (Test-Path -LiteralPath $tempDir) {
        Remove-Item -LiteralPath $tempDir -ErrorAction SilentlyContinue
    }
}
