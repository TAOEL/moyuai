param(
    [string]$Configuration = "Debug"
)

$ErrorActionPreference = "Stop"
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot = Resolve-Path (Join-Path $scriptDir "..\..\..\..")
$exe = Join-Path $repoRoot "clients\cdr\tests\HostHarness\Moyu.Cdr.HostHarness\bin\$Configuration\net48\Moyu.Cdr.HostHarness.exe"
$mainDll = Join-Path $repoRoot "clients\cdr\tests\Fixtures\SmokeMain\bin\$Configuration\net48\Moyu.Cdr.Smoke.Main.dll"
$ancillaryDll = Join-Path $repoRoot "clients\cdr\tests\Fixtures\SmokeAncillary\bin\$Configuration\net48\Moyu.Cdr.Smoke.Ancillary.dll"

foreach ($path in @($exe, $mainDll, $ancillaryDll)) {
    if (-not (Test-Path -LiteralPath $path)) {
        throw "构建产物不存在，请先编译 $Configuration：$path"
    }
}

function New-SmokeRoot([string]$prefix) {
    $root = Join-Path $env:TEMP ("t4-06-smoke-" + $prefix + "-" + [guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Path $root | Out-Null
    return $root
}

function Invoke-Harness([string[]]$arguments) {
    $stdout = Join-Path $env:TEMP ("t4-06-smoke-out-" + [guid]::NewGuid().ToString("N") + ".log")
    $stderr = Join-Path $env:TEMP ("t4-06-smoke-err-" + [guid]::NewGuid().ToString("N") + ".log")
    $process = Start-Process -FilePath $exe -ArgumentList $arguments -NoNewWindow -Wait -PassThru `
        -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    $output = ""
    if (Test-Path -LiteralPath $stdout) { $output += (Get-Content -LiteralPath $stdout -Raw) }
    if (Test-Path -LiteralPath $stderr) { $output += (Get-Content -LiteralPath $stderr -Raw) }
    return [pscustomobject]@{
        ExitCode = $process.ExitCode
        Output = $output
        Root = $null
    }
}

function Prepare-Package([string]$root, [bool]$withAncillary, [string]$mainEntry) {
    $arguments = @(
        "--prepare-module-smoke",
        "--main", $mainDll,
        "--out", $root
    )
    if ($withAncillary) {
        $arguments += @("--ancillary", $ancillaryDll)
    }
    if (-not [string]::IsNullOrWhiteSpace($mainEntry)) {
        $arguments += @("--main-entry", $mainEntry)
    }
    $result = Invoke-Harness $arguments
    if ($result.ExitCode -ne 0) {
        throw "准备签名测试包失败：$($result.Output)"
    }
    return Join-Path $root "modules\module.smoke.component\1.0.0"
}

function Invoke-ModuleLoad(
    [string]$root,
    [string]$installDirectory,
    [string]$mainRelativePath,
    [string]$loadMode,
    [string]$invokeMethod,
    [string]$stageAncillary) {
    $arguments = @(
        "--module-load-smoke",
        "--install-dir", $installDirectory,
        "--keyring", (Join-Path $root "keyring.json"),
        "--root-keys", (Join-Path $root "root-keys.json"),
        "--main", $mainRelativePath,
        "--load-mode", $loadMode,
        "--invoke-type", "Moyu.Cdr.Smoke.Main.SmokeMainApi",
        "--invoke-method", $invokeMethod
    )
    if (-not [string]::IsNullOrWhiteSpace($stageAncillary)) {
        $arguments += @("--stage-ancillary", $stageAncillary)
    }
    return Invoke-Harness $arguments
}

$cases = @()

# 1. 正常查找：主/附属同目录、不注册解析器，由主 DLL 直接调用附属 DLL。
$normalRoot = New-SmokeRoot "normal"
$normalInstall = Prepare-Package $normalRoot $true ""
$normal = Invoke-ModuleLoad $normalRoot $normalInstall "Moyu.Cdr.Smoke.Main.dll" "normal" "RunNormal" ""
$cases += [pscustomobject]@{
    Name = "normal-lookup-legal"
    Passed = ($normal.ExitCode -eq 0) -and ($normal.Output -match "MainResult: ancillary-ok\|") -and ($normal.Output -match "LoadMode: normal")
    Evidence = $normal.Output.Trim()
    Root = $normalRoot
}

# 2. AssemblyResolve：主 DLL 在 bin/，附属 DLL 在根目录，正常查找必然失败，只能走解析器。
$resolverRoot = New-SmokeRoot "resolver"
$resolverInstall = Prepare-Package $resolverRoot $true "bin/Moyu.Cdr.Smoke.Main.dll"
$resolver = Invoke-ModuleLoad $resolverRoot $resolverInstall "bin/Moyu.Cdr.Smoke.Main.dll" "resolver" "RunByLoad" ""
$cases += [pscustomobject]@{
    Name = "resolver-callback-legal"
    Passed = ($resolver.ExitCode -eq 0) -and ($resolver.Output -match "ResolverEvents: 1") -and ($resolver.Output -match "MainResult: ancillary-ok\|")
    Evidence = $resolver.Output.Trim()
    Root = $resolverRoot
}

# 3. 正常查找：同目录附属 DLL 被篡改，主 DLL 加载前的目录预检应直接拒绝。
$normalTamperRoot = New-SmokeRoot "normal-tamper"
$normalTamperInstall = Prepare-Package $normalTamperRoot $true ""
Add-Content -LiteralPath (Join-Path $normalTamperInstall "Moyu.Cdr.Smoke.Ancillary.dll") -Value "tampered"
$normalTamper = Invoke-ModuleLoad $normalTamperRoot $normalTamperInstall "Moyu.Cdr.Smoke.Main.dll" "normal" "RunNormal" ""
$cases += [pscustomobject]@{
    Name = "normal-lookup-tampered"
    Passed = ($normalTamper.ExitCode -ne 0) -and ($normalTamper.Output -match "size does not match signed package")
    Evidence = $normalTamper.Output.Trim()
    Root = $normalTamperRoot
}

# 4. AssemblyResolve：签名包里的附属 DLL 在主 DLL 加载后被篡改，解析器门禁应拒绝。
$resolverTamperRoot = New-SmokeRoot "resolver-tamper"
$resolverTamperInstall = Prepare-Package $resolverTamperRoot $true "bin/Moyu.Cdr.Smoke.Main.dll"
Add-Content -LiteralPath (Join-Path $resolverTamperInstall "Moyu.Cdr.Smoke.Ancillary.dll") -Value "tampered"
$resolverTamper = Invoke-ModuleLoad $resolverTamperRoot $resolverTamperInstall "bin/Moyu.Cdr.Smoke.Main.dll" "resolver" "RunByLoad" ""
$cases += [pscustomobject]@{
    Name = "resolver-callback-tampered"
    Passed = ($resolverTamper.ExitCode -ne 0) -and ($resolverTamper.Output -match "ResolverEvents: 1")
    Evidence = $resolverTamper.Output.Trim()
    Root = $resolverTamperRoot
}

# 5. AssemblyResolve：包内没有附属 DLL，主 DLL 加载后才放入未签 DLL，解析器应拒绝。
$resolverUnlistedRoot = New-SmokeRoot "resolver-unlisted"
$resolverUnlistedInstall = Prepare-Package $resolverUnlistedRoot $false "bin/Moyu.Cdr.Smoke.Main.dll"
$resolverUnlisted = Invoke-ModuleLoad $resolverUnlistedRoot $resolverUnlistedInstall "bin/Moyu.Cdr.Smoke.Main.dll" "resolver" "RunByLoad" $ancillaryDll
$cases += [pscustomobject]@{
    Name = "resolver-callback-unlisted"
    Passed = ($resolverUnlisted.ExitCode -ne 0) -and ($resolverUnlisted.Output -match "ResolverEvents: 1")
    Evidence = $resolverUnlisted.Output.Trim()
    Root = $resolverUnlistedRoot
}

# 6. 正常查找：主 DLL 目录多出未列入签名包的 DLL，主 DLL 加载前应直接拒绝。
$normalUnlistedRoot = New-SmokeRoot "normal-unlisted"
$normalUnlistedInstall = Prepare-Package $normalUnlistedRoot $false ""
Copy-Item -LiteralPath $ancillaryDll -Destination (Join-Path $normalUnlistedInstall "Moyu.Cdr.Evil.dll")
$normalUnlisted = Invoke-ModuleLoad $normalUnlistedRoot $normalUnlistedInstall "Moyu.Cdr.Smoke.Main.dll" "normal" "RunNormal" ""
$cases += [pscustomobject]@{
    Name = "normal-lookup-unlisted"
    Passed = ($normalUnlisted.ExitCode -ne 0) -and ($normalUnlisted.Output -match "not listed in the signed package")
    Evidence = $normalUnlisted.Output.Trim()
    Root = $normalUnlistedRoot
}

foreach ($case in $cases) {
    Write-Host ("[{0}] {1}" -f ($(if ($case.Passed) { "PASS" } else { "FAIL" })), $case.Name)
    Write-Host ("  Root: " + $case.Root)
    Write-Host ("  " + ($case.Evidence -replace "`r`n", "`n  "))
}

$failed = $cases | Where-Object { -not $_.Passed }
if ($failed.Count -gt 0) {
    Write-Error ("模块加载隔离测试失败：" + (($failed | ForEach-Object { $_.Name }) -join ", "))
    exit 1
}

Write-Host "MODULE_LOAD_SMOKE_SUITE PASSED"
exit 0
