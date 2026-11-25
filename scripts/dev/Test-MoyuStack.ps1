param(
  [int]$ServerPort = 3000,
  [int]$WebPort = 3001,
  [int]$VerifyPort = 3002,
  [int]$AdminPort = 5173
)

$ErrorActionPreference = "Continue"
$failures = 0

function Probe([string]$name, [string]$url, [int]$expected, [hashtable]$headers = @{}) {
  try {
    $response = Invoke-WebRequest -Uri $url -UseBasicParsing -MaximumRedirection 0 -TimeoutSec 8 -Headers $headers -ErrorAction Stop
    $code = [int]$response.StatusCode
  } catch {
    if ($_.Exception.Response) { $code = [int]$_.Exception.Response.StatusCode } else { $code = 0 }
  }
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
Probe "verify" "http://127.0.0.1:$VerifyPort/public/navigation?navKey=account_sidebar" 200
Probe "admin" "http://localhost:$AdminPort/admin-next/" 200

if ($failures -gt 0) {
  Write-Host "[result] FAIL ($failures 项)"
  exit 1
}
Write-Host "[result] PASS（四端可访问；3000/3001 为真实库，3002/5173 为测试环境）"
