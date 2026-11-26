param(
  [int]$ServerPort = 3000,
  [int]$WebPort = 3001,
  [int]$VerifyPort = 3002,
  [int]$AdminPort = 5173,
  [switch]$SkipBuild,
  [switch]$WithVerify,
  [switch]$WithAdmin
)

$ErrorActionPreference = "Stop"
$root = Resolve-Path (Join-Path $PSScriptRoot "..\..")
$runDir = Join-Path $root "artifacts\run"
$logDir = Join-Path $root "artifacts\logs"
New-Item -ItemType Directory -Force -Path $runDir, $logDir | Out-Null
$pidFile = Join-Path $runDir "pids.json"
$state = [ordered]@{}

# 管理端 dev 地址是 localhost:<AdminPort>，而 server/.env 的 ADMIN_BFF_ORIGIN 是 127.0.0.1:3000。
# 两者不一致会让管理端 step-up 被 Origin 校验拒绝（Admin request origin is missing or not allowed）。
# 仅在启动管理端时注入前端实际 Origin；不启动管理端时不改 server 的同源部署口径。
if ($WithAdmin) {
  $env:ADMIN_BFF_ORIGIN = "http://localhost:$AdminPort"
}

function Test-PortListening([int]$port) {
  return [bool](Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue)
}

function Read-State {
  if (Test-Path -LiteralPath $pidFile) {
    try { return Get-Content -LiteralPath $pidFile -Raw | ConvertFrom-Json } catch { return @{} }
  }
  return @{}
}

function Save-State($value) {
  $value | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $pidFile -Encoding utf8
}

function Start-Logged([string]$name, [string]$workingDirectory, [string]$commandLine) {
  $stdout = Join-Path $logDir "$name.out.log"
  $stderr = Join-Path $logDir "$name.err.log"
  $process = Start-Process -FilePath "cmd.exe" -ArgumentList "/d", "/s", "/c", $commandLine `
    -WorkingDirectory $workingDirectory -RedirectStandardOutput $stdout -RedirectStandardError $stderr `
    -WindowStyle Hidden -PassThru
  return $process
}

$existing = Read-State
$existingProps = @($existing.PSObject.Properties | ForEach-Object { $_.Name })
foreach ($key in $existingProps) {
  if ($key) { $state[$key] = $existing.$key }
}

# 1) server 3000
if (Test-PortListening $ServerPort) {
  Write-Host "[skip] server $ServerPort 已在监听"
  if ($WithAdmin) {
    Write-Host "[warn] 3000 已运行，ADMIN_BFF_ORIGIN 不会热更新；若管理端 step-up 报 Origin，先 Stop-MoyuStack 再启动"
  }
} else {
  if (-not $SkipBuild) {
    Write-Host "[build] server"
    Push-Location (Join-Path $root "server")
    try { npm run build 2>&1 | Out-Host; if ($LASTEXITCODE -ne 0) { throw "server build failed" } } finally { Pop-Location }
  }
  $env:PORT = "$ServerPort"
  $env:WEB_BFF_ORIGIN = "http://127.0.0.1:$WebPort"
  $proc = Start-Logged "server-$ServerPort" (Join-Path $root "server") "node dist/main.js"
  $state["server"] = @{ pid = $proc.Id; port = $ServerPort; startedAt = (Get-Date).ToString("o") }
  Write-Host "[start] server $ServerPort pid=$($proc.Id)"
}

# 2) user-web 3001（必须在 build 与 start 时都注入 API_PROXY_TARGET）
if (Test-PortListening $WebPort) {
  Write-Host "[skip] user-web $WebPort 已在监听"
} else {
  $env:API_PROXY_TARGET = "http://127.0.0.1:$ServerPort"
  if (-not $SkipBuild) {
    Write-Host "[build] user-web (API_PROXY_TARGET=$($env:API_PROXY_TARGET))"
    Push-Location (Join-Path $root "user-web")
    try { npm run build 2>&1 | Out-Host; if ($LASTEXITCODE -ne 0) { throw "user-web build failed" } } finally { Pop-Location }
  }
  $proc = Start-Logged "user-web-$WebPort" (Join-Path $root "user-web") "npx next start -p $WebPort"
  $state["web"] = @{ pid = $proc.Id; port = $WebPort; startedAt = (Get-Date).ToString("o") }
  Write-Host "[start] user-web $WebPort pid=$($proc.Id)"
}

# 3) 可选：测试库验证实例 3002
if ($WithVerify) {
  if (Test-PortListening $VerifyPort) {
    Write-Host "[skip] verify $VerifyPort 已在监听"
  } else {
    $env:WEB_BFF_ORIGIN = "http://127.0.0.1:$WebPort"
    $env:ADMIN_BFF_ORIGIN = "http://localhost:$AdminPort"
    $env:PORT = "$VerifyPort"
    $proc = Start-Logged "verify-$VerifyPort" (Join-Path $root "server") "node scripts/start-web-verify-instance.mjs $VerifyPort http://127.0.0.1:$WebPort http://localhost:$AdminPort"
    $state["verify"] = @{ pid = $proc.Id; port = $VerifyPort; startedAt = (Get-Date).ToString("o") }
    Write-Host "[start] verify $VerifyPort pid=$($proc.Id)"
  }
}

# 4) 可选：admin-web Vite dev 5173
if ($WithAdmin) {
  if (Test-PortListening $AdminPort) {
    Write-Host "[skip] admin-web $AdminPort 已在监听"
  } else {
    $env:ADMIN_API_TARGET = "http://127.0.0.1:$ServerPort"
    $proc = Start-Logged "admin-web-$AdminPort" (Join-Path $root "admin-web") "npm run dev -- --port $AdminPort"
    $state["admin"] = @{ pid = $proc.Id; port = $AdminPort; startedAt = (Get-Date).ToString("o") }
    Write-Host "[start] admin-web $AdminPort pid=$($proc.Id)"
  }
}

Save-State $state
Write-Host "[ok] PID 记录：$pidFile"
Write-Host "[next] 健康检查：pwsh scripts/dev/Test-MoyuStack.ps1 -ServerPort $ServerPort -WebPort $WebPort -VerifyPort $VerifyPort -AdminPort $AdminPort"

