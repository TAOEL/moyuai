param(
    # 只处理明确批准的 CorelDRAW 版本；默认 25/26，27 需显式指定。
    [ValidateSet('25', '26', '27')]
    [string[]]$SuiteVersion = @('25', '26'),
    [string]$QuarantineRoot = (Join-Path $env:LOCALAPPDATA 'Moyu.Cdr\_retired-addons'),
    [string]$EvidencePath = '',
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$hostNames = @{ '25' = 'CorelDRAW 2024'; '26' = 'CorelDRAW 2025'; '27' = 'CorelDRAW 2026' }
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$records = @()

foreach ($suite in $SuiteVersion) {
    $suiteRoot = "C:\Program Files\Corel\CorelDRAW Graphics Suite\$suite"
    $target = Join-Path $suiteRoot 'Programs64\Addons\DesignStudioPoc'
    $cdrPath = Join-Path $suiteRoot 'Programs64\CorelDrw.exe'
    $marker = Join-Path $target '.designstudio-poc-owned'
    $manifest = Join-Path $target 'designstudio-poc-install-manifest.json'

    if (-not (Test-Path -LiteralPath $target)) {
        $records += [pscustomobject]@{
            suite = $suite
            host = $hostNames[$suite]
            status = 'not-installed'
            source = $target
        }
        continue
    }
    # 只处理明确标记为旧 DESIGN STUDIO POC 的目录，避免误碰 Corel 自带插件或第三方插件。
    if (-not (Test-Path -LiteralPath $marker -PathType Leaf)) {
        throw "Refusing to retire an unowned Add-ons directory: $target"
    }

    $running = Get-Process -Name CorelDRW -ErrorAction SilentlyContinue | Where-Object {
        $_.Path -eq $cdrPath
    }
    if ($running) {
        throw "$($hostNames[$suite]) is running. Close it before retiring the legacy addon."
    }

    $files = Get-ChildItem -LiteralPath $target -Recurse -File
    $bytes = ($files | Measure-Object -Property Length -Sum).Sum
    $manifestHash = if (Test-Path -LiteralPath $manifest) {
        (Get-FileHash -LiteralPath $manifest -Algorithm SHA256).Hash.ToLowerInvariant()
    } else { $null }

    if ($DryRun) {
        $records += [pscustomobject]@{
            suite = $suite
            host = $hostNames[$suite]
            status = 'dry-run'
            source = $target
            files = $files.Count
            bytes = $bytes
            manifestSha256 = $manifestHash
        }
        continue
    }

    New-Item -ItemType Directory -Path $QuarantineRoot -Force | Out-Null
    $destination = Join-Path $QuarantineRoot ("DesignStudioPoc-suite{0}-{1}" -f $suite, $stamp)
    if (Test-Path -LiteralPath $destination) {
        throw "Quarantine destination already exists: $destination"
    }

    # 以“移入隔离区”代替删除，保留完整回退副本；确认新宿主正常后再人工清理隔离区。
    Move-Item -LiteralPath $target -Destination $destination
    if (Test-Path -LiteralPath $target) {
        throw "Source still exists after move: $target"
    }
    if (-not (Test-Path -LiteralPath (Join-Path $destination '.designstudio-poc-owned'))) {
        throw "Quarantine copy is missing ownership marker: $destination"
    }

    $backupFiles = Get-ChildItem -LiteralPath $destination -Recurse -File
    $records += [pscustomobject]@{
        suite = $suite
        host = $hostNames[$suite]
        status = 'retired'
        source = $target
        quarantine = $destination
        files = $backupFiles.Count
        bytes = ($backupFiles | Measure-Object -Property Length -Sum).Sum
        manifestSha256 = $manifestHash
        retiredAt = (Get-Date).ToString('o')
    }
}

$records | ForEach-Object { $_ | ConvertTo-Json -Compress }

if ($EvidencePath) {
    $payload = [pscustomobject]@{
        product = 'DESIGN STUDIO'
        operation = 'retire-legacy-addon'
        dryRun = [bool]$DryRun
        suiteVersions = $SuiteVersion
        quarantineRoot = $QuarantineRoot
        records = $records
    }
    $payload | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $EvidencePath -Encoding UTF8
}
