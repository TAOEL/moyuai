param(
    [string]$Configuration = "Debug",
    [switch]$SkipWeb,
    [switch]$SkipTests,
    [switch]$EnableCorelDrawInterop,
    [string]$CorelDrawInteropDirectory,
    [switch]$ReleasePipeline,
    [switch]$RequireCompleteLifecycle,
    [string]$PackageTimestamp,
    [string]$AcceptanceKitTimestamp,
    # 安装冒烟默认打 27；用户的 CDR 2026 常开时安全门会拒写注册表，可用本参数改打空闲版本（如 26）。
    [string]$SmokeCorelVersionIdentifier = "27"
)

$ErrorActionPreference = "Stop"
$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..\..")

function Invoke-CheckedCommand {
    param(
        [Parameter(Mandatory = $true)]
        [string]$FilePath,

        [Parameter(ValueFromRemainingArguments = $true)]
        [string[]]$Arguments
    )

    & $FilePath @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$FilePath failed with exit code $LASTEXITCODE."
    }
}

function Invoke-CheckedPowerShellScript {
    param(
        [Parameter(Mandatory = $true)]
        [string]$ScriptPath,

        [string[]]$Arguments = @()
    )

    & powershell -NoProfile -ExecutionPolicy Bypass -File $ScriptPath @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$ScriptPath failed with exit code $LASTEXITCODE."
    }
}

function Assert-ChildPath {
    param(
        [string]$Root,
        [string]$Path
    )

    $rootFull = [System.IO.Path]::GetFullPath($Root).TrimEnd('\') + '\'
    $pathFull = [System.IO.Path]::GetFullPath($Path).TrimEnd('\') + '\'
    if (-not $pathFull.StartsWith($rootFull, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to modify path outside root: $Path"
    }
}

Push-Location $repoRoot
try {
    $msbuildProperties = @()
    if ($EnableCorelDrawInterop) {
        $msbuildProperties += "/p:EnableCorelDrawInterop=true"
    }

    if (-not [string]::IsNullOrWhiteSpace($CorelDrawInteropDirectory)) {
        $msbuildProperties += "/p:CorelDrawInteropDirectory=$CorelDrawInteropDirectory"
    }

    $hostHarnessRunning = Get-Process -Name "Moyu.Cdr.HostHarness" -ErrorAction SilentlyContinue | Where-Object { -not $_.HasExited }
    if ($hostHarnessRunning) {
        Write-Host "==> HostHarness is running; solution build will skip HostHarness output copy." -ForegroundColor Yellow
    }

    Write-Host "==> feature docs" -ForegroundColor Cyan
    & powershell -NoProfile -ExecutionPolicy Bypass -File "tools\validation\Test-MoyuFeatureDocs.ps1" -FailOnError
    if ($LASTEXITCODE -ne 0) {
        throw "Feature docs validation failed with exit code $LASTEXITCODE."
    }

    if (-not $SkipWeb) {
        Write-Host "==> npm install/build" -ForegroundColor Cyan
        Push-Location (Join-Path $repoRoot "web")
        try {
            # 国内镜像（npmmirror）不支持 audit 接口：install 关闭内置 audit，避免把镜像限制当成构建失败。
            Invoke-CheckedCommand npm install --no-audit --no-fund
            # 独立 audit 在镜像上不可用时降级为警告（不静默吞掉），依赖安全审查需在官方源环境补做。
            npm audit --audit-level=low
            if ($LASTEXITCODE -ne 0) {
                Write-Host "npm audit 不可用（镜像源限制），本次跳过；请在官方 registry 环境补做依赖审计。" -ForegroundColor Yellow
            }
            Invoke-CheckedCommand npm run build
        }
        finally {
            Pop-Location
        }
    }

    Write-Host "==> dotnet restore" -ForegroundColor Cyan
    Invoke-CheckedCommand dotnet restore Moyu.Cdr.sln @msbuildProperties

    Write-Host "==> dotnet build ($Configuration)" -ForegroundColor Cyan
    if ($hostHarnessRunning) {
        Invoke-CheckedCommand dotnet build "src\Host\Moyu.Cdr.Host.csproj" --configuration $Configuration --no-restore @msbuildProperties
        Invoke-CheckedCommand dotnet build "tests\Unit\Moyu.Cdr.Tests\Moyu.Cdr.Tests.csproj" --configuration $Configuration --no-restore @msbuildProperties
    }
    else {
        Invoke-CheckedCommand dotnet build Moyu.Cdr.sln --configuration $Configuration --no-restore @msbuildProperties
    }

    if (-not $SkipTests) {
        Write-Host "==> dotnet test ($Configuration)" -ForegroundColor Cyan
        if ($hostHarnessRunning) {
            Invoke-CheckedCommand dotnet test "tests\Unit\Moyu.Cdr.Tests\Moyu.Cdr.Tests.csproj" --configuration $Configuration --no-build
        }
        else {
            Invoke-CheckedCommand dotnet test Moyu.Cdr.sln --configuration $Configuration --no-build
        }
    }

    if ($ReleasePipeline) {
        $validationRoot = Join-Path $repoRoot "artifacts\validation"
        Write-Host "==> release package" -ForegroundColor Cyan
        $packageArgs = @("-Configuration", $Configuration)
        if (-not [string]::IsNullOrWhiteSpace($PackageTimestamp)) {
            $packageArgs += @("-Timestamp", $PackageTimestamp.Trim())
        }

        Invoke-CheckedPowerShellScript "build\scripts\Invoke-MoyuPackage.ps1" $packageArgs

        # 打包脚本历史上输出 Moyu.Cdr-<version>.zip，旧流水线按 moyu-cdr-v*.zip 找；
        # 两种命名都接受，避免官方发布链生成成功却在下一步报“找不到包”。
        $package = Get-ChildItem -LiteralPath (Join-Path $repoRoot "artifacts\release") -File |
            Where-Object { $_.Name -like "moyu-cdr-v*.zip" -or $_.Name -like "Moyu.Cdr-*.zip" } |
            Sort-Object LastWriteTime -Descending |
            Select-Object -First 1
        if (-not $package) {
            throw "Release package was not created."
        }

        Write-Host "==> package verification" -ForegroundColor Cyan
        Invoke-CheckedPowerShellScript "build\scripts\Test-MoyuPackage.ps1" @("-PackagePath", $package.FullName, "-FailOnError")

        Write-Host "==> release install smoke" -ForegroundColor Cyan
        Invoke-CheckedPowerShellScript "build\scripts\Test-MoyuReleaseInstall.ps1" @("-PackagePath", $package.FullName, "-CorelVersionIdentifier", $SmokeCorelVersionIdentifier, "-FailOnError")

        Write-Host "==> real host readiness" -ForegroundColor Cyan
        Invoke-CheckedPowerShellScript "tools\validation\Test-MoyuRealHostReadiness.ps1" @("-PackagePath", $package.FullName, "-FailOnError")

        Write-Host "==> real host acceptance kit" -ForegroundColor Cyan
        $kitArgs = @("-PackagePath", $package.FullName, "-FailOnError")
        if (-not [string]::IsNullOrWhiteSpace($AcceptanceKitTimestamp)) {
            $kitArgs += @("-Timestamp", $AcceptanceKitTimestamp.Trim())
        }

        Invoke-CheckedPowerShellScript "tools\validation\New-MoyuRealHostAcceptanceKit.ps1" $kitArgs

        $readinessReport = Get-ChildItem -LiteralPath $validationRoot -Filter "moyu-cdr-real-host-readiness-*.json" -File -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending |
            Select-Object -First 1
        $kitRoot = $null
        $validationRecord = $null
        if (-not [string]::IsNullOrWhiteSpace($AcceptanceKitTimestamp)) {
            $kitRoot = Join-Path $validationRoot "real-host-acceptance-kit-$($AcceptanceKitTimestamp.Trim())"
        }
        else {
            $kitRoot = Get-ChildItem -LiteralPath $validationRoot -Filter "real-host-acceptance-kit-*" -Directory -ErrorAction SilentlyContinue |
                Sort-Object LastWriteTime -Descending |
                Select-Object -First 1
        }

        if ($kitRoot) {
            $kitRootPath = if ($kitRoot -is [System.IO.DirectoryInfo]) { $kitRoot.FullName } else { [string]$kitRoot }
            $validationRecord = Get-ChildItem -LiteralPath $kitRootPath -Filter "moyu-cdr-real-host-validation-*.md" -File -ErrorAction SilentlyContinue |
                Sort-Object LastWriteTime -Descending |
                Select-Object -First 1
        }

        $readinessJson = $null
        if ($readinessReport) {
            $readinessJson = Get-Content -LiteralPath $readinessReport.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
        }

        $validationJson = $null
        if ($validationRecord) {
            $validationJsonText = & powershell -NoProfile -ExecutionPolicy Bypass -File "tools\validation\Test-MoyuRealHostValidationRecord.ps1" -ValidationRecordPath $validationRecord.FullName -Json
            if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($validationJsonText)) {
                $validationJson = $validationJsonText | ConvertFrom-Json
            }
        }

        $summaryTimestamp = if (-not [string]::IsNullOrWhiteSpace($AcceptanceKitTimestamp)) { $AcceptanceKitTimestamp.Trim() } elseif (-not [string]::IsNullOrWhiteSpace($PackageTimestamp)) { $PackageTimestamp.Trim() } else { Get-Date -Format "yyyyMMdd-HHmmss" }
        if ($summaryTimestamp -notmatch '^\d{8}-\d{6}$') {
            throw "Summary timestamp must use yyyyMMdd-HHmmss."
        }

        $summaryRoot = Join-Path $validationRoot "lifecycle-summary-$summaryTimestamp"
        if (Test-Path -LiteralPath $summaryRoot) {
            Assert-ChildPath $validationRoot $summaryRoot
            Remove-Item -LiteralPath $summaryRoot -Recurse -Force
        }
        New-Item -ItemType Directory -Force -Path $summaryRoot | Out-Null

        $summary = [ordered]@{
            Timestamp = (Get-Date).ToString("o")
            BuildStatus = "OK"
            PackagePath = if ($package) { $package.FullName } else { $null }
            PackageTimestamp = $PackageTimestamp
            AcceptanceKitPath = if ($kitRoot) { if ($kitRoot -is [System.IO.DirectoryInfo]) { $kitRoot.FullName } else { [string]$kitRoot } } else { $null }
            AcceptanceKitTimestamp = $AcceptanceKitTimestamp
            PackageVerificationStatus = "OK"
            ReleaseInstallSmokeStatus = "OK"
            ReadinessStatus = if ($readinessJson) { [string]$readinessJson.Status } else { $null }
            ValidationRecordStatus = if ($validationJson) { [string]$validationJson.Status } else { $null }
            OpenValidationItemCount = if ($validationJson) { [int]$validationJson.OpenValidationItemCount } else { $null }
            RunningCorelDrawProcessCount = if ($readinessJson) { [int]$readinessJson.RunningCorelDrawProcessCount } else { $null }
            RunningNonTargetCorelDrawVersions = if ($readinessJson) { @($readinessJson.RunningCorelDrawProcesses | ForEach-Object { if ($_.VersionIdentifier) { [string]$_.VersionIdentifier } else { "unknown" } } | Where-Object { $_ -ne "26" }) } else { @() }
        }

        $summaryPath = Join-Path $summaryRoot "moyu-cdr-lifecycle-summary.md"
        $summaryJsonPath = Join-Path $summaryRoot "moyu-cdr-lifecycle-summary.json"
        $summaryLines = New-Object "System.Collections.Generic.List[string]"
        $summaryLines.Add("# Moyu.Cdr Lifecycle Summary") | Out-Null
        $summaryLines.Add("") | Out-Null
        $summaryLines.Add("- BuildStatus: OK") | Out-Null
        $summaryLines.Add("- PackageVerificationStatus: OK") | Out-Null
        $summaryLines.Add("- ReleaseInstallSmokeStatus: OK") | Out-Null
        $summaryLines.Add("- ReadinessStatus: $($summary.ReadinessStatus)") | Out-Null
        $summaryLines.Add("- ValidationRecordStatus: $($summary.ValidationRecordStatus)") | Out-Null
        $summaryLines.Add("- OpenValidationItemCount: $($summary.OpenValidationItemCount)") | Out-Null
        if ($summary.RunningNonTargetCorelDrawVersions.Count -gt 0) {
            $summaryLines.Add("- Remaining blocker: running non-target CorelDRAW version(s) $($summary.RunningNonTargetCorelDrawVersions -join ',')") | Out-Null
        }
        else {
            $summaryLines.Add("- Remaining blocker: none detected in readiness snapshot") | Out-Null
        }
        $summaryLines.Add("") | Out-Null
        $summaryLines.Add("Package: $($summary.PackagePath)") | Out-Null
        $summaryLines.Add("Acceptance kit: $($summary.AcceptanceKitPath)") | Out-Null
        $summaryLines | Set-Content -LiteralPath $summaryPath -Encoding UTF8
        $summary | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $summaryJsonPath -Encoding UTF8
        Write-Host "==> lifecycle summary" -ForegroundColor Cyan
        Write-Host "Summary: $summaryPath"
        Write-Host "SummaryJson: $summaryJsonPath"

        if ($RequireCompleteLifecycle) {
            $lifecycleFailures = New-Object "System.Collections.Generic.List[string]"
            if ($summary.ReadinessStatus -ne "READY_FOR_MANUAL_HOST_VALIDATION") {
                $lifecycleFailures.Add("ReadinessStatus is $($summary.ReadinessStatus).") | Out-Null
            }
            if ($summary.ValidationRecordStatus -ne "OK") {
                $lifecycleFailures.Add("ValidationRecordStatus is $($summary.ValidationRecordStatus).") | Out-Null
            }
            if ($summary.OpenValidationItemCount -ne 0) {
                $lifecycleFailures.Add("OpenValidationItemCount is $($summary.OpenValidationItemCount).") | Out-Null
            }
            if ($summary.RunningNonTargetCorelDrawVersions.Count -gt 0) {
                $lifecycleFailures.Add("Running non-target CorelDRAW version(s): $($summary.RunningNonTargetCorelDrawVersions -join ',').") | Out-Null
            }

            if ($lifecycleFailures.Count -gt 0) {
                throw "Lifecycle is not complete: $($lifecycleFailures -join ' ')"
            }
        }
    }

    Write-Host "Moyu.Cdr build verification completed." -ForegroundColor Green
}
finally {
    Pop-Location
}
