# 真实启停入口的隔离验收。
#
# 为什么单独做这个测试：
# - 单元测试只能证明“所有权判断”逻辑，不能证明 Start-MoyuStack -> pids.json -> Stop-MoyuStack 的真实链路；
# - 这里只在仓内 artifacts 隔离目录启动一个不连数据库的 Node HTTP 测试服务，使用独立端口和独立 pids 文件；
# - 全程不读取、不修改 artifacts/run/pids.json，不碰 3000/3001/3002/5173 上用户现有服务，不连接任何数据库。

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "..\dev\MoyuProcessOwnership.ps1")

$root = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$work = Join-Path $root "artifacts\test-runs\$stamp-process-lifecycle"
$fixture = Join-Path $work "fixture"
New-Item -ItemType Directory -Force -Path $work, $fixture | Out-Null

$startScript = Join-Path $root "scripts\dev\Start-MoyuStack.ps1"
$stopScript = Join-Path $root "scripts\dev\Stop-MoyuStack.ps1"
$pwsh = (Get-Command pwsh).Source
$node = (Get-Command node.exe).Source
$servicePath = Join-Path $fixture "service.mjs"

@'
import http from "node:http";
const port = Number(process.argv[2]);
const server = http.createServer((req, res) => {
  res.writeHead(200, { "content-type": "text/plain; charset=utf-8" });
  res.end("ok");
});
server.listen(port, "127.0.0.1");
'@ | Set-Content -LiteralPath $servicePath -Encoding utf8

$script:passed = 0
$script:sentinel = $null
$script:testPids = New-Object System.Collections.Generic.List[string]

function Assert-True {
  param([bool]$Condition, [string]$Message)
  if (-not $Condition) { throw "FAIL: $Message" }
  $script:passed += 1
  Write-Host "PASS $Message"
}

function Get-Free-TestPort {
  param([int]$StartAt)
  for ($port = $StartAt; $port -lt ($StartAt + 40); $port += 1) {
    $owner = Get-MoyuPortOwner -Port $port
    if ($owner.Ok -and $owner.Pid -eq 0) { return $port }
  }
  throw "在 $StartAt 附近找不到空闲测试端口"
}

function Invoke-MoyuScript {
  param(
    [Parameter(Mandatory = $true)][string]$FilePath,
    [string[]]$Arguments = @()
  )
  # 不能用 native 命令 + 管道捕获输出：Start/Stop 会派生 cmd/node，管道可能被后台子进程持有，
  # 导致测试一直等 EOF。这里用独立 stdout/stderr 文件 + Wait，只等待脚本进程本身。
  $token = [guid]::NewGuid().ToString("N")
  $stdout = Join-Path $work "$token.out.log"
  $stderr = Join-Path $work "$token.err.log"
  # Start-Process 的 ArgumentList 数组不会自动给含空格的值加引号；
  # 这里显式给每个参数加双引号，避免 -HarnessCommand 被拆成多个参数。
  $allArguments = @("-NoProfile", "-File", $FilePath) + $Arguments
  $argumentLine = ($allArguments | ForEach-Object { '"' + (([string]$_) -replace '"', '\"') + '"' }) -join " "
  $process = Start-Process -FilePath $pwsh -ArgumentList $argumentLine `
    -WorkingDirectory $root -RedirectStandardOutput $stdout -RedirectStandardError $stderr `
    -WindowStyle Hidden -PassThru
  # 不能用 -Wait：Start 会派生仍要长期运行的 cmd/node，Start-Process -Wait 会连子孙一起等。
  # WaitForExit 只等这个执行 Start/Stop 的 pwsh 进程，随后由 pids/端口断言判断业务结果。
  $process.WaitForExit()
  $output = @()
  # Start/Stop 是 Windows PowerShell 控制台程序，重定向文件是 OEM 编码；
  # 用 OEM 读回才能让脱敏日志里的中文保持可读。
  if (Test-Path -LiteralPath $stdout) { $output += Get-Content -LiteralPath $stdout -Raw -Encoding oem }
  if (Test-Path -LiteralPath $stderr) { $output += Get-Content -LiteralPath $stderr -Raw -Encoding oem }
  return [pscustomobject]@{ Output = ($output -join "`n"); ExitCode = $process.ExitCode }
}

function Read-State {
  param([string]$Path)
  if (-not (Test-Path -LiteralPath $Path)) { throw "找不到测试状态文件 $Path" }
  return Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json -AsHashtable
}

function Write-State {
  param([string]$Path, $State)
  Set-Content -LiteralPath $Path -Value ($State | ConvertTo-Json -Depth 12) -Encoding utf8
}

function New-Empty-State {
  param([string]$Path)
  Write-State -Path $Path -State ([ordered]@{ version = 2; processes = [ordered]@{} })
}

function Get-Record {
  param($State, [string]$Key)
  if ($null -eq $State -or $null -eq $State["processes"]) { return $null }
  return $State["processes"][$Key]
}

function Get-PortPid {
  param([int]$Port)
  $owner = Get-MoyuPortOwner -Port $Port
  if (-not $owner.Ok) { throw "端口 $Port 查询失败：$($owner.Error)" }
  return [int]$owner.Pid
}

function Wait-PortPid {
  param([int]$Port, [int]$ExpectedPid, [int]$TimeoutMs = 8000)
  $deadline = (Get-Date).AddMilliseconds($TimeoutMs)
  do {
    $pidValue = Get-PortPid -Port $Port
    if ($pidValue -eq $ExpectedPid) { return $true }
    Start-Sleep -Milliseconds 200
  } while ((Get-Date) -lt $deadline)
  return $false
}

function Get-ProtectedSnapshot {
  $snapshot = [ordered]@{}
  foreach ($port in @(3000, 3001, 3002, 5173)) {
    $owner = Get-MoyuPortOwner -Port $port
    if (-not $owner.Ok) { $snapshot["$port"] = "ERROR:$($owner.Error)" }
    else { $snapshot["$port"] = [int]$owner.Pid }
  }
  return ($snapshot | ConvertTo-Json -Compress)
}

function Get-FileSha {
  param([string]$Path)
  if (-not (Test-Path -LiteralPath $Path)) { return "MISSING" }
  return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
}

function Start-Harness {
  param([string]$Key, [int]$Port, [string]$PidsPath)
  return Invoke-MoyuScript -FilePath $startScript -Arguments @(
    "-Harness",
    "-HarnessKey", $Key,
    "-HarnessPort", "$Port",
    "-HarnessWorkingDirectory", $fixture,
    "-HarnessCommand", "node service.mjs $Port",
    "-Root", $work,
    "-PidsFile", $PidsPath
  )
}

function Stop-Harness {
  param(
    [string]$PidsPath,
    [string]$Keys,
    [switch]$IncludeVerify,
    [switch]$IncludeAdmin
  )
  $arguments = @("-PidsFile", $PidsPath, "-KnownKeys", $Keys)
  if ($IncludeVerify) { $arguments += "-IncludeVerify" }
  if ($IncludeAdmin) { $arguments += "-IncludeAdmin" }
  return Invoke-MoyuScript -FilePath $stopScript -Arguments $arguments
}

function Start-TestService {
  param([int]$Port, [string]$StdoutPath, [string]$StderrPath)
  return Start-Process -FilePath $node -ArgumentList @($servicePath, "$Port") `
    -WorkingDirectory $fixture -WindowStyle Hidden -PassThru `
    -RedirectStandardOutput $StdoutPath -RedirectStandardError $StderrPath
}

$protectedBefore = Get-ProtectedSnapshot
$dailyPids = Join-Path $root "artifacts\run\pids.json"
$dailyPidsBefore = Get-FileSha -Path $dailyPids

Write-Host "PowerShell=$($PSVersionTable.PSVersion) OS=$($PSVersionTable.OS) Root=$root"
Write-Host "隔离目录=$work"

try {
  # 1. 正常启动、读回记录、再次核验、正常停止；同时启动一条不登记的哨兵服务证明无关进程不受影响。
  $pids1 = Join-Path $work "pids-lifecycle.json"
  New-Empty-State -Path $pids1
  $script:testPids.Add($pids1)
  $port1 = Get-Free-TestPort -StartAt 3911

  $start1 = Start-Harness -Key "lifecycle" -Port $port1 -PidsPath $pids1
  Assert-True ($start1.ExitCode -eq 0) "Start 实际入口正常启动（exit=$($start1.ExitCode)）"
  Assert-True ($start1.Output -match "\[start\] lifecycle") "Start 输出包含启动记录"
  $state1 = Read-State -Path $pids1
  $record1 = Get-Record -State $state1 -Key "lifecycle"
  Assert-True ($null -ne $record1) "启动后 pids 中可读回 lifecycle 记录"
  Assert-True ([int]$record1["version"] -eq 2) "读回记录仍是 version=2"
  Assert-True ([int]$record1["port"] -eq $port1) "读回记录端口一致"
  Assert-True ([int]$record1["wrapperPid"] -ne [int]$record1["listenerPid"]) "读回记录区分 wrapperPid/listenerPid"
  Assert-True ($record1["projectPath"] -eq $fixture) "读回记录项目路径一致"

  $owner1 = Get-MoyuPortOwner -Port $port1
  Assert-True ($owner1.Ok -and $owner1.Pid -eq [int]$record1["listenerPid"]) "端口 owner 等于读回的 listenerPid"
  $lookup = { param($processId) Get-MoyuProcessInfo -ProcessId $processId }
  $verdict1 = Test-MoyuRecordOwnership -Record $record1 -PortOwner $owner1 -ProcessLookup $lookup
  Assert-True $verdict1.Ok "读回记录再次通过现有身份核验"

  $sentinelPort = Get-Free-TestPort -StartAt ($port1 + 10)
  $script:sentinel = Start-TestService -Port $sentinelPort `
    -StdoutPath (Join-Path $work "sentinel.out.log") -StderrPath (Join-Path $work "sentinel.err.log")
  Assert-True (Wait-PortPid -Port $sentinelPort -ExpectedPid $script:sentinel.Id) "哨兵服务已监听"
  $sentinelPid = [int]$script:sentinel.Id

  # 端口已被无关进程占用时，Start 必须拒绝接管，且不写记录、不结束占用进程。
  $pidsBlocked = Join-Path $work "pids-blocked.json"
  New-Empty-State -Path $pidsBlocked
  $script:testPids.Add($pidsBlocked)
  $startBlocked = Start-Harness -Key "blocked" -Port $sentinelPort -PidsPath $pidsBlocked
  Assert-True ($startBlocked.ExitCode -eq 1) "Start 遇到未知端口占用时拒绝启动（exit=$($startBlocked.ExitCode)）"
  Assert-True ($startBlocked.Output -match "占用|occupied") "Start 明确报告端口已被占用"
  Assert-True ($null -eq (Get-Record -State (Read-State -Path $pidsBlocked) -Key "blocked")) "Start 拒绝时不写 blocked 记录"
  Assert-True ((Get-Process -Id $sentinelPid -ErrorAction SilentlyContinue) -ne $null) "Start 拒绝后无关哨兵仍运行"
  Assert-True ((Get-PortPid -Port $sentinelPort) -eq $sentinelPid) "Start 拒绝后哨兵端口仍监听"

  # 测试模式的记录路径隔离检查：缺失路径、日常记录路径、越出 artifacts/test-runs 的路径，
  # 都必须在读写 pids 或启动/停止进程之前被拒绝。这里用脚本副本和副本内的日常路径，
  # 避免故障版本真的写到仓根 artifacts/run/pids.json。
  $negativeRepo = Join-Path $work "negative-repo"
  $negativeDev = Join-Path $negativeRepo "scripts\dev"
  $negativeRun = Join-Path $negativeRepo "artifacts\run"
  $negativeTests = Join-Path $negativeRepo "artifacts\test-runs"
  New-Item -ItemType Directory -Force -Path $negativeDev, $negativeRun, $negativeTests | Out-Null
  Copy-Item -Path (Join-Path $root "scripts\dev\*.ps1") -Destination $negativeDev -Force
  $negativeStart = Join-Path $negativeDev "Start-MoyuStack.ps1"
  $negativeStop = Join-Path $negativeDev "Stop-MoyuStack.ps1"
  $negativeDaily = Join-Path $negativeRun "pids.json"
  # 先验证不带 -KnownKeys 的日常 Stop 仍沿用原来的日常记录路径。
  New-Empty-State -Path $negativeDaily
  $stopDefault = Invoke-MoyuScript -FilePath $negativeStop -Arguments @()
  Assert-True ($stopDefault.ExitCode -eq 0) "Stop 日常命令不带 -KnownKeys 仍按原用法运行（exit=$($stopDefault.ExitCode)）"
  # 故意写成坏 JSON：若旧实现先读记录再校验测试路径，会先报解析失败，测试即可暴露顺序错误。
  Set-Content -LiteralPath $negativeDaily -Value '{"broken":' -Encoding utf8
  $negativeDailyHash = Get-FileSha -Path $negativeDaily
  $negativeOutside = Join-Path $negativeRepo "outside-pids.json"
  $negativeValid = Join-Path $negativeTests "pids-valid.json"
  New-Empty-State -Path $negativeValid
  $negativeValidHash = Get-FileSha -Path $negativeValid

  # 回归 1：测试模式漏传 -Root 时，日志/运行目录仍必须跟随测试记录目录，不能落回仓根。
  $negativeRootlessPids = Join-Path $negativeTests "pids-without-root.json"
  New-Empty-State -Path $negativeRootlessPids
  $startNoRoot = Invoke-MoyuScript -FilePath $negativeStart -Arguments @(
    "-Harness", "-HarnessKey", "without-root", "-HarnessPort", "$sentinelPort",
    "-HarnessWorkingDirectory", $fixture, "-HarnessCommand", "node service.mjs $sentinelPort",
    "-PidsFile", $negativeRootlessPids
  )
  Assert-True ($startNoRoot.ExitCode -eq 1) "Start 测试模式漏传 -Root 返回非零（exit=$($startNoRoot.ExitCode)）"
  Assert-True (-not (Test-Path -LiteralPath (Join-Path $negativeRepo "artifacts\logs"))) "漏传 -Root 时未创建仓根 logs 目录"
  Assert-True (Test-Path -LiteralPath (Join-Path $negativeTests "run")) "漏传 -Root 时运行目录仍在测试记录目录"
  Assert-True (Test-Path -LiteralPath (Join-Path $negativeTests "logs")) "漏传 -Root 时日志目录仍在测试记录目录"
  Assert-True ((Get-PortPid -Port $sentinelPort) -eq $sentinelPid) "漏传 -Root 时未启动新服务"

  # 回归 2：目录链接指向测试目录外时，Start/Stop 共用守卫必须在读写前拒绝。
  $linkTarget = Join-Path $work ("link-target-" + [guid]::NewGuid().ToString("N"))
  $linkDir = Join-Path $negativeTests ("link-outside-" + [guid]::NewGuid().ToString("N"))
  New-Item -ItemType Directory -Force -Path $linkTarget | Out-Null
  $linkTargetPids = Join-Path $linkTarget "pids.json"
  New-Empty-State -Path $linkTargetPids
  $linkTargetHash = Get-FileSha -Path $linkTargetPids
  New-Item -ItemType Junction -Path $linkDir -Target $linkTarget | Out-Null
  $linkPids = Join-Path $linkDir "pids.json"
  $negativeTestsFull = [System.IO.Path]::GetFullPath($negativeTests)
  $linkTargetFull = [System.IO.Path]::GetFullPath($linkTarget)
  Assert-True ((Test-Path -LiteralPath $linkPids) -and -not $linkTargetFull.StartsWith($negativeTestsFull + [System.IO.Path]::DirectorySeparatorChar, [System.StringComparison]::OrdinalIgnoreCase)) "目录链接已指向测试目录外的假数据"

  $startLink = Invoke-MoyuScript -FilePath $negativeStart -Arguments @(
    "-Harness", "-HarnessKey", "link-outside", "-HarnessPort", "$sentinelPort",
    "-HarnessWorkingDirectory", $fixture, "-HarnessCommand", "node service.mjs $sentinelPort",
    "-PidsFile", $linkPids
  )
  Assert-True ($startLink.ExitCode -eq 1) "Start 遇到测试目录外目录链接时返回非零（exit=$($startLink.ExitCode)）"
  Assert-True ($startLink.Output -match "链接|重解析点|junction|symbolic") "Start 明确拒绝目录链接"
  Assert-True ((Get-FileSha -Path $linkTargetPids) -eq $linkTargetHash) "Start 拒绝链接时未改写链接目标记录"

  $stopLink = Invoke-MoyuScript -FilePath $negativeStop -Arguments @("-KnownKeys", "lifecycle", "-PidsFile", $linkPids)
  Assert-True ($stopLink.ExitCode -eq 1) "Stop 遇到测试目录外目录链接时返回非零（exit=$($stopLink.ExitCode)）"
  Assert-True ($stopLink.Output -match "链接|重解析点|junction|symbolic") "Stop 明确拒绝目录链接"
  Assert-True ((Get-FileSha -Path $linkTargetPids) -eq $linkTargetHash) "Stop 拒绝链接时未改写链接目标记录"

  # 回归 3：artifacts/test-runs 本身是指向外部的目录链接时，Start/Stop 都必须拒绝。
  $rootLinkRepo = Join-Path $work ("test-root-link-repo-" + [guid]::NewGuid().ToString("N"))
  $rootLinkDev = Join-Path $rootLinkRepo "scripts\dev"
  $rootLinkArtifacts = Join-Path $rootLinkRepo "artifacts"
  $rootLinkTest = Join-Path $rootLinkArtifacts "test-runs"
  $rootLinkTarget = Join-Path $work ("test-root-target-" + [guid]::NewGuid().ToString("N"))
  New-Item -ItemType Directory -Force -Path $rootLinkDev, $rootLinkArtifacts, $rootLinkTarget | Out-Null
  Copy-Item -Path (Join-Path $root "scripts\dev\*.ps1") -Destination $rootLinkDev -Force
  $rootLinkTargetPids = Join-Path $rootLinkTarget "pids.json"
  New-Empty-State -Path $rootLinkTargetPids
  $rootLinkTargetHash = Get-FileSha -Path $rootLinkTargetPids
  New-Item -ItemType Junction -Path $rootLinkTest -Target $rootLinkTarget | Out-Null
  $rootLinkPids = Join-Path $rootLinkTest "pids.json"
  Assert-True (Test-Path -LiteralPath $rootLinkPids) "test-runs 本身已是指向假数据的外部目录链接"

  $startRootLink = Invoke-MoyuScript -FilePath (Join-Path $rootLinkDev "Start-MoyuStack.ps1") -Arguments @(
    "-Harness", "-HarnessKey", "root-link", "-HarnessPort", "$sentinelPort",
    "-HarnessWorkingDirectory", $fixture, "-HarnessCommand", "node service.mjs $sentinelPort",
    "-Root", $rootLinkRepo, "-PidsFile", $rootLinkPids
  )
  Assert-True ($startRootLink.ExitCode -eq 1) "Start 遇到 test-runs 本身目录链接时返回非零（exit=$($startRootLink.ExitCode)）"
  Assert-True ($startRootLink.Output -match "链接|重解析点|junction|symbolic") "Start 明确拒绝 test-runs 本身目录链接"
  Assert-True ((Get-FileSha -Path $rootLinkTargetPids) -eq $rootLinkTargetHash) "Start 拒绝 test-runs 链接时未改写链接目标记录"
  Assert-True ((Get-PortPid -Port $sentinelPort) -eq $sentinelPid) "Start 拒绝 test-runs 链接时未启动新服务"

  $stopRootLink = Invoke-MoyuScript -FilePath (Join-Path $rootLinkDev "Stop-MoyuStack.ps1") -Arguments @("-KnownKeys", "root-link", "-PidsFile", $rootLinkPids)
  Assert-True ($stopRootLink.ExitCode -eq 1) "Stop 遇到 test-runs 本身目录链接时返回非零（exit=$($stopRootLink.ExitCode)）"
  Assert-True ($stopRootLink.Output -match "链接|重解析点|junction|symbolic") "Stop 明确拒绝 test-runs 本身目录链接"
  Assert-True ((Get-FileSha -Path $rootLinkTargetPids) -eq $rootLinkTargetHash) "Stop 拒绝 test-runs 链接时未改写链接目标记录"

  # 回归 4：测试目录内的 logs 是指向外部的目录链接时，Start 必须在创建日志前拒绝。
  $logLinkRepo = Join-Path $work ("logs-link-repo-" + [guid]::NewGuid().ToString("N"))
  $logLinkDev = Join-Path $logLinkRepo "scripts\dev"
  $logLinkTest = Join-Path $logLinkRepo "artifacts\test-runs"
  $logLinkTarget = Join-Path $work ("logs-target-" + [guid]::NewGuid().ToString("N"))
  New-Item -ItemType Directory -Force -Path $logLinkDev, $logLinkTest, $logLinkTarget | Out-Null
  Copy-Item -Path (Join-Path $root "scripts\dev\*.ps1") -Destination $logLinkDev -Force
  $logLinkMarker = Join-Path $logLinkTarget "marker.txt"
  Set-Content -LiteralPath $logLinkMarker -Value "fake logs target" -Encoding utf8
  $logLinkMarkerHash = Get-FileSha -Path $logLinkMarker
  New-Item -ItemType Junction -Path (Join-Path $logLinkTest "logs") -Target $logLinkTarget | Out-Null
  $logLinkPids = Join-Path $logLinkTest "pids.json"
  New-Empty-State -Path $logLinkPids
  Assert-True (Test-Path -LiteralPath (Join-Path $logLinkTest "logs")) "测试目录 logs 已是指向假数据的外部目录链接"

  $startLogLink = Invoke-MoyuScript -FilePath (Join-Path $logLinkDev "Start-MoyuStack.ps1") -Arguments @(
    "-Harness", "-HarnessKey", "logs-link", "-HarnessPort", "$sentinelPort",
    "-HarnessWorkingDirectory", $fixture, "-HarnessCommand", "node service.mjs $sentinelPort",
    "-Root", $logLinkRepo, "-PidsFile", $logLinkPids
  )
  Assert-True ($startLogLink.ExitCode -eq 1) "Start 遇到测试目录 logs 链接时返回非零（exit=$($startLogLink.ExitCode)）"
  Assert-True ($startLogLink.Output -match "链接|重解析点|junction|symbolic") "Start 明确拒绝测试目录 logs 链接"
  Assert-True ((Get-FileSha -Path $logLinkMarker) -eq $logLinkMarkerHash) "Start 拒绝 logs 链接时未改动链接目标"
  Assert-True ((Get-PortPid -Port $sentinelPort) -eq $sentinelPid) "Start 拒绝 logs 链接时未启动新服务"

  $startMissing = Invoke-MoyuScript -FilePath $negativeStart -Arguments @(
    "-Harness", "-HarnessKey", "missing-path", "-HarnessPort", "$sentinelPort",
    "-HarnessWorkingDirectory", $fixture, "-HarnessCommand", "node service.mjs $sentinelPort",
    "-Root", $negativeRepo
  )
  Assert-True ($startMissing.ExitCode -eq 1) "Start 测试模式漏传 -PidsFile 返回非零（exit=$($startMissing.ExitCode)）"
  Assert-True ($startMissing.Output -match "PidsFile.*test-runs|必须显式指定.*PidsFile") "Start 漏传路径明确指向测试记录路径"
  Assert-True ((Get-FileSha -Path $negativeDaily) -eq $negativeDailyHash) "Start 漏传路径时未读取/改写记录"
  Assert-True ((Get-PortPid -Port $sentinelPort) -eq $sentinelPid) "Start 漏传路径时未启动新服务"

  $startDaily = Invoke-MoyuScript -FilePath $negativeStart -Arguments @(
    "-Harness", "-HarnessKey", "daily-path", "-HarnessPort", "$sentinelPort",
    "-HarnessWorkingDirectory", $fixture, "-HarnessCommand", "node service.mjs $sentinelPort",
    "-Root", $negativeRepo, "-PidsFile", $negativeDaily
  )
  Assert-True ($startDaily.ExitCode -eq 1) "Start 测试模式传入日常记录路径返回非零（exit=$($startDaily.ExitCode)）"
  Assert-True ($startDaily.Output -match "日常记录|test-runs") "Start 明确拒绝日常记录路径"
  Assert-True ((Get-FileSha -Path $negativeDaily) -eq $negativeDailyHash) "Start 拒绝日常记录路径时未改写记录"

  $startOutside = Invoke-MoyuScript -FilePath $negativeStart -Arguments @(
    "-Harness", "-HarnessKey", "outside-path", "-HarnessPort", "$sentinelPort",
    "-HarnessWorkingDirectory", $fixture, "-HarnessCommand", "node service.mjs $sentinelPort",
    "-Root", $negativeRepo, "-PidsFile", $negativeOutside
  )
  Assert-True ($startOutside.ExitCode -eq 1) "Start 测试模式传入测试目录外路径返回非零（exit=$($startOutside.ExitCode)）"
  Assert-True ($startOutside.Output -match "test-runs|必须位于") "Start 明确拒绝测试目录外路径"
  Assert-True (-not (Test-Path -LiteralPath $negativeOutside)) "Start 拒绝越界路径时未创建记录文件"

  $stopMissing = Invoke-MoyuScript -FilePath $negativeStop -Arguments @("-KnownKeys", "lifecycle")
  Assert-True ($stopMissing.ExitCode -eq 1) "Stop 自定义 -KnownKeys 漏传 -PidsFile 返回非零（exit=$($stopMissing.ExitCode)）"
  Assert-True ($stopMissing.Output -match "PidsFile.*test-runs|必须显式指定.*PidsFile") "Stop 漏传路径明确指向测试记录路径"
  Assert-True ((Get-FileSha -Path $negativeDaily) -eq $negativeDailyHash) "Stop 漏传路径时未读取/改写日常记录"

  $stopDaily = Invoke-MoyuScript -FilePath $negativeStop -Arguments @("-KnownKeys", "lifecycle", "-PidsFile", $negativeDaily)
  Assert-True ($stopDaily.ExitCode -eq 1) "Stop 自定义 -KnownKeys 传入日常记录路径返回非零（exit=$($stopDaily.ExitCode)）"
  Assert-True ($stopDaily.Output -match "日常记录|test-runs") "Stop 明确拒绝日常记录路径"
  Assert-True ((Get-FileSha -Path $negativeDaily) -eq $negativeDailyHash) "Stop 拒绝日常记录路径时未改写记录"

  $stopOutside = Invoke-MoyuScript -FilePath $negativeStop -Arguments @("-KnownKeys", "lifecycle", "-PidsFile", $negativeOutside)
  Assert-True ($stopOutside.ExitCode -eq 1) "Stop 自定义 -KnownKeys 传入测试目录外路径返回非零（exit=$($stopOutside.ExitCode)）"
  Assert-True ($stopOutside.Output -match "test-runs|必须位于") "Stop 明确拒绝测试目录外路径"
  Assert-True (-not (Test-Path -LiteralPath $negativeOutside)) "Stop 拒绝越界路径时未创建记录文件"

  $stopValid = Invoke-MoyuScript -FilePath $negativeStop -Arguments @("-KnownKeys", "lifecycle", "-PidsFile", $negativeValid)
  Assert-True ($stopValid.ExitCode -eq 0) "Stop 自定义 -KnownKeys 使用合法测试记录路径仍可运行（exit=$($stopValid.ExitCode)）"
  Assert-True ((Get-FileSha -Path $negativeValid) -eq $negativeValidHash) "合法测试记录路径未被误写"

  $stop1 = Stop-Harness -PidsPath $pids1 -Keys "lifecycle"
  Assert-True ($stop1.ExitCode -eq 0) "Stop 实际入口正常停止（exit=$($stop1.ExitCode)）"
  Assert-True ($stop1.Output -match "\[stop\] lifecycle") "Stop 输出包含成功项"
  Assert-True ((Get-PortPid -Port $port1) -eq 0) "停止后端口已释放"
  $state1After = Read-State -Path $pids1
  Assert-True ($null -eq (Get-Record -State $state1After -Key "lifecycle")) "停止成功后对应记录已移除"
  Assert-True ($null -eq (Get-MoyuProcessInfo -ProcessId ([int]$record1["wrapperPid"]))) "停止后 wrapper 已退出"
  Assert-True ($null -eq (Get-MoyuProcessInfo -ProcessId ([int]$record1["listenerPid"]))) "停止后 listener 已退出"
  Assert-True ((Get-Process -Id $sentinelPid -ErrorAction SilentlyContinue) -ne $null) "无关哨兵进程持续运行"
  Assert-True ((Get-PortPid -Port $sentinelPort) -eq $sentinelPid) "无关哨兵端口仍在监听"

  # 2. 未选择停止的可选服务保持原样；显式选择后才停止。
  $pids2 = Join-Path $work "pids-optional.json"
  New-Empty-State -Path $pids2
  $script:testPids.Add($pids2)
  $port2 = Get-Free-TestPort -StartAt ($port1 + 20)

  $start2 = Start-Harness -Key "verify" -Port $port2 -PidsPath $pids2
  Assert-True ($start2.ExitCode -eq 0) "可选服务 start 入口成功（exit=$($start2.ExitCode)）"
  $record2 = Get-Record -State (Read-State -Path $pids2) -Key "verify"
  Assert-True ($null -ne $record2) "可选服务记录已写入"

  $stop2Keep = Stop-Harness -PidsPath $pids2 -Keys "verify"
  Assert-True ($stop2Keep.ExitCode -eq 0) "未选择停止可选服务时整体成功（exit=$($stop2Keep.ExitCode)）"
  Assert-True ($stop2Keep.Output -match "\[keep\] verify") "未选择停止的 verify 被保留"
  Assert-True ($null -ne (Get-Record -State (Read-State -Path $pids2) -Key "verify")) "verify 记录仍在 pids 中"
  Assert-True ((Get-PortPid -Port $port2) -eq [int]$record2["listenerPid"]) "未选择停止的 verify 仍在监听"

  $stop2 = Stop-Harness -PidsPath $pids2 -Keys "verify" -IncludeVerify
  Assert-True ($stop2.ExitCode -eq 0) "显式选择 verify 后正常停止（exit=$($stop2.ExitCode)）"
  Assert-True ((Get-PortPid -Port $port2) -eq 0) "显式停止后 verify 端口释放"
  Assert-True ($null -eq (Get-Record -State (Read-State -Path $pids2) -Key "verify")) "显式停止后 verify 记录移除"

  # 3. 部分失败：真实服务成功停止，坏记录保留，整体 exit 1，并明确列出失败项。
  $pids3 = Join-Path $work "pids-partial.json"
  New-Empty-State -Path $pids3
  $script:testPids.Add($pids3)
  $port3 = Get-Free-TestPort -StartAt ($port1 + 30)

  $start3 = Start-Harness -Key "lifecycle" -Port $port3 -PidsPath $pids3
  Assert-True ($start3.ExitCode -eq 0) "部分失败场景的 start 入口成功（exit=$($start3.ExitCode)）"
  $record3 = Get-Record -State (Read-State -Path $pids3) -Key "lifecycle"
  Assert-True ($null -ne $record3) "部分失败场景的服务记录已写入"

  $state3 = Read-State -Path $pids3
  $badPort = Get-Free-TestPort -StartAt ($port1 + 40)
  $badRecord = $record3 | ConvertTo-Json -Depth 12 | ConvertFrom-Json -AsHashtable
  $badRecord["key"] = "bad"
  $badRecord["wrapperPid"] = 999999
  $badRecord["listenerPid"] = 999998
  $badRecord["port"] = $badPort
  $badRecord["listenerCommandLine"] = "node not-our-service.mjs $badPort"
  $badRecord["ownershipToken"] = "bad-record-without-live-process"
  # 把坏记录放在真实成功项前面，确保 Stop 遇到失败后仍继续处理后面的 lifecycle。
  $ordered = [ordered]@{}
  $ordered["bad"] = $badRecord
  $ordered["lifecycle"] = $state3["processes"]["lifecycle"]
  $state3["processes"] = $ordered
  Write-State -Path $pids3 -State $state3

  $stop3 = Stop-Harness -PidsPath $pids3 -Keys "bad,lifecycle"
  Assert-True ($stop3.ExitCode -eq 1) "部分失败时 Stop 返回非零（exit=$($stop3.ExitCode)）"
  Assert-True ($stop3.Output -match "\[fail\].*bad") "Stop 输出明确列出失败项 bad"
  Assert-True ($stop3.Output.IndexOf("[warn] bad") -lt $stop3.Output.IndexOf("[stop] lifecycle")) "坏记录在成功项前失败后仍继续停止后面的服务"
  Assert-True ((Get-PortPid -Port $port3) -eq 0) "部分失败时成功项仍被停止并释放端口"
  $state3After = Read-State -Path $pids3
  Assert-True ($null -eq (Get-Record -State $state3After -Key "lifecycle")) "部分失败时成功项记录已移除"
  Assert-True ($null -ne (Get-Record -State $state3After -Key "bad")) "部分失败时失败项记录被保留"
  Assert-True ((Get-Process -Id $sentinelPid -ErrorAction SilentlyContinue) -ne $null) "部分失败时无关哨兵仍在运行"

  Assert-True ((Get-ProtectedSnapshot) -eq $protectedBefore) "四端受保护服务 PID 未变化"
  Assert-True ((Get-FileSha -Path $dailyPids) -eq $dailyPidsBefore) "日常 artifacts/run/pids.json 未被修改"
  Write-Host "OK: $script:passed 项真实启停隔离断言通过"
} finally {
  # 只清理本测试自己启动的哨兵和测试 pids 记录；不碰日常 pids、四端服务或数据库。
  if ($null -ne $script:sentinel -and -not $script:sentinel.HasExited) {
    & taskkill.exe /PID ([int]$script:sentinel.Id) /T /F *> $null
  }
  foreach ($pidsPath in $script:testPids) {
    try {
      if (Test-Path -LiteralPath $pidsPath) {
        $state = Read-State -Path $pidsPath
        if ($state -and $state["processes"] -and $state["processes"].Count -gt 0) {
          $keys = @($state["processes"].Keys)
          # bad 是合成失败记录，用来证明“部分失败保留失败项”；它不是真实服务，保留为测试证据。
          if ($keys -contains "bad") {
            Write-Host "[cleanup][keep] bad 为合成失败记录，保留在测试 pids 中作为证据"
            $keys = @($keys | Where-Object { $_ -ne "bad" })
          }
          if ($keys.Count -gt 0) {
            $cleanup = Stop-Harness -PidsPath $pidsPath -Keys ($keys -join ",") -IncludeVerify -IncludeAdmin
            if ($cleanup.ExitCode -ne 0) {
              Write-Host "[cleanup][warn] 测试记录清理未完成：$($keys -join ',')"
            }
          }
        }
      }
    } catch {
      Write-Host "[cleanup][warn] $($_.Exception.Message)"
    }
  }
}
