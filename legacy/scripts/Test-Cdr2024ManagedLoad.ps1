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
$staticFlags = [Reflection.BindingFlags]::Static -bor [Reflection.BindingFlags]::NonPublic -bor [Reflection.BindingFlags]::Public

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
$ctor5 = $routerType.GetConstructors($flags) | Where-Object { $_.GetParameters().Count -eq 5 } | Select-Object -First 1
if ($null -eq $ctor5) { throw 'BridgeRouter 5-argument constructor not found.' }
$handle = $routerType.GetMethod('HandleMessage', $flags)
$capType = $assembly.GetType('DesignStudio.Cdr2024.Bridge.CapabilityTable', $true)
$capFactory = $capType.GetMethod('Cdr2024', $staticFlags)

function New-Capabilities {
    return $capFactory.Invoke($null, @())
}

function New-Router($cloud) {
    $arguments = [object[]]::new(5)
    $arguments[0] = $hostAdapter
    $arguments[1] = [string]'test-session'
    $arguments[2] = $post
    $arguments[3] = New-Capabilities
    $arguments[4] = $cloud
    return $ctor5.Invoke($arguments)
}

function Invoke-Bridge($router, [hashtable]$Envelope) {
    $json = $Envelope | ConvertTo-Json -Depth 8 -Compress
    $invokeArguments = [object[]]::new(1)
    $invokeArguments[0] = [string]$json
    return ($handle.Invoke($router, $invokeArguments) | ConvertFrom-Json)
}

function Expect-Error($router, [string]$Command, [string]$Code, [hashtable]$Payload = @{}) {
    $response = Invoke-Bridge $router @{
        protocolVersion = '1'; hostSessionId = 'test-session'; requestId = "r-$Command-$Code"; command = $Command; payload = $Payload
    }
    if ($response.ok -or $response.error.code -ne $Code) {
        throw "Expected $Code for $Command but got: $($response | ConvertTo-Json -Depth 6 -Compress)"
    }
    Write-Host "PASS: $Command -> $Code"
}

# --- Stub cloud gate: lets the harness drive entitlement states without a server. ---
# Compiled by tools/DesignStudio.BridgeTestStub (dotnet build -c Release); never shipped.
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$stubDll = Join-Path $repoRoot 'tools\DesignStudio.BridgeTestStub\bin\Release\net48\DesignStudio.BridgeTestStub.dll'
if (-not (Test-Path -LiteralPath $stubDll -PathType Leaf)) {
    throw "缺少回归桩程序集：$stubDll（先 dotnet build tools\DesignStudio.BridgeTestStub -c Release）"
}
Add-Type -Path $stubDll

function New-FullGrant {
    $list = [System.Collections.Generic.List[DesignStudio.Cdr2024.Cloud.CloudEntitlement]]::new()
    foreach ($key in @('core.app', 'host.bridge', 'host.cdr')) {
        $item = [DesignStudio.Cdr2024.Cloud.CloudEntitlement]::new()
        $item.Key = $key
        $item.Value = $true
        $list.Add($item)
    }
    $max = [DesignStudio.Cdr2024.Cloud.CloudEntitlement]::new()
    $max.Key = 'max.objects'
    $max.Value = 1000
    $list.Add($max)
    return $list
}

# --- Bootstrap and envelope checks (no cloud configured). ---
$nullRouter = New-Router $null
$hello = Invoke-Bridge $nullRouter @{
    protocolVersion = '1'; hostSessionId = $null; requestId = 'r-hello'; command = 'bridge.hello'; payload = @{}
}
if (-not $hello.ok -or $hello.data.hostSessionId -ne 'test-session') { throw 'Bridge hello failed.' }
Write-Host 'PASS: bridge.hello / helloAck'

$ping = Invoke-Bridge $nullRouter @{
    protocolVersion = '1'; hostSessionId = 'test-session'; requestId = 'r-ping'; command = 'host.ping'; payload = @{}
}
if (-not $ping.ok -or -not $ping.data.timestamp) { throw 'Bridge ping failed.' }
Write-Host 'PASS: host.ping with negotiated session'

$wrongSession = Invoke-Bridge $nullRouter @{
    protocolVersion = '1'; hostSessionId = 'wrong'; requestId = 'r-session'; command = 'host.ping'; payload = @{}
}
if ($wrongSession.ok -or $wrongSession.error.code -ne 'SESSION_MISMATCH') { throw 'Session mismatch was not rejected.' }
Write-Host 'PASS: invalid hostSessionId rejected'

Expect-Error $nullRouter 'system.execute' 'COMMAND_NOT_ALLOWED'
Expect-Error $nullRouter 'host.getSnapshot' 'ONLINE_REQUIRED'
Expect-Error $nullRouter 'cloud.status' 'CLOUD_NOT_CONFIGURED'
$nullRouter.Dispose()

# --- Dual gating with a configured cloud gate. ---
$fullStub = [DesignStudio.BridgeTestStub.StubCloudGate]::new()
$fullStub.Entitlements = New-FullGrant
$fullRouter = New-Router $fullStub

# Full grant passes the gate and reaches the (absent) real host.
Expect-Error $fullRouter 'host.getSnapshot' 'HOST_UNAVAILABLE'
Expect-Error $fullRouter 'system.execute' 'COMMAND_NOT_ALLOWED'

# Missing host binding entitlement denies every business command.
$noCdrStub = [DesignStudio.BridgeTestStub.StubCloudGate]::new()
$noCdrStub.Entitlements = New-FullGrant
$removed = $noCdrStub.Entitlements | Where-Object { $_.Key -eq 'host.cdr' }
$noCdrStub.Entitlements.Remove($removed) | Out-Null
$noCdrRouter = New-Router $noCdrStub
Expect-Error $noCdrRouter 'host.getSnapshot' 'ENTITLEMENT_REQUIRED'
Expect-Error $noCdrRouter 'text.replaceFont' 'ENTITLEMENT_REQUIRED' @{ targetFont = 'Arial' }
$noCdrRouter.Dispose()

# core.app=false is not a grant.
$falseAppStub = [DesignStudio.BridgeTestStub.StubCloudGate]::new()
$falseAppStub.Entitlements = New-FullGrant
($falseAppStub.Entitlements | Where-Object { $_.Key -eq 'core.app' }).Value = $false
$falseAppRouter = New-Router $falseAppStub
Expect-Error $falseAppRouter 'font.list' 'ENTITLEMENT_REQUIRED'
$falseAppRouter.Dispose()

# Cloud failure maps to ONLINE_REQUIRED.
$downStub = [DesignStudio.BridgeTestStub.StubCloudGate]::new()
$downStub.FailCode = 'CLOUD_UNAVAILABLE'
$downRouter = New-Router $downStub
Expect-Error $downRouter 'host.createRectangle' 'ONLINE_REQUIRED' @{ x = 0; y = 0; width = 10; height = 10 }
$downRouter.Dispose()

# Missing max.objects denies object-limited batch commands.
$noMaxStub = [DesignStudio.BridgeTestStub.StubCloudGate]::new()
$noMaxStub.Entitlements = New-FullGrant
$removedMax = $noMaxStub.Entitlements | Where-Object { $_.Key -eq 'max.objects' }
$noMaxStub.Entitlements.Remove($removedMax) | Out-Null
$noMaxRouter = New-Router $noMaxStub
Expect-Error $noMaxRouter 'text.list' 'ENTITLEMENT_REQUIRED'
$noMaxRouter.Dispose()

# --- Batch clamp math (private static, exercised directly). ---
$clamp = $routerType.GetMethod('ClampObjectLimit', $staticFlags)
$reqType = $assembly.GetType('DesignStudio.Cdr2024.Bridge.BridgeRequest', $true)
function Invoke-Clamp([string]$Command, $Payload, [int]$Limit) {
    $request = [Activator]::CreateInstance($reqType, $true)
    $request.Command = $Command
    $request.Payload = $Payload
    $clamp.Invoke($null, [object[]]@($request, $Limit)) | Out-Null
    return $request.Payload
}
$clamped = Invoke-Clamp 'text.list' ([System.Collections.Generic.Dictionary[string, object]]::new()) 50
if ($clamped['maxItems'] -ne 50) { throw "text.list default was not clamped to 50: $($clamped['maxItems'])" }
Write-Host 'PASS: text.list default maxItems clamped to entitlement limit'

$explicit = [System.Collections.Generic.Dictionary[string, object]]::new()
$explicit['maxItems'] = 200
$clamped = Invoke-Clamp 'text.setFillColor' $explicit 50
if ($clamped['maxItems'] -ne 50) { throw "explicit maxItems was not clamped: $($clamped['maxItems'])" }
Write-Host 'PASS: explicit maxItems clamped to entitlement limit'

$fit = Invoke-Clamp 'text.fitSize' ([System.Collections.Generic.Dictionary[string, object]]::new()) 200
if ($fit['maxItems'] -ne 100) { throw "text.fitSize default changed: $($fit['maxItems'])" }
Write-Host 'PASS: text.fitSize keeps its 100 default under the hard cap'

$modifyPayload = [System.Collections.Generic.Dictionary[string, object]]::new()
$modifyPayload['width'] = 10
$clamped = Invoke-Clamp 'host.modifySelection' $modifyPayload 200
if ($clamped.ContainsKey('maxItems')) { throw 'host.modifySelection must not gain a maxItems parameter.' }
Write-Host 'PASS: host.modifySelection payload untouched (single object)'

$hardCapped = Invoke-Clamp 'text.list' ([System.Collections.Generic.Dictionary[string, object]]::new()) 200
if ($hardCapped['maxItems'] -ne 200) { throw "hard cap not applied: $($hardCapped['maxItems'])" }
Write-Host 'PASS: hard cap 200 applied'

# --- Capability gate stays independent of entitlements. ---
$env:DESIGNSTUDIO_DISABLED_CAPABILITIES = 'text.list'
try {
    $degradedRouter = New-Router $fullStub
    Expect-Error $degradedRouter 'text.list' 'UNSUPPORTED_CAPABILITY'
    $degradedHello = Invoke-Bridge $degradedRouter @{
        protocolVersion = '1'; hostSessionId = $null; requestId = 'r-hello-degraded'; command = 'bridge.hello'; payload = @{}
    }
    if ($degradedHello.data.capabilities -contains 'text.list') { throw 'Degraded capability still advertised.' }
    Write-Host 'PASS: disabled capability hidden from hello and denied before entitlements'
    $degradedRouter.Dispose()
}
finally {
    Remove-Item Env:DESIGNSTUDIO_DISABLED_CAPABILITIES -ErrorAction SilentlyContinue
}

$fullRouter.Dispose()
$hostAdapter.Dispose()
Write-Host 'ALL MANAGED LOAD AND BRIDGE TESTS PASSED'
