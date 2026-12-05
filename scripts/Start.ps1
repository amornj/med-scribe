[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
function Find-MedScribe {
    $dist = Join-Path $project 'dist'
    if (-not (Test-Path -LiteralPath $dist)) { return $null }
    Get-ChildItem -LiteralPath $dist -Directory -Filter 'MedScribe*' |
        ForEach-Object { Get-Item -LiteralPath (Join-Path $_.FullName 'MedScribe.exe') -ErrorAction SilentlyContinue } |
        Sort-Object @{ Expression = { [Version]$_.VersionInfo.FileVersion }; Descending = $true }, @{ Expression = { $_.LastWriteTimeUtc }; Descending = $true } |
        Select-Object -First 1
}
$app = Find-MedScribe
if (-not $app) {
    & (Join-Path $PSScriptRoot 'Build.ps1')
    $app = Find-MedScribe
}
if (-not $app) { throw 'Med Scribe could not be built or found.' }
Start-Process -FilePath $app.FullName -WorkingDirectory $app.DirectoryName -WindowStyle Normal
