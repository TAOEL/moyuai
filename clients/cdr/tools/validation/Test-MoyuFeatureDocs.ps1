param(
    [string]$FeaturesDirectory = "docs\features",
    [switch]$Json,
    [switch]$FailOnError
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..\..")
$featuresRoot = Join-Path $repoRoot $FeaturesDirectory
$indexPath = Join-Path $featuresRoot "README.md"
$actionsPath = Join-Path $repoRoot "src\Shared\Actions.cs"
$requiredFiles = @("README.md", "FLOW.md", "CONTRACT.md", "ACCEPTANCE.md")
$featureActionMap = [ordered]@{
    "batch-export" = @("batchExport", "batchExportReadDocumentInfo")
    "batch-layout" = @("batchLayout", "batchLayoutBindSelection", "batchLayoutCaptureTemplate")
    "batch-replace-font" = @("batchReplaceFontCreateDocumentList")
    "banner-batch-maker" = @("bannerBatchMake")
    "center-objects" = @("centerObjects")
    "cleanup-redundant" = @("cleanupRedundant")
    "convert-text" = @("detectConvertText", "convertText")
    "font-management" = @("fontManagerReadDocumentFonts", "fontManagerReadAvailableFonts", "fontManagerReadSelectionText", "fontManagerApplyFont")
    "normalize-size" = @("normalizeSize")
    "smart-translate" = @("smartTranslateReadSelectionText", "smartTranslateCaptureSelectionImage", "smartTranslateRun", "smartTranslateApplyText", "smartTranslateInsertText")
}
$documentationOnlyFeatures = @("ai-model", "rapid-ocr")
$knownFeatures = @($featureActionMap.Keys + $documentationOnlyFeatures)
$crossCuttingActions = @(
    "echo",
    "getState",
    "detectToolRuntime",
    "cancelCurrentTask",
    # 账号与授权命令横切所有业务工具，面板实现见 src/Host/NativePanels/Panels/AccountPanel.cs；
    # 不放入任一业务功能，避免把云授权误当成某个工具的能力。
    "cloud.login",
    "cloud.register",
    "cloud.password.resetRequest",
    "cloud.password.resetConfirm",
    "cloud.activate",
    "cloud.status",
    "cloud.logout",
    "cloud.ensure",
    # 模块目录、套餐、订单与同步属于账号/云授权横切能力，不是单个设计工具的功能。
    "cloud.modules",
    "cloud.plans",
    "cloud.order",
    "cloud.sync.pull",
    "cloud.sync.push"
)
$mappedActions = @($featureActionMap.Values | ForEach-Object { $_ })
$failures = New-Object "System.Collections.Generic.List[string]"
$features = New-Object "System.Collections.Generic.List[object]"

if (-not (Test-Path -LiteralPath $featuresRoot)) {
    $failures.Add("Features directory not found: $featuresRoot") | Out-Null
}

if (-not (Test-Path -LiteralPath $indexPath)) {
    $failures.Add("Feature index not found: $indexPath") | Out-Null
}

$indexText = if (Test-Path -LiteralPath $indexPath) {
    Get-Content -LiteralPath $indexPath -Raw
}
else {
    ""
}

$actionSourceAvailable = Test-Path -LiteralPath $actionsPath
$actionValues = @()
if ($actionSourceAvailable) {
    $actionsText = Get-Content -LiteralPath $actionsPath -Raw
    $actionValues = [regex]::Matches($actionsText, 'public\s+const\s+string\s+\w+\s*=\s*"([^"]+)"') | ForEach-Object { $_.Groups[1].Value }

    foreach ($action in $mappedActions) {
        if ($actionValues -notcontains $action) {
            $failures.Add("Feature action map references missing action in Actions.cs: $action") | Out-Null
        }
    }

    foreach ($action in $actionValues) {
        if (($mappedActions -notcontains $action) -and ($crossCuttingActions -notcontains $action)) {
            $failures.Add("Action is not mapped to a feature doc or cross-cutting action: $action") | Out-Null
        }
    }
}

foreach ($featureName in $featureActionMap.Keys) {
    $featureDirectory = Join-Path $featuresRoot $featureName
    if (-not (Test-Path -LiteralPath $featureDirectory)) {
        $failures.Add("Mapped feature directory is missing: $featureName") | Out-Null
        continue
    }

    $contractPath = Join-Path $featureDirectory "CONTRACT.md"
    if (-not (Test-Path -LiteralPath $contractPath)) {
        continue
    }

    $contractText = Get-Content -LiteralPath $contractPath -Raw
    foreach ($action in $featureActionMap[$featureName]) {
        if ($contractText -notlike ("*" + $action + "*")) {
            $failures.Add("Feature $featureName CONTRACT.md does not mention action: $action") | Out-Null
        }
    }
}

foreach ($featureName in $documentationOnlyFeatures) {
    if (-not (Test-Path -LiteralPath (Join-Path $featuresRoot $featureName))) {
        $failures.Add("Documented feature directory is missing: $featureName") | Out-Null
    }
}

if (Test-Path -LiteralPath $featuresRoot) {
    foreach ($directory in @(Get-ChildItem -LiteralPath $featuresRoot -Directory | Sort-Object Name)) {
        $missing = @()
        foreach ($file in $requiredFiles) {
            if (-not (Test-Path -LiteralPath (Join-Path $directory.FullName $file))) {
                $missing += $file
            }
        }

        $link = $directory.Name + "/README.md"
        $indexed = $indexText -like ("*" + $link + "*")
        if (-not $indexed) {
            $failures.Add("Feature is missing from docs/features/README.md: $($directory.Name)") | Out-Null
        }

        if ($knownFeatures -notcontains $directory.Name) {
            $failures.Add("Feature directory is not listed in Test-MoyuFeatureDocs.ps1 known features: $($directory.Name)") | Out-Null
        }

        foreach ($file in $missing) {
            $failures.Add("Feature $($directory.Name) is missing $file") | Out-Null
        }

        $features.Add([pscustomobject]@{
            Name = $directory.Name
            Indexed = $indexed
            MissingFiles = $missing
        }) | Out-Null
    }
}

$status = if ($failures.Count -eq 0) { "OK" } else { "FAILED" }
$report = [pscustomobject]@{
    Timestamp = (Get-Date).ToString("o")
    Status = $status
    FeaturesDirectory = [string]$featuresRoot
    FeatureCount = $features.Count
    RequiredFiles = @($requiredFiles)
    ActionSourceAvailable = $actionSourceAvailable
    MappedActionCount = $mappedActions.Count
    CrossCuttingActions = @($crossCuttingActions)
    DocumentationOnlyFeatures = @($documentationOnlyFeatures)
    Features = @($features.ToArray())
    FatalFailures = @($failures.ToArray())
}

if ($Json) {
    $report | ConvertTo-Json -Depth 6
}
else {
    "Status: $status"
    "FeatureCount: $($features.Count)"
    "ActionSourceAvailable: $actionSourceAvailable"
    "MappedActionCount: $($mappedActions.Count)"
    foreach ($feature in $features) {
        $missingText = if ($feature.MissingFiles.Count -eq 0) { "-" } else { $feature.MissingFiles -join ", " }
        " - $($feature.Name): indexed=$($feature.Indexed), missing=$missingText"
    }

    foreach ($failure in $failures) {
        "ERROR: $failure"
    }
}

if ($FailOnError -and $failures.Count -gt 0) {
    exit 1
}
