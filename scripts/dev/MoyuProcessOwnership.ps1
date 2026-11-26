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
        $connection = Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction Stop |
            Select-Object -First 1
        if (-not $connection) {
            return [pscustomobject]@{ Ok = $true; Pid = 0; Error = $null }
        }
        return [pscustomobject]@{ Ok = $true; Pid = [int]$connection.OwningProcess; Error = $null }
    } catch {
        # Get-NetTCPConnection 在“没有任何监听连接”时会抛出 CIM No matching 错误，
        # 这代表端口空闲，不是查询故障；其他异常才按 fail closed 处理。
        if ($_.Exception.Message -match "No matching MSFT_NetTCPConnection") {
            return [pscustomobject]@{ Ok = $true; Pid = 0; Error = $null }
        }
        # 查询失败不等于端口空闲；调用方必须保留记录并报告，不能继续启动或删除记录。
        return [pscustomobject]@{ Ok = $false; Pid = 0; Error = $_.Exception.Message }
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
        wrapperCreationTime = [string]$WrapperProcess.CreationTime
        listenerCreationTime = [string]$ListenerProcess.CreationTime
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
    $wrapperCreationTime = [string](Get-MoyuRecordValue -Record $Record -Name "wrapperCreationTime")
    $listenerCreationTime = [string](Get-MoyuRecordValue -Record $Record -Name "listenerCreationTime")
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

    if ([string]$wrapper.CreationTime -ne $wrapperCreationTime) {
        $reasons.Add("wrapper 创建时间变化，PID 可能已被系统复用")
    }
    if ([string]$listener.CreationTime -ne $listenerCreationTime) {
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
