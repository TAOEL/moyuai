# 用途：把 docs/templates/project-base 复制成一个新项目底座，并替换占位符。
# 为什么需要：新项目每次手抄入口文档，必漏项；模板 + 一条命令能保证开局结构一致。
# 用法：
#   pwsh -NoProfile -File scripts/maintenance/New-ProjectBase.ps1 `
#     -TargetDir "C:\work\demo" -ProjectName "示例项目" -Purpose "一句话说明"
# 规则：目标目录已存在且非空时直接失败，绝不覆盖（避免把别人的项目冲掉）。

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$TargetDir,
    [Parameter(Mandatory = $true)][string]$ProjectName,
    [string]$Purpose = "（待补充：一句话说清这个项目解决什么问题）",
    [string]$Owner = "项目负责人",
    [switch]$AllowNonEmpty
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$templateRoot = Join-Path $repoRoot "docs/templates/project-base"

if (-not (Test-Path -LiteralPath $templateRoot)) {
    throw "找不到模板目录：$templateRoot"
}

# 目标目录非空就停：这里不做“合并”，合并会把模板内容混进已有项目。
if (Test-Path -LiteralPath $TargetDir) {
    $existing = Get-ChildItem -LiteralPath $TargetDir -Force | Where-Object { $_.Name -ne ".git" }
    if ($existing -and -not $AllowNonEmpty) {
        throw "目标目录已存在且非空：$TargetDir（确认要写入请加 -AllowNonEmpty）"
    }
} else {
    New-Item -ItemType Directory -Path $TargetDir -Force | Out-Null
}

$date = Get-Date -Format "yyyy-MM-dd"
# 取当前分支：新仓库还没有第一个提交时，rev-parse 会返回字面量 HEAD，不能直接写进文档。
$branch = "main"
try {
    $branch = (& git -C $TargetDir symbolic-ref --short HEAD 2>$null)
    if (-not $branch) { $branch = "main" }
} catch {
    $branch = "main"
}
$head = "（尚未提交）"
try {
    $h = (& git -C $TargetDir rev-parse --short HEAD 2>$null)
    if ($h) { $head = $h }
} catch {
    $head = "（尚未提交）"
}

$replacements = @{
    "{{PROJECT_NAME}}"    = $ProjectName
    "{{PROJECT_PURPOSE}}" = $Purpose
    "{{DATE}}"            = $date
    "{{OWNER}}"           = $Owner
    "{{BRANCH}}"          = $branch
    "{{HEAD}}"            = $head
    "{{PUSHED}}"          = "否（本地分支，无上游）"
}

$copied = 0
Get-ChildItem -LiteralPath $templateRoot -Recurse -File | ForEach-Object {
    $relative = $_.FullName.Substring($templateRoot.Length).TrimStart('\', '/')
    $destination = Join-Path $TargetDir $relative
    $destinationDir = Split-Path -Parent $destination
    if (-not (Test-Path -LiteralPath $destinationDir)) {
        New-Item -ItemType Directory -Path $destinationDir -Force | Out-Null
    }

    # 只对文本类文件做替换；二进制原样复制。
    $isText = $_.Extension -in @(".md", ".txt", ".json", ".ps1", ".mjs", ".yml", ".yaml", ".gitignore", "")
    if ($isText) {
        $content = [System.IO.File]::ReadAllText($_.FullName)
        foreach ($key in $replacements.Keys) {
            $content = $content.Replace($key, $replacements[$key])
        }
        [System.IO.File]::WriteAllText($destination, $content, (New-Object System.Text.UTF8Encoding($false)))
    } else {
        Copy-Item -LiteralPath $_.FullName -Destination $destination -Force
    }
    $copied++
}

Write-Output "已生成项目底座：$TargetDir"
Write-Output "  项目名：$ProjectName"
Write-Output "  文件数：$copied"
Write-Output "  下一步：cd `"$TargetDir`" 后先读 HANDOFF.md，再按 README 填命令"
