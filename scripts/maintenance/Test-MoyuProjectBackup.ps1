[CmdletBinding()]
param(
    [string]$BackupRoot = 'C:\Users\Administrator\Desktop\DEo\doubao\moyuai\local\backups\pre-migration-r2',
    [string]$RestoreRoot = 'C:\Users\Administrator\Desktop\DEo\doubao\moyuai\local\backups\restore-check\方案C-迁移前-r2',
    [switch]$SyntheticOnly,
    [string]$SyntheticTestRoot = 'C:\Users\Administrator\Desktop\DEo\doubao\moyuai\local\backups\restore-check\synthetic-negative-test-r4'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Invoke-GitToFiles {
    param(
        [string[]]$ArgumentList,
        [string]$StdOutPath,
        [string]$StdErrPath
    )

    # Git 会把正常进展也写到 stderr；本函数内临时放宽错误偏好，只以退出码判定成败。
    $previousPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & git @ArgumentList 1> $StdOutPath 2> $StdErrPath
        return $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previousPreference
    }
}

function Read-JsonFile {
    param([string]$Path)

    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw "缺少必需文件：$Path"
    }
    return Get-Content -LiteralPath $Path -Encoding UTF8 -Raw | ConvertFrom-Json
}

function Get-RelativeFilePath {
    param(
        [string]$Root,
        [string]$FullName
    )

    return $FullName.Substring($Root.Length).TrimStart('\', '/') -replace '\\', '/'
}

function Assert-SafeRelativePath {
    param([string]$RelativePath)

    if ([string]::IsNullOrWhiteSpace($RelativePath) -or [IO.Path]::IsPathRooted($RelativePath)) {
        throw '清单包含空路径或绝对路径。'
    }
    if ($RelativePath.Contains(':') -or $RelativePath -match '(^|/)\.\.(/|$)') {
        throw "清单包含不安全相对路径：$RelativePath"
    }
}

function New-ManifestFromWorktree {
    param([string]$BackupRoot)

    $worktreeRoot = Join-Path $BackupRoot 'worktree'
    $manifestRoot = Join-Path $BackupRoot 'manifest'
    New-Item -ItemType Directory -Path $manifestRoot -Force > $null

    $entries = @(
        Get-ChildItem -LiteralPath $worktreeRoot -Recurse -Force -File |
            Sort-Object FullName |
            ForEach-Object {
                [ordered]@{
                    path = Get-RelativeFilePath -Root $worktreeRoot -FullName $_.FullName
                    size = [int64]$_.Length
                    sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
                }
            }
    )
    $filesManifestPath = Join-Path $manifestRoot 'files.json'
    $filesDocument = [ordered]@{
        schemaVersion = 1
        hashAlgorithm = 'SHA-256'
        files = $entries
    }
    $filesDocument | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $filesManifestPath -Encoding UTF8

    [ordered]@{
        directories = @()
        filePatterns = @()
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $manifestRoot 'excluded.json') -Encoding UTF8

    $totalBytes = [int64]0
    foreach ($entry in $entries) {
        $totalBytes += [int64]$entry['size']
    }
    $summary = [ordered]@{
        schemaVersion = 1
        createdAt = (Get-Date).ToString('o')
        result = 'passed'
        fileCount = $entries.Count
        totalBytes = $totalBytes
        hashAlgorithm = 'SHA-256'
        filesManifestSha256 = (Get-FileHash -LiteralPath $filesManifestPath -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    $summary | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $manifestRoot 'summary.json') -Encoding UTF8
}

function Test-BackupManifest {
    param(
        [string]$BackupRoot,
        [switch]$RequireGit
    )

    $worktreeRoot = Join-Path $BackupRoot 'worktree'
    $manifestRoot = Join-Path $BackupRoot 'manifest'
    if (-not (Test-Path -LiteralPath $worktreeRoot -PathType Container)) {
        throw '备份缺少 worktree 目录。'
    }

    $filesManifestPath = Join-Path $manifestRoot 'files.json'
    $manifest = Read-JsonFile -Path $filesManifestPath
    $summary = Read-JsonFile -Path (Join-Path $manifestRoot 'summary.json')
    $null = Read-JsonFile -Path (Join-Path $manifestRoot 'excluded.json')
    $entries = @($manifest.files)

    if ($manifest.hashAlgorithm -ne 'SHA-256') {
        throw '清单哈希算法不是 SHA-256。'
    }
    if ([int]$summary.fileCount -ne $entries.Count) {
        throw '摘要中的文件数与清单不一致。'
    }

    $actualFiles = @(Get-ChildItem -LiteralPath $worktreeRoot -Recurse -Force -File)
    if ($actualFiles.Count -ne $entries.Count) {
        throw "快照实际文件数与清单不一致：实际 $($actualFiles.Count)，清单 $($entries.Count)。"
    }

    $actualPaths = @{}
    foreach ($file in $actualFiles) {
        $actualRelative = Get-RelativeFilePath -Root $worktreeRoot -FullName $file.FullName
        $actualPaths[$actualRelative.ToLowerInvariant()] = $true
    }

    $seenPaths = @{}
    $entryBytes = [int64]0
    foreach ($entry in $entries) {
        $relativePath = ([string]$entry.path) -replace '\\', '/'
        Assert-SafeRelativePath -RelativePath $relativePath
        $pathKey = $relativePath.ToLowerInvariant()
        if ($seenPaths.ContainsKey($pathKey)) {
            throw "清单包含重复路径：$relativePath"
        }
        $seenPaths[$pathKey] = $true
        if (-not $actualPaths.ContainsKey($pathKey)) {
            throw "清单文件缺失：$relativePath"
        }

        $filePath = Join-Path $worktreeRoot ($relativePath -replace '/', '\')
        $file = Get-Item -LiteralPath $filePath -Force
        if ([int64]$file.Length -ne [int64]$entry.size) {
            throw "文件大小不一致：$relativePath"
        }
        $actualHash = (Get-FileHash -LiteralPath $filePath -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actualHash -ne ([string]$entry.sha256).ToLowerInvariant()) {
            throw "SHA-256 不一致：$relativePath"
        }
        $entryBytes += [int64]$entry.size
    }

    foreach ($pathKey in $actualPaths.Keys) {
        if (-not $seenPaths.ContainsKey($pathKey)) {
            throw "快照包含未登记文件：$pathKey"
        }
    }
    if ([int64]$summary.totalBytes -ne $entryBytes) {
        throw '摘要中的总字节数与清单不一致。'
    }
    $actualManifestHash = (Get-FileHash -LiteralPath $filesManifestPath -Algorithm SHA256).Hash.ToLowerInvariant()
    if (([string]$summary.filesManifestSha256).ToLowerInvariant() -ne $actualManifestHash) {
        throw 'files.json 自身的 SHA-256 与摘要不一致。'
    }

    if ($RequireGit) {
        $gitRoot = Join-Path $BackupRoot 'git'
        foreach ($name in @('history.bundle', 'branch.txt', 'status.txt')) {
            if (-not (Test-Path -LiteralPath (Join-Path $gitRoot $name) -PathType Leaf)) {
                throw "Git 备份缺少 $name"
            }
        }
        # bundle verify 必须在仓库内运行；此处先确认包可读且含预期分支。
        $headListPath = Join-Path $gitRoot 'bundle-list-heads.txt'
        $listCode = Invoke-GitToFiles `
            -ArgumentList @('bundle', 'list-heads', (Join-Path $gitRoot 'history.bundle')) `
            -StdOutPath $headListPath `
            -StdErrPath (Join-Path $gitRoot 'bundle-list-heads.stderr.txt')
        if ($listCode -ne 0) {
            throw "Git bundle 无法读取，退出码 $listCode"
        }
        $bundleRef = Get-BackupField -GitRoot $gitRoot -Name 'bundleRef'
        $expectedHead = Get-BackupField -GitRoot $gitRoot -Name 'head'
        $headList = @(Get-Content -LiteralPath $headListPath -Encoding UTF8)
        if ($headList.Count -lt 1) {
            throw 'Git bundle 中没有可用引用。'
        }
        $matchedRef = $headList | Where-Object { $_ -match ('^' + [regex]::Escape($expectedHead) + '\s') }
        if (-not $matchedRef) {
            throw 'Git bundle 不包含基线 HEAD 对应的对象。'
        }
        if ($bundleRef -ne 'HEAD' -and -not ($headList | Where-Object { $_ -match [regex]::Escape($bundleRef) + '$' })) {
            throw "Git bundle 中缺少分支引用：$bundleRef"
        }
    }

    return [ordered]@{
        fileCount = $entries.Count
        totalBytes = $entryBytes
        manifestSha256 = $actualManifestHash
        gitVerified = [bool]$RequireGit
    }
}

function Test-RestoredFiles {
    param(
        [string]$BackupRoot,
        [string]$RestoredWorktree,
        [switch]$SkipGitPointer
    )

    $manifest = Read-JsonFile -Path (Join-Path $BackupRoot 'manifest\files.json')
    $checked = 0
    foreach ($entry in @($manifest.files)) {
        $relativePath = ([string]$entry.path) -replace '\\', '/'
        Assert-SafeRelativePath -RelativePath $relativePath
        if ($SkipGitPointer -and $relativePath.Equals('.git', [StringComparison]::OrdinalIgnoreCase)) {
            continue
        }
        $restoredPath = Join-Path $RestoredWorktree ($relativePath -replace '/', '\')
        if (-not (Test-Path -LiteralPath $restoredPath -PathType Leaf)) {
            throw "恢复副本缺少文件：$relativePath"
        }
        $file = Get-Item -LiteralPath $restoredPath -Force
        if ([int64]$file.Length -ne [int64]$entry.size) {
            throw "恢复文件大小不一致：$relativePath"
        }
        $actualHash = (Get-FileHash -LiteralPath $restoredPath -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actualHash -ne ([string]$entry.sha256).ToLowerInvariant()) {
            throw "恢复文件 SHA-256 不一致：$relativePath"
        }
        $checked++
    }
    return $checked
}

function Assert-RobocopySuccess {
    param([int]$ExitCode)

    if ($ExitCode -ge 8) {
        throw "恢复复制失败，Robocopy 退出码 $ExitCode。"
    }
}

function Get-BackupField {
    param(
        [string]$GitRoot,
        [string]$Name
    )

    $line = Get-Content -LiteralPath (Join-Path $GitRoot 'branch.txt') -Encoding UTF8 |
        Where-Object { $_ -like "$Name=*" } |
        Select-Object -First 1
    if ([string]::IsNullOrWhiteSpace([string]$line)) {
        throw "branch.txt 缺少字段：$Name"
    }
    return ([string]$line).Substring($Name.Length + 1)
}

function Restore-Backup {
    param(
        [string]$BackupRoot,
        [string]$RestoreRoot
    )

    if (Test-Path -LiteralPath $RestoreRoot) {
        throw '恢复目标已存在；为避免覆盖，本次恢复已停止。'
    }
    $backupFull = [IO.Path]::GetFullPath($BackupRoot).TrimEnd('\')
    $restoreFull = [IO.Path]::GetFullPath($RestoreRoot).TrimEnd('\')
    if ($restoreFull.StartsWith($backupFull + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw '恢复目标不能位于真实备份内部。'
    }

    New-Item -ItemType Directory -Path $restoreFull -Force > $null
    $gitRoot = Join-Path $backupFull 'git'
    $bundlePath = Join-Path $gitRoot 'history.bundle'
    $worktreeRoot = Join-Path $backupFull 'worktree'
    $branch = Get-BackupField -GitRoot $gitRoot -Name 'branch'
    $expectedHead = Get-BackupField -GitRoot $gitRoot -Name 'head'

    $repositoryRoot = Join-Path $restoreFull 'repository'
    $initCode = Invoke-GitToFiles `
        -ArgumentList @('init', '--quiet', $repositoryRoot) `
        -StdOutPath (Join-Path $restoreFull 'init.stdout.txt') `
        -StdErrPath (Join-Path $restoreFull 'init.stderr.txt')
    if ($initCode -ne 0) {
        throw "初始化恢复仓库失败，退出码 $initCode"
    }

    # 先取到 refs/restore/* 下，避免 Git 拒绝写入当前已检出的分支。
    $checkoutTarget = $branch
    if ($branch -eq 'HEAD') {
        $checkoutTarget = 'restored'
        $fetchRefSpec = 'HEAD:refs/restore/restored'
    }
    else {
        $fetchRefSpec = "refs/heads/$branch`:refs/restore/$branch"
    }
    $fetchCode = Invoke-GitToFiles `
        -ArgumentList @('-C', $repositoryRoot, 'fetch', '--quiet', $bundlePath, $fetchRefSpec) `
        -StdOutPath (Join-Path $restoreFull 'fetch.stdout.txt') `
        -StdErrPath (Join-Path $restoreFull 'fetch.stderr.txt')
    if ($fetchCode -ne 0) {
        throw "从 Git bundle 取回历史失败，退出码 $fetchCode"
    }

    $checkoutCode = Invoke-GitToFiles `
        -ArgumentList @('-C', $repositoryRoot, 'checkout', '--force', '-B', $checkoutTarget, "refs/restore/$checkoutTarget") `
        -StdOutPath (Join-Path $restoreFull 'checkout.stdout.txt') `
        -StdErrPath (Join-Path $restoreFull 'checkout.stderr.txt')
    if ($checkoutCode -ne 0) {
        throw "恢复仓库切换分支失败，退出码 $checkoutCode"
    }

    # 此时已有仓库上下文，可执行完整的 bundle 校验（连通性 + 前置条件）。
    $verifyCode = Invoke-GitToFiles `
        -ArgumentList @('-C', $repositoryRoot, 'bundle', 'verify', $bundlePath) `
        -StdOutPath (Join-Path $restoreFull 'bundle-verify.stdout.txt') `
        -StdErrPath (Join-Path $restoreFull 'bundle-verify.stderr.txt')
    if ($verifyCode -ne 0) {
        throw "恢复后 Git bundle 完整校验失败，退出码 $verifyCode"
    }

    # 快照中的 .git 是原 worktree 指针文件，不能覆盖新仓库的 .git 目录。
    & robocopy.exe $worktreeRoot $repositoryRoot /E /COPY:DAT /DCOPY:T /R:1 /W:1 /XJ /NFL /NDL /NP /XD .git /XF .git > $null
    Assert-RobocopySuccess -ExitCode $LASTEXITCODE

    $checked = Test-RestoredFiles -BackupRoot $backupFull -RestoredWorktree $repositoryRoot -SkipGitPointer

    $actualHead = (& git -C $repositoryRoot rev-parse HEAD)
    if ($LASTEXITCODE -ne 0) {
        throw '恢复副本无法读取 Git HEAD。'
    }
    if ([string]$actualHead -ne $expectedHead) {
        throw "恢复副本 HEAD 与备份基线不一致：实际 $actualHead，期望 $expectedHead"
    }

    $restoredStatus = @(& git -c core.quotepath=false -C $repositoryRoot status --porcelain=v1 --untracked-files=all)
    $restoredStatus | Set-Content -LiteralPath (Join-Path $restoreFull 'restored-status.txt') -Encoding UTF8
    $originalStatus = @(Get-Content -LiteralPath (Join-Path $gitRoot 'status.txt') -Encoding UTF8)

    $commitCount = (& git -C $repositoryRoot rev-list --count HEAD)
    if ($LASTEXITCODE -ne 0) {
        throw '恢复副本无法统计提交数量。'
    }

    return [ordered]@{
        restoredWorktree = $repositoryRoot
        checkedFiles = $checked
        head = [string]$actualHead
        branch = $branch
        commitCount = [int]$commitCount
        restoredStatusEntries = $restoredStatus.Count
        originalStatusEntries = $originalStatus.Count
        gitHistoryRecovered = $true
    }
}

function New-SyntheticGoodBackup {
    param(
        [string]$Root,
        [string]$SourceRoot
    )

    New-Item -ItemType Directory -Path $Root -Force > $null
    New-Item -ItemType Directory -Path $SourceRoot -Force > $null
    & git -C $SourceRoot init --quiet 1> (Join-Path $Root 'synthetic-git-init.stdout.txt') 2> (Join-Path $Root 'synthetic-git-init.stderr.txt')
    if ($LASTEXITCODE -ne 0) {
        throw '合成样本 Git 初始化失败。'
    }
    & git -C $SourceRoot config user.email 'synthetic@example.invalid' 1> $null 2> $null
    & git -C $SourceRoot config user.name 'Synthetic Fixture' 1> $null 2> $null

    $nested = Join-Path $SourceRoot 'nested'
    New-Item -ItemType Directory -Path $nested -Force > $null
    'alpha-normal-content' | Set-Content -LiteralPath (Join-Path $SourceRoot 'alpha.txt') -Encoding UTF8
    'beta-normal-content' | Set-Content -LiteralPath (Join-Path $nested 'beta.txt') -Encoding UTF8
    'must-survive-restore' | Set-Content -LiteralPath (Join-Path $nested 'missing.txt') -Encoding UTF8

    & git -C $SourceRoot add --all 1> $null 2> $null
    & git -C $SourceRoot commit --quiet -m 'synthetic baseline' 1> (Join-Path $Root 'synthetic-commit.stdout.txt') 2> (Join-Path $Root 'synthetic-commit.stderr.txt')
    if ($LASTEXITCODE -ne 0) {
        throw '合成样本提交失败。'
    }

    # 提交后故意留下一个未提交改动和一个未跟踪文件，验证快照确实保护未提交工作。
    'alpha-UNCOMMITTED-content' | Set-Content -LiteralPath (Join-Path $SourceRoot 'alpha.txt') -Encoding UTF8
    'untracked-content' | Set-Content -LiteralPath (Join-Path $SourceRoot 'untracked.txt') -Encoding UTF8

    $gitRoot = Join-Path $Root 'git'
    New-Item -ItemType Directory -Path $gitRoot -Force > $null
    $branch = (& git -C $SourceRoot branch --show-current)
    if ($LASTEXITCODE -ne 0) {
        throw '合成样本读取分支失败。'
    }
    $head = (& git -C $SourceRoot rev-parse HEAD)
    if ($LASTEXITCODE -ne 0) {
        throw '合成样本读取 HEAD 失败。'
    }
    @("branch=$branch"; "head=$head"; "sourceRoot=$SourceRoot"; "bundleRef=refs/heads/$branch") |
        Set-Content -LiteralPath (Join-Path $gitRoot 'branch.txt') -Encoding UTF8
    @(& git -c core.quotepath=false -C $SourceRoot status --porcelain=v1 --untracked-files=all) |
        Set-Content -LiteralPath (Join-Path $gitRoot 'status.txt') -Encoding UTF8

    & git -C $SourceRoot bundle create (Join-Path $gitRoot 'history.bundle') "refs/heads/$branch" 1> (Join-Path $gitRoot 'bundle-create.stdout.txt') 2> (Join-Path $gitRoot 'bundle-create.stderr.txt')
    if ($LASTEXITCODE -ne 0) {
        throw '合成样本创建 Git bundle 失败。'
    }

    & robocopy.exe $SourceRoot (Join-Path $Root 'worktree') /E /COPY:DAT /DCOPY:T /R:0 /W:0 /NFL /NDL /NP /XD .git /XF .git > $null
    Assert-RobocopySuccess -ExitCode $LASTEXITCODE

    New-ManifestFromWorktree -BackupRoot $Root
}

function Invoke-SyntheticTests {
    param([string]$TestRoot)

    if (Test-Path -LiteralPath $TestRoot) {
        throw '合成测试目录已存在；为避免覆盖，本次测试已停止。'
    }

    $good = Join-Path $TestRoot 'good'
    $badMissing = Join-Path $TestRoot 'bad-missing'
    $badHash = Join-Path $TestRoot 'bad-hash'
    $restored = Join-Path $TestRoot 'restored'
    $source = Join-Path $TestRoot 'source'
    New-SyntheticGoodBackup -Root $good -SourceRoot $source

    New-Item -ItemType Directory -Path $badMissing -Force > $null
    Copy-Item -LiteralPath (Join-Path $good 'manifest') -Destination (Join-Path $badMissing 'manifest') -Recurse
    & robocopy.exe (Join-Path $good 'worktree') (Join-Path $badMissing 'worktree') /E /COPY:DAT /DCOPY:T /R:0 /W:0 /NFL /NDL /NP /XF missing.txt > $null
    Assert-RobocopySuccess -ExitCode $LASTEXITCODE

    Copy-Item -LiteralPath $good -Destination $badHash -Recurse
    # 与原文等长，确保拦下它的是 SHA-256，而不是文件大小检查。
    'alpha-TAMPERED__X-content' | Set-Content -LiteralPath (Join-Path $badHash 'worktree\alpha.txt') -Encoding UTF8

    $goodResult = Test-BackupManifest -BackupRoot $good
    $restoreResult = Restore-Backup -BackupRoot $good -RestoreRoot $restored

    $missingRejected = $false
    $missingReason = ''
    try {
        $null = Test-BackupManifest -BackupRoot $badMissing
    }
    catch {
        $missingRejected = $true
        $missingReason = $_.Exception.Message
    }

    $hashRejected = $false
    $hashReason = ''
    try {
        $null = Test-BackupManifest -BackupRoot $badHash
    }
    catch {
        $hashRejected = $true
        $hashReason = $_.Exception.Message
    }

    if (-not $missingRejected) {
        throw '缺文件合成样本没有被拦截。'
    }
    if (-not $hashRejected) {
        throw '坏哈希合成样本没有被拦截。'
    }

    $result = [ordered]@{
        executedAt = (Get-Date).ToString('o')
        normalSamplePassed = $true
        missingSampleRejected = $missingRejected
        missingReason = $missingReason
        badHashSampleRejected = $hashRejected
        badHashReason = $hashReason
        restoredFileCount = $restoreResult.checkedFiles
        restoredHashesPassed = $true
        sourceFileCount = $goodResult.fileCount
        testRoot = $TestRoot
    }
    $result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $TestRoot 'synthetic-results.json') -Encoding UTF8
    return $result
}

$previousOutputEncoding = [Console]::OutputEncoding
try {
    [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)

    if ($SyntheticOnly) {
        $result = Invoke-SyntheticTests -TestRoot $SyntheticTestRoot
        Write-Host "合成测试通过：正常样本与恢复通过，缺文件和坏哈希均被拦截。校验文件数：$($result.restoredFileCount)。"
    }
    else {
        $verification = Test-BackupManifest -BackupRoot $BackupRoot -RequireGit
        $restore = Restore-Backup -BackupRoot $BackupRoot -RestoreRoot $RestoreRoot
        $result = [ordered]@{
            executedAt = (Get-Date).ToString('o')
            backupFileCount = $verification.fileCount
            backupTotalBytes = $verification.totalBytes
            manifestSha256 = $verification.manifestSha256
            gitBundleVerified = $verification.gitVerified
            restoredFileCount = $restore.checkedFiles
            gitHistoryRecovered = $restore.gitHistoryRecovered
            restoredHead = $restore.head
            restoredBranch = $restore.branch
            restoredCommitCount = $restore.commitCount
            originalStatusEntries = $restore.originalStatusEntries
            restoredStatusEntries = $restore.restoredStatusEntries
            result = 'passed'
        }
        $result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $RestoreRoot 'restore-verification.json') -Encoding UTF8
        Write-Host "真实备份校验与隔离恢复通过：$($restore.checkedFiles) 个文件哈希一致，Git HEAD 一致。"
    }
}
catch {
    Write-Error ("备份校验或恢复失败：{0}" -f $_.Exception.Message)
    exit 1
}
finally {
    [Console]::OutputEncoding = $previousOutputEncoding
}
