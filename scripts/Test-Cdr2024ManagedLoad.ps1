[CmdletBinding()]
param(
    [string]$ArtifactPath = ''
)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($ArtifactPath)) {
    $scriptDirectory = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
    $ArtifactPath = Join-Path ([IO.Path]::GetFullPath((Join-Path $scriptDirectory '..'))) 'artifacts\cdr2024-poc'
}
$artifact = [IO.Path]::GetFullPath($ArtifactPath)
$flags = [Reflection.BindingFlags]::Instance -bor [Reflection.BindingFlags]::NonPublic

Add-Type -Path (Join-Path $artifact 'Microsoft.Web.WebView2.Core.dll')
Add-Type -Path (Join-Path $artifact 'Microsoft.Web.WebView2.Wpf.dll')
Add-Type -Path (Join-Path $artifact 'DesignStudio.Cdr2024.dll')
$assembly = [Reflection.Assembly]::LoadFrom((Join-Path $artifact 'DesignStudio.Cdr2024.dll'))

$dockerType = $assembly.GetType('DesignStudio.Cdr2024.Addon.DockerEntry', $true)
$docker = $dockerType.GetConstructor([Type[]]@([object])).Invoke(@([object]::new()))
if ($null -eq $docker.Content) { throw 'DockerEntry did not create its WPF content.' }
$docker.Dispose()
Write-Host 'PASS: net48 WPF DockerEntry constructor and Dispose'

$hostType = $assembly.GetType('DesignStudio.Cdr2024.Host.CdrHostAdapter', $true)
$hostAdapter = $hostType.GetConstructors($flags)[0].Invoke([object[]]@([object]::new()))
$script:posted = $null
$post = [Action[string]]{ param($json) $script:posted = $json }
$routerType = $assembly.GetType('DesignStudio.Cdr2024.Bridge.BridgeRouter', $true)
$routerArguments = [object[]]::new(3)
$routerArguments[0] = $hostAdapter
$routerArguments[1] = [string]'test-session'
$routerArguments[2] = $post
$router = $routerType.GetConstructors($flags)[0].Invoke($routerArguments)
$handle = $routerType.GetMethod('HandleMessage', $flags)

function Invoke-Bridge([hashtable]$Envelope) {
    $json = $Envelope | ConvertTo-Json -Depth 8 -Compress
    $invokeArguments = [object[]]::new(1)
    $invokeArguments[0] = [string]$json
    return ($handle.Invoke($router, $invokeArguments) | ConvertFrom-Json)
}

$hello = Invoke-Bridge @{
    protocolVersion = '1'; hostSessionId = $null; requestId = 'r-hello'; command = 'bridge.hello'; payload = @{}
}
if (-not $hello.ok -or $hello.data.hostSessionId -ne 'test-session') { throw 'Bridge hello failed.' }
Write-Host 'PASS: bridge.hello / helloAck'

$ping = Invoke-Bridge @{
    protocolVersion = '1'; hostSessionId = 'test-session'; requestId = 'r-ping'; command = 'host.ping'; payload = @{}
}
if (-not $ping.ok -or -not $ping.data.timestamp) { throw 'Bridge ping failed.' }
Write-Host 'PASS: host.ping with negotiated session'

$wrongSession = Invoke-Bridge @{
    protocolVersion = '1'; hostSessionId = 'wrong'; requestId = 'r-session'; command = 'host.ping'; payload = @{}
}
if ($wrongSession.ok -or $wrongSession.error.code -ne 'SESSION_MISMATCH') { throw 'Session mismatch was not rejected.' }
Write-Host 'PASS: invalid hostSessionId rejected'

$unknown = Invoke-Bridge @{
    protocolVersion = '1'; hostSessionId = 'test-session'; requestId = 'r-command'; command = 'system.execute'; payload = @{}
}
if ($unknown.ok -or $unknown.error.code -ne 'COMMAND_NOT_ALLOWED') { throw 'Unknown command was not rejected.' }
Write-Host 'PASS: unknown command rejected'

$noHost = Invoke-Bridge @{
    protocolVersion = '1'; hostSessionId = 'test-session'; requestId = 'r-host'; command = 'host.getSnapshot'; payload = @{}
}
if ($noHost.ok -or $noHost.error.code -ne 'HOST_UNAVAILABLE') { throw 'Missing host was not reported correctly.' }
Write-Host 'PASS: unavailable CDR host returns structured error'

$router.Dispose()
$hostAdapter.Dispose()
Write-Host 'ALL MANAGED LOAD AND BRIDGE TESTS PASSED'
