[CmdletBinding()]
param([string]$AppDirectory = '', [string]$OllamaPath = '', [string]$ModelDirectory = '', [string]$PythonPath = '')
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (-not $AppDirectory) { $AppDirectory = Split-Path -Parent $PSScriptRoot }
$AppDirectory = [IO.Path]::GetFullPath($AppDirectory)
if (-not (Test-Path -LiteralPath (Join-Path $AppDirectory 'MedScribe.exe'))) {
    throw 'Build the app first using scripts/Build.ps1, then run the setup script from the built app folder.'
}
if (-not $OllamaPath) { $OllamaPath = Join-Path $env:LOCALAPPDATA 'Programs\Ollama\ollama.exe' }
if (-not (Test-Path -LiteralPath $OllamaPath)) { throw 'Install Ollama from https://ollama.com/download/windows before setup, or pass -OllamaPath.' }
$localPathsFile = Join-Path $AppDirectory 'local-models.json'
if (Test-Path -LiteralPath $localPathsFile) {
    $localPaths = Get-Content -LiteralPath $localPathsFile -Raw | ConvertFrom-Json
    if (-not $ModelDirectory) { $ModelDirectory = $localPaths.models }
    if (-not $PythonPath) { $PythonPath = $localPaths.python }
}
if (-not $ModelDirectory) { $ModelDirectory = Join-Path $env:LOCALAPPDATA 'MedScribe\models' }
if (-not $PythonPath) { $PythonPath = Join-Path $env:LOCALAPPDATA 'MedScribe\runtime\Scripts\python.exe' }
$python = [IO.Path]::GetFullPath($PythonPath)
$runtime = Split-Path -Parent (Split-Path -Parent $python)
if (-not (Test-Path -LiteralPath $python)) {
    Write-Output 'Creating the isolated Python runtime (requires Python 3.14 installed).'
    $launcher = Get-Command py.exe -ErrorAction SilentlyContinue
    if ($launcher) { & $launcher.Source -3.14 -m venv $runtime }
    else { & python.exe -m venv $runtime }
    if ($LASTEXITCODE -ne 0) { throw 'Install Python 3.14 x64 from python.org and run setup again.' }
}
Write-Output 'Installing CUDA PyTorch and speech dependencies. This can take several minutes.'
& $python -m pip install --disable-pip-version-check --no-cache-dir torch==2.13.0 --index-url https://download.pytorch.org/whl/cu130
if ($LASTEXITCODE -ne 0) { throw 'CUDA PyTorch installation failed.' }
& $python -m pip install --disable-pip-version-check --no-cache-dir -r (Join-Path $AppDirectory 'python\requirements.txt')
if ($LASTEXITCODE -ne 0) { throw 'Speech dependency installation failed.' }
Write-Output 'Downloading Typhoon CTX and Whisper base.en from their official repositories.'
& $python (Join-Path $PSScriptRoot 'download_models.py') $ModelDirectory
if ($LASTEXITCODE -ne 0) { throw 'Speech model download or GPU validation failed.' }
$env:OLLAMA_HOST = '127.0.0.1:18465'
$env:OLLAMA_MODELS = Join-Path $ModelDirectory 'ollama'
$env:OLLAMA_NO_CLOUD = '1'
$ownedServer = $null
try {
    $running = $false
    try { $null = Invoke-RestMethod 'http://127.0.0.1:18465/api/version' -TimeoutSec 2; $running = $true } catch { }
    if (-not $running) {
        Write-Output 'Starting the private local note-model service.'
        $ownedServer = Start-Process -FilePath $OllamaPath -ArgumentList 'serve' -WindowStyle Hidden -PassThru
        for ($attempt = 0; $attempt -lt 40; $attempt++) {
            Start-Sleep -Milliseconds 250
            try { $null = Invoke-RestMethod 'http://127.0.0.1:18465/api/version' -TimeoutSec 1; $running = $true; break } catch { }
        }
    }
    if (-not $running) { throw 'Private Ollama service did not start on port 18465.' }
    Write-Output 'Downloading MedGemma 2 E4B. The official model is several GB.'
    $body = @{ model = 'medgemma2:e4b'; stream = $false } | ConvertTo-Json
    $result = Invoke-RestMethod -Uri 'http://127.0.0.1:18465/api/pull' -Method Post -ContentType 'application/json' -Body $body -TimeoutSec 3600
    if ($result.status -ne 'success') { throw 'MedGemma 2 E4B download failed. Update Ollama if the model is unsupported, then run setup again.' }
    Write-Output 'Setup complete. Open Med Scribe and select Save & load models.'
} finally {
    if ($ownedServer -and -not $ownedServer.HasExited) { Stop-Process -Id $ownedServer.Id }
}
