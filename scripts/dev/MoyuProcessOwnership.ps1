# 墨鱼本地栈进程所有权工具。
#
# 为什么要有这个文件：
# - Start-MoyuStack 用 cmd.exe 包装启动服务，记录的 PID 是 cmd wrapper，不是真正监听端口的 node；
# - Stop-MoyuStack 不能只凭一个 PID 或宽泛正则杀进程，否则 PID 被系统复用时会误杀别的项目；
# - 这里把“记录是否仍属于我们”的判断收成可注入、可单测的纯逻辑，Stop 只负责执行杀进程。
#
# 注意：本文件只定义函数，不执行任何停止/启动动作。

function Get-MoyuProcessInfo {
    param([Parameter(Mandatory = $true)][int]$ProcessId)

    # ErrorAction Stop：查询失败必须让调用方 fail closed，不能把“查不到”当成“进程已退出”。
    $proc = Get-CimInstance -ClassName Win32_Process -Filter "ProcessId=$ProcessId" -ErrorAction Stop
    if (-not $proc) { return $null }

    return [pscustomobject]@{
        ProcessId       = [int]$proc.ProcessId
        ParentProcessId = [int]$proc.ParentProcessId
        Name            = [string]$proc.Name
        ExecutablePath  = [string]$proc.ExecutablePath
        CommandLine     = [string]$proc.CommandLine
        CreationTime    = ([datetime]$proc.CreationDate).ToUniversalTime().ToString("o")
    }
}

function Get-MoyuPortOwner {
    param([Parameter(Mandatory = $true)][int]$Port)

    try {
        # 直接用 CIM 查询，不依赖 Get-NetTCPConnection 在“没有匹配对象”时的英文报错文本；
        # 中文系统上那句报错可能被本地化，靠字符串判断会把空闲端口误判成查询失败。
        $connection = Get-CimInstance -Namespace "root/StandardCimv2" `
            -ClassName "MSFT_NetTCPConnection" `
            -Filter "LocalPort=$Port AND State=2" `
            -ErrorAction Stop |
            Select-Object -First 1
        if (-not $connection) {
            return [pscustomobject]@{ Ok = $true; Pid = 0; Error = $null }
        }
        return [pscustomobject]@{ Ok = $true; Pid = [int]$connection.OwningProcess; Error = $null }
    } catch {
        # 查询失败不等于端口空闲；调用方必须保留记录并报告，不能继续启动或删除记录。
        return [pscustomobject]@{ Ok = $false; Pid = 0; Error = $_.Exception.Message }
    }
}

function Assert-MoyuPathChainWithoutReparsePoint {
    param(
        [Parameter(Mandatory = $true)][string]$BasePath,
        [Parameter(Mandatory = $true)][string]$TargetPath,
        [Parameter(Mandatory = $true)][string]$Mode
    )

    # 从 BasePath 到 TargetPath 的每一段都必须检查；只查文件本身会漏掉父目录链接，
    # 只查测试记录目录会漏掉 test-runs 本身、run/logs 以及输出日志文件。
    $baseFull = [System.IO.Path]::GetFullPath($BasePath)
    $targetFull = [System.IO.Path]::GetFullPath($TargetPath)
    $basePrefix = $baseFull
    if (-not $basePrefix.EndsWith("\") -and -not $basePrefix.EndsWith("/")) {
        $basePrefix += [System.IO.Path]::DirectorySeparatorChar
    }
    if (-not $targetFull.Equals($baseFull, [System.StringComparison]::OrdinalIgnoreCase) -and
        -not $targetFull.StartsWith($basePrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "$Mode 的路径必须位于 $baseFull 下；当前：$targetFull"
    }

    if (Test-Path -LiteralPath $baseFull) {
        $baseItem = Get-Item -LiteralPath $baseFull -Force -ErrorAction Stop
        if (($baseItem.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "$Mode 的路径包含链接/重解析点，可能指向别处；拒绝：$baseFull"
        }
    }
    $relative = $targetFull.Substring($baseFull.Length).TrimStart([char[]]@("\", "/"))
    if ([string]::IsNullOrWhiteSpace($relative)) { return }
    $current = $baseFull
    foreach ($segment in ($relative -split "[\\/]")) {
        if ([string]::IsNullOrWhiteSpace($segment)) { continue }
        $current = Join-Path $current $segment
        if (-not (Test-Path -LiteralPath $current)) { continue }
        $item = Get-Item -LiteralPath $current -Force -ErrorAction Stop
        if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "$Mode 的路径包含链接/重解析点，可能指向别处；拒绝：$current"
        }
    }
}

function Resolve-MoyuTestPidsPath {
    param(
        # Path 允许空串进入函数体，由函数自己给出“必须显式指定”的业务错误，
        # 而不是让 PowerShell 参数绑定先抛一句无法指向测试目录的英文错误。
        [Parameter(Mandatory = $true)][AllowEmptyString()][string]$Path,
        [Parameter(Mandatory = $true)][string]$RepoRoot,
        [Parameter(Mandatory = $true)][string]$Mode,
        # Start 需要同时锁定实际要用的 run/logs/输出日志；Stop 不传 Key/Port 时只检查记录路径。
        [string]$Key,
        [int]$Port = 0
    )

    # 测试模式的唯一路径守卫：Start/Stop 共用，且在读写 pids 之前调用。
    # 记录目录、记录文件、记录文件旁的临时写入位置都必须在同一次检查内确认，
    # 防止只检查文件路径、却让日志/临时文件落到日常目录或测试目录之外。
    if ([string]::IsNullOrWhiteSpace($Path)) {
        throw "$Mode 必须显式指定 -PidsFile；测试记录/日志/临时文件必须位于仓库 artifacts\test-runs 下，不能使用日常记录"
    }

    $repoRootFull = [System.IO.Path]::GetFullPath($RepoRoot)
    $testRoot = [System.IO.Path]::GetFullPath((Join-Path $repoRootFull "artifacts\test-runs"))
    $dailyPath = [System.IO.Path]::GetFullPath((Join-Path $repoRootFull "artifacts\run\pids.json"))
    if ([System.IO.Path]::IsPathRooted($Path)) {
        $fullPath = [System.IO.Path]::GetFullPath($Path)
    } else {
        $fullPath = [System.IO.Path]::GetFullPath((Join-Path $repoRootFull $Path))
    }
    if ([string]::Equals($fullPath, $dailyPath, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "$Mode 不能使用日常记录路径：$dailyPath；测试记录/日志/临时文件必须位于 artifacts\test-runs 下"
    }

    $recordDirectory = [System.IO.Path]::GetDirectoryName($fullPath)
    $tempFile = "$fullPath.tmp"
    $testPrefix = $testRoot
    if (-not $testPrefix.EndsWith("\") -and -not $testPrefix.EndsWith("/")) {
        $testPrefix += [System.IO.Path]::DirectorySeparatorChar
    }
    if (-not $recordDirectory.Equals($testRoot, [System.StringComparison]::OrdinalIgnoreCase) -and
        -not $recordDirectory.StartsWith($testPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "$Mode 的记录目录必须位于 $testRoot 下；当前：$recordDirectory"
    }
    if (-not $fullPath.StartsWith($testPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "$Mode 的 -PidsFile 必须位于 $testRoot 下；当前：$fullPath"
    }
    if (-not $tempFile.StartsWith($testPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "$Mode 的临时写入路径必须位于 $testRoot 下；当前：$tempFile"
    }

    $runDirectory = $null
    $logDirectory = $null
    $outputLog = $null
    $errorLog = $null
    $hasRuntimePaths = -not [string]::IsNullOrWhiteSpace($Key) -and $Port -gt 0
    if ($hasRuntimePaths) {
        $runDirectory = Join-Path $recordDirectory "run"
        $logDirectory = Join-Path $recordDirectory "logs"
        $outputLog = Join-Path $logDirectory "$Key-$Port.out.log"
        $errorLog = Join-Path $logDirectory "$Key-$Port.err.log"
    }

    # 从仓根到 test-runs（包含 test-runs 本身）逐段检查，避免 artifacts 或 test-runs
    # 本身就是 junction/symlink，导致后续所有检查都落在一个别处目录上。
    Assert-MoyuPathChainWithoutReparsePoint -BasePath $repoRootFull -TargetPath $testRoot -Mode $Mode

    # 记录目录、记录文件和临时写入位置必须共享同一条“不跟随链接”的检查。
    foreach ($candidate in @($recordDirectory, $fullPath, $tempFile)) {
        Assert-MoyuPathChainWithoutReparsePoint -BasePath $testRoot -TargetPath $candidate -Mode $Mode
    }

    if ($hasRuntimePaths) {
        # Start 实际要创建的 run/logs 以及两个输出日志文件也必须在同一次检查内，
        # 不能只检查 pids 路径而让日志目录指到测试目录外。
        foreach ($runtimeCandidate in @($runDirectory, $logDirectory, $outputLog, $errorLog)) {
            Assert-MoyuPathChainWithoutReparsePoint -BasePath $testRoot -TargetPath $runtimeCandidate -Mode $Mode
        }
    }

    return [pscustomobject]@{
        PidsFile         = $fullPath
        RecordDirectory  = $recordDirectory
        TempFile         = $tempFile
        TestRoot         = $testRoot
        RunDirectory     = $runDirectory
        LogDirectory     = $logDirectory
        OutputLog        = $outputLog
        ErrorLog         = $errorLog
    }
}

function New-MoyuLauncherCommand {
    param(
        [Parameter(Mandatory = $true)][string]$OwnershipToken,
        [Parameter(Mandatory = $true)][string]$WorkingDirectory,
        [Parameter(Mandatory = $true)][string]$CommandLine
    )

    # set "VAR=value" 比裸 set 更稳：路径/命令里出现特殊字符时不会被 cmd 提前截断。
    return "set `"MOYU_STACK_OWNER_TOKEN=$OwnershipToken`" && cd /d `"$WorkingDirectory`" && $CommandLine"
}

function Get-MoyuRecordValue {
    param(
        [Parameter(Mandatory = $true)]$Record,
        [Parameter(Mandatory = $true)][string]$Name
    )

    if ($null -eq $Record) { return $null }
    if ($Record -is [System.Collections.IDictionary]) {
        if ($Record.Contains($Name)) { return $Record[$Name] }
        return $null
    }
    if ($Record.PSObject.Properties.Name -contains $Name) { return $Record.$Name }
    return $null
}

function ConvertTo-MoyuCreationTimeText {
    param($Value)

    # ConvertFrom-Json 会把 ISO 时间字符串还原成 DateTime，直接 ToString() 会丢掉原始格式；
    # 这里统一转回 UTC 的 round-trip 文本，保证记录读回后仍能和 CIM 创建时间比较。
    if ($null -eq $Value) { return $null }
    if ($Value -is [DateTimeOffset]) { return $Value.UtcDateTime.ToString("o") }
    if ($Value -is [DateTime]) { return ([DateTime]$Value).ToUniversalTime().ToString("o") }
    return [string]$Value
}

function ConvertTo-MoyuCreationTimeTicks {
    param([string]$Value)

    # 只接受可解析的时间文本；空值/非法值返回 $null，由调用方 fail closed。
    # 比较 ticks（100ns）而不是秒或字符串，避免不同 ISO 小数位数把同一时刻误判为 PID 复用。
    if ([string]::IsNullOrWhiteSpace($Value)) { return $null }
    $parsed = [DateTimeOffset]::MinValue
    $styles = [System.Globalization.DateTimeStyles]::AllowWhiteSpaces -bor [System.Globalization.DateTimeStyles]::RoundtripKind
    if (-not [DateTimeOffset]::TryParse($Value, [System.Globalization.CultureInfo]::InvariantCulture, $styles, [ref]$parsed)) {
        return $null
    }
    return $parsed.UtcDateTime.Ticks
}

function New-MoyuOwnershipRecord {
    param(
        [Parameter(Mandatory = $true)][string]$Key,
        [Parameter(Mandatory = $true)][int]$Port,
        [Parameter(Mandatory = $true)][string]$ProjectPath,
        [Parameter(Mandatory = $true)][string]$Root,
        [Parameter(Mandatory = $true)][string]$OwnershipToken,
        [Parameter(Mandatory = $true)]$WrapperProcess,
        [Parameter(Mandatory = $true)]$ListenerProcess
    )

    if (-not $WrapperProcess -or -not $ListenerProcess) {
        throw "无法建立进程记录：wrapper 或 listener 进程信息为空"
    }

    return [ordered]@{
        version             = 2
        key                 = $Key
        wrapperPid          = [int]$WrapperProcess.ProcessId
        listenerPid         = [int]$ListenerProcess.ProcessId
        port                = [int]$Port
        projectPath         = $ProjectPath
        root                = $Root
        startedAt           = [DateTime]::UtcNow.ToString("o")
        wrapperCreationTime = ConvertTo-MoyuCreationTimeText $WrapperProcess.CreationTime
        listenerCreationTime = ConvertTo-MoyuCreationTimeText $ListenerProcess.CreationTime
        wrapperName         = [string]$WrapperProcess.Name
        wrapperPath         = [string]$WrapperProcess.ExecutablePath
        listenerName        = [string]$ListenerProcess.Name
        listenerPath        = [string]$ListenerProcess.ExecutablePath
        wrapperCommandLine  = [string]$WrapperProcess.CommandLine
        listenerCommandLine = [string]$ListenerProcess.CommandLine
        ownershipToken      = $OwnershipToken
    }
}

function Get-MoyuProcessAncestorChain {
    param(
        [Parameter(Mandatory = $true)][int]$ProcessId,
        [Parameter(Mandatory = $true)][scriptblock]$ProcessLookup,
        [int]$MaxDepth = 8
    )

    $chain = @()
    $current = $ProcessId
    for ($depth = 0; $depth -lt $MaxDepth; $depth += 1) {
        $info = & $ProcessLookup $current
        if ($null -eq $info) { break }
        $parent = [int]$info.ParentProcessId
        if ($parent -le 0) { break }
        $chain += $parent
        $current = $parent
    }
    return $chain
}

function Test-MoyuRecordOwnership {
    param(
        [Parameter(Mandatory = $true)]$Record,
        [Parameter(Mandatory = $true)]$PortOwner,
        [Parameter(Mandatory = $true)][scriptblock]$ProcessLookup
    )

    $reasons = New-Object System.Collections.Generic.List[string]

    $version = Get-MoyuRecordValue -Record $Record -Name "version"
    if ($null -eq $Record -or $null -eq $version -or [int]$version -ne 2) {
        return [pscustomobject]@{ Ok = $false; Reasons = @("记录不是 v2 所有权结构，无法确认归属") }
    }

    $wrapperPid = Get-MoyuRecordValue -Record $Record -Name "wrapperPid"
    $listenerPid = Get-MoyuRecordValue -Record $Record -Name "listenerPid"
    $port = Get-MoyuRecordValue -Record $Record -Name "port"
    $projectPath = [string](Get-MoyuRecordValue -Record $Record -Name "projectPath")
    $wrapperCreationTime = ConvertTo-MoyuCreationTimeText (Get-MoyuRecordValue -Record $Record -Name "wrapperCreationTime")
    $listenerCreationTime = ConvertTo-MoyuCreationTimeText (Get-MoyuRecordValue -Record $Record -Name "listenerCreationTime")
    $wrapperName = [string](Get-MoyuRecordValue -Record $Record -Name "wrapperName")
    $wrapperPath = [string](Get-MoyuRecordValue -Record $Record -Name "wrapperPath")
    $listenerName = [string](Get-MoyuRecordValue -Record $Record -Name "listenerName")
    $listenerPath = [string](Get-MoyuRecordValue -Record $Record -Name "listenerPath")
    $wrapperCommandLine = [string](Get-MoyuRecordValue -Record $Record -Name "wrapperCommandLine")
    $listenerCommandLine = [string](Get-MoyuRecordValue -Record $Record -Name "listenerCommandLine")
    $ownershipToken = [string](Get-MoyuRecordValue -Record $Record -Name "ownershipToken")

    foreach ($pair in @(
        @{ Name = "wrapperPid"; Value = $wrapperPid },
        @{ Name = "listenerPid"; Value = $listenerPid },
        @{ Name = "port"; Value = $port },
        @{ Name = "projectPath"; Value = $projectPath },
        @{ Name = "wrapperCreationTime"; Value = $wrapperCreationTime },
        @{ Name = "listenerCreationTime"; Value = $listenerCreationTime },
        @{ Name = "wrapperName"; Value = $wrapperName },
        @{ Name = "wrapperPath"; Value = $wrapperPath },
        @{ Name = "listenerName"; Value = $listenerName },
        @{ Name = "listenerPath"; Value = $listenerPath },
        @{ Name = "wrapperCommandLine"; Value = $wrapperCommandLine },
        @{ Name = "listenerCommandLine"; Value = $listenerCommandLine },
        @{ Name = "ownershipToken"; Value = $ownershipToken }
    )) {
        if ($null -eq $pair.Value -or [string]::IsNullOrWhiteSpace([string]$pair.Value)) {
            $reasons.Add("记录缺少字段 $($pair.Name)")
        }
    }
    if ($reasons.Count -gt 0) {
        return [pscustomobject]@{ Ok = $false; Reasons = $reasons.ToArray() }
    }

    if ($null -eq $PortOwner -or -not $PortOwner.Ok) {
        $reasons.Add("端口 owner 查询失败：$($PortOwner.Error)")
        return [pscustomobject]@{ Ok = $false; Reasons = $reasons.ToArray() }
    }
    if ([int]$PortOwner.Pid -ne [int]$listenerPid) {
        $reasons.Add("端口 owner=$($PortOwner.Pid) 与记录 listenerPid=$listenerPid 不一致")
    }

    try {
        $wrapper = & $ProcessLookup ([int]$wrapperPid)
        $listener = & $ProcessLookup ([int]$listenerPid)
    } catch {
        $reasons.Add("进程信息查询失败：$($_.Exception.Message)")
        return [pscustomobject]@{ Ok = $false; Reasons = $reasons.ToArray() }
    }

    if ($null -eq $wrapper) {
        $reasons.Add("wrapper PID $wrapperPid 已不存在")
    }
    if ($null -eq $listener) {
        $reasons.Add("listener PID $listenerPid 已不存在")
    }
    if ($reasons.Count -gt 0) {
        return [pscustomobject]@{ Ok = $false; Reasons = $reasons.ToArray() }
    }

    $wrapperRecordTicks = ConvertTo-MoyuCreationTimeTicks $wrapperCreationTime
    $listenerRecordTicks = ConvertTo-MoyuCreationTimeTicks $listenerCreationTime
    $wrapperProcessTicks = ConvertTo-MoyuCreationTimeTicks (ConvertTo-MoyuCreationTimeText $wrapper.CreationTime)
    $listenerProcessTicks = ConvertTo-MoyuCreationTimeTicks (ConvertTo-MoyuCreationTimeText $listener.CreationTime)

    if ($null -eq $wrapperRecordTicks) { $reasons.Add("wrapper 创建时间无效，无法确认 PID 未被复用") }
    if ($null -eq $listenerRecordTicks) { $reasons.Add("listener 创建时间无效，无法确认 PID 未被复用") }
    if ($null -eq $wrapperProcessTicks) { $reasons.Add("wrapper 进程创建时间无效，无法确认 PID 未被复用") }
    if ($null -eq $listenerProcessTicks) { $reasons.Add("listener 进程创建时间无效，无法确认 PID 未被复用") }
    if ($null -ne $wrapperRecordTicks -and $null -ne $wrapperProcessTicks -and $wrapperRecordTicks -ne $wrapperProcessTicks) {
        $reasons.Add("wrapper 创建时间变化，PID 可能已被系统复用")
    }
    if ($null -ne $listenerRecordTicks -and $null -ne $listenerProcessTicks -and $listenerRecordTicks -ne $listenerProcessTicks) {
        $reasons.Add("listener 创建时间变化，PID 可能已被系统复用")
    }
    if ([string]$wrapper.Name -ne $wrapperName -or [string]$listener.Name -ne $listenerName) {
        $reasons.Add("进程名与记录不一致（wrapper/listener）")
    }
    if ([string]$wrapper.ExecutablePath -ne $wrapperPath -or [string]$listener.ExecutablePath -ne $listenerPath) {
        $reasons.Add("可执行文件路径与记录不一致（wrapper/listener）")
    }
    if ([string]$wrapper.CommandLine -ne $wrapperCommandLine) {
        $reasons.Add("wrapper 命令行与记录不一致")
    }
    if ([string]$listener.CommandLine -ne $listenerCommandLine) {
        $reasons.Add("listener 命令行与记录不一致")
    }

    if ($projectPath.Length -gt 0) {
        if ([string]$wrapper.CommandLine -notmatch [regex]::Escape($projectPath)) {
            $reasons.Add("wrapper 命令行不包含记录中的项目路径")
        }
    }
    if ($ownershipToken.Length -gt 0) {
        if ([string]$wrapper.CommandLine -notmatch [regex]::Escape($ownershipToken)) {
            $reasons.Add("wrapper 命令行不包含本次启动的 ownershipToken")
        }
    }

    try {
        $ancestors = Get-MoyuProcessAncestorChain -ProcessId ([int]$listenerPid) -ProcessLookup $ProcessLookup
    } catch {
        $reasons.Add("进程父链查询失败：$($_.Exception.Message)")
        return [pscustomobject]@{ Ok = $false; Reasons = $reasons.ToArray() }
    }
    if (-not ($ancestors -contains [int]$wrapperPid)) {
        $reasons.Add("listener 的父链不包含 wrapper，无法证明 wrapper/listener 属于同一次启动")
    }

    return [pscustomobject]@{ Ok = ($reasons.Count -eq 0); Reasons = $reasons.ToArray() }
}

function Test-MoyuStopOutcome {
    param(
        [Parameter(Mandatory = $true)]$Record,
        [Parameter(Mandatory = $true)]$PortOwner,
        [Parameter(Mandatory = $true)][scriptblock]$ProcessLookup
    )

    $reasons = New-Object System.Collections.Generic.List[string]
    if ($null -eq $PortOwner -or -not $PortOwner.Ok) {
        $reasons.Add("停止后端口 owner 查询失败：$($PortOwner.Error)")
        return [pscustomobject]@{ Ok = $false; Reasons = $reasons.ToArray() }
    }

    $wrapperPid = [int](Get-MoyuRecordValue -Record $Record -Name "wrapperPid")
    $listenerPid = [int](Get-MoyuRecordValue -Record $Record -Name "listenerPid")
    $port = Get-MoyuRecordValue -Record $Record -Name "port"

    try {
        $wrapper = & $ProcessLookup $wrapperPid
        $listener = & $ProcessLookup $listenerPid
    } catch {
        $reasons.Add("停止后进程查询失败：$($_.Exception.Message)")
        return [pscustomobject]@{ Ok = $false; Reasons = $reasons.ToArray() }
    }

    if ($null -ne $wrapper) { $reasons.Add("wrapper PID $wrapperPid 仍在运行") }
    if ($null -ne $listener) { $reasons.Add("listener PID $listenerPid 仍在运行") }
    if ([int]$PortOwner.Pid -ne 0) {
        $reasons.Add("端口 $port 仍被 PID $($PortOwner.Pid) 占用")
    }

    return [pscustomobject]@{ Ok = ($reasons.Count -eq 0); Reasons = $reasons.ToArray() }
}

function Get-MoyuRecordDisposition {
    param(
        [Parameter(Mandatory = $true)][int]$TaskkillExitCode,
        [Parameter(Mandatory = $true)]$StopOutcome
    )

    if ($TaskkillExitCode -ne 0) { return "Keep" }
    if ($null -eq $StopOutcome -or -not $StopOutcome.Ok) { return "Keep" }
    return "Remove"
}
