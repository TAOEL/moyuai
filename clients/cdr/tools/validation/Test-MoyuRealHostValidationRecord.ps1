param(
    [string]$ValidationRecordPath,
    [switch]$Json,
    [switch]$FailOnError
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..\..")

function Get-LatestValidationRecordPath {
    $root = Join-Path $repoRoot "artifacts\validation"
    if (-not (Test-Path -LiteralPath $root)) {
        return $null
    }

    $file = Get-ChildItem -LiteralPath $root -Filter "moyu-cdr-real-host-validation-*.md" -File -Recurse -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1

    if ($file) {
        return $file.FullName
    }

    return $null
}

function Get-OpenValidationItems {
    param([string]$Path)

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

function Test-SummaryFieldFilled {
    param(
        [string]$Text,
        [string]$Label
    )

    return ($Text -match "(?m)^\s*-\s*$([regex]::Escape($Label))\s*:\s*\S")
}

if ([string]::IsNullOrWhiteSpace($ValidationRecordPath)) {
    $ValidationRecordPath = Get-LatestValidationRecordPath
}

$failures = New-Object "System.Collections.Generic.List[string]"
$openItems = @()
$summaryMissing = New-Object "System.Collections.Generic.List[string]"

if ([string]::IsNullOrWhiteSpace($ValidationRecordPath)) {
    $failures.Add("ValidationRecordPath was not provided and no validation record was found.") | Out-Null
}
elseif (-not (Test-Path -LiteralPath $ValidationRecordPath)) {
    $failures.Add("Validation record was not found: $ValidationRecordPath") | Out-Null
}
else {
    $ValidationRecordPath = [System.IO.Path]::GetFullPath($ValidationRecordPath)
    $text = Get-Content -LiteralPath $ValidationRecordPath -Raw -Encoding UTF8
    $openItems = @(Get-OpenValidationItems $ValidationRecordPath)

    $summaryPass = -join ([char[]]@(0x672C, 0x8F6E, 0x662F, 0x5426, 0x901A, 0x8FC7))
    $summaryFix = -join ([char[]]@(0x9700, 0x8981, 0x4FEE, 0x590D, 0x7684, 0x95EE, 0x9898))
    $summaryDeferred = -join ([char[]]@(0x53EF, 0x5EF6, 0x671F, 0x7684, 0x95EE, 0x9898))
    $summaryNext = -join ([char[]]@(0x4E0B, 0x4E00, 0x8F6E, 0x56DE, 0x5F52, 0x91CD, 0x70B9))

    if (-not (Test-SummaryFieldFilled $text $summaryPass)) {
        $summaryMissing.Add($summaryPass) | Out-Null
    }

    if (-not (Test-SummaryFieldFilled $text $summaryFix)) {
        $summaryMissing.Add($summaryFix) | Out-Null
    }

    if (-not (Test-SummaryFieldFilled $text $summaryDeferred)) {
        $summaryMissing.Add($summaryDeferred) | Out-Null
    }

    if (-not (Test-SummaryFieldFilled $text $summaryNext)) {
        $summaryMissing.Add($summaryNext) | Out-Null
    }
}

if ($failures.Count -eq 0 -and $openItems.Count -eq 0 -and $summaryMissing.Count -eq 0) {
    $status = "OK"
}
else {
    $status = "INCOMPLETE"
}
$result = [pscustomobject]@{
    Timestamp = (Get-Date).ToString("o")
    ValidationRecordPath = $ValidationRecordPath
    OpenValidationItemCount = $openItems.Count
    OpenValidationItems = @($openItems)
    MissingSummaryFieldCount = $summaryMissing.Count
    MissingSummaryFields = @($summaryMissing)
    FatalFailures = @($failures)
    Status = $status
}

if ($Json) {
    $result | ConvertTo-Json -Depth 5
    if ($FailOnError -and $status -ne "OK") {
        exit 1
    }

    exit 0
}

Write-Host "Moyu.Cdr real host validation record check" -ForegroundColor Cyan
Write-Host "ValidationRecordPath: $ValidationRecordPath"
Write-Host "OpenValidationItemCount: $($openItems.Count)"
Write-Host "MissingSummaryFieldCount: $($summaryMissing.Count)"
Write-Host "Status: $status" -ForegroundColor $(if ($status -eq "OK") { "Green" } else { "Yellow" })

if ($openItems.Count -gt 0) {
    Write-Host "Open validation items:" -ForegroundColor Yellow
    foreach ($item in @($openItems | Select-Object -First 12)) {
        Write-Host "  - $item" -ForegroundColor Yellow
    }
}

if ($summaryMissing.Count -gt 0) {
    Write-Host "Missing summary fields:" -ForegroundColor Yellow
    foreach ($field in $summaryMissing) {
        Write-Host "  - $field" -ForegroundColor Yellow
    }
}

if ($failures.Count -gt 0) {
    Write-Host "Failures:" -ForegroundColor Yellow
    foreach ($failure in $failures) {
        Write-Host "  - $failure" -ForegroundColor Yellow
    }
}

if ($FailOnError -and $status -ne "OK") {
    exit 1
}
