[CmdletBinding()]
param([switch]$Test, [string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $project 'dist\MedScribe-Windows-x64' }
elseif (-not [IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory = Join-Path $project $OutputDirectory }
$output = [IO.Path]::GetFullPath($OutputDirectory)
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Med Scribe needs Windows x64 and .NET Framework 4.8.' }
New-Item -ItemType Directory -Force -Path $output | Out-Null
$references = @('System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.Web.Extensions.dll', 'System.Net.Http.dll')
$common = @('/nologo', '/platform:x64', '/optimize+', '/warn:4', '/utf8output', '/codepage:65001')
foreach ($reference in $references) { $common += "/reference:$framework\$reference" }
$sources = @(Get-ChildItem -LiteralPath (Join-Path $project 'windows') -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
$iconTool = Join-Path $output 'CreateIcon.exe'
& $compiler @common /target:exe /main:MedScribe.IconTool "/out:$iconTool" (Join-Path $project 'windows\Theme.cs') (Join-Path $project 'scripts\IconTool.cs')
if ($LASTEXITCODE -ne 0) { throw 'Icon compilation failed.' }
$icon = Join-Path $output 'MedScribe.ico'
& $iconTool $icon
if ($LASTEXITCODE -ne 0) { throw 'Icon generation failed.' }
& $compiler @common /target:winexe /main:MedScribe.Program "/out:$output\MedScribe.exe" "/win32manifest:$project\windows\app.manifest" "/win32icon:$icon" @sources
if ($LASTEXITCODE -ne 0) { throw 'Med Scribe compilation failed.' }
[IO.File]::WriteAllText((Join-Path $output 'MedScribe.exe.config'), '<?xml version="1.0"?><configuration><startup><supportedRuntime version="v4.0" sku=".NETFramework,Version=v4.8"/></startup></configuration>')
foreach ($directory in @('python', 'scripts')) {
    $destination = Join-Path $output $directory
    New-Item -ItemType Directory -Force -Path $destination | Out-Null
    if ($directory -eq 'python') { Get-ChildItem -LiteralPath (Join-Path $project $directory) -File | Copy-Item -Destination $destination -Force }
    else { foreach ($name in @('Setup-Models.ps1', 'download_models.py')) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $destination -Force } }
}
foreach ($name in @('README.md', 'THIRD-PARTY-NOTICES.md')) { Copy-Item -LiteralPath (Join-Path $project $name) -Destination $output -Force }
$localPaths = @{ python = (Join-Path $project '.venv\Scripts\python.exe'); models = (Join-Path $project 'models'); ollama = (Join-Path $env:LOCALAPPDATA 'Programs\Ollama\ollama.exe') }
$localPaths | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'local-models.json') -Encoding UTF8
Write-Output "Built $output\MedScribe.exe"
if ($Test) {
    $testDirectory = Join-Path $project '.build\tests'
    New-Item -ItemType Directory -Force -Path $testDirectory | Out-Null
    & $compiler @common /target:exe /main:MedScribe.Tests "/out:$testDirectory\Tests.exe" @sources (Join-Path $project 'tests\Tests.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
    & (Join-Path $testDirectory 'Tests.exe')
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    python -B -m unittest discover -s (Join-Path $project 'tests') -p 'test_*.py' -v
    if ($LASTEXITCODE -ne 0) { throw 'Python tests failed.' }
}
