# 用途：对底座模板做一次真实的合成项目套版测试（生成 → 断言 → 秘密扫描 → 出结果）。
# 为什么需要：模板"看起来对"不等于"能用"，必须真的生成一次并检查，才敢给新项目用。
# 用法：pwsh -NoProfile -File scripts/maintenance/Test-ProjectBaseTemplate.ps1
# 输出：artifacts/project-base-smoke/<时间戳>/（合成项目 + verification.json）
# 退出码：0 = 全部通过；1 = 有断言失败。

[CmdletBinding()]
param(
    [string]$OutputRoot
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not $OutputRoot) {
    $OutputRoot = Join-Path $repoRoot "artifacts/project-base-smoke"
}
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$target = Join-Path $OutputRoot $stamp
New-Item -ItemType Directory -Path $target -Force | Out-Null

$checks = New-Object System.Collections.Generic.List[object]
function Add-Check([string]$name, [bool]$ok, [string]$detail) {
    $checks.Add([pscustomobject]@{ name = $name; ok = $ok; detail = $detail })
}

# 1) 生成
& pwsh -NoProfile -File (Join-Path $PSScriptRoot "New-ProjectBase.ps1") `
    -TargetDir $target `
    -ProjectName "底座合成示例" `
    -Purpose "验证通用项目底座模板能否独立开局（不含任何业务代码）"
Add-Check "生成退出码为 0" ($LASTEXITCODE -eq 0) "New-ProjectBase.ps1 exit=$LASTEXITCODE"

# 2) 必需入口齐全
$required = @(
    "README.md",
    "PROJECT_MAP.md",
    "HANDOFF.md",
    "AGENTS.md",
    ".spec-flow/tasks.md",
    "docs/README.md",
    "docs/memory/inbox/README.md"
)
foreach ($rel in $required) {
    $path = Join-Path $target $rel
    Add-Check "存在 $rel" (Test-Path -LiteralPath $path) $path
}

# 3) 占位符必须全部替换
$leftovers = @()
Get-ChildItem -LiteralPath $target -Recurse -File -Include *.md, *.json, *.txt |
    ForEach-Object {
        $text = [System.IO.File]::ReadAllText($_.FullName)
        if ($text.Contains("{{")) { $leftovers += $_.FullName.Substring($target.Length).TrimStart('\') }
    }
Add-Check "无残留占位符" ($leftovers.Count -eq 0) ($leftovers -join ", ")

# 4) 项目名与用途已落地
$readme = [System.IO.File]::ReadAllText((Join-Path $target "README.md"))
Add-Check "README 写入项目名" ($readme.Contains("底座合成示例")) "README.md"
Add-Check "README 写入用途" ($readme.Contains("不含任何业务代码")) "README.md"

# 5) 模板不含业务代码与品牌
$businessWords = @("墨鱼", "Moyu", "CorelDRAW", "CorelDRAW", "DesignStudio")
$hitWords = @()
foreach ($word in $businessWords) {
    $found = Get-ChildItem -LiteralPath $target -Recurse -File |
        Where-Object { $_.Extension -in @(".md", ".json", ".txt") } |
        Where-Object { [System.IO.File]::ReadAllText($_.FullName).Contains($word) }
    if ($found) { $hitWords += $word }
}
Add-Check "无业务标签" ($hitWords.Count -eq 0) ($hitWords -join ", ")

# 6) 生成物过秘密扫描（复用现成规则，只报位置不回显）
& node (Join-Path $repoRoot "scripts/governance/check-memory-secrets.mjs") --root $target | Out-Null
Add-Check "秘密扫描通过" ($LASTEXITCODE -eq 0) "check-memory-secrets exit=$LASTEXITCODE"

# 7) 任务账与收件箱有可用骨架
$tasks = [System.IO.File]::ReadAllText((Join-Path $target ".spec-flow/tasks.md"))
Add-Check "任务账含待拍板与未验证两节" ($tasks.Contains("待拍板") -and $tasks.Contains("未验证")) "tasks.md"
$inbox = [System.IO.File]::ReadAllText((Join-Path $target "docs/memory/inbox/README.md"))
Add-Check "收件箱写明不直接改规则" ($inbox.Contains("不直接改")) "inbox/README.md"

$failed = $checks | Where-Object { -not $_.ok }
$result = [pscustomobject]@{
    generatedAt = (Get-Date).ToString("s")
    target      = $target
    total       = $checks.Count
    passed      = ($checks | Where-Object { $_.ok }).Count
    failed      = $failed.Count
    checks      = $checks
}
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $target "verification.json") -Encoding utf8NoBOM

foreach ($c in $checks) {
    $mark = if ($c.ok) { "PASS" } else { "FAIL" }
    $line = "$mark $($c.name)"
    if ($c.detail) { $line = $line + "（$($c.detail)）" }
    Write-Output $line
}
Write-Output "结果：$($result.passed)/$($result.total) 通过，输出 $target"

if ($failed.Count -gt 0) { exit 1 }
