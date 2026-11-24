# 运行 ego-browser 任务脚本
# 为什么需要这层封装：PowerShell 5.1 会破坏 -e 里的双引号和中文；官方要求把多行逻辑写进 .mjs 文件，
# 再用一行 -e 入口加载。这个脚本负责把本地路径转成 file:// URI，避免路径空格导致加载失败。
param(
    [Parameter(Mandatory = $true)]
    [string]$ScriptPath,

    [switch]$Quiet
)

$ErrorActionPreference = 'Stop'

if (-not (Get-Command ego-browser -ErrorAction SilentlyContinue)) {
    throw 'ego-browser CLI 不在 PATH。请先打开 ego lite 完成 onboarding，再重开终端。'
}

$resolved = (Resolve-Path -LiteralPath $ScriptPath -ErrorAction Stop).Path
if ([IO.Path]::GetExtension($resolved) -notin @('.mjs', '.js')) {
    throw "只接受 .mjs 或 .js 任务脚本: $resolved"
}

# .NET Uri 会把 Windows 路径里的空格、中文和反斜杠正确转成 file:/// URI。
$scriptUri = ([System.Uri]::new($resolved)).AbsoluteUri
$entry = "await import('$scriptUri')"

if ($Quiet) {
    & ego-browser nodejs -e $entry > $null
}
else {
    & ego-browser nodejs -e $entry
}
exit $LASTEXITCODE
