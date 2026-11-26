param(
    [string]$PackagePath,
    [string]$OutputDirectory,
    [string]$Timestamp,
    [string]$CorelDrawVersion = "CorelDRAW 26",
    [string]$CorelVersionIdentifier = "26",
    [string]$RegistrationKind = "AddIn",
    [string]$ConfirmedRegistryPath = "HKCU:\Software\Corel\...",
    [string]$ConfirmedManifestPath,
    [string]$InstallRoot,
    [switch]$SkipRegistrationPlan,
    [switch]$Json,
    [switch]$FailOnError
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..\..")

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

function Get-DefaultPackagePath {
    if (Test-Path -LiteralPath (Join-Path $repoRoot "package-manifest.json")) {
        return [string]$repoRoot
    }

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

    return $null
}

function Get-LatestFile {
    param(
        [string]$Directory,
        [string]$Filter
    )

    if (-not (Test-Path -LiteralPath $Directory)) {
        return $null
    }

    return Get-ChildItem -LiteralPath $Directory -Filter $Filter -File -Recurse -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1
}

function Get-OpenValidationItems {
    param([string]$Path)

    if ([string]::IsNullOrWhiteSpace($Path) -or -not (Test-Path -LiteralPath $Path)) {
        return @()
    }

    $items = New-Object "System.Collections.Generic.List[string]"
    $headers = $null
    $resultHeader = -join ([char[]]@(0x7ED3, 0x679C))
    foreach ($line in @(Get-Content -LiteralPath $Path -Encoding UTF8)) {
        if ($line -notmatch '^\s*\|') {
            $headers = $null
            continue
        }

        $cells = @($line.Trim().Trim('|').Split('|') | ForEach-Object { $_.Trim() })
        if ($cells.Count -lt 3) {
            continue
        }

        if ($cells -contains $resultHeader) {
            $headers = $cells
            continue
        }

        if ($line -match '^\s*\|[\s:-]+\|') {
            continue
        }

        if ($null -eq $headers) {
            continue
        }

        $resultIndex = [Array]::IndexOf($headers, $resultHeader)
        if ($resultIndex -lt 0 -or $resultIndex -ge $cells.Count) {
            continue
        }

        if ([string]::IsNullOrWhiteSpace($cells[$resultIndex])) {
            $label = @($cells | Select-Object -First $resultIndex | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }) -join " / "
            if (-not [string]::IsNullOrWhiteSpace($label)) {
                $items.Add($label) | Out-Null
            }
        }
    }

    return @($items)
}

if ([string]::IsNullOrWhiteSpace($PackagePath)) {
    $PackagePath = Get-DefaultPackagePath
}

if ([string]::IsNullOrWhiteSpace($PackagePath)) {
    throw "PackagePath was not provided and no release package was found."
}

if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $repoRoot "artifacts\validation"
}

if ([string]::IsNullOrWhiteSpace($ConfirmedManifestPath)) {
    $ConfirmedManifestPath = Join-Path $repoRoot "artifacts\registration\moyu-cdr-coreldraw-registration-manifest.confirmed.json"
}

if ([string]::IsNullOrWhiteSpace($InstallRoot)) {
    $localAppData = [Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData)
    $InstallRoot = Join-Path $localAppData "Moyu.Cdr"
}

$timestamp = if ([string]::IsNullOrWhiteSpace($Timestamp)) { Get-Date -Format "yyyyMMdd-HHmmss" } else { $Timestamp.Trim() }
if ($timestamp -notmatch '^\d{8}-\d{6}$') {
    throw "Timestamp must use yyyyMMdd-HHmmss."
}

$kitRoot = Join-Path $OutputDirectory "real-host-acceptance-kit-$timestamp"
if (Test-Path -LiteralPath $kitRoot) {
    Assert-ChildPath $OutputDirectory $kitRoot
    Remove-Item -LiteralPath $kitRoot -Recurse -Force
}

New-Item -ItemType Directory -Force -Path $kitRoot | Out-Null

$readinessTool = Join-Path $PSScriptRoot "Test-MoyuRealHostReadiness.ps1"
$executionPlanTool = Join-Path $PSScriptRoot "New-MoyuRealHostExecutionPlan.ps1"
$validationRecordTool = Join-Path $PSScriptRoot "New-MoyuRealHostValidationRecord.ps1"
$commandChecklistTool = Join-Path $PSScriptRoot "New-MoyuRealHostCommandChecklist.ps1"

foreach ($tool in @($readinessTool, $executionPlanTool, $validationRecordTool)) {
    if (-not (Test-Path -LiteralPath $tool)) {
        throw "Required validation tool is missing: $tool"
    }
}

$readinessJsonText = & powershell -NoProfile -ExecutionPolicy Bypass -File $readinessTool `
    -PackagePath $PackagePath `
    -OutputDirectory $kitRoot `
    -Json

if ($LASTEXITCODE -ne 0) {
    throw "Test-MoyuRealHostReadiness.ps1 failed with exit code $LASTEXITCODE."
}

$readiness = $readinessJsonText | ConvertFrom-Json
$runningCorelDrawProcessCount = if ($null -ne $readiness.RunningCorelDrawProcessCount) { [int]$readiness.RunningCorelDrawProcessCount } else { 0 }
$runningCorelDrawVersions = @($readiness.RunningCorelDrawProcesses | ForEach-Object {
    if ([string]::IsNullOrWhiteSpace($_.VersionIdentifier)) { "unknown" } else { [string]$_.VersionIdentifier }
} | Select-Object -Unique)
$runningCorelDrawVersionText = if ($runningCorelDrawVersions.Count -eq 0) { "-" } else { $runningCorelDrawVersions -join "," }
$runningNonTargetCorelDrawVersions = @($runningCorelDrawVersions | Where-Object { $_ -ne $CorelVersionIdentifier })
$runningNonTargetCorelDrawVersionText = if ($runningNonTargetCorelDrawVersions.Count -eq 0) { "-" } else { $runningNonTargetCorelDrawVersions -join "," }

& powershell -NoProfile -ExecutionPolicy Bypass -File $executionPlanTool `
    -OutputDirectory $kitRoot `
    -CorelDrawVersion $CorelDrawVersion `
    -CorelVersionIdentifier $CorelVersionIdentifier `
    -RegistrationKind $RegistrationKind `
    -ConfirmedRegistryPath $ConfirmedRegistryPath `
    -ConfirmedManifestPath $ConfirmedManifestPath `
    -InstallRoot $InstallRoot *> $null

if ($LASTEXITCODE -ne 0) {
    throw "New-MoyuRealHostExecutionPlan.ps1 failed with exit code $LASTEXITCODE."
}

$validationArgs = @(
    "-NoProfile",
    "-ExecutionPolicy",
    "Bypass",
    "-File",
    $validationRecordTool,
    "-OutputDirectory",
    $kitRoot,
    "-CorelDrawVersion",
    $CorelDrawVersion,
    "-CorelVersionIdentifier",
    $CorelVersionIdentifier,
    "-RegistrationManifestPath",
    $ConfirmedManifestPath
)

if ($SkipRegistrationPlan) {
    $validationArgs += "-SkipRegistrationPlan"
}

& powershell @validationArgs *> $null
if ($LASTEXITCODE -ne 0) {
    throw "New-MoyuRealHostValidationRecord.ps1 failed with exit code $LASTEXITCODE."
}

$readinessMarkdown = Get-LatestFile $kitRoot "moyu-cdr-real-host-readiness-*.md"
$executionPlan = Get-LatestFile $kitRoot "moyu-cdr-real-host-execution-plan-*.md"
$validationRecord = Get-LatestFile $kitRoot "moyu-cdr-real-host-validation-*.md"
$registrationConfirmation = Get-LatestFile $kitRoot "moyu-cdr-registration-confirmation-*.md"
$commandChecklist = $null
$openValidationItems = @()

if (Test-Path -LiteralPath $commandChecklistTool) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File $commandChecklistTool `
        -AcceptanceKitDirectory $kitRoot `
        -PackagePath $PackagePath `
        -CorelVersionIdentifier $CorelVersionIdentifier `
        -RegistrationKind $RegistrationKind `
        -ConfirmedRegistryPath $ConfirmedRegistryPath `
        -ConfirmedManifestPath $ConfirmedManifestPath `
        -InstallRoot $InstallRoot *> $null

    if ($LASTEXITCODE -ne 0) {
        throw "New-MoyuRealHostCommandChecklist.ps1 failed with exit code $LASTEXITCODE."
    }

    $commandChecklist = Get-LatestFile $kitRoot "moyu-cdr-real-host-command-checklist-*.md"
}

if ($validationRecord) {
    $openValidationItems = @(Get-OpenValidationItems $validationRecord.FullName)
}

$indexPath = Join-Path $kitRoot "README.md"
$indexLines = New-Object "System.Collections.Generic.List[string]"
$indexLines.Add("# Moyu.Cdr Real Host Acceptance Kit") | Out-Null
$indexLines.Add("") | Out-Null
$indexLines.Add("GeneratedAt: $(Get-Date -Format "yyyy-MM-dd HH:mm:ss")") | Out-Null
$indexLines.Add("PackagePath: $([System.IO.Path]::GetFullPath($PackagePath))") | Out-Null
$indexLines.Add("ReadinessStatus: $($readiness.Status)") | Out-Null
$indexLines.Add("CorelDrawVersion: $CorelDrawVersion") | Out-Null
$indexLines.Add("CorelVersionIdentifier: $CorelVersionIdentifier") | Out-Null
$indexLines.Add("RunningCorelDrawProcessCount: $runningCorelDrawProcessCount") | Out-Null
$indexLines.Add("RunningCorelDrawVersions: $runningCorelDrawVersionText") | Out-Null
$indexLines.Add("RunningNonTargetCorelDrawVersions: $runningNonTargetCorelDrawVersionText") | Out-Null
$indexLines.Add("OpenValidationItemCount: $($openValidationItems.Count)") | Out-Null
$indexLines.Add("") | Out-Null
$indexLines.Add("## Safety Notes") | Out-Null
if ($runningNonTargetCorelDrawVersions.Count -eq 0) {
    $indexLines.Add("- No running non-target CorelDRAW version was detected.") | Out-Null
}
else {
    $indexLines.Add("- Running non-target CorelDRAW version(s) detected: $runningNonTargetCorelDrawVersionText. Do not register, mount, or run this CorelDRAW $CorelVersionIdentifier validation against those versions.") | Out-Null
}
$indexLines.Add("") | Out-Null
$indexLines.Add("## Files") | Out-Null
$indexLines.Add("- Readiness report: $($readinessMarkdown.FullName)") | Out-Null
$indexLines.Add("- Execution plan: $($executionPlan.FullName)") | Out-Null
$indexLines.Add("- Command checklist: $($commandChecklist.FullName)") | Out-Null
$indexLines.Add("- Validation record draft: $($validationRecord.FullName)") | Out-Null
$indexLines.Add("- Registration confirmation draft: $($registrationConfirmation.FullName)") | Out-Null
$indexLines.Add("") | Out-Null
$indexLines.Add("## Validation Follow-up") | Out-Null
if ($openValidationItems.Count -eq 0) {
    $indexLines.Add("- No open validation result cells were detected.") | Out-Null
}
else {
    $indexLines.Add("- Fill the empty result cells in the validation record before marking real-host acceptance complete.") | Out-Null
    foreach ($item in @($openValidationItems | Select-Object -First 12)) {
        $indexLines.Add("  - $item") | Out-Null
    }
}
$indexLines.Add("") | Out-Null
$indexLines.Add("## Next Steps") | Out-Null
$indexLines.Add("1. Open the execution plan first.") | Out-Null
$indexLines.Add("2. Confirm the real CorelDRAW registration path before writing registry values.") | Out-Null
$indexLines.Add("3. Generate a CONFIRMED registration manifest only after the path is verified.") | Out-Null
$indexLines.Add("4. Preview registration writes before installing into CorelDRAW.") | Out-Null
$indexLines.Add("5. Fill the validation record only with real CorelDRAW host results.") | Out-Null
$indexLines.Add("6. Run Test-MoyuRealHostValidationRecord.ps1 after filling the record; only Status: OK can close real-host acceptance.") | Out-Null
$indexLines | Set-Content -LiteralPath $indexPath -Encoding UTF8

$result = [pscustomobject]@{
    Timestamp = (Get-Date).ToString("o")
    PackagePath = [System.IO.Path]::GetFullPath($PackagePath)
    KitRoot = [System.IO.Path]::GetFullPath($kitRoot)
    ReadinessStatus = [string]$readiness.Status
    RunningCorelDrawProcessCount = $runningCorelDrawProcessCount
    RunningCorelDrawVersions = @($runningCorelDrawVersions)
    RunningNonTargetCorelDrawVersions = @($runningNonTargetCorelDrawVersions)
    OpenValidationItemCount = $openValidationItems.Count
    OpenValidationItems = @($openValidationItems)
    ReadinessReport = if ($readinessMarkdown) { $readinessMarkdown.FullName } else { $null }
    ExecutionPlan = if ($executionPlan) { $executionPlan.FullName } else { $null }
    CommandChecklist = if ($commandChecklist) { $commandChecklist.FullName } else { $null }
    ValidationRecord = if ($validationRecord) { $validationRecord.FullName } else { $null }
    RegistrationConfirmation = if ($registrationConfirmation) { $registrationConfirmation.FullName } else { $null }
    Index = $indexPath
}

if ($Json) {
    $result | ConvertTo-Json -Depth 5
    if ($FailOnError -and $readiness.Status -ne "READY_FOR_MANUAL_HOST_VALIDATION") {
        exit 1
    }

    exit 0
}

Write-Host "Moyu.Cdr real host acceptance kit created." -ForegroundColor Green
Write-Host "KitRoot: $kitRoot"
Write-Host "Index: $indexPath"
Write-Host "ReadinessStatus: $($readiness.Status)" -ForegroundColor $(if ($readiness.Status -eq "READY_FOR_MANUAL_HOST_VALIDATION") { "Green" } else { "Yellow" })
Write-Host "RunningCorelDrawProcessCount: $runningCorelDrawProcessCount"
Write-Host "RunningCorelDrawVersions: $runningCorelDrawVersionText"
Write-Host "RunningNonTargetCorelDrawVersions: $runningNonTargetCorelDrawVersionText" -ForegroundColor $(if ($runningNonTargetCorelDrawVersions.Count -eq 0) { "Green" } else { "Yellow" })
Write-Host "OpenValidationItemCount: $($openValidationItems.Count)"
if ($readinessMarkdown) {
    Write-Host "ReadinessReport: $($readinessMarkdown.FullName)"
}
if ($executionPlan) {
    Write-Host "ExecutionPlan: $($executionPlan.FullName)"
}
if ($commandChecklist) {
    Write-Host "CommandChecklist: $($commandChecklist.FullName)"
}
if ($validationRecord) {
    Write-Host "ValidationRecord: $($validationRecord.FullName)"
}
if ($registrationConfirmation) {
    Write-Host "RegistrationConfirmation: $($registrationConfirmation.FullName)"
}

if ($FailOnError -and $readiness.Status -ne "READY_FOR_MANUAL_HOST_VALIDATION") {
    exit 1
}
