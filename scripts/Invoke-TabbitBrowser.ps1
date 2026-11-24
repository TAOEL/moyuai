# 运行 Tabbit CLI 的 JavaScript 任务
# 为什么需要这层封装：Tabbit CLI 在 Windows 上要求固定一个实例，并把多行 JS 从 stdin 喂进去；
# 直接让 PowerShell 管道传中文/多行内容容易被编码破坏，所以这里统一切到 UTF-8 文件，再交给 CLI。
param(
    [Parameter(Mandatory = $true)]
    [string]$ScriptPath,

    [Parameter(Mandatory = $true)]
    [string]$TaskName,

    [int]$TimeoutMs = 20000,

    [switch]$Finish,

    [switch]$Discard,

    [string]$TabbitCliPath
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($TaskName)) {
    throw 'TaskName 不能为空。'
}
if ($TaskName.Contains('"')) {
    throw 'TaskName 不能包含双引号。'
}
if ($TimeoutMs -le 0) {
    throw "TimeoutMs 必须是正整数，当前为 $TimeoutMs。"
}

if (-not $TabbitCliPath) {
    $TabbitCliPath = Join-Path $env:LOCALAPPDATA 'Tabbit\LocalAgent\bin\tabbit-cli.exe'
}
if (-not (Test-Path -LiteralPath $TabbitCliPath)) {
    throw "找不到 Tabbit CLI: $TabbitCliPath"
}

$resolvedScript = (Resolve-Path -LiteralPath $ScriptPath -ErrorAction Stop).Path
if ([IO.Path]::GetExtension($resolvedScript) -notin @('.js', '.mjs')) {
    throw "只接受 .js 或 .mjs 任务脚本: $resolvedScript"
}

$tempDir = Join-Path $env:TEMP ("tabbit-run-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempDir -Force | Out-Null
$diagnoseOut = Join-Path $tempDir 'diagnose.json'
$diagnoseErr = Join-Path $tempDir 'diagnose.err'
$stdoutPath = Join-Path $tempDir 'nodejs.out'
$stderrPath = Join-Path $tempDir 'nodejs.err'
$finishErr = Join-Path $tempDir 'finish.err'
$taskStarted = $false
$oldInstance = $env:TABBIT_PLAYWRIGHT_INSTANCE

try {
    # 先让 CLI 选出一个实例；stdout 被丢弃，只从 stderr 读实例 ID。
    & $TabbitCliPath diagnose > $diagnoseOut 2> $diagnoseErr
    if ($LASTEXITCODE -ne 0) {
        $diagText = if (Test-Path -LiteralPath $diagnoseErr) { Get-Content -LiteralPath $diagnoseErr -Raw } else { '' }
        throw "Tabbit CLI 连接失败，退出码 $LASTEXITCODE`n$diagText"
    }

    $diagErrText = if (Test-Path -LiteralPath $diagnoseErr) { Get-Content -LiteralPath $diagnoseErr -Raw } else { '' }
    if ($diagErrText -match 'TABBIT_PLAYWRIGHT_INSTANCE=([0-9A-Fa-f]{16})') {
        $instance = $Matches[1]
    }
    elseif ($oldInstance) {
        $instance = $oldInstance
    }
    else {
        throw '没有从 Tabbit CLI 读到实例 ID，也没有可用的 TABBIT_PLAYWRIGHT_INSTANCE。'
    }
    $env:TABBIT_PLAYWRIGHT_INSTANCE = $instance

    $requestId = 'tab-' + (Get-Date -Format 'yyyyMMddHHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
    $argList = @(
        'nodejs',
        '--task', ('"' + $TaskName + '"'),
        '--request-id', $requestId,
        '--timeout-ms', [string]$TimeoutMs
    )

    $taskStarted = $true
    $proc = Start-Process -FilePath $TabbitCliPath `
        -ArgumentList $argList `
        -RedirectStandardInput $resolvedScript `
        -RedirectStandardOutput $stdoutPath `
        -RedirectStandardError $stderrPath `
        -NoNewWindow -Wait -PassThru

    if ($proc.ExitCode -ne 0) {
        $stdoutText = if (Test-Path -LiteralPath $stdoutPath) { Get-Content -LiteralPath $stdoutPath -Raw } else { '' }
        $stderrText = if (Test-Path -LiteralPath $stderrPath) { Get-Content -LiteralPath $stderrPath -Raw } else { '' }
        throw "tabbit-cli nodejs 失败，退出码 $($proc.ExitCode)`n$stderrText`n$stdoutText"
    }

    $stdout = if (Test-Path -LiteralPath $stdoutPath) { Get-Content -LiteralPath $stdoutPath -Raw } else { '' }
    if ([string]::IsNullOrWhiteSpace($stdout)) {
        throw 'tabbit-cli nodejs 没有返回 JSON 结果。'
    }
    Write-Output $stdout
}
finally {
    if ($Finish -and $taskStarted) {
        $finishArgs = @('finish', '--task', $TaskName)
        if ($Discard) { $finishArgs += '--discard' }
        try {
            & $TabbitCliPath @finishArgs > $null 2> $finishErr
            if ($LASTEXITCODE -ne 0) {
                $finishText = if (Test-Path -LiteralPath $finishErr) { Get-Content -LiteralPath $finishErr -Raw } else { '' }
                Write-Warning "Tabbit 任务收尾失败，退出码 $LASTEXITCODE。$finishText"
            }
        }
        catch {
            Write-Warning "Tabbit 任务收尾异常：$($_.Exception.Message)"
        }
    }

    if ($null -eq $oldInstance) {
        Remove-Item Env:TABBIT_PLAYWRIGHT_INSTANCE -ErrorAction SilentlyContinue
    }
    else {
        $env:TABBIT_PLAYWRIGHT_INSTANCE = $oldInstance
    }

    foreach ($file in @($diagnoseOut, $diagnoseErr, $stdoutPath, $stderrPath, $finishErr)) {
        if (Test-Path -LiteralPath $file) {
            Remove-Item -LiteralPath $file -ErrorAction SilentlyContinue
        }
    }
    if (Test-Path -LiteralPath $tempDir) {
        Remove-Item -LiteralPath $tempDir -ErrorAction SilentlyContinue
    }
}
