[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$project = Join-Path $root 'src\DesignStudio.Cdr2024\DesignStudio.Cdr2024.csproj'
$artifact = Join-Path $root 'artifacts\cdr2024-poc'

if (-not (Test-Path -LiteralPath $project -PathType Leaf)) {
    throw "Project not found: $project"
}
if (-not (Test-Path -LiteralPath $artifact)) {
    New-Item -ItemType Directory -Path $artifact | Out-Null
}

& dotnet build $project --configuration $Configuration --output $artifact -p:Platform=x64 --nologo
if ($LASTEXITCODE -ne 0) {
    throw "CDR 2024 POC build failed with exit code $LASTEXITCODE"
}

$required = @('DesignStudio.Cdr2024.dll', 'Microsoft.Web.WebView2.Wpf.dll', 'UI\index.html', 'Deploy\AppUI.xslt')
foreach ($relative in $required) {
    $path = Join-Path $artifact $relative
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Build output is incomplete: $path"
    }
}

Write-Host "Build verified: $artifact"
