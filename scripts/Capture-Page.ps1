# 页面截图入口：Tabbit 原生优先，ego printToPDF 兜底
# 为什么这样切：Tabbit 的 page.screenshot 是真实浏览器 PNG；ego 在窗口隐藏/后台时
# 原生截图会超时，但 printToPDF + Ghostscript 仍能出图，保留为最后一道保障。
param(
    [Parameter(Mandatory = $true)]
    [string]$Url,

    [Parameter(Mandatory = $true)]
    [string]$OutputPath,

    [string]$TaskName = "page screenshot",

    [switch]$FullPage,

    [string]$WaitSelector,

    [switch]$ClearInputs,

    [int]$WaitMs = 500,

    [int]$TimeoutMs = 30000,

    [ValidateSet('Auto', 'Tabbit', 'Ego')]
    [string]$Browser = 'Auto',

    [string]$TabbitCliPath,

    [string]$GhostscriptPath
)

$ErrorActionPreference = 'Stop'

$resolvedOutput = [IO.Path]::GetFullPath($OutputPath)
if ([IO.Path]::GetExtension($resolvedOutput).ToLowerInvariant() -ne '.png') {
    throw "OutputPath 必须是 .png 文件: $resolvedOutput"
}

if ($Browser -eq 'Ego' -and $FullPage) {
    throw 'ego 兜底只支持首屏，不能用于 -FullPage；请使用 Tabbit。'
}

$tabbitFailure = $null

if ($Browser -ne 'Ego') {
    try {
        $result = & (Join-Path $PSScriptRoot 'Capture-TabbitPage.ps1') `
            -Url $Url `
            -OutputPath $resolvedOutput `
            -TaskName $TaskName `
            -FullPage:$FullPage `
            -WaitSelector $WaitSelector `
            -ClearInputs:$ClearInputs `
            -WaitMs $WaitMs `
            -TimeoutMs $TimeoutMs `
            -TabbitCliPath $TabbitCliPath
        return $result
    }
    catch {
        $tabbitFailure = $_.Exception.Message
        if ($Browser -eq 'Tabbit') {
            throw
        }
        if ($FullPage) {
            throw "Tabbit 全页截图失败，ego 兜底只能截首屏，不能静默降级。原因：$tabbitFailure"
        }
        Write-Warning "Tabbit 原生截图失败，回退 ego。原因：$tabbitFailure"
    }
}

try {
    $ego = & (Join-Path $PSScriptRoot 'Capture-EgoPage.ps1') `
        -Url $Url `
        -OutputPath $resolvedOutput `
        -TaskName "$TaskName-ego" `
        -ClearInputs:$ClearInputs `
        -GhostscriptPath $GhostscriptPath
}
catch {
    if ($tabbitFailure) {
        throw "Tabbit 与 ego 都没能生成截图。Tabbit：$tabbitFailure；ego：$($_.Exception.Message)"
    }
    throw
}

if (-not $ego -or -not (Test-Path -LiteralPath $ego.FullName)) {
    throw "ego 没有返回有效的截图文件: $resolvedOutput"
}

[pscustomobject]@{
    Engine = 'ego-print'
    TaskName = "$TaskName-ego"
    Url = $Url
    Title = $null
    Width = $null
    Height = $null
    FullPage = $false
    Bytes = $ego.Length
    Path = $ego.FullName
    Sha256 = (Get-FileHash -LiteralPath $ego.FullName -Algorithm SHA256).Hash
    FallbackReason = $tabbitFailure
    Note = 'printToPDF + Ghostscript，静态首屏兜底'
}
