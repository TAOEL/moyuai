param(
  [int]$ServerPort = 3000,
  [int]$WebPort = 3001,
  [int]$VerifyPort = 3002,
  [int]$AdminPort = 5173,
  [switch]$SkipVerify,
  [switch]$SkipAdmin,
  [int]$WaitSeconds = 0
)

$ErrorActionPreference = "Continue"
$failures = 0

function Probe([string]$name, [string]$url, [int]$expected, [hashtable]$headers = @{}) {
  $code = 0
  $deadline = (Get-Date).AddSeconds([Math]::Max(0, $WaitSeconds))
  do {
    try {
      $response = Invoke-WebRequest -Uri $url -UseBasicParsing -MaximumRedirection 0 -TimeoutSec 8 -Headers $headers -ErrorAction Stop
      $code = [int]$response.StatusCode
    } catch {
      if ($_.Exception.Response) { $code = [int]$_.Exception.Response.StatusCode } else { $code = 0 }
    }
    if ($code -eq $expected -or (Get-Date) -ge $deadline) { break }
    Start-Sleep -Milliseconds 500
  } while ($true)

  if ($code -eq $expected) {
    Write-Host ("PASS  {0,-10} {1} -> {2}" -f $name, $url, $code)
  } else {
    Write-Host ("FAIL  {0,-10} {1} -> {2} (expect {3})" -f $name, $url, $code, $expected)
    $script:failures += 1
  }
}

Probe "server" "http://127.0.0.1:$ServerPort/public/navigation?navKey=account_sidebar" 200
Probe "web" "http://127.0.0.1:$WebPort/login" 200
Probe "web-gate" "http://127.0.0.1:$WebPort/account" 307
Probe "web-me" "http://127.0.0.1:$WebPort/web/me" 401
if (-not $SkipVerify) {
  Probe "verify" "http://127.0.0.1:$VerifyPort/public/navigation?navKey=account_sidebar" 200
}
if (-not $SkipAdmin) {
  Probe "admin" "http://localhost:$AdminPort/admin-next/" 200
}

if ($failures -gt 0) {
  Write-Host "[result] FAIL ($failures 项)"
  exit 1
}
$checked = @("server", "web")
if (-not $SkipVerify) { $checked += "verify" }
if (-not $SkipAdmin) { $checked += "admin" }
Write-Host ("[result] PASS（已检查 {0}）" -f ($checked -join "/"))