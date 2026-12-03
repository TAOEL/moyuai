# 用途：用本地验收会话批量采集「需要登录」的账户中心页面截图。
# 为什么单独一个脚本：账户区有服务端门禁，普通截图只能拿到登录页；
# 这里先把验收账号的 moyu_web_at / moyu_web_rt 注入 ego 测试浏览器，再逐页 printToPDF。
#
# 参数：
#   -SessionFile   会话 JSON（含 cookies 数组），默认 $env:TEMP\moyu-ui-session\session.json
#   -OutDir        PNG 输出目录（必填，会自动创建）
#   -Prefix        文件名前缀，默认 account；改前/改后可用 before-/after- 区分
#   -BaseUrl       默认 http://localhost:3001
#   -Routes        要采集的路由，默认账户中心 9 个页面
#   -GhostscriptPath 可选，默认自动找 C:\Program Files\gs 下最新版本
#
# 输出：OutDir\<Prefix>-<页面名>.png（内容第 1 页）以及 -p2/-p3（发生分页时的后续页）。
# 注意：printToPDF 偶尔把正文放到第 2 页（register 页就出现过），所以保留全部分页，不丢证据。
param(
    [string]$SessionFile = (Join-Path $env:TEMP 'moyu-ui-session\session.json'),
    [Parameter(Mandatory = $true)][string]$OutDir,
    [string]$Prefix = 'account',
    [string]$BaseUrl = 'http://localhost:3001',
    [string[]]$Routes = @(
        '/account', '/account/orders', '/account/subscriptions', '/account/credits',
        '/account/devices', '/account/profile', '/account/security', '/account/sessions', '/account/support'
    ),
    [string]$GhostscriptPath
)

$ErrorActionPreference = 'Stop'
# 命令行用 -Routes "/account,/account/orders" 传逗号串：pwsh 之间传数组会被拆成位置参数。
$Routes = $Routes | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ }
if (-not (Test-Path -LiteralPath $SessionFile)) { throw "会话文件不存在: $SessionFile（先注册验收账号并保存 cookie）" }
$resolvedOut = [IO.Path]::GetFullPath($OutDir)
New-Item -ItemType Directory -Path $resolvedOut -Force | Out-Null

if (-not $GhostscriptPath) {
    $versions = Get-ChildItem -LiteralPath 'C:\Program Files\gs' -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '^gs\d' } | Sort-Object Name -Descending
    if (-not $versions) { throw '没有找到 Ghostscript，请用 -GhostscriptPath 指定 gswin64c.exe' }
    $GhostscriptPath = Join-Path $versions[0].FullName 'bin\gswin64c.exe'
}

$tempDir = Join-Path $env:TEMP ("account-capture-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempDir -Force | Out-Null
$taskScript = Join-Path $tempDir 'capture.mjs'

# 路由表用 JSON 注入，避免中文/引号拼接问题；文件名只取路由最后一段，概览用 overview。
$shots = $Routes | ForEach-Object {
    $name = ($_ -split '/')[-1]
    if ($_ -eq '/account') { $name = 'overview' }
    # 根路由最后一段是空字符串，直接当文件名会得到 "final--1.png" 这种看不懂的名字
    if ([string]::IsNullOrWhiteSpace($name)) { $name = 'home' }
    @{ url = ($BaseUrl + $_); name = $name }
}
$shotsJson = ConvertTo-Json -InputObject $shots -Compress
$sessionJson = (Resolve-Path -LiteralPath $SessionFile).Path.Replace('\', '/')
$tempJson = $tempDir.Replace('\', '/')

$taskScriptText = @"
import fs from 'node:fs/promises';
const session = JSON.parse(await fs.readFile('$sessionJson', 'utf8'));
// PowerShell 序列化单个路由时会输出对象而不是数组，这里统一成数组，避免单页采集报 not iterable。
const rawShots = $shotsJson;
const shots = Array.isArray(rawShots) ? rawShots : [rawShots];
const task = await taskSpace('moyu account capture');
const page = task.page('p1');
await page.cdp('Network.enable');
for (const c of session.cookies) {
  await page.cdp('Network.setCookie', { name: c.name, value: c.value, url: c.url, httpOnly: true, secure: false });
}
for (const shot of shots) {
  await page.goto(shot.url, { timeout: 30000, waitUntil: 'load' });
  await page.waitForTimeout(3000);
  const info = await page.info();
  const result = await page.cdp('Page.printToPDF', {
    printBackground: true, paperWidth: info.w / 96, paperHeight: info.h / 96,
    marginTop: 0, marginBottom: 0, marginLeft: 0, marginRight: 0, preferCSSPageSize: false,
  }, { timeout: 20000 });
  if (!result?.data) throw new Error('printToPDF 无数据: ' + shot.name);
  await fs.writeFile('$tempJson/' + shot.name + '.pdf', Buffer.from(result.data, 'base64'));
  const text = await page.evaluate(() => document.body.innerText.slice(0, 120));
  console.log('SNAP', shot.name, JSON.stringify(text));
}
await task.finish({ keep: [] });
"@
[IO.File]::WriteAllText($taskScript, $taskScriptText, [Text.UTF8Encoding]::new($false))

try {
    & (Join-Path $PSScriptRoot 'Invoke-EgoBrowser.ps1') -ScriptPath $taskScript
    if ($LASTEXITCODE -ne 0) { throw "ego-browser 任务失败，退出码 $LASTEXITCODE" }

    foreach ($shot in $shots) {
        $pdf = Join-Path $tempDir ($shot.name + '.pdf')
        if (-not (Test-Path -LiteralPath $pdf)) { throw "PDF 未生成: $pdf" }
        $target = Join-Path $resolvedOut ("{0}-{1}-%d.png" -f $Prefix, $shot.name)
        & $GhostscriptPath -dSAFER -dBATCH -dNOPAUSE -sDEVICE=png16m -r96 -dTextAlphaBits=4 `
            -dGraphicsAlphaBits=4 "-sOutputFile=$target" $pdf 2>&1 | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Ghostscript 转 PNG 失败: $($shot.name)" }
    }
    Get-ChildItem -LiteralPath $resolvedOut -Filter "$Prefix-*.png" | Select-Object Name, Length
}
finally {
    # 只清理本次生成的临时 PDF 与脚本，不碰用户文件
    if (Test-Path -LiteralPath $tempDir) {
        Get-ChildItem -LiteralPath $tempDir -File | ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force -ErrorAction SilentlyContinue }
        Remove-Item -LiteralPath $tempDir -Force -ErrorAction SilentlyContinue
    }
}
