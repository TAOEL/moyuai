param(
  [switch]$IncludeVerify,
  [switch]$IncludeAdmin
)

$ErrorActionPreference = "Stop"
$root = Resolve-Path (Join-Path $PSScriptRoot "..\..")
$pidFile = Join-Path $root "artifacts\run\pids.json"
if (-not (Test-Path -LiteralPath $pidFile)) {
  Write-Host "[skip] 没有 PID 记录：$pidFile"
  exit 0
}
$state = Get-Content -LiteralPath $pidFile -Raw | ConvertFrom-Json

function Stop-One([string]$name, [int]$processId) {
  if (-not $processId) { return }
  $proc = Get-CimInstance Win32_Process -Filter "ProcessId=$processId" -ErrorAction SilentlyContinue
  if (-not $proc) {
    Write-Host "[skip] $name pid=$processId 已不存在"
    return
  }
  $cmd = [string]$proc.CommandLine
  # 只停本脚本启动的已知命令行，避免 PID 复用误杀其它进程
  if ($cmd -notmatch "dist/main.js|next start|start-web-verify-instance|vite|npm run dev") {
    Write-Host "[skip] $name pid=$processId 命令行不匹配，拒绝停止：$cmd"
    return
  }
  # /T 连带子进程（node/npx 常由 cmd 包裹）；/F 强制结束，避免脚本自己等自己
  & taskkill.exe /PID $processId /T /F | Out-Null
  Write-Host "[stop] $name pid=$processId"
}

Stop-One "server" $state.server.pid
Stop-One "web" $state.web.pid
if ($IncludeVerify) { Stop-One "verify" $state.verify.pid }
if ($IncludeAdmin) { Stop-One "admin" $state.admin.pid }

# 清空记录，避免下次误用旧 PID
"{}" | Set-Content -LiteralPath $pidFile -Encoding utf8
Write-Host "[ok] 已停止记录中的进程（未记录的服务不会被动）"
