[CmdletBinding()]
param(
    [string]$SourceRoot = 'C:\Users\Administrator\Desktop\DEo\doubao\moyuai',
    [string]$BackupRoot = 'C:\Users\Administrator\Desktop\DEo\doubao\moyuai\local\backups\pre-migration-r2'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# 说明：Windows PowerShell 5.1 会把本机命令写到 stderr 的正常提示当成错误记录。
# 因此这里把 stdout 与 stderr 分别重定向到文件，只依据退出码判断成败。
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

function Get-SnapshotManifest {
    param([string]$WorktreeRoot)

    $entries = @(
        Get-ChildItem -LiteralPath $WorktreeRoot -Recurse -Force -File |
            Sort-Object FullName |
            ForEach-Object {
                $relativePath = $_.FullName.Substring($WorktreeRoot.Length).TrimStart('\', '/') -replace '\\', '/'
                [ordered]@{
                    path = $relativePath
                    size = [int64]$_.Length
                    sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
                }
            }
    )

    return $entries
}

$previousOutputEncoding = [Console]::OutputEncoding

try {
    [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)

    $sourceFull = [IO.Path]::GetFullPath($SourceRoot).TrimEnd('\')
    $backupFull = [IO.Path]::GetFullPath($BackupRoot).TrimEnd('\')

    if (-not (Test-Path -LiteralPath $sourceFull -PathType Container)) {
        throw '源工作区不存在。'
    }
    if (Test-Path -LiteralPath $backupFull) {
        throw '备份目标已存在；为避免覆盖旧备份，本次执行已停止。'
    }
    if ($backupFull.StartsWith($sourceFull + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw '备份目标不能位于源工作区内部，否则会把备份自身再次复制。'
    }

    $branch = (& git -C $sourceFull branch --show-current)
    if ($LASTEXITCODE -ne 0) { throw '读取当前分支失败。' }
    $head = (& git -C $sourceFull rev-parse HEAD)
    if ($LASTEXITCODE -ne 0) { throw '读取 HEAD 失败。' }
    $statusBefore = @(& git -c core.quotepath=false -C $sourceFull status --porcelain=v1 --untracked-files=all)
    if ($LASTEXITCODE -ne 0) { throw '读取工作区状态失败。' }

    if ([string]::IsNullOrWhiteSpace([string]$branch)) {
        $bundleRef = 'HEAD'
        $branch = 'HEAD'
    }
    else {
        $bundleRef = "refs/heads/$branch"
    }

    $worktreeRoot = Join-Path $backupFull 'worktree'
    $gitRoot = Join-Path $backupFull 'git'
    $manifestRoot = Join-Path $backupFull 'manifest'
    $bundlePath = Join-Path $gitRoot 'history.bundle'
    $copyLog = Join-Path $backupFull 'worktree-copy.log'

    New-Item -ItemType Directory -Path $worktreeRoot -Force > $null
    New-Item -ItemType Directory -Path $gitRoot -Force > $null
    New-Item -ItemType Directory -Path $manifestRoot -Force > $null

    $branchLines = @(
        "branch=$branch"
        "head=$head"
        "sourceRoot=$sourceFull"
        'bundleRef=' + $bundleRef
    )
    $branchLines | Set-Content -LiteralPath (Join-Path $gitRoot 'branch.txt') -Encoding UTF8
    $statusBefore | Set-Content -LiteralPath (Join-Path $gitRoot 'status.txt') -Encoding UTF8

    # 当前仓库是 Git worktree，根 .git 是指针文件；单独保存一份，便于人工核对。
    $pointerPath = Join-Path $sourceFull '.git'
    $pointerKind = 'missing'
    if (Test-Path -LiteralPath $pointerPath -PathType Leaf) {
        $pointerKind = 'file'
        Copy-Item -LiteralPath $pointerPath -Destination (Join-Path $gitRoot 'worktree-pointer.txt')
    }
    elseif (Test-Path -LiteralPath $pointerPath -PathType Container) {
        $pointerKind = 'directory'
    }

    $createCode = Invoke-GitToFiles `
        -ArgumentList @('-C', $sourceFull, 'bundle', 'create', $bundlePath, $bundleRef) `
        -StdOutPath (Join-Path $gitRoot 'bundle-create.stdout.txt') `
        -StdErrPath (Join-Path $gitRoot 'bundle-create.stderr.txt')
    if ($createCode -ne 0) {
        throw "创建历史 bundle 失败，退出码 $createCode"
    }

    $verifyCode = Invoke-GitToFiles `
        -ArgumentList @('-C', $sourceFull, 'bundle', 'verify', $bundlePath) `
        -StdOutPath (Join-Path $gitRoot 'bundle-verify.stdout.txt') `
        -StdErrPath (Join-Path $gitRoot 'bundle-verify.stderr.txt')
    if ($verifyCode -ne 0) {
        throw "校验历史 bundle 失败，退出码 $verifyCode"
    }

    # 只排除可重建内容；没有 /MIR、/PURGE 或任何删除目标文件的参数。
    $excludedDirectories = @('node_modules', 'dist', '.next', 'bin', 'obj', 'coverage', '.vs', 'artifacts')
    $excludedFilePatterns = @('*.log', '*.tsbuildinfo')
    $robocopyArguments = @(
        $sourceFull,
        $worktreeRoot,
        '/E',
        '/COPY:DAT',
        '/DCOPY:T',
        '/R:1',
        '/W:1',
        '/XJ',
        '/NFL',
        '/NDL',
        '/NP',
        '/XD'
    ) + $excludedDirectories + @(
        '/XF'
    ) + $excludedFilePatterns + @(
        "/LOG:$copyLog"
    )

    & robocopy.exe @robocopyArguments > $null
    $robocopyExitCode = $LASTEXITCODE
    if ($robocopyExitCode -ge 8) {
        throw "工作区复制失败，Robocopy 退出码 $robocopyExitCode。详情仅保存在本机复制日志中。"
    }

    $entries = @(Get-SnapshotManifest -WorktreeRoot $worktreeRoot)
    $totalBytes = [int64]0
    foreach ($entry in $entries) {
        $totalBytes += [int64]$entry['size']
    }

    $filesDocument = [ordered]@{
        schemaVersion = 1
        hashAlgorithm = 'SHA-256'
        files = $entries
    }
    $filesManifestPath = Join-Path $manifestRoot 'files.json'
    $filesDocument | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $filesManifestPath -Encoding UTF8

    $excludedDocument = [ordered]@{
        directories = @(
            $excludedDirectories | ForEach-Object {
                [ordered]@{
                    name = $_
                    reason = '可重建的依赖、构建输出或本地生成物。'
                }
            }
        )
        filePatterns = @(
            $excludedFilePatterns | ForEach-Object {
                [ordered]@{
                    pattern = $_
                    reason = '可重建的日志或编译缓存。'
                }
            }
        )
        note = '根 .git 指针文件未被排除；独立 Git 历史由 git/history.bundle 恢复。'
    }
    $excludedDocument | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $manifestRoot 'excluded.json') -Encoding UTF8

    $statusAfter = @(& git -c core.quotepath=false -C $sourceFull status --porcelain=v1 --untracked-files=all)
    if ($LASTEXITCODE -ne 0) { throw '复查工作区状态失败。' }
    $headAfter = (& git -C $sourceFull rev-parse HEAD)
    if ($LASTEXITCODE -ne 0) { throw '复查 HEAD 失败。' }
    if (($statusBefore -join "`n") -ne ($statusAfter -join "`n") -or $head -ne $headAfter) {
        throw '备份期间 Git 状态发生变化；为保护新增改动，本次备份判定失败。'
    }

    $summary = [ordered]@{
        schemaVersion = 1
        createdAt = (Get-Date).ToString('o')
        result = 'passed'
        branch = $branch
        head = $head
        bundleRef = $bundleRef
        gitPointerKind = $pointerKind
        fileCount = $entries.Count
        totalBytes = $totalBytes
        hashAlgorithm = 'SHA-256'
        filesManifestSha256 = (Get-FileHash -LiteralPath $filesManifestPath -Algorithm SHA256).Hash.ToLowerInvariant()
        robocopyExitCode = $robocopyExitCode
        statusEntryCount = $statusBefore.Count
    }
    $summary | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $manifestRoot 'summary.json') -Encoding UTF8

    Write-Host "备份完成：$($entries.Count) 个文件，$totalBytes 字节。"
    Write-Host "SHA-256 清单：$filesManifestPath"
    Write-Host "Git 历史：$bundlePath"
}
catch {
    Write-Error ("备份失败：{0}" -f $_.Exception.Message)
    exit 1
}
finally {
    [Console]::OutputEncoding = $previousOutputEncoding
}
