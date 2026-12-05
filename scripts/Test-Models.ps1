[CmdletBinding()]
param([string]$WavFile = '', [switch]$NotesOnly, [switch]$LettersOnly, [ValidateSet('th','en')][string]$SpeechLanguage = 'th', [string]$AppDirectory = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $AppDirectory) { $AppDirectory = Join-Path $project 'dist\MedScribe-Windows-x64' }
elseif (-not [IO.Path]::IsPathRooted($AppDirectory)) { $AppDirectory = Join-Path $project $AppDirectory }
$app = [IO.Path]::GetFullPath($AppDirectory)
$paths = Get-Content -LiteralPath (Join-Path $app 'local-models.json') -Raw | ConvertFrom-Json
if (-not $NotesOnly -and -not $LettersOnly) {
    if (-not $WavFile) { throw 'Pass -WavFile with a synthetic 16 kHz mono PCM16 WAV (up to 25 seconds).' }
    & $paths.python (Join-Path $project 'tests\smoke_models.py') $app $paths.models $paths.python $WavFile $SpeechLanguage
    if ($LASTEXITCODE -ne 0) { throw 'Real ASR test failed.' }
}
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$common = @('/nologo', '/platform:x64', '/optimize+', '/codepage:65001')
foreach ($reference in @('System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Web.Extensions.dll','System.Net.Http.dll')) { $common += "/reference:$framework\$reference" }
$output = Join-Path $project '.build\tests\ModelSmoke.exe'
$sources = @(Get-ChildItem -LiteralPath (Join-Path $project 'windows') -Filter '*.cs' | ForEach-Object { $_.FullName })
& (Join-Path $framework 'csc.exe') @common /target:exe /main:MedScribe.ModelSmoke "/out:$output" @sources (Join-Path $project 'tests\ModelSmoke.cs')
if ($LASTEXITCODE -ne 0) { throw 'Model smoke test compilation failed.' }
if ($LettersOnly) { & $output --letters-only }
else { & $output }
if ($LASTEXITCODE -ne 0) { throw 'Real note model tests failed.' }
