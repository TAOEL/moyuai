param(
    [string]$PackagePath,
    [switch]$Json,
    [switch]$FailOnError
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..\..")
$tempRoot = $null

function Add-Failure {
    param(
        [System.Collections.Generic.List[string]]$Failures,
        [string]$Message
    )

    $Failures.Add($Message) | Out-Null
}

function Get-DefaultPackagePath {
    $releaseRoot = Join-Path $repoRoot "artifacts\release"
    if (-not (Test-Path -LiteralPath $releaseRoot)) {
        return $null
    }

    $zip = Get-ChildItem -LiteralPath $releaseRoot -Filter "moyu-cdr-v*.zip" -File -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1

    if ($zip) {
        return $zip.FullName
    }

    $directory = Get-ChildItem -LiteralPath $releaseRoot -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -like "moyu-cdr-v*" } |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1

    if ($directory) {
        return $directory.FullName
    }

    return $null
}

function Resolve-PackageRoot {
    param([string]$Path)

    $fullPath = [System.IO.Path]::GetFullPath($Path)
    if (-not (Test-Path -LiteralPath $fullPath)) {
        throw "Package path does not exist: $fullPath"
    }

    $item = Get-Item -LiteralPath $fullPath
    if ($item.PSIsContainer) {
        return [pscustomobject]@{
            Root = $item.FullName
            Source = $item.FullName
            IsZip = $false
            TempRoot = $null
        }
    }

    if ($item.Extension -ne ".zip") {
        throw "Package path must be a directory or .zip file: $fullPath"
    }

    $temp = Join-Path $env:TEMP ("moyu-cdr-package-verify-" + [Guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Force -Path $temp | Out-Null
    Expand-Archive -LiteralPath $item.FullName -DestinationPath $temp -Force

    return [pscustomobject]@{
        Root = $temp
        Source = $item.FullName
        IsZip = $true
        TempRoot = $temp
    }
}

function Test-RequiredFile {
    param(
        [string]$Root,
        [string]$RelativePath,
        [System.Collections.Generic.List[string]]$Failures
    )

    $path = Join-Path $Root $RelativePath
    if (-not (Test-Path -LiteralPath $path)) {
        Add-Failure $Failures "Missing required file: $RelativePath"
        return $false
    }

    return $true
}

function Test-MarkdownLinks {
    param(
        [string]$Root,
        [string]$RelativePath,
        [System.Collections.Generic.List[string]]$Failures
    )

    $path = Join-Path $Root $RelativePath
    if (-not (Test-Path -LiteralPath $path)) {
        return
    }

    $baseDirectory = Split-Path -Parent $path
    $text = Get-Content -LiteralPath $path -Raw -Encoding UTF8
    foreach ($match in [regex]::Matches($text, '\[[^\]]+\]\(([^)]+\.md)(?:#[^)]+)?\)')) {
        $target = $match.Groups[1].Value
        if ($target -match '^[a-z]+://' -or [System.IO.Path]::IsPathRooted($target)) {
            continue
        }

        $rootFull = [System.IO.Path]::GetFullPath($Root).TrimEnd('\') + '\'
        $targetPath = [System.IO.Path]::GetFullPath((Join-Path $baseDirectory $target))
        if (-not $targetPath.StartsWith($rootFull, [System.StringComparison]::OrdinalIgnoreCase)) {
            Add-Failure $Failures "Markdown link target escapes package in ${RelativePath}: $target"
            continue
        }

        if (-not (Test-Path -LiteralPath $targetPath)) {
            Add-Failure $Failures "Markdown link target is missing in ${RelativePath}: $target"
        }
    }
}

function Test-PackageMarkdownLinks {
    param(
        [string]$Root,
        [System.Collections.Generic.List[string]]$Failures
    )

    Test-MarkdownLinks $Root "README.md" $Failures
    $rootFull = [System.IO.Path]::GetFullPath($Root).TrimEnd('\') + '\'

    foreach ($directory in @("docs", "tools")) {
        $scanRoot = Join-Path $Root $directory
        if (-not (Test-Path -LiteralPath $scanRoot)) {
            continue
        }

        foreach ($file in @(Get-ChildItem -LiteralPath $scanRoot -Recurse -Filter "*.md" -File | Sort-Object FullName)) {
            $relative = $file.FullName.Substring($rootFull.Length)
            Test-MarkdownLinks $Root $relative $Failures
        }
    }
}

function Test-PackageScriptReferences {
    param(
        [string]$Root,
        [System.Collections.Generic.List[string]]$Failures
    )

    $rootFull = [System.IO.Path]::GetFullPath($Root).TrimEnd('\') + '\'
    $docsRoot = Join-Path $Root "docs"
    $toolsRoot = Join-Path $Root "tools"
    $files = New-Object "System.Collections.Generic.List[object]"

    foreach ($relative in @("README.md")) {
        $path = Join-Path $Root $relative
        if (Test-Path -LiteralPath $path) {
            $files.Add((Get-Item -LiteralPath $path)) | Out-Null
        }
    }

    if (Test-Path -LiteralPath $docsRoot) {
        foreach ($file in @(Get-ChildItem -LiteralPath $docsRoot -Filter "REAL_HOST*.md" -File | Sort-Object FullName)) {
            $files.Add($file) | Out-Null
        }
    }

    if (Test-Path -LiteralPath $toolsRoot) {
        foreach ($file in @(Get-ChildItem -LiteralPath $toolsRoot -Recurse -Filter "README.md" -File | Sort-Object FullName)) {
            $files.Add($file) | Out-Null
        }
    }

    foreach ($file in $files) {
        $relative = $file.FullName.Substring($rootFull.Length)
        $text = Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8
        foreach ($match in [regex]::Matches($text, '(?i)(?:^|[\s`"''(])((?:\.\\)?(?:installer|tools)[\\/][^\s`"'')|]+?\.ps1)')) {
            $target = $match.Groups[1].Value.Trim()
            $normalized = $target.TrimStart('.\').Replace('/', '\')
            $targetPath = Join-Path $Root $normalized
            if (-not (Test-Path -LiteralPath $targetPath)) {
                Add-Failure $Failures "Package doc script reference is missing in ${relative}: $target"
            }
        }
    }
}

function Test-ValidationToolSmoke {
    param(
        [string]$Root,
        [System.Collections.Generic.List[string]]$Failures
    )

    $validationTool = Join-Path $Root "tools\validation\New-MoyuRealHostValidationRecord.ps1"
    $executionPlanTool = Join-Path $Root "tools\validation\New-MoyuRealHostExecutionPlan.ps1"
    if (-not (Test-Path -LiteralPath $validationTool)) {
        return
    }

    $smokeRoot = Join-Path $env:TEMP ("moyu-cdr-validation-tool-smoke-" + [Guid]::NewGuid().ToString("N"))

    try {
        & powershell -NoProfile -ExecutionPolicy Bypass -File $validationTool `
            -OutputDirectory $smokeRoot `
            -CorelDrawVersion "CorelDRAW Package Verify" `
            -CorelVersionIdentifier 27 `
            -DockHostMode Debug `
            -DisableOfficialCorelDockerAdapter `
            -SkipRegistrationPlan *> $null
        if ($LASTEXITCODE -ne 0) {
            Add-Failure $Failures "Validation record generator smoke failed with exit code $LASTEXITCODE."
            return
        }

        $validationRecord = Get-ChildItem -LiteralPath $smokeRoot -Filter "moyu-cdr-real-host-validation-*.md" -File -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending |
            Select-Object -First 1
        $registrationRecord = Get-ChildItem -LiteralPath $smokeRoot -Filter "moyu-cdr-registration-confirmation-*.md" -File -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending |
            Select-Object -First 1

        if (-not $validationRecord) {
            Add-Failure $Failures "Validation record generator did not create a real host validation record."
            return
        }

        if (-not $registrationRecord) {
            Add-Failure $Failures "Validation record generator did not create a registration confirmation record."
            return
        }

        $validationText = Get-Content -LiteralPath $validationRecord.FullName -Raw -Encoding UTF8
        $registrationText = Get-Content -LiteralPath $registrationRecord.FullName -Raw -Encoding UTF8

        if ($validationText -notmatch [regex]::Escape("CorelDRAW Package Verify")) {
            Add-Failure $Failures "Validation record generator did not prefill CorelDRAW version."
        }

        foreach ($requiredText in @(
            "AllowOfficialCorelDockerAdapter",
            "False",
            "Docker Adapter",
            "ActiveDockPanelHostKind = CorelDocker",
            "ActiveDockerAdapterType = CorelDockerAdapter",
            "IsDockerAdapterAttached = True",
            "WebViewCreateCount <= 1",
            "OfficialCorelDockerAdapterDefaultEnabled = false")) {
            if ($validationText -notmatch [regex]::Escape($requiredText)) {
                Add-Failure $Failures "Validation record generator output is missing Docker gate text: $requiredText"
            }
        }

        if ($registrationText -notmatch "\|\s*27\s*\|") {
            Add-Failure $Failures "Validation record generator did not prefill CorelDRAW version identifier."
        }

        if (Test-Path -LiteralPath $executionPlanTool) {
            & powershell -NoProfile -ExecutionPolicy Bypass -File $executionPlanTool `
                -OutputDirectory $smokeRoot `
                -CorelDrawVersion "CorelDRAW Package Verify" `
                -CorelVersionIdentifier 27 `
                -ConfirmedRegistryPath "HKCU:\Software\Corel\Moyu.CdrPackageVerify\27" *> $null

            if ($LASTEXITCODE -ne 0) {
                Add-Failure $Failures "Real host execution plan generator smoke failed with exit code $LASTEXITCODE."
                return
            }

            $executionPlan = Get-ChildItem -LiteralPath $smokeRoot -Filter "moyu-cdr-real-host-execution-plan-*.md" -File -ErrorAction SilentlyContinue |
                Sort-Object LastWriteTime -Descending |
                Select-Object -First 1

            if (-not $executionPlan) {
                Add-Failure $Failures "Real host execution plan generator did not create a plan."
                return
            }

            $executionPlanText = Get-Content -LiteralPath $executionPlan.FullName -Raw -Encoding UTF8
            foreach ($requiredText in @(
                "New-MoyuRealHostValidationRecord.ps1",
                "New-MoyuConfirmedCorelRegistrationManifest.ps1",
                "PreviewCorelDrawRegistration",
                "RegisterCorelDrawAddIn",
                "UnregisterCorelDrawAddIn",
                "Stop conditions")) {
                if ($executionPlanText -notmatch [regex]::Escape($requiredText)) {
                    Add-Failure $Failures "Real host execution plan is missing required text: $requiredText"
                }
            }
        }

        $overrideRoot = Join-Path $smokeRoot "override"
        & powershell -NoProfile -ExecutionPolicy Bypass -File $validationTool `
            -OutputDirectory $overrideRoot `
            -CorelDrawVersion "CorelDRAW Package Verify" `
            -CorelVersionIdentifier 27 `
            -DockHostMode CorelDocker `
            -AllowOfficialCorelDockerAdapter `
            -ActiveDockPanelHostKind CorelDocker `
            -ActiveDockerAdapterType CorelDockerAdapter `
            -IsDockerAdapterAttached True `
            -WebViewCreateCount 1 `
            -SkipRegistrationPlan *> $null

        if ($LASTEXITCODE -ne 0) {
            Add-Failure $Failures "Validation record generator override smoke failed with exit code $LASTEXITCODE."
            return
        }

        $overrideRecord = Get-ChildItem -LiteralPath $overrideRoot -Filter "moyu-cdr-real-host-validation-*.md" -File -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending |
            Select-Object -First 1

        if (-not $overrideRecord) {
            Add-Failure $Failures "Validation record generator override smoke did not create a real host validation record."
            return
        }

        $overrideText = Get-Content -LiteralPath $overrideRecord.FullName -Raw -Encoding UTF8
        foreach ($requiredText in @(
            "| DockHostMode | CorelDocker |",
            "| AllowOfficialCorelDockerAdapter | True |",
            "| ActiveDockPanelHostKind | CorelDocker |",
            "| ActiveDockerAdapterType | CorelDockerAdapter |",
            "| IsDockerAdapterAttached | True |",
            "| WebViewCreateCount | 1 |")) {
            if ($overrideText -notmatch [regex]::Escape($requiredText)) {
                Add-Failure $Failures "Validation record generator override output is missing snapshot text: $requiredText"
            }
        }
    }
    catch {
        Add-Failure $Failures "Validation record generator smoke threw an exception: $($_.Exception.Message)"
    }
    finally {
        if (Test-Path -LiteralPath $smokeRoot) {
            Remove-Item -LiteralPath $smokeRoot -Recurse -Force
        }
    }
}

function Test-FeatureDocsSmoke {
    param(
        [string]$Root,
        [System.Collections.Generic.List[string]]$Failures
    )

    $tool = Join-Path $Root "tools\validation\Test-MoyuFeatureDocs.ps1"
    if (-not (Test-Path -LiteralPath $tool)) {
        return
    }

    & powershell -NoProfile -ExecutionPolicy Bypass -File $tool -FailOnError *> $null
    if ($LASTEXITCODE -ne 0) {
        Add-Failure $Failures "Feature docs package validation failed with exit code $LASTEXITCODE."
    }
}

function Test-RegistrationManifestGeneratorSmoke {
    param(
        [string]$Root,
        [System.Collections.Generic.List[string]]$Failures
    )

    $generator = Join-Path $Root "installer\New-MoyuCorelRegistrationManifest.ps1"
    $confirmedGenerator = Join-Path $Root "installer\New-MoyuConfirmedCorelRegistrationManifest.ps1"
    $previewTool = Join-Path $Root "installer\Get-MoyuCorelRegistrationPreview.ps1"
    $validator = Join-Path $Root "installer\Test-MoyuCorelRegistrationManifest.ps1"
    if (-not (Test-Path -LiteralPath $generator) -or -not (Test-Path -LiteralPath $validator)) {
        return
    }

    $smokeRoot = Join-Path $env:TEMP ("moyu-cdr-registration-manifest-smoke-" + [Guid]::NewGuid().ToString("N"))
    $manifestPath = Join-Path $smokeRoot "moyu-cdr-coreldraw-registration-manifest.confirmed-smoke.json"

    try {
        New-Item -ItemType Directory -Force -Path $smokeRoot | Out-Null
        $confirmedAt = (Get-Date).ToString("o")

        & powershell -NoProfile -ExecutionPolicy Bypass -File $generator `
            -OutputPath $manifestPath `
            -Status CONFIRMED `
            -EnableCorelVersionIdentifier 27 `
            -ProductLabel "Moyu.Cdr" `
            -RegistrationKind "AddIn" `
            -RegistryPath "HKCU:\Software\Corel\Moyu.CdrPackageVerify\27" `
            -ConfirmationSource "package verification smoke" `
            -ConfirmedBy "PackageVerifier" `
            -ConfirmedAt $confirmedAt *> $null

        if ($LASTEXITCODE -ne 0) {
            Add-Failure $Failures "Registration manifest generator smoke failed with exit code $LASTEXITCODE."
            return
        }

        & powershell -NoProfile -ExecutionPolicy Bypass -File $validator -ManifestPath $manifestPath -RequireConfirmed -FailOnError *> $null
        if ($LASTEXITCODE -ne 0) {
            Add-Failure $Failures "Generated registration manifest did not pass RequireConfirmed validation."
            return
        }

        $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
        $enabledTargets = @($manifest.Targets | Where-Object { [bool]$_.Enabled })
        if ($enabledTargets.Count -ne 1 -or [string]$enabledTargets[0].CorelVersionIdentifier -ne "27") {
            Add-Failure $Failures "Registration manifest generator did not enable exactly one target version 27."
        }

        if (Test-Path -LiteralPath $previewTool) {
            $previewJson = & powershell -NoProfile -ExecutionPolicy Bypass -File $previewTool `
                -ManifestPath $manifestPath `
                -InstallRoot $smokeRoot `
                -Json `
                -FailOnError

            if ($LASTEXITCODE -ne 0) {
                Add-Failure $Failures "Registration preview smoke failed with exit code $LASTEXITCODE."
                return
            }

            $preview = $previewJson | ConvertFrom-Json
            if ($preview.Status -ne "OK" -or [int]$preview.WouldWriteCount -ne 1) {
                Add-Failure $Failures "Registration preview did not report exactly one safe write."
            }

            $firstWrite = @($preview.WouldWrite | Select-Object -First 1)
            if (-not $firstWrite -or [string]$firstWrite.RegistryPath -ne "HKCU:\Software\Corel\Moyu.CdrPackageVerify\27") {
                Add-Failure $Failures "Registration preview did not report the expected registry path."
            }
        }

        if (Test-Path -LiteralPath $confirmedGenerator) {
            $confirmedManifestPath = Join-Path $smokeRoot "moyu-cdr-coreldraw-registration-manifest.confirmed-helper-smoke.json"
            & powershell -NoProfile -ExecutionPolicy Bypass -File $confirmedGenerator `
                -OutputPath $confirmedManifestPath `
                -CorelVersionIdentifier 27 `
                -ProductLabel "Moyu.Cdr" `
                -RegistrationKind "AddIn" `
                -RegistryPath "HKCU:\Software\Corel\Moyu.CdrPackageVerifyConfirmedHelper\27" `
                -ConfirmationSource "package verification confirmed helper smoke" `
                -ConfirmedBy "PackageVerifier" `
                -ConfirmedAt $confirmedAt *> $null

            if ($LASTEXITCODE -ne 0) {
                Add-Failure $Failures "Confirmed registration manifest helper smoke failed with exit code $LASTEXITCODE."
                return
            }

            & powershell -NoProfile -ExecutionPolicy Bypass -File $validator -ManifestPath $confirmedManifestPath -RequireConfirmed -FailOnError *> $null
            if ($LASTEXITCODE -ne 0) {
                Add-Failure $Failures "Confirmed registration manifest helper output did not pass RequireConfirmed validation."
                return
            }
        }
    }
    catch {
        Add-Failure $Failures "Registration manifest generator smoke threw an exception: $($_.Exception.Message)"
    }
    finally {
        if (Test-Path -LiteralPath $smokeRoot) {
            Remove-Item -LiteralPath $smokeRoot -Recurse -Force
        }
    }
}

function Test-RegistrationPlanSmoke {
    param(
        [string]$Root,
        [System.Collections.Generic.List[string]]$Failures
    )

    $planTool = Join-Path $Root "installer\Get-MoyuCorelRegistrationPlan.ps1"
    if (-not (Test-Path -LiteralPath $planTool)) {
        return
    }

    $smokeRoot = Join-Path $env:TEMP ("moyu-cdr-registration-plan-smoke-" + [Guid]::NewGuid().ToString("N"))

    try {
        New-Item -ItemType Directory -Force -Path $smokeRoot | Out-Null
        & powershell -NoProfile -ExecutionPolicy Bypass -File $planTool -OutputDirectory $smokeRoot *> $null

        if ($LASTEXITCODE -ne 0) {
            Add-Failure $Failures "Registration plan smoke failed with exit code $LASTEXITCODE."
            return
        }

        $jsonReport = Get-ChildItem -LiteralPath $smokeRoot -Filter "moyu-cdr-coreldraw-registration-plan-*.json" -File -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending |
            Select-Object -First 1
        $markdownReport = Get-ChildItem -LiteralPath $smokeRoot -Filter "moyu-cdr-coreldraw-registration-plan-*.md" -File -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending |
            Select-Object -First 1

        if (-not $jsonReport) {
            Add-Failure $Failures "Registration plan smoke did not create a JSON report."
            return
        }

        if (-not $markdownReport) {
            Add-Failure $Failures "Registration plan smoke did not create a Markdown report."
            return
        }

        $report = Get-Content -LiteralPath $jsonReport.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($report.PSObject.Properties["EvidenceSummary"] -eq $null) {
            Add-Failure $Failures "Registration plan JSON is missing EvidenceSummary."
        }

        if ($report.PSObject.Properties["ManifestFieldChecklist"] -eq $null -or @($report.ManifestFieldChecklist).Count -eq 0) {
            Add-Failure $Failures "Registration plan JSON is missing ManifestFieldChecklist."
        }

        $markdownText = Get-Content -LiteralPath $markdownReport.FullName -Raw -Encoding UTF8
        if ($markdownText -notmatch "Manifest Confirmation Checklist") {
            Add-Failure $Failures "Registration plan Markdown is missing Manifest Confirmation Checklist."
        }

        if ($markdownText -notmatch "These candidates are evidence for manual review only") {
            Add-Failure $Failures "Registration plan Markdown does not mark registry candidates as manual-review evidence."
        }
    }
    catch {
        Add-Failure $Failures "Registration plan smoke threw an exception: $($_.Exception.Message)"
    }
    finally {
        if (Test-Path -LiteralPath $smokeRoot) {
            Remove-Item -LiteralPath $smokeRoot -Recurse -Force
        }
    }
}

function Test-RealHostReadinessSmoke {
    param(
        [string]$Root,
        [System.Collections.Generic.List[string]]$Failures
    )

    $readinessTool = Join-Path $Root "tools\validation\Test-MoyuRealHostReadiness.ps1"
    if (-not (Test-Path -LiteralPath $readinessTool)) {
        return
    }

    $smokeRoot = Join-Path $env:TEMP ("moyu-cdr-real-host-readiness-smoke-" + [Guid]::NewGuid().ToString("N"))

    try {
        New-Item -ItemType Directory -Force -Path $smokeRoot | Out-Null
        $readinessJson = & powershell -NoProfile -ExecutionPolicy Bypass -File $readinessTool `
            -PackagePath $Root `
            -OutputDirectory $smokeRoot `
            -Json

        if ($LASTEXITCODE -ne 0) {
            Add-Failure $Failures "Real host readiness smoke failed with exit code $LASTEXITCODE."
            return
        }

        $readiness = $readinessJson | ConvertFrom-Json
        if ($readiness.Status -ne "READY_FOR_MANUAL_HOST_VALIDATION" -and $readiness.Status -ne "BLOCKED") {
            Add-Failure $Failures "Real host readiness smoke returned an unknown status: $($readiness.Status)"
        }

        $fatalFailures = @($readiness.FatalFailures)
        foreach ($failure in $fatalFailures) {
            if ($failure -match "Missing required file" `
                -or $failure -match "generator failed" `
                -or $failure -match "smoke output was not created") {
                Add-Failure $Failures "Real host readiness smoke reported a package/tool failure: $failure"
            }
        }

        foreach ($requiredText in @(
            "tools\validation\New-MoyuRealHostExecutionPlan.ps1",
            "tools\validation\New-MoyuRealHostValidationRecord.ps1",
            "docs\REAL_HOST_ACCEPTANCE_QUICKSTART.md",
            "docs\REAL_HOST_EXECUTION_PLAN_TEMPLATE.md")) {
            if (@($readiness.RequiredFiles) -notcontains $requiredText) {
                Add-Failure $Failures "Real host readiness smoke is missing required file check: $requiredText"
            }
        }

        if ([string]::IsNullOrWhiteSpace([string]$readiness.SmokeOutputDirectory) -or -not (Test-Path -LiteralPath ([string]$readiness.SmokeOutputDirectory))) {
            Add-Failure $Failures "Real host readiness smoke did not create a smoke output directory."
        }
    }
    catch {
        Add-Failure $Failures "Real host readiness smoke threw an exception: $($_.Exception.Message)"
    }
    finally {
        if (Test-Path -LiteralPath $smokeRoot) {
            Remove-Item -LiteralPath $smokeRoot -Recurse -Force
        }
    }
}

function Test-RealHostAcceptanceKitSmoke {
    param(
        [string]$Root,
        [System.Collections.Generic.List[string]]$Failures
    )

    $kitTool = Join-Path $Root "tools\validation\New-MoyuRealHostAcceptanceKit.ps1"
    if (-not (Test-Path -LiteralPath $kitTool)) {
        return
    }

    $smokeRoot = Join-Path $env:TEMP ("moyu-cdr-real-host-kit-smoke-" + [Guid]::NewGuid().ToString("N"))

    try {
        New-Item -ItemType Directory -Force -Path $smokeRoot | Out-Null
        $kitJson = & powershell -NoProfile -ExecutionPolicy Bypass -File $kitTool `
            -PackagePath $Root `
            -OutputDirectory $smokeRoot `
            -CorelDrawVersion "CorelDRAW Package Verify" `
            -CorelVersionIdentifier 27 `
            -SkipRegistrationPlan `
            -Json

        if ($LASTEXITCODE -ne 0) {
            Add-Failure $Failures "Real host acceptance kit smoke failed with exit code $LASTEXITCODE."
            return
        }

        $kit = $kitJson | ConvertFrom-Json
        if ($kit.ReadinessStatus -ne "READY_FOR_MANUAL_HOST_VALIDATION" -and $kit.ReadinessStatus -ne "BLOCKED") {
            Add-Failure $Failures "Real host acceptance kit returned an unknown readiness status: $($kit.ReadinessStatus)"
        }

        foreach ($field in @("Index", "ReadinessReport", "ExecutionPlan", "CommandChecklist", "ValidationRecord", "RegistrationConfirmation")) {
            $path = [string]$kit.$field
            if ([string]::IsNullOrWhiteSpace($path) -or -not (Test-Path -LiteralPath $path)) {
                Add-Failure $Failures "Real host acceptance kit did not create file: $field"
            }
        }

        if (-not [string]::IsNullOrWhiteSpace([string]$kit.Index) -and (Test-Path -LiteralPath ([string]$kit.Index))) {
            $indexText = Get-Content -LiteralPath ([string]$kit.Index) -Raw -Encoding UTF8
            foreach ($requiredText in @("ReadinessStatus", "RunningCorelDrawProcessCount", "RunningCorelDrawVersions", "RunningNonTargetCorelDrawVersions", "OpenValidationItemCount", "Safety Notes", "Validation Follow-up", "Test-MoyuRealHostValidationRecord.ps1", "Execution plan", "Command checklist", "Validation record draft", "CONFIRMED registration manifest")) {
                if ($indexText -notmatch [regex]::Escape($requiredText)) {
                    Add-Failure $Failures "Real host acceptance kit index is missing required text: $requiredText"
                }
            }
        }

        if (-not [string]::IsNullOrWhiteSpace([string]$kit.CommandChecklist) -and (Test-Path -LiteralPath ([string]$kit.CommandChecklist))) {
            $checklistText = Get-Content -LiteralPath ([string]$kit.CommandChecklist) -Raw -Encoding UTF8
            foreach ($requiredText in @("Invoke-MoyuCorelDrawComSmoke.ps1", "Invoke-MoyuRealHostRegistrationDryRun.ps1", "Test-MoyuRealHostInstallState.ps1", "Test-MoyuRealHostValidationRecord.ps1", "New-MoyuConfirmedCorelRegistrationManifest.ps1", "PreviewCorelDrawRegistration", "RegisterCorelDrawAddIn", "UnregisterCorelDrawAddIn")) {
                if ($checklistText -notmatch [regex]::Escape($requiredText)) {
                    Add-Failure $Failures "Real host command checklist is missing required command text: $requiredText"
                }
            }
        }

        $recordTool = Join-Path $Root "tools\validation\Test-MoyuRealHostValidationRecord.ps1"
        if ((Test-Path -LiteralPath $recordTool) -and -not [string]::IsNullOrWhiteSpace([string]$kit.ValidationRecord) -and (Test-Path -LiteralPath ([string]$kit.ValidationRecord))) {
            $recordJson = & powershell -NoProfile -ExecutionPolicy Bypass -File $recordTool -ValidationRecordPath ([string]$kit.ValidationRecord) -Json
            if ($LASTEXITCODE -ne 0) {
                Add-Failure $Failures "Real host validation record checker failed with exit code $LASTEXITCODE."
            }
            else {
                $recordCheck = $recordJson | ConvertFrom-Json
                if ($recordCheck.Status -ne "INCOMPLETE") {
                    Add-Failure $Failures "Generated validation record draft should be INCOMPLETE before manual fill, got: $($recordCheck.Status)"
                }

                if ([int]$recordCheck.OpenValidationItemCount -le 0) {
                    Add-Failure $Failures "Generated validation record draft should report open validation items."
                }
            }
        }
    }
    catch {
        Add-Failure $Failures "Real host acceptance kit smoke threw an exception: $($_.Exception.Message)"
    }
    finally {
        if (Test-Path -LiteralPath $smokeRoot) {
            Remove-Item -LiteralPath $smokeRoot -Recurse -Force
        }
    }
}

function Test-RealHostRegistrationDryRunSmoke {
    param(
        [string]$Root,
        [System.Collections.Generic.List[string]]$Failures
    )

    $dryRunTool = Join-Path $Root "tools\validation\Invoke-MoyuRealHostRegistrationDryRun.ps1"
    if (-not (Test-Path -LiteralPath $dryRunTool)) {
        return
    }

    $smokeRoot = Join-Path $env:TEMP ("moyu-cdr-registration-dry-run-smoke-" + [Guid]::NewGuid().ToString("N"))
    $sourcePath = Join-Path $Root "App"

    try {
        New-Item -ItemType Directory -Force -Path $smokeRoot | Out-Null
        $dryRunJson = & powershell -NoProfile -ExecutionPolicy Bypass -File $dryRunTool `
            -SourcePath $sourcePath `
            -InstallRoot $smokeRoot `
            -OutputDirectory $smokeRoot `
            -CorelVersionIdentifier 27 `
            -RegistrationKind AddIn `
            -RegistryPath "HKCU:\Software\Corel\Moyu.CdrPackageVerifyDryRun\27" `
            -Json `
            -FailOnError

        if ($LASTEXITCODE -ne 0) {
            Add-Failure $Failures "Real host registration dry run smoke failed with exit code $LASTEXITCODE."
            return
        }

        $dryRun = $dryRunJson | ConvertFrom-Json
        if ($dryRun.Status -ne "OK") {
            Add-Failure $Failures "Real host registration dry run status is not OK: $($dryRun.Status)"
        }

        if ([int]$dryRun.WouldWriteCount -ne 1) {
            Add-Failure $Failures "Real host registration dry run did not preview exactly one registry write."
        }

        foreach ($field in @("ManifestPath", "PreviewJson", "PreviewMarkdown")) {
            $path = [string]$dryRun.$field
            if ([string]::IsNullOrWhiteSpace($path) -or -not (Test-Path -LiteralPath $path)) {
                Add-Failure $Failures "Real host registration dry run did not create file: $field"
            }
        }
    }
    catch {
        Add-Failure $Failures "Real host registration dry run smoke threw an exception: $($_.Exception.Message)"
    }
    finally {
        if (Test-Path -LiteralPath $smokeRoot) {
            Remove-Item -LiteralPath $smokeRoot -Recurse -Force
        }
    }
}

function Read-ChecksumFile {
    param([string]$Path)

    $entries = @{}
    $lines = Get-Content -LiteralPath $Path -Encoding UTF8
    foreach ($line in $lines) {
        if ([string]::IsNullOrWhiteSpace($line)) {
            continue
        }

        $match = [regex]::Match($line, "^([0-9a-fA-F]{64})\s\s(.+)$")
        if (-not $match.Success) {
            throw "Invalid checksum line: $line"
        }

        $entries[$match.Groups[2].Value] = $match.Groups[1].Value.ToLowerInvariant()
    }

    return $entries
}

if ([string]::IsNullOrWhiteSpace($PackagePath)) {
    $PackagePath = Get-DefaultPackagePath
}

if ([string]::IsNullOrWhiteSpace($PackagePath)) {
    throw "PackagePath was not provided and no release package was found."
}

$resolved = Resolve-PackageRoot $PackagePath
$tempRoot = $resolved.TempRoot
$root = $resolved.Root
$failures = New-Object "System.Collections.Generic.List[string]"
$requiredFiles = @(
    "App\Moyu.Cdr.Host.dll",
    "App\Moyu.Cdr.AddonShell.dll",
    "App\WebUI\index.html",
    "App\license-keys.json",
    "Payload\module\module.manifest.json",
    "Payload\module\package.zip",
    "Trust\keyring.json",
    "Trust\keyring-cache.json",
    "Trust\root-keys.json",
    "installer\Install-Moyu.Cdr.ps1",
    "installer\Uninstall-Moyu.Cdr.ps1",
    "installer\Test-MoyuInstallPrerequisites.ps1",
    "installer\Get-MoyuCorelRegistrationPlan.ps1",
    "installer\Get-MoyuCorelRegistrationPreview.ps1",
    "installer\New-MoyuCorelRegistrationManifest.ps1",
    "installer\New-MoyuConfirmedCorelRegistrationManifest.ps1",
    "installer\Test-MoyuCorelRegistrationManifest.ps1",
    "tools\validation\New-MoyuRealHostValidationRecord.ps1",
    "tools\validation\New-MoyuRealHostExecutionPlan.ps1",
    "tools\validation\Test-MoyuRealHostReadiness.ps1",
    "tools\validation\New-MoyuRealHostAcceptanceKit.ps1",
    "tools\validation\New-MoyuRealHostCommandChecklist.ps1",
    "tools\validation\Invoke-MoyuCorelDrawComSmoke.ps1",
    "tools\validation\Test-MoyuFeatureDocs.ps1",
    "tools\validation\Install-MoyuCorelDrawAddon.ps1",
    "tools\validation\Set-MoyuCorelDrawAddonAutoLoad.ps1",
    "tools\validation\Test-MoyuCorelDrawAddonLoad.ps1",
    "tools\validation\Test-MoyuCorelDrawAddonState.ps1",
    "tools\validation\Invoke-MoyuRealHostRegistrationDryRun.ps1",
    "tools\validation\Test-MoyuRealHostInstallState.ps1",
    "tools\validation\Test-MoyuRealHostValidationRecord.ps1",
    "tools\validation\README.md",
    "package-manifest.json",
    "SHA256SUMS.txt",
    "VERSION",
    "README.md",
    "CHANGELOG.md",
    "docs\README.md",
    "docs\RELEASE_CHECKLIST.md",
    "docs\STABILITY_TEST_PLAN.md",
    "docs\REAL_HOST_ACCEPTANCE_QUICKSTART.md",
    "docs\REAL_HOST_EXECUTION_PLAN_TEMPLATE.md",
    "docs\REAL_HOST_COMMAND_CHECKLIST_TEMPLATE.md",
    "docs\REAL_HOST_VALIDATION_TEMPLATE.md",
    "docs\CORELDRAW_REGISTRATION_CONFIRMATION_TEMPLATE.md",
    "docs\CORELDRAW_HOST_BINDING_CHECKLIST.md",
    "docs\CORELDRAW_DOCKER_ADAPTER_ENABLEMENT.md",
    "docs\CORELDRAW_ADDONS_MOUNT_REFERENCE.md",
    "docs\features\README.md"
)

try {
    foreach ($relative in $requiredFiles) {
        Test-RequiredFile $root $relative $failures | Out-Null
    }
    Test-PackageMarkdownLinks $root $failures
    Test-PackageScriptReferences $root $failures

    $manifestPath = Join-Path $root "package-manifest.json"
    $checksumPath = Join-Path $root "SHA256SUMS.txt"
    $manifest = $null
    $checksumEntries = @{}

    if (Test-Path -LiteralPath $manifestPath) {
        try {
            $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
        }
        catch {
            Add-Failure $failures "package-manifest.json is not valid JSON: $($_.Exception.Message)"
        }
    }

    if (Test-Path -LiteralPath $checksumPath) {
        try {
            $checksumEntries = Read-ChecksumFile $checksumPath
        }
        catch {
            Add-Failure $failures "SHA256SUMS.txt is invalid: $($_.Exception.Message)"
        }
    }

    $files = Get-ChildItem -LiteralPath $root -Recurse -File | Sort-Object FullName
    $actualFileCount = @($files).Count

    # “AI 智能文字识别”已延后迭代：RapidOCR 的 Python 运行时和 ONNX 模型
    # 不允许再进入试用包，出现任意一个都算交付范围错误。
    $rapidOcrFiles = @($files | Where-Object {
        $relative = $_.FullName.Substring($root.Length).TrimStart('\')
        $relative.StartsWith("App\Assets\RapidOCR\", [System.StringComparison]::OrdinalIgnoreCase)
    })
    if ($rapidOcrFiles.Count -gt 0) {
        Add-Failure $failures ("Package still contains removed RapidOCR assets: " + (($rapidOcrFiles | ForEach-Object { $_.FullName.Substring($root.Length).TrimStart('\') }) -join ", "))
    }

    # 试用包只允许携带公钥清单、keyring 和本地缓存；私钥进入客户包等同泄露签名能力。
    $allowedTrustFiles = @("keyring.json", "keyring-cache.json", "root-keys.json")
    $unexpectedTrustFiles = @($files | Where-Object {
        $relative = $_.FullName.Substring($root.Length).TrimStart('\')
        if (-not $relative.StartsWith("Trust\", [System.StringComparison]::OrdinalIgnoreCase)) {
            return $false
        }
        $leaf = Split-Path -Leaf $relative
        return -not ($allowedTrustFiles -contains $leaf)
    })
    if ($unexpectedTrustFiles.Count -gt 0) {
        Add-Failure $failures ("Package contains unexpected Trust files: " + (($unexpectedTrustFiles | ForEach-Object { $_.FullName.Substring($root.Length).TrimStart('\') }) -join ", "))
    }

    # 正式包只允许带公钥。除文件名白名单外，再扫内容，防止把 PEM 私钥塞进合法文件名。
    $licenseKeysPathForScan = Join-Path $root "App\license-keys.json"
    if (Test-Path -LiteralPath $licenseKeysPathForScan) {
        $licenseText = Get-Content -LiteralPath $licenseKeysPathForScan -Raw -Encoding UTF8
        if ($licenseText -match "PRIVATE KEY") {
            Add-Failure $failures "App\license-keys.json contains private key material."
        }
        try {
            $licensePayload = $licenseText | ConvertFrom-Json
            if (-not $licensePayload.keys -or @($licensePayload.keys).Count -eq 0) {
                Add-Failure $failures "App\license-keys.json does not contain any public key."
            }
        }
        catch {
            Add-Failure $failures "App\license-keys.json is invalid: $($_.Exception.Message)"
        }
    }

    foreach ($trustName in $allowedTrustFiles) {
        $trustPath = Join-Path $root (Join-Path "Trust" $trustName)
        if (Test-Path -LiteralPath $trustPath) {
            $trustText = Get-Content -LiteralPath $trustPath -Raw -Encoding UTF8
            if ($trustText -match "PRIVATE KEY") {
                Add-Failure $failures "Trust\$trustName contains private key material."
            }
        }
    }

    $bootstrapManifestPath = Join-Path $root "Payload\module\module.manifest.json"
    $bootstrapPackagePath = Join-Path $root "Payload\module\package.zip"
    if ((Test-Path -LiteralPath $bootstrapManifestPath) -and (Test-Path -LiteralPath $bootstrapPackagePath)) {
        try {
            $bootstrapManifest = Get-Content -LiteralPath $bootstrapManifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
            $bootstrapHash = (Get-FileHash -LiteralPath $bootstrapPackagePath -Algorithm SHA256).Hash.ToLowerInvariant()
            $bootstrapSize = (Get-Item -LiteralPath $bootstrapPackagePath).Length
            if ($bootstrapHash -ne [string]$bootstrapManifest.packageHash) {
                Add-Failure $failures "Bootstrap packageHash does not match package.zip."
            }
            if ([long]$bootstrapManifest.packageSize -ne $bootstrapSize) {
                Add-Failure $failures "Bootstrap packageSize does not match package.zip."
            }
            if ([string]$bootstrapManifest.moduleId -ne "moyu.cdr.host") {
                Add-Failure $failures "Bootstrap moduleId must be moyu.cdr.host."
            }
        }
        catch {
            Add-Failure $failures "Bootstrap manifest is invalid: $($_.Exception.Message)"
        }
    }

    if ($manifest -ne $null) {
        if ($manifest.Product -ne "Moyu.Cdr") {
            Add-Failure $failures "Manifest Product is not Moyu.Cdr."
        }

        if ([string]::IsNullOrWhiteSpace([string]$manifest.Version)) {
            Add-Failure $failures "Manifest Version is missing."
        }

        if ([string]::IsNullOrWhiteSpace([string]$manifest.Configuration)) {
            Add-Failure $failures "Manifest Configuration is missing."
        }

        $versionFile = Join-Path $root "VERSION"
        if (Test-Path -LiteralPath $versionFile) {
            $versionText = (Get-Content -LiteralPath $versionFile -Raw -Encoding UTF8).Trim()
            if ($versionText -ne [string]$manifest.Version) {
                Add-Failure $failures "Manifest Version does not match VERSION file."
            }
        }

        $hostAssemblyPath = Join-Path $root "App\Moyu.Cdr.Host.dll"
        if (Test-Path -LiteralPath $hostAssemblyPath) {
            $versionInfo = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($hostAssemblyPath)
            if ($versionInfo.ProductVersion -ne [string]$manifest.Version) {
                Add-Failure $failures "Host assembly ProductVersion does not match manifest Version."
            }
        }

        if ([int]$manifest.FileCount -ne $actualFileCount -and [int]$manifest.FileCount -ne ($actualFileCount - 2)) {
            Add-Failure $failures "Manifest FileCount does not match package file count."
        }

        foreach ($field in @("HostAssembly", "WebUiIndex", "LicenseTrust", "Installer", "Uninstaller", "BootstrapManifest", "BootstrapPackage", "TrustKeyring", "TrustKeyringCache", "TrustRootKeys", "ValidationRecordGenerator")) {
            if ([string]::IsNullOrWhiteSpace([string]$manifest.$field)) {
                Add-Failure $failures "Manifest field is missing: $field"
            }
        }

        if ($manifest.PSObject.Properties["RuntimeSafety"] -eq $null) {
            Add-Failure $failures "Manifest RuntimeSafety section is missing."
        }
        else {
            if ([string]$manifest.RuntimeSafety.DefaultDockHostMode -ne "Debug") {
                Add-Failure $failures "RuntimeSafety DefaultDockHostMode must be Debug."
            }

            if ([string]$manifest.RuntimeSafety.CorelDockerStatus -ne "PlaceholderFallbackRequired") {
                Add-Failure $failures "RuntimeSafety CorelDockerStatus must be PlaceholderFallbackRequired."
            }

            if ([bool]$manifest.RuntimeSafety.SingleWebViewRequired -ne $true) {
                Add-Failure $failures "RuntimeSafety SingleWebViewRequired must be true."
            }

            if ([bool]$manifest.RuntimeSafety.RealCorelDrawValidationRequired -ne $true) {
                Add-Failure $failures "RuntimeSafety RealCorelDrawValidationRequired must be true."
            }

            if ($manifest.RuntimeSafety.PSObject.Properties["OfficialCorelDockerAdapterDefaultEnabled"] -eq $null) {
                Add-Failure $failures "RuntimeSafety OfficialCorelDockerAdapterDefaultEnabled is missing."
            }
            elseif ([bool]$manifest.RuntimeSafety.OfficialCorelDockerAdapterDefaultEnabled -ne $false) {
                Add-Failure $failures "RuntimeSafety OfficialCorelDockerAdapterDefaultEnabled must be false until real Docker validation is complete."
            }
        }
    }

    $stabilityPlan = Join-Path $root "docs\STABILITY_TEST_PLAN.md"
    if (Test-Path -LiteralPath $stabilityPlan) {
        $stabilityText = Get-Content -LiteralPath $stabilityPlan -Raw -Encoding UTF8
        if ($stabilityText -notmatch "DockHostMode CorelDocker") {
            Add-Failure $failures "STABILITY_TEST_PLAN.md does not document CorelDocker fallback smoke command."
        }
    }

    $hostBindingChecklist = Join-Path $root "docs\CORELDRAW_HOST_BINDING_CHECKLIST.md"
    if (Test-Path -LiteralPath $hostBindingChecklist) {
        $hostBindingText = Get-Content -LiteralPath $hostBindingChecklist -Raw -Encoding UTF8
        if ($hostBindingText -notmatch "DockHostFallbackCount") {
            Add-Failure $failures "CORELDRAW_HOST_BINDING_CHECKLIST.md does not document DockHostFallbackCount."
        }
    }

    $dockerEnablement = Join-Path $root "docs\CORELDRAW_DOCKER_ADAPTER_ENABLEMENT.md"
    if (Test-Path -LiteralPath $dockerEnablement) {
        $dockerEnablementText = Get-Content -LiteralPath $dockerEnablement -Raw -Encoding UTF8
        foreach ($requiredText in @(
            "AllowOfficialCorelDockerAdapter",
            "OfficialCorelDockerAdapterDefaultEnabled",
            "ActiveDockPanelHostKind = CorelDocker",
            "ActiveDockerAdapterType = CorelDockerAdapter",
            "IsDockerAdapterAttached = True",
            "WebViewCreateCount <= 1")) {
            if ($dockerEnablementText -notmatch [regex]::Escape($requiredText)) {
                Add-Failure $failures "CORELDRAW_DOCKER_ADAPTER_ENABLEMENT.md is missing enablement rule: $requiredText"
            }
        }
    }

    $realHostQuickstart = Join-Path $root "docs\REAL_HOST_ACCEPTANCE_QUICKSTART.md"
    if (Test-Path -LiteralPath $realHostQuickstart) {
        $quickstartText = Get-Content -LiteralPath $realHostQuickstart -Raw -Encoding UTF8
        foreach ($requiredText in @(
            "New-MoyuRealHostExecutionPlan.ps1",
            "New-MoyuRealHostValidationRecord.ps1",
            "New-MoyuConfirmedCorelRegistrationManifest.ps1",
            "PreviewCorelDrawRegistration",
            "RegisterCorelDrawAddIn",
            "UnregisterCorelDrawAddIn",
            "Stop conditions")) {
            if ($quickstartText -notmatch [regex]::Escape($requiredText)) {
                Add-Failure $failures "REAL_HOST_ACCEPTANCE_QUICKSTART.md is missing required step text: $requiredText"
            }
        }
    }

    $registrationTemplate = Join-Path $root "docs\CORELDRAW_REGISTRATION_CONFIRMATION_TEMPLATE.md"
    if (Test-Path -LiteralPath $registrationTemplate) {
        $registrationText = Get-Content -LiteralPath $registrationTemplate -Raw -Encoding UTF8
        foreach ($requiredText in @("CorelVersionIdentifier", "ProductLabel", "RegistrationKind", "RegistryPath", "ConfirmationSource", "ConfirmedBy", "ConfirmedAt")) {
            if ($registrationText -notmatch [regex]::Escape($requiredText)) {
                Add-Failure $failures "CORELDRAW_REGISTRATION_CONFIRMATION_TEMPLATE.md is missing field: $requiredText"
            }
        }
    }

    $validationTool = Join-Path $root "tools\validation\New-MoyuRealHostValidationRecord.ps1"
    if (Test-Path -LiteralPath $validationTool) {
        $validationToolText = Get-Content -LiteralPath $validationTool -Raw -Encoding UTF8
        foreach ($requiredText in @("REAL_HOST_VALIDATION_TEMPLATE.md", "CORELDRAW_REGISTRATION_CONFIRMATION_TEMPLATE.md", "Get-MoyuCorelRegistrationPlan.ps1")) {
            if ($validationToolText -notmatch [regex]::Escape($requiredText)) {
                Add-Failure $failures "New-MoyuRealHostValidationRecord.ps1 is missing dependency reference: $requiredText"
            }
        }
    }

    $executionPlanTool = Join-Path $root "tools\validation\New-MoyuRealHostExecutionPlan.ps1"
    if (Test-Path -LiteralPath $executionPlanTool) {
        $executionPlanToolText = Get-Content -LiteralPath $executionPlanTool -Raw -Encoding UTF8
        foreach ($requiredText in @("REAL_HOST_EXECUTION_PLAN_TEMPLATE.md")) {
            if ($executionPlanToolText -notmatch [regex]::Escape($requiredText)) {
                Add-Failure $failures "New-MoyuRealHostExecutionPlan.ps1 is missing execution step text: $requiredText"
            }
        }
    }

    $executionPlanTemplate = Join-Path $root "docs\REAL_HOST_EXECUTION_PLAN_TEMPLATE.md"
    if (Test-Path -LiteralPath $executionPlanTemplate) {
        $executionPlanTemplateText = Get-Content -LiteralPath $executionPlanTemplate -Raw -Encoding UTF8
        foreach ($requiredText in @("PreviewCorelDrawRegistration", "RegisterCorelDrawAddIn", "UnregisterCorelDrawAddIn", "Stop conditions")) {
            if ($executionPlanTemplateText -notmatch [regex]::Escape($requiredText)) {
                Add-Failure $failures "REAL_HOST_EXECUTION_PLAN_TEMPLATE.md is missing execution step text: $requiredText"
            }
        }
    }

    $acceptanceQuickstart = Join-Path $root "docs\REAL_HOST_ACCEPTANCE_QUICKSTART.md"
    if (Test-Path -LiteralPath $acceptanceQuickstart) {
        $acceptanceQuickstartText = Get-Content -LiteralPath $acceptanceQuickstart -Raw -Encoding UTF8
        foreach ($requiredText in @("New-MoyuRealHostExecutionPlan.ps1", "New-MoyuRealHostValidationRecord.ps1", "New-MoyuConfirmedCorelRegistrationManifest.ps1", "Install-Moyu.Cdr.ps1", "Uninstall-Moyu.Cdr.ps1")) {
            if ($acceptanceQuickstartText -notmatch [regex]::Escape($requiredText)) {
                Add-Failure $failures "REAL_HOST_ACCEPTANCE_QUICKSTART.md is missing step text: $requiredText"
            }
        }
    }

    foreach ($relative in @(
        "installer\Install-Moyu.Cdr.ps1",
        "installer\Uninstall-Moyu.Cdr.ps1",
        "tools\validation\Install-MoyuCorelDrawAddon.ps1",
        "tools\validation\Set-MoyuCorelDrawAddonAutoLoad.ps1")) {
        $scriptPath = Join-Path $root $relative
        if (Test-Path -LiteralPath $scriptPath) {
            $scriptText = Get-Content -LiteralPath $scriptPath -Raw -Encoding UTF8
            if ($scriptText -notmatch [regex]::Escape("Target CorelDRAW process is running")) {
                Add-Failure $failures "$relative is missing target CorelDRAW process guard."
            }
        }
    }

    Test-ValidationToolSmoke $root $failures
    Test-FeatureDocsSmoke $root $failures
    Test-RegistrationManifestGeneratorSmoke $root $failures
    Test-RegistrationPlanSmoke $root $failures
    Test-RealHostReadinessSmoke $root $failures
    Test-RealHostAcceptanceKitSmoke $root $failures
    Test-RealHostRegistrationDryRunSmoke $root $failures

    foreach ($entry in $checksumEntries.GetEnumerator()) {
        $path = Join-Path $root $entry.Key
        if (-not (Test-Path -LiteralPath $path)) {
            Add-Failure $failures "Checksum entry points to missing file: $($entry.Key)"
            continue
        }

        $actual = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -ne $entry.Value) {
            Add-Failure $failures "Checksum mismatch: $($entry.Key)"
        }
    }

    $status = if ($failures.Count -eq 0) { "OK" } else { "FAILED" }
    $result = [pscustomobject]@{
        Timestamp = (Get-Date).ToString("o")
        PackagePath = [System.IO.Path]::GetFullPath($PackagePath)
        PackageRoot = $root
        IsZip = [bool]$resolved.IsZip
        FileCount = $actualFileCount
        ChecksumEntryCount = $checksumEntries.Count
        RequiredFiles = $requiredFiles
        FatalFailures = @($failures)
        Status = $status
    }

    if ($Json) {
        $result | ConvertTo-Json -Depth 5
        if ($FailOnError -and $failures.Count -gt 0) {
            exit 1
        }

        exit 0
    }

    Write-Host "Moyu.Cdr package verification" -ForegroundColor Cyan
    Write-Host "PackagePath: $PackagePath"
    Write-Host "PackageRoot: $root"
    Write-Host "IsZip: $($resolved.IsZip)"
    Write-Host "FileCount: $actualFileCount"
    Write-Host "ChecksumEntryCount: $($checksumEntries.Count)"
    Write-Host "Status: $status" -ForegroundColor $(if ($status -eq "OK") { "Green" } else { "Yellow" })

    if ($failures.Count -gt 0) {
        Write-Host "Required actions:" -ForegroundColor Yellow
        $failures | ForEach-Object { Write-Host "  - $_" -ForegroundColor Yellow }
    }

    if ($FailOnError -and $failures.Count -gt 0) {
        exit 1
    }
}
finally {
    if (-not [string]::IsNullOrWhiteSpace($tempRoot) -and (Test-Path -LiteralPath $tempRoot)) {
        Remove-Item -LiteralPath $tempRoot -Recurse -Force
    }
}
