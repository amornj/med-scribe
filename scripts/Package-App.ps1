[CmdletBinding()]
param([string]$AppDirectory = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $AppDirectory) { $AppDirectory = Join-Path $project 'dist\MedScribe-Windows-x64' }
elseif (-not [IO.Path]::IsPathRooted($AppDirectory)) { $AppDirectory = Join-Path $project $AppDirectory }
$app = [IO.Path]::GetFullPath($AppDirectory)
$staging = Join-Path $project ('.build\app-only-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $staging | Out-Null
# An explicit allowlist prevents local models, runtimes, paths and clinical data
# from entering the distributable, even after setup on a developer's PC.
foreach ($name in @('MedScribe.exe','MedScribe.exe.config','MedScribe.ico','README.md','THIRD-PARTY-NOTICES.md')) {
    Copy-Item -LiteralPath (Join-Path $app $name) -Destination $staging
}
foreach ($folder in @('python','scripts')) { New-Item -ItemType Directory -Path (Join-Path $staging $folder) | Out-Null }
foreach ($name in @('asr_worker.py','requirements.txt')) { Copy-Item -LiteralPath (Join-Path $app "python\$name") -Destination (Join-Path $staging 'python') }
foreach ($name in @('Setup-Models.ps1','download_models.py')) { Copy-Item -LiteralPath (Join-Path $app "scripts\$name") -Destination (Join-Path $staging 'scripts') }
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $app 'MedScribe.exe')).FileVersion
$release = ([version]$version).ToString(3)
$zip = Join-Path $project "dist\MedScribe-v$release-Windows-x64-app-only.zip"
Compress-Archive -Path (Join-Path $staging '*') -DestinationPath $zip -Force
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText($zip + '.sha256', $hash + '  ' + [IO.Path]::GetFileName($zip) + [Environment]::NewLine)
Write-Output "Packaged $zip (app only; no model weights or Python runtime)"
