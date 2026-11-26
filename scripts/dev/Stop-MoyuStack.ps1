param(
  [switch]$IncludeVerify,
  [switch]$IncludeAdmin,
  [string]$PidsFile,
  [string[]]$KnownKeys = @("server", "web", "verify", "admin")
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "MoyuProcessOwnership.ps1")

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path

$dailyPidFile = Join-Path $repoRoot "artifacts\run\pids.json"
if ($PSBoundParameters.ContainsKey("KnownKeys")) {
  # 自定义 key 模式使用启停共用的测试路径守卫；漏传时绝不能退回日常记录。
  $testPath = Resolve-MoyuTestPidsPath -Path $PidsFile -RepoRoot $repoRoot -Mode "Stop -KnownKeys"
  $pidFile = $testPath.PidsFile
} elseif ([string]::IsNullOrWhiteSpace($PidsFile)) {
  $pidFile = $dailyPidFile
} else {
  $pidFile = [System.IO.Path]::GetFullPath($PidsFile)
}
if (-not (Test-Path -LiteralPath $pidFile)) {
  Write-Host "[skip] 没有 PID 记录：$pidFile"
  exit 0
}

function Read-MoyuStateFile {
  try {
    $raw = Get-Content -LiteralPath $pidFile -Raw | ConvertFrom-Json -AsHashtable
  } catch {
    throw "pids.json 解析失败，拒绝停止任何进程：$($_.Exception.Message)"
  }
  if ($null -eq $raw -or ($raw -is [System.Collections.IDictionary] -and $raw.Count -eq 0)) {
    return [pscustomobject]@{ Version = 2; Processes = [ordered]@{}; Legacy = $false }
  }
  if ($raw -is [System.Collections.IDictionary] -and $raw.Contains("version") -and [int]$raw["version"] -eq 2 -and $raw.Contains("processes") -and $raw["processes"] -is [System.Collections.IDictionary]) {
    return [pscustomobject]@{ Version = 2; Processes = $raw["processes"]; Legacy = $false }
  }
  return [pscustomobject]@{ Version = 0; Processes = [ordered]@{}; Legacy = $true }
}

function Save-MoyuStateFile {
  param([System.Collections.IDictionary]$Processes)
  $document = [ordered]@{ version = 2; processes = $Processes }
  $json = $document | ConvertTo-Json -Depth 12
  $tempFile = "$pidFile.tmp"
  Set-Content -LiteralPath $tempFile -Value $json -Encoding utf8
  Move-Item -LiteralPath $tempFile -Destination $pidFile -Force
}

$state = Read-MoyuStateFile
if ($state.Legacy) {
  Write-Host "[warn] pids.json 是旧格式，无法核验 wrapper/listener 所有权；保留文件，不停止任何进程"
  exit 2
}
$processes = $state.Processes
$remaining = [ordered]@{}
foreach ($key in $processes.Keys) { $remaining[$key] = $processes[$key] }

$processLookup = { param($processId) Get-MoyuProcessInfo -ProcessId $processId }
# 允许从命令行传 "lifecycle,bad" 这样的逗号列表，方便隔离测试；默认仍是四个生产 key。
$knownKeys = @($KnownKeys | ForEach-Object { $_ -split "," } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$script:failedKeys = New-Object System.Collections.Generic.List[string]

function Stop-One {
  param([string]$Key, $Record)

  $version = Get-MoyuRecordValue -Record $Record -Name "version"
  if ($null -eq $Record -or $null -eq $version -or [int]$version -ne 2) {
    Write-Host "[warn] $Key 记录不是 v2 所有权结构；保留记录，不停止"
    return $false
  }

  $port = [int](Get-MoyuRecordValue -Record $Record -Name "port")
  $portOwner = Get-MoyuPortOwner -Port $port
  if (-not $portOwner.Ok) {
    Write-Host "[warn] $Key 端口 $port owner 查询失败；保留记录，不停止：$($portOwner.Error)"
    return $false
  }

  # 杀之前再次核验：PID 存在、创建时间、进程名/路径、命令行、端口 owner、父链；
  # 任何一项不一致都 fail closed，绝不凭宽泛正则匹配就结束进程。
  $verdict = Test-MoyuRecordOwnership -Record $Record -PortOwner $portOwner -ProcessLookup $processLookup
  if (-not $verdict.Ok) {
    Write-Host "[warn] $Key 所有权核验失败；保留记录，不停止。原因：$($verdict.Reasons -join '；')"
    return $false
  }

  $wrapperPid = [int](Get-MoyuRecordValue -Record $Record -Name "wrapperPid")
  $killOutput = & taskkill.exe /PID $wrapperPid /T /F 2>&1 | Out-String
  $killExitCode = $LASTEXITCODE
  if ($killExitCode -ne 0) {
    Write-Host "[warn] $Key taskkill 失败（exit=$killExitCode）；保留记录，不视为已停止。输出：$($killOutput.Trim())"
    return $false
  }

  $outcome = $null
  for ($attempt = 0; $attempt -lt 10; $attempt += 1) {
    Start-Sleep -Milliseconds 300
    $afterOwner = Get-MoyuPortOwner -Port $port
    $outcome = Test-MoyuStopOutcome -Record $Record -PortOwner $afterOwner -ProcessLookup $processLookup
    if ($outcome.Ok) { break }
  }

  $disposition = Get-MoyuRecordDisposition -TaskkillExitCode $killExitCode -StopOutcome $outcome
  if ($disposition -ne "Remove") {
    Write-Host "[warn] $Key taskkill 已返回成功，但未确认目标进程/端口完全退出；保留记录。原因：$($outcome.Reasons -join '；')"
    return $false
  }

  Write-Host "[stop] $Key wrapperPid=$wrapperPid listenerPid=$([int](Get-MoyuRecordValue -Record $Record -Name 'listenerPid')) port=$port"
  return $true
}

foreach ($key in @($processes.Keys)) {
  if ($key -notin $knownKeys) {
    Write-Host "[warn] 未知记录 key=$key；保留，不停止"
    continue
  }
  if ($key -eq "verify" -and -not $IncludeVerify) {
    Write-Host "[keep] verify 未加 -IncludeVerify；保留记录，不停止"
    continue
  }
  if ($key -eq "admin" -and -not $IncludeAdmin) {
    Write-Host "[keep] admin 未加 -IncludeAdmin；保留记录，不停止"
    continue
  }

  try {
    $stopped = Stop-One -Key $key -Record $processes[$key]
  } catch {
    # 单项内部异常也必须归入失败，不能让一个坏记录中断后面其他项的停止。
    Write-Host "[warn] $key 停止过程异常；保留记录，不停止。原因：$($_.Exception.Message)"
    $stopped = $false
  }
  if ($stopped) {
    $remaining.Remove($key)
  } else {
    $script:failedKeys.Add($key)
  }
  # 每处理一项就落盘：即使脚本随后异常退出，成功停止的记录也不会残留。
  Save-MoyuStateFile -Processes $remaining
}

Save-MoyuStateFile -Processes $remaining
if ($script:failedKeys.Count -gt 0) {
  # 请求停止的服务有任一项失败：保留失败记录，继续处理了其他项，但整体必须返回非零。
  Write-Host "[fail] 未停止记录：$($script:failedKeys -join ', ')"
  exit 1
}
Write-Host "[ok] 已按所有权核验停止记录中的进程；未确认的记录已保留，未记录的服务不会被动"
exit 0
