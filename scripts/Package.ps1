[CmdletBinding()]
param(
    [ValidatePattern('^v\d+\.\d+\.\d+(\.\d+)?$')]
    [string] $Tag = 'v1.0.2',

    [ValidatePattern('^[A-Za-z0-9-]+/[A-Za-z0-9_.-]+$')]
    [string] $Repository,

    [string] $Dotnet = 'dotnet'
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$VersionParts = $Tag.Substring(1).Split('.')
$Version = if ($VersionParts.Count -eq 3) { $Tag.Substring(1) + '.0' } else { $Tag.Substring(1) }
$BuildDir = Join-Path $Root ".build\package\$Tag"
$ReleaseDir = Join-Path $Root "dist\$Tag"
$BuildArgs = @(
    'build', (Join-Path $Root 'profiteer-helper.csproj'), '--configuration', 'Release',
    '--output', $BuildDir, "-p:Version=$Version", "-p:AssemblyVersion=$Version", "-p:FileVersion=$Version"
)

& $Dotnet @BuildArgs
if ($LASTEXITCODE -ne 0) {
    throw "Plugin build failed with exit code $LASTEXITCODE."
}

New-Item -ItemType Directory -Force -Path $ReleaseDir | Out-Null
$ManifestPath = Join-Path $BuildDir 'profiteer-helper.json'
$Manifest = Get-Content -Raw (Join-Path $Root 'profiteer-helper.json') | ConvertFrom-Json -AsHashtable
$Manifest.AssemblyVersion = $Version
$Manifest.LastUpdate = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
if ($Repository) {
    $Manifest.RepoUrl = "https://github.com/$Repository"
}
$Manifest | ConvertTo-Json -Depth 6 | Set-Content -Encoding utf8NoBOM -LiteralPath $ManifestPath

$Files = @('profiteer-helper.dll', 'profiteer-helper.json', 'LICENSE', 'THIRD_PARTY_NOTICES.md') |
    ForEach-Object { Join-Path $BuildDir $_ }
$Deps = Join-Path $BuildDir 'profiteer-helper.deps.json'
if (Test-Path -LiteralPath $Deps -PathType Leaf) {
    $Files += $Deps
}
Compress-Archive -LiteralPath $Files -DestinationPath (Join-Path $ReleaseDir 'latest.zip') -Force

if ($Repository) {
    $Download = "$($Manifest.RepoUrl)/releases/download/$Tag/latest.zip"
    $Manifest.DownloadLinkInstall = $Download
    $Manifest.DownloadLinkUpdate = $Download
    $Manifest.DownloadCount = 0
    ConvertTo-Json -InputObject @($Manifest) -Depth 6 |
        Set-Content -Encoding utf8NoBOM -LiteralPath (Join-Path $ReleaseDir 'repo.json')
}

Write-Output $ReleaseDir
