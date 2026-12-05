[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$ThaiWav, [Parameter(Mandatory=$true)][string]$EnglishWav, [string]$AppDirectory = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $AppDirectory) { $AppDirectory = Join-Path $project 'dist\MedScribe-Windows-x64' }
elseif (-not [IO.Path]::IsPathRooted($AppDirectory)) { $AppDirectory = Join-Path $project $AppDirectory }
$paths = Get-Content -LiteralPath (Join-Path $AppDirectory 'local-models.json') -Raw | ConvertFrom-Json
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$common = @('/nologo', '/platform:x64', '/optimize+', '/codepage:65001')
foreach ($reference in @('System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Web.Extensions.dll','System.Net.Http.dll')) { $common += "/reference:$framework\$reference" }
$testDirectory = Join-Path $project '.build\tests'
$workerDirectory = Join-Path $testDirectory 'python'
New-Item -ItemType Directory -Force -Path $workerDirectory | Out-Null
Copy-Item -LiteralPath (Join-Path $AppDirectory 'python\asr_worker.py') -Destination $workerDirectory -Force
$output = Join-Path $testDirectory 'SpeechSmoke.exe'
$sources = @(Get-ChildItem -LiteralPath (Join-Path $project 'windows') -Filter '*.cs' | ForEach-Object { $_.FullName })
& (Join-Path $framework 'csc.exe') @common /target:exe /main:MedScribe.SpeechSmoke "/out:$output" @sources (Join-Path $project 'tests\SpeechSmoke.cs')
if ($LASTEXITCODE -ne 0) { throw 'Speech service test compilation failed.' }
& $output $paths.python $paths.models ([IO.Path]::GetFullPath($ThaiWav)) ([IO.Path]::GetFullPath($EnglishWav))
if ($LASTEXITCODE -ne 0) { throw 'Speech service GPU checks failed.' }
