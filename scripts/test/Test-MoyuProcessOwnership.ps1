# 进程所有权安全验证：全部使用假进程表，不读取、不结束任何真实进程。
$ErrorActionPreference = "Stop"
$helper = Join-Path $PSScriptRoot "..\dev\MoyuProcessOwnership.ps1"
. $helper

$script:passed = 0
function Assert-True {
  param([bool]$Condition, [string]$Message)
  if (-not $Condition) { throw "FAIL: $Message" }
  $script:passed += 1
  Write-Host "PASS $Message"
}

function New-FakeProcess {
  param([int]$ProcessId, [int]$ParentProcessId, [string]$Name, [string]$Path, [string]$CommandLine, [string]$CreationTime)
  return [pscustomobject]@{
    ProcessId = $ProcessId
    ParentProcessId = $ParentProcessId
    Name = $Name
    ExecutablePath = $Path
    CommandLine = $CommandLine
    CreationTime = $CreationTime
  }
}

$projectPath = "C:\Users\Administrator\Desktop\DEo\doubao\刀\server"
$ownershipToken = "0123456789abcdef0123456789abcdef"
$wrapperCommand = New-MoyuLauncherCommand -OwnershipToken $ownershipToken -WorkingDirectory $projectPath -CommandLine "node dist/main.js"
$listenerCommand = "node dist/main.js"

$script:fakeProcesses = @{
  100 = New-FakeProcess -ProcessId 100 -ParentProcessId 1 -Name "cmd.exe" -Path "C:\Windows\System32\cmd.exe" -CommandLine $wrapperCommand -CreationTime "2026-11-26T01:02:03.0000000Z"
  200 = New-FakeProcess -ProcessId 200 -ParentProcessId 100 -Name "node.exe" -Path "C:\Program Files\nodejs\node.exe" -CommandLine $listenerCommand -CreationTime "2026-11-26T01:02:04.0000000Z"
}
$lookup = { param($processId) if ($script:fakeProcesses.ContainsKey([int]$processId)) { $script:fakeProcesses[[int]$processId] } else { $null } }
$portOwner = [pscustomobject]@{ Ok = $true; Pid = 200; Error = $null }

$record = New-MoyuOwnershipRecord -Key "server" -Port 3000 -ProjectPath $projectPath -Root $projectPath `
  -OwnershipToken $ownershipToken -WrapperProcess $script:fakeProcesses[100] -ListenerProcess $script:fakeProcesses[200]

$verdict = Test-MoyuRecordOwnership -Record $record -PortOwner $portOwner -ProcessLookup $lookup
Assert-True $verdict.Ok "wrapper/listener/端口 owner/创建时间/命令行/父链全部匹配时放行"
Assert-True ($record.version -eq 2) "记录包含 version=2"
Assert-True ($record.wrapperPid -ne $record.listenerPid) "wrapper 与 listener 分开记录"
Assert-True ($record.listenerPid -eq 200) "记录 listenerPid"
Assert-True ($record.ownershipToken -eq $ownershipToken) "记录 ownershipToken"

# 记录序列化回归：写入 JSON、读回 Hashtable，再用同一套身份校验确认归属。
# 这里不连接任何真实进程，只验证进程记录结构不会在落盘/回读时丢字段或改变类型。
$roundTripPath = Join-Path ([System.IO.Path]::GetTempPath()) ("moyu-ownership-" + [guid]::NewGuid().ToString("N") + ".json")
try {
  $stateDocument = [ordered]@{ version = 2; processes = [ordered]@{ server = $record } }
  Set-Content -LiteralPath $roundTripPath -Value ($stateDocument | ConvertTo-Json -Depth 12) -Encoding utf8
  $loadedState = Get-Content -LiteralPath $roundTripPath -Raw | ConvertFrom-Json -AsHashtable
  $loadedRecord = $loadedState["processes"]["server"]
  $roundTripVerdict = Test-MoyuRecordOwnership -Record $loadedRecord -PortOwner $portOwner -ProcessLookup $lookup
  Assert-True $roundTripVerdict.Ok "记录写入、读回后再次核验通过（原因：$($roundTripVerdict.Reasons -join '；')）"
  Assert-True ((ConvertTo-MoyuCreationTimeText $loadedRecord["wrapperCreationTime"]) -eq (ConvertTo-MoyuCreationTimeText $record.wrapperCreationTime)) "读回后保留 wrapper 创建时间的原始精度"
  Assert-True ((ConvertTo-MoyuCreationTimeText $loadedRecord["listenerCreationTime"]) -eq (ConvertTo-MoyuCreationTimeText $record.listenerCreationTime)) "读回后保留 listener 创建时间的原始精度"
} finally {
  if (Test-Path -LiteralPath $roundTripPath) { Remove-Item -LiteralPath $roundTripPath -Force }
}

# 同一时刻可能以不同 ISO 精度表达：记录里是 7 位小数，CIM 运行时也可能是 3 位。
# 必须按时间值比较并保留 100ns 精度，不能按字符串逐字比较。
$originalWrapperCreation = $script:fakeProcesses[100].CreationTime
$script:fakeProcesses[100].CreationTime = "2026-11-26T01:02:03.000Z"
$sameInstantVerdict = Test-MoyuRecordOwnership -Record $record -PortOwner $portOwner -ProcessLookup $lookup
Assert-True $sameInstantVerdict.Ok "同一创建时刻的不同 ISO 精度表示应通过"
$script:fakeProcesses[100].CreationTime = $originalWrapperCreation

$missingCreationRecord = $record | ConvertTo-Json -Depth 12 | ConvertFrom-Json -AsHashtable
$missingCreationRecord.Remove("listenerCreationTime")
$missingVerdict = Test-MoyuRecordOwnership -Record $missingCreationRecord -PortOwner $portOwner -ProcessLookup $lookup
Assert-True (-not $missingVerdict.Ok) "创建时间缺失时拒绝"
Assert-True (($missingVerdict.Reasons -join "；") -match "缺少字段") "创建时间缺失原因明确"

$invalidCreationRecord = $record | ConvertTo-Json -Depth 12 | ConvertFrom-Json -AsHashtable
$invalidCreationRecord["listenerCreationTime"] = "not-a-time"
$invalidVerdict = Test-MoyuRecordOwnership -Record $invalidCreationRecord -PortOwner $portOwner -ProcessLookup $lookup
Assert-True (-not $invalidVerdict.Ok) "创建时间无效时拒绝"
Assert-True (($invalidVerdict.Reasons -join "；") -match "无效") "创建时间无效原因明确"

$badPort = [pscustomobject]@{ Ok = $true; Pid = 999; Error = $null }
$verdict = Test-MoyuRecordOwnership -Record $record -PortOwner $badPort -ProcessLookup $lookup
Assert-True (-not $verdict.Ok) "端口被未知 PID 占用时拒绝"
Assert-True (($verdict.Reasons -join "；") -match "端口 owner") "端口不一致原因明确"

$originalCreation = $script:fakeProcesses[200].CreationTime
$script:fakeProcesses[200].CreationTime = "2026-11-26T09:09:09.0000000Z"
$verdict = Test-MoyuRecordOwnership -Record $record -PortOwner $portOwner -ProcessLookup $lookup
Assert-True (-not $verdict.Ok) "listener 创建时间变化（PID 复用）时拒绝"
Assert-True (($verdict.Reasons -join "；") -match "PID 可能已被系统复用") "PID 复用原因明确"
$script:fakeProcesses[200].CreationTime = $originalCreation

$originalParent = $script:fakeProcesses[200].ParentProcessId
$script:fakeProcesses[200].ParentProcessId = 777
$verdict = Test-MoyuRecordOwnership -Record $record -PortOwner $portOwner -ProcessLookup $lookup
Assert-True (-not $verdict.Ok) "listener 父链不包含 wrapper 时拒绝"
Assert-True (($verdict.Reasons -join "；") -match "父链不包含 wrapper") "父链不一致原因明确"
$script:fakeProcesses[200].ParentProcessId = $originalParent

$originalListenerCommand = $script:fakeProcesses[200].CommandLine
$script:fakeProcesses[200].CommandLine = "node other-project/main.js"
$verdict = Test-MoyuRecordOwnership -Record $record -PortOwner $portOwner -ProcessLookup $lookup
Assert-True (-not $verdict.Ok) "listener 命令行变化时拒绝"
Assert-True (($verdict.Reasons -join "；") -match "listener 命令行") "listener 命令行原因明确"
$script:fakeProcesses[200].CommandLine = $originalListenerCommand

$originalWrapperCommand = $script:fakeProcesses[100].CommandLine
$script:fakeProcesses[100].CommandLine = "cmd.exe /c node other-project/main.js"
$verdict = Test-MoyuRecordOwnership -Record $record -PortOwner $portOwner -ProcessLookup $lookup
Assert-True (-not $verdict.Ok) "wrapper 命令行缺少项目路径/token 时拒绝"
Assert-True (($verdict.Reasons -join "；") -match "项目路径|ownershipToken") "wrapper 命令行原因明确"
$script:fakeProcesses[100].CommandLine = $originalWrapperCommand

$legacy = [ordered]@{ pid = 100; port = 3000; startedAt = "2026-11-26T01:02:03Z" }
$verdict = Test-MoyuRecordOwnership -Record $legacy -PortOwner $portOwner -ProcessLookup $lookup
Assert-True (-not $verdict.Ok) "旧格式记录无法确认所有权时拒绝"

$throwLookup = { param($processId) throw "query failed" }
$verdict = Test-MoyuRecordOwnership -Record $record -PortOwner $portOwner -ProcessLookup $throwLookup
Assert-True (-not $verdict.Ok) "进程查询失败时 fail closed"
Assert-True (($verdict.Reasons -join "；") -match "查询失败") "查询失败原因明确"

$stoppedPort = [pscustomobject]@{ Ok = $true; Pid = 0; Error = $null }
$stopOutcome = Test-MoyuStopOutcome -Record $record -PortOwner $stoppedPort -ProcessLookup $lookup
Assert-True (-not $stopOutcome.Ok) "杀进程后 wrapper/listener 仍存在时不算停止成功"

$emptyLookup = { param($processId) $null }
$stopOutcome = Test-MoyuStopOutcome -Record $record -PortOwner $stoppedPort -ProcessLookup $emptyLookup
Assert-True $stopOutcome.Ok "wrapper/listener 都退出且端口空闲时确认停止成功"

$stopOutcome = Test-MoyuStopOutcome -Record $record -PortOwner $portOwner -ProcessLookup $emptyLookup
Assert-True (-not $stopOutcome.Ok) "端口仍被 listener 占用时不算停止成功"

$queryFailPort = [pscustomobject]@{ Ok = $false; Pid = 0; Error = "access denied" }
$stopOutcome = Test-MoyuStopOutcome -Record $record -PortOwner $queryFailPort -ProcessLookup $emptyLookup
Assert-True (-not $stopOutcome.Ok) "停止后端口查询失败时不算成功"

Assert-True ((Get-MoyuRecordDisposition -TaskkillExitCode 1 -StopOutcome $stopOutcome) -eq "Keep") "taskkill 非 0 退出码保留记录"
Assert-True ((Get-MoyuRecordDisposition -TaskkillExitCode 0 -StopOutcome $stopOutcome) -eq "Keep") "未确认退出保留记录"
$successOutcome = [pscustomobject]@{ Ok = $true; Reasons = @() }
Assert-True ((Get-MoyuRecordDisposition -TaskkillExitCode 0 -StopOutcome $successOutcome) -eq "Remove") "taskkill 成功且确认退出才移除记录"

Write-Host "OK: $script:passed 项进程所有权断言通过（未操作真实进程）"
