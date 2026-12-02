param(
  [switch]$StopOnFailure
)

$ErrorActionPreference = "Stop"
# 只保留字符串路径。PathInfo 被 ConvertTo-Json 展开时会带出 Provider/Drive 等整棵对象，
# 曾生成 2.4MB 的 summary 并把回归进程卡在序列化阶段。
$root = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$logDir = Join-Path $root "artifacts\test-runs\$stamp"
New-Item -ItemType Directory -Force -Path $logDir | Out-Null
$results = @()

function Invoke-Step {
  param(
    [string]$Name,
    [string]$WorkDir,
    [string]$FilePath,
    [string[]]$Arguments
  )

  $safeName = $Name -replace "[^a-zA-Z0-9_.-]", "_"
  $logPath = Join-Path $logDir "$safeName.log"
  Write-Host ("[step] {0}" -f $Name)
  Write-Host ("       {0} {1} (cwd={2})" -f $FilePath, ($Arguments -join " "), $WorkDir)

  $code = 1
  Push-Location -LiteralPath (Join-Path $root $WorkDir)
  try {
    & $FilePath @Arguments 2>&1 | Tee-Object -FilePath $logPath
    $code = if ($LASTEXITCODE -ne $null) { $LASTEXITCODE } else { 0 }
  } catch {
    $_ | Out-String | Tee-Object -FilePath $logPath -Append
    $code = 1
  } finally {
    Pop-Location
  }

  $status = if ($code -eq 0) { "PASS" } else { "FAIL" }
  Write-Host ("[result] {0}: {1}" -f $status, $Name)
  $script:results += [pscustomobject]@{
    name = $Name
    status = $status
    exitCode = $code
    workDir = $WorkDir
    command = "$FilePath $($Arguments -join ' ')"
    log = $logPath
  }

  if ($code -ne 0 -and $StopOnFailure) {
    throw "Step failed: $Name"
  }
}

# 契约与权益生成器（活动检查 + 明确标注的 legacy 历史检查）
Invoke-Step "contract:cloud" "." "node" @("contracts\validate-cloud.mjs")
Invoke-Step "contract:cdr-cloud" "." "node" @("contracts\validate-cdr-cloud.mjs")
Invoke-Step "contract:entitlement-policy" "." "node" @("contracts\validate-entitlement-policy.mjs")
Invoke-Step "contract:entitlement-generator-check" "." "node" @("contracts\generate-entitlement-policy-cs.mjs", "--check")
Invoke-Step "contract:platform-matrix" "." "node" @("contracts\validate-platform-matrix.mjs")
Invoke-Step "contract:web-api" "." "node" @("contracts\validate-web-api.mjs")
Invoke-Step "contract:admin-api" "." "node" @("contracts\validate-admin-api.mjs")
Invoke-Step "contract:admin-policy" "." "node" @("contracts\validate-admin-policy.mjs")
Invoke-Step "contract:legacy-bridge" "." "node" @("contracts\validate.mjs")
Invoke-Step "contract:legacy-ui-capabilities" "." "node" @("contracts\test-ui-capabilities.mjs")
Invoke-Step "contract:legacy-ui-behavior" "." "node" @("contracts\test-ui-behavior.mjs")
Invoke-Step "contract:adobe-cep" "." "node" @("contracts\test-adobe-cep.mjs")

# 服务端
Invoke-Step "server:unit" "services/cloud" "npm.cmd" @("test")
Invoke-Step "server:e2e" "services/cloud" "npm.cmd" @("run", "test:e2e")

# 用户端 Web
Invoke-Step "user-web:test" "apps/user-web" "npm.cmd" @("test")
Invoke-Step "user-web:build" "apps/user-web" "npm.cmd" @("run", "build")

# Admin Web
Invoke-Step "admin-web:test" "apps/admin-web" "npm.cmd" @("test")
Invoke-Step "admin-web:build" "apps/admin-web" "npm.cmd" @("run", "build")

# CDR 现役工程
Invoke-Step "cdr:restore" "clients\cdr" "dotnet" @("restore", "Moyu.Cdr.sln")
Invoke-Step "cdr:build" "clients\cdr" "dotnet" @("build", "Moyu.Cdr.sln", "--no-restore")
Invoke-Step "cdr:test" "clients\cdr" "dotnet" @("test", "Moyu.Cdr.sln", "--no-build", "--no-restore")

$passed = @($results | Where-Object { $_.status -eq "PASS" }).Count
$failed = @($results | Where-Object { $_.status -eq "FAIL" }).Count
$summary = [pscustomobject]@{
  startedAt = $stamp
  root = $root
  passed = $passed
  failed = $failed
  total = $results.Count
  steps = $results
}
$summary | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $logDir "summary.json") -Encoding utf8

Write-Host ""
Write-Host ("[summary] PASS={0} FAIL={1} TOTAL={2}" -f $passed, $failed, $results.Count)
Write-Host ("[summary] logs: {0}" -f $logDir)
foreach ($result in $results) {
  Write-Host ("{0,-6} {1}" -f $result.status, $result.name)
}

if ($failed -gt 0) { exit 1 }
exit 0
