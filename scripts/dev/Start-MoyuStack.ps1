param(
  [int]$ServerPort = 3000,
  [int]$WebPort = 3001,
  [int]$VerifyPort = 3002,
  [int]$AdminPort = 5173,
  [switch]$SkipBuild,
  [switch]$WithVerify,
  [switch]$WithAdmin,
  [switch]$SkipHealthCheck,
  [int]$HealthWaitSeconds = 30,
  [string]$Root,
  [string]$PidsFile,
  [switch]$Harness,
  [string]$HarnessKey = "harness",
  [int]$HarnessPort = 0,
  [string]$HarnessWorkingDirectory,
  [string]$HarnessCommand,
  [int]$HarnessWaitSeconds = 20
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "MoyuProcessOwnership.ps1")

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path

if ($Harness) {
  # 启停共用的入口守卫：先确认记录目录、记录文件和临时写入位置都在测试目录内，
  # 再解析日志/运行目录、创建文件或读取任何 pids。
  $testPath = Resolve-MoyuTestPidsPath -Path $PidsFile -RepoRoot $repoRoot -Mode "Start -Harness" -Key $HarnessKey -Port $HarnessPort
  $pidFile = $testPath.PidsFile
  $recordDir = $testPath.RecordDirectory
}

if ($Harness) {
  # 测试模式的日志和运行文件跟随测试记录目录，不能因为漏传 -Root 落回仓根日常目录。
  $root = $recordDir
  $runDir = $testPath.RunDirectory
  $logDir = $testPath.LogDirectory
  New-Item -ItemType Directory -Force -Path $root, $runDir, $logDir | Out-Null
} else {
  if ([string]::IsNullOrWhiteSpace($Root)) {
    $root = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
  } else {
    $root = (Resolve-Path -LiteralPath $Root).Path
  }
  $runDir = Join-Path $root "artifacts\run"
  $logDir = Join-Path $root "artifacts\logs"
  New-Item -ItemType Directory -Force -Path $runDir, $logDir | Out-Null
  if ([string]::IsNullOrWhiteSpace($PidsFile)) {
    $pidFile = Join-Path $runDir "pids.json"
  } else {
    $pidFile = [System.IO.Path]::GetFullPath($PidsFile)
    New-Item -ItemType Directory -Force -Path ([System.IO.Path]::GetDirectoryName($pidFile)) | Out-Null
  }
}

# 管理端 dev 地址是 localhost:<AdminPort>，而 services/cloud/.env 的 ADMIN_BFF_ORIGIN 是 127.0.0.1:3000。
# 两者不一致会让管理端 step-up 被 Origin 校验拒绝（Admin request origin is missing or not allowed）。
# 仅在启动管理端时注入前端实际 Origin；不启动管理端时不改 server 的同源部署口径。
if ($WithAdmin) {
  $env:ADMIN_BFF_ORIGIN = "http://localhost:$AdminPort"
}

function Read-MoyuStateFile {
  if (-not (Test-Path -LiteralPath $pidFile)) {
    return [pscustomobject]@{ Version = 2; Processes = [ordered]@{}; Legacy = $false; Raw = $null }
  }
  try {
    $raw = Get-Content -LiteralPath $pidFile -Raw | ConvertFrom-Json -AsHashtable
  } catch {
    throw "pids.json 解析失败，拒绝继续：$($_.Exception.Message)"
  }
  if ($null -eq $raw -or ($raw -is [System.Collections.IDictionary] -and $raw.Count -eq 0)) {
    return [pscustomobject]@{ Version = 2; Processes = [ordered]@{}; Legacy = $false; Raw = $raw }
  }
  if ($raw -is [System.Collections.IDictionary] -and $raw.Contains("version") -and [int]$raw["version"] -eq 2 -and $raw.Contains("processes") -and $raw["processes"] -is [System.Collections.IDictionary]) {
    return [pscustomobject]@{ Version = 2; Processes = $raw["processes"]; Legacy = $false; Raw = $raw }
  }
  # 旧格式（平铺 server/web/...）没有 wrapper/listener 身份，无法证明所有权，必须保留并拒绝接管。
  return [pscustomobject]@{ Version = 0; Processes = [ordered]@{}; Legacy = $true; Raw = $raw }
}

function Save-MoyuStateFile {
  param([System.Collections.IDictionary]$Processes)
  $document = [ordered]@{
    version   = 2
    processes = $Processes
  }
  $json = $document | ConvertTo-Json -Depth 12
  $tempFile = "$pidFile.tmp"
  Set-Content -LiteralPath $tempFile -Value $json -Encoding utf8
  Move-Item -LiteralPath $tempFile -Destination $pidFile -Force
}

function Get-PortOwnerText {
  param([int]$Port)
  $owner = Get-MoyuPortOwner -Port $Port
  if (-not $owner.Ok) { return "unknown（端口 owner 查询失败：$($owner.Error)）" }
  if ($owner.Pid -eq 0) { return "free" }
  try {
    $proc = Get-MoyuProcessInfo -ProcessId $owner.Pid
  } catch {
    return "pid=$($owner.Pid)（进程信息查询失败）"
  }
  if ($null -eq $proc) { return "pid=$($owner.Pid)（进程已不存在）" }
  return "pid=$($owner.Pid) cmd=$($proc.CommandLine)"
}

function Remove-MoyuFailedLaunch {
  param($WrapperProcess, [string]$OwnershipToken)
  if ($null -eq $WrapperProcess) { return }
  if ([string]$WrapperProcess.CommandLine -notmatch [regex]::Escape($OwnershipToken)) { return }
  & taskkill.exe /PID ([int]$WrapperProcess.ProcessId) /T /F *> $null
}

function Clear-StaleState {
  param([string]$Key, [int]$Port)
  if (-not $processes.Contains($Key)) { return }
  $record = $processes[$Key]
  $recordVersion = Get-MoyuRecordValue -Record $record -Name "version"
  if ($null -eq $record -or $null -eq $recordVersion -or [int]$recordVersion -ne 2) {
    Write-Host "[warn] $Key 存在无法确认归属的旧记录；保留记录，不接管、不删除"
    return
  }

  $owner = Get-MoyuPortOwner -Port $Port
  if (-not $owner.Ok) {
    Write-Host "[warn] $Key 端口 $Port owner 查询失败；保留记录，不接管（$($owner.Error)）"
    return
  }

  $processLookup = { param($processId) Get-MoyuProcessInfo -ProcessId $processId }
  $verdict = Test-MoyuRecordOwnership -Record $record -PortOwner $owner -ProcessLookup $processLookup
  if (($verdict.Reasons -join "；") -match "缺少字段|不是 v2") {
    Write-Host "[warn] $Key 记录结构不完整；保留记录，不接管。原因：$($verdict.Reasons -join '；')"
    return
  }

  if ($owner.Pid -gt 0) {
    if ($verdict.Ok) { return }
    # 只有“记录里的 wrapper/listener 都已经不存在”才允许移除记录；
    # 端口现在被谁占用与记录是否可删除无关，绝不把新进程登记成自己启动的。
    try {
      $wrapper = & $processLookup ([int](Get-MoyuRecordValue -Record $record -Name "wrapperPid"))
      $listener = & $processLookup ([int](Get-MoyuRecordValue -Record $record -Name "listenerPid"))
    } catch {
      Write-Host "[warn] $Key 旧记录进程查询失败；保留记录，不接管（$($_.Exception.Message)）"
      return
    }
    if ($null -eq $wrapper -and $null -eq $listener) {
      Write-Host "[warn] $Key 端口 $Port 已被 PID $($owner.Pid) 占用，旧记录进程已不存在；移除旧记录，不接管该进程"
      $processes.Remove($Key)
      return
    }
    Write-Host "[warn] $Key 记录与端口 $Port owner 不一致；保留记录，不接管。原因：$($verdict.Reasons -join '；')"
    return
  }

  try {
    $wrapper = & $processLookup ([int](Get-MoyuRecordValue -Record $record -Name "wrapperPid"))
    $listener = & $processLookup ([int](Get-MoyuRecordValue -Record $record -Name "listenerPid"))
  } catch {
    Write-Host "[warn] $Key 旧记录进程查询失败；保留记录，不接管（$($_.Exception.Message)）"
    return
  }
  if ($null -eq $wrapper -and $null -eq $listener) {
    Write-Host "[warn] $Key 的旧记录进程已不存在；移除旧记录"
    $processes.Remove($Key)
    return
  }
  Write-Host "[warn] $Key 记录仍指向存活进程但端口 $Port 未监听；保留记录，拒绝覆盖启动"
}

function Start-MoyuRecordedProcess {
  param(
    [string]$Key,
    [int]$Port,
    [string]$WorkingDirectory,
    [string]$CommandLine,
    [int]$WaitSeconds
  )

  $ownershipToken = [guid]::NewGuid().ToString("N")
  $markedCommand = New-MoyuLauncherCommand -OwnershipToken $ownershipToken -WorkingDirectory $WorkingDirectory -CommandLine $CommandLine
  $stdout = Join-Path $logDir "$Key-$Port.out.log"
  $stderr = Join-Path $logDir "$Key-$Port.err.log"
  $process = Start-Process -FilePath "cmd.exe" -ArgumentList "/d", "/s", "/c", $markedCommand `
    -WorkingDirectory $WorkingDirectory -RedirectStandardOutput $stdout -RedirectStandardError $stderr `
    -WindowStyle Hidden -PassThru

  $wrapperInfo = Get-MoyuProcessInfo -ProcessId $process.Id
  if ($null -eq $wrapperInfo) {
    throw "启动 $Key 后无法读取 wrapper 进程信息，拒绝写入所有权记录"
  }

  $deadline = (Get-Date).AddSeconds([Math]::Max(5, $WaitSeconds))
  $owner = $null
  do {
    Start-Sleep -Milliseconds 250
    $owner = Get-MoyuPortOwner -Port $Port
    if (-not $owner.Ok) { break }
    if ($owner.Pid -gt 0) { break }
  } while ((Get-Date) -lt $deadline)

  if ($null -eq $owner -or -not $owner.Ok -or $owner.Pid -eq 0) {
    Remove-MoyuFailedLaunch -WrapperProcess $wrapperInfo -OwnershipToken $ownershipToken
    $reason = if ($null -eq $owner) { "未获得端口状态" } elseif (-not $owner.Ok) { $owner.Error } else { "端口未被监听" }
    throw "启动 $Key 后未确认监听进程（$reason）；已尝试结束本次启动的 wrapper，不写记录"
  }

  $listenerInfo = Get-MoyuProcessInfo -ProcessId $owner.Pid
  if ($null -eq $listenerInfo) {
    Remove-MoyuFailedLaunch -WrapperProcess $wrapperInfo -OwnershipToken $ownershipToken
    throw "端口 $Port 的 owner PID $($owner.Pid) 无法读取进程信息，拒绝登记"
  }

  $record = New-MoyuOwnershipRecord -Key $Key -Port $Port -ProjectPath $WorkingDirectory -Root $root `
    -OwnershipToken $ownershipToken -WrapperProcess $wrapperInfo -ListenerProcess $listenerInfo
  $verdict = Test-MoyuRecordOwnership -Record $record -PortOwner $owner `
    -ProcessLookup { param($processId) Get-MoyuProcessInfo -ProcessId $processId }
  if (-not $verdict.Ok) {
    Remove-MoyuFailedLaunch -WrapperProcess $wrapperInfo -OwnershipToken $ownershipToken
    throw "启动 $Key 后所有权核验失败：$($verdict.Reasons -join '；')"
  }

  return $record
}

$state = Read-MoyuStateFile
if ($state.Legacy -and $state.Raw -and $state.Raw.Count -gt 0) {
  throw "pids.json 是旧格式，无法确认进程所有权；保留原文件，拒绝启动覆盖。请人工确认后迁移或清理。"
}
$processes = $state.Processes

# 隔离验收入口：只启动一个不连数据库的轻量测试服务，使用独立端口和独立 pids 文件。
# 生产默认路径不会进入这里；Harness 仍复用同一套记录写入和所有权核验。
if ($Harness) {
  if ([string]::IsNullOrWhiteSpace($HarnessKey) -or $HarnessKey -notmatch '^[A-Za-z0-9_-]+$') {
    throw "HarnessKey 非法；只允许字母、数字、下划线和短横线"
  }
  if ($HarnessPort -le 0 -or $HarnessPort -gt 65535) { throw "HarnessPort 必须在 1-65535 之间" }
  if ([string]::IsNullOrWhiteSpace($HarnessWorkingDirectory)) { throw "HarnessWorkingDirectory 不能为空" }
  if ([string]::IsNullOrWhiteSpace($HarnessCommand)) { throw "HarnessCommand 不能为空" }
  $harnessWorkDir = (Resolve-Path -LiteralPath $HarnessWorkingDirectory).Path

  Clear-StaleState $HarnessKey $HarnessPort
  Save-MoyuStateFile -Processes $processes

  $owner = Get-MoyuPortOwner -Port $HarnessPort
  if (-not $owner.Ok) { throw "Harness 端口 $HarnessPort 状态查询失败，拒绝启动：$($owner.Error)" }
  if ($owner.Pid -gt 0) {
    throw "Harness 端口 $HarnessPort 已被 PID $($owner.Pid) 占用；不接管、不登记、不启动"
  }
  if ($processes.Contains($HarnessKey)) {
    throw "Harness 记录 $HarnessKey 仍存在且端口空闲；无法确认旧记录归属，拒绝覆盖启动"
  }

  $record = Start-MoyuRecordedProcess -Key $HarnessKey -Port $HarnessPort -WorkingDirectory $harnessWorkDir `
    -CommandLine $HarnessCommand -WaitSeconds $HarnessWaitSeconds
  $processes[$HarnessKey] = $record
  Save-MoyuStateFile -Processes $processes
  Write-Host "[start] $HarnessKey $HarnessPort wrapperPid=$($record['wrapperPid']) listenerPid=$($record['listenerPid'])"
  Write-Host "[ok] Harness PID 记录：$pidFile（version=2，含 wrapper/listener 身份）"
  exit 0
}

# 旧 pids.json 可能记录的是已经退出的进程，或者端口已被别的进程接管。
# 只清理记录，不结束任何进程；Stop-MoyuStack 仍会逐项核验所有权后才会停止。
Clear-StaleState "server" $ServerPort
Clear-StaleState "web" $WebPort
Clear-StaleState "verify" $VerifyPort
Clear-StaleState "admin" $AdminPort
Save-MoyuStateFile -Processes $processes

$targets = @(
  [pscustomobject]@{ Key = "server"; Port = $ServerPort; Enabled = $true },
  [pscustomobject]@{ Key = "web"; Port = $WebPort; Enabled = $true },
  [pscustomobject]@{ Key = "verify"; Port = $VerifyPort; Enabled = [bool]$WithVerify },
  [pscustomobject]@{ Key = "admin"; Port = $AdminPort; Enabled = [bool]$WithAdmin }
)
# 启动前统一预检：端口查询失败、或端口空闲但还留着未确认记录时，直接 fail closed。
foreach ($target in $targets) {
  if (-not $target.Enabled) { continue }
  $owner = Get-MoyuPortOwner -Port $target.Port
  if (-not $owner.Ok) { throw "端口 $($target.Port) 状态查询失败，拒绝启动：$($owner.Error)" }
  if ($owner.Pid -eq 0 -and $processes.Contains($target.Key)) {
    throw "$($target.Key) 端口 $($target.Port) 空闲，但 pids.json 仍有未确认归属的记录；拒绝覆盖启动"
  }
}

# 1) server 3000
$serverOwner = Get-MoyuPortOwner -Port $ServerPort
if ($serverOwner.Pid -gt 0) {
  Write-Host "[skip] server $ServerPort 已在监听（$(Get-PortOwnerText $ServerPort)）"
  if ($WithAdmin) {
    Write-Host "[warn] 3000 已运行，ADMIN_BFF_ORIGIN 不会热更新；若管理端 step-up 报 Origin，先 Stop-MoyuStack 再启动"
  }
} else {
  if (-not $SkipBuild) {
    Write-Host "[build] server"
    Push-Location (Join-Path $root "services\cloud")
    try { npm run build 2>&1 | Out-Host; if ($LASTEXITCODE -ne 0) { throw "server build failed" } } finally { Pop-Location }
  }
  $env:PORT = "$ServerPort"
  $env:WEB_BFF_ORIGIN = "http://127.0.0.1:$WebPort"
  $record = Start-MoyuRecordedProcess -Key "server" -Port $ServerPort -WorkingDirectory (Join-Path $root "services\cloud") `
    -CommandLine "node dist/main.js" -WaitSeconds $HealthWaitSeconds
  $processes["server"] = $record
  Save-MoyuStateFile -Processes $processes
  Write-Host "[start] server $ServerPort wrapperPid=$($record["wrapperPid"]) listenerPid=$($record["listenerPid"])"
}

# 2) user-web 3001（必须在 build 与 start 时都注入 API_PROXY_TARGET）
$webOwner = Get-MoyuPortOwner -Port $WebPort
if ($webOwner.Pid -gt 0) {
  Write-Host "[skip] user-web $WebPort 已在监听（$(Get-PortOwnerText $WebPort)）"
} else {
  $env:API_PROXY_TARGET = "http://127.0.0.1:$ServerPort"
  if (-not $SkipBuild) {
    Write-Host "[build] user-web (API_PROXY_TARGET=$($env:API_PROXY_TARGET))"
    Push-Location (Join-Path $root "apps\user-web")
    try { npm run build 2>&1 | Out-Host; if ($LASTEXITCODE -ne 0) { throw "user-web build failed" } } finally { Pop-Location }
  }
  $record = Start-MoyuRecordedProcess -Key "web" -Port $WebPort -WorkingDirectory (Join-Path $root "apps\user-web") `
    -CommandLine "npx next start -p $WebPort" -WaitSeconds $HealthWaitSeconds
  $processes["web"] = $record
  Save-MoyuStateFile -Processes $processes
  Write-Host "[start] user-web $WebPort wrapperPid=$($record["wrapperPid"]) listenerPid=$($record["listenerPid"])"
}

# 3) 可选：测试库验证实例 3002
if ($WithVerify) {
  $verifyOwner = Get-MoyuPortOwner -Port $VerifyPort
  if ($verifyOwner.Pid -gt 0) {
    Write-Host "[skip] verify $VerifyPort 已在监听（$(Get-PortOwnerText $VerifyPort)）"
  } else {
    $env:WEB_BFF_ORIGIN = "http://127.0.0.1:$WebPort"
    $env:ADMIN_BFF_ORIGIN = "http://localhost:$AdminPort"
    $env:PORT = "$VerifyPort"
    $record = Start-MoyuRecordedProcess -Key "verify" -Port $VerifyPort -WorkingDirectory (Join-Path $root "services\cloud") `
      -CommandLine "node scripts/start-web-verify-instance.mjs $VerifyPort http://127.0.0.1:$WebPort http://localhost:$AdminPort" `
      -WaitSeconds $HealthWaitSeconds
    $processes["verify"] = $record
    Save-MoyuStateFile -Processes $processes
    Write-Host "[start] verify $VerifyPort wrapperPid=$($record["wrapperPid"]) listenerPid=$($record["listenerPid"])"
  }
}

# 4) 可选：admin-web Vite dev 5173
if ($WithAdmin) {
  $adminOwner = Get-MoyuPortOwner -Port $AdminPort
  if ($adminOwner.Pid -gt 0) {
    Write-Host "[skip] admin-web $AdminPort 已在监听（$(Get-PortOwnerText $AdminPort)）"
  } else {
    $env:ADMIN_API_TARGET = "http://127.0.0.1:$ServerPort"
    $record = Start-MoyuRecordedProcess -Key "admin" -Port $AdminPort -WorkingDirectory (Join-Path $root "apps\admin-web") `
      -CommandLine "npm run dev -- --port $AdminPort" -WaitSeconds $HealthWaitSeconds
    $processes["admin"] = $record
    Save-MoyuStateFile -Processes $processes
    Write-Host "[start] admin-web $AdminPort wrapperPid=$($record["wrapperPid"]) listenerPid=$($record["listenerPid"])"
  }
}

Save-MoyuStateFile -Processes $processes
Write-Host "[ok] PID 记录：$pidFile（version=2，含 wrapper/listener 身份）"

if ($SkipHealthCheck) {
  Write-Host "[warn] 已按 -SkipHealthCheck 跳过启动后健康检查"
} else {
  Write-Host "[health] 等待并检查已启动组件（最多 $HealthWaitSeconds 秒）"
  $healthScript = Join-Path $PSScriptRoot "Test-MoyuStack.ps1"
  & pwsh -NoProfile -File $healthScript -ServerPort $ServerPort -WebPort $WebPort -VerifyPort $VerifyPort -AdminPort $AdminPort -SkipVerify:(-not $WithVerify) -SkipAdmin:(-not $WithAdmin) -WaitSeconds $HealthWaitSeconds
  if ($LASTEXITCODE -ne 0) { throw "启动后健康检查失败；不会自动结束任何未知进程" }
}
$nextFlags = @()
if (-not $WithVerify) { $nextFlags += "-SkipVerify" }
if (-not $WithAdmin) { $nextFlags += "-SkipAdmin" }
Write-Host "[next] 可再次执行：pwsh scripts/dev/Test-MoyuStack.ps1 $($nextFlags -join ' ')"

