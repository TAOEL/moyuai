param(
    [string]$Configuration = "Debug",
    [string]$InstallRoot
)

$ErrorActionPreference = "Stop"
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot = Resolve-Path (Join-Path $scriptDir "..\..\..\..")
$exe = Join-Path $repoRoot "clients\cdr\tests\HostHarness\Moyu.Cdr.HostHarness\bin\$Configuration\net48\Moyu.Cdr.HostHarness.exe"

if (-not (Test-Path -LiteralPath $exe)) {
    throw "构建产物不存在，请先编译 $Configuration：$exe"
}

if ([string]::IsNullOrWhiteSpace($InstallRoot)) {
    $root = Join-Path $repoRoot ("artifacts\tmp\t4-06-bootstrap-" + $Configuration.ToLowerInvariant() + "-" + (Get-Date -Format "yyyyMMdd-HHmmss"))
} else {
    $root = [System.IO.Path]::GetFullPath($InstallRoot)
}

New-Item -ItemType Directory -Path $root -Force | Out-Null
$reportPath = Join-Path $root "report.json"
$process = Start-Process -FilePath $exe -ArgumentList @(
    "--module-bootstrap-smoke",
    "--install-root", $root,
    "--report", $reportPath
) -Wait -PassThru

if (-not (Test-Path -LiteralPath $reportPath)) {
    throw "首装冒烟未生成报告：$reportPath（退出码 $($process.ExitCode)）"
}

$report = Get-Content -LiteralPath $reportPath -Raw -Encoding UTF8 | ConvertFrom-Json
Write-Host ("[BOOTSTRAP] {0}" -f $report.passed)
Write-Host ("  InstallRoot: " + $root)
Write-Host ("  Report: " + $reportPath)
if (-not $report.passed) {
    Write-Host ("  Error: " + [string]$report.error)
    exit 1
}

exit 0
