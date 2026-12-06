<#
.SYNOPSIS
  Creates a demo set of synthetic receipts, so the app can be tried without real data.
  Receipts are generated locally by DocEngine: photos and scans of paper receipts with QR codes,
  OFD and bank PDFs, screenshots, HEIC, refunds and duplicates, sorted into category folders.
.PARAMETER Count
  Number of documents (default 40).
.PARAMETER Month
  Month of the receipts, YYYY-MM (default 2026-07).
.PARAMETER Hard
  Strong photo distortions (blur, tilt, JPEG artifacts) to see how recognition copes.
.PARAMETER Force
  Recreate the set if it already exists.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\demo.ps1
  powershell -ExecutionPolicy Bypass -File scripts\demo.ps1 -Count 100 -Month 2026-08 -Hard
#>
param(
    [ValidateRange(1, 1000)]
    [int]$Count = 40,
    [ValidatePattern('^\d{4}-\d{2}$')]
    [string]$Month = '2026-07',
    [switch]$Hard,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$venvPython = Join-Path $root 'docengine\.venv\Scripts\python.exe'
if (-not (Test-Path $venvPython)) {
    throw 'DocEngine virtualenv not found. Run scripts\setup.ps1 first.'
}

$suffix = if ($Hard) { '-hard' } else { '' }
# samples\ is excluded from git: demo files never get into the repository.
$out = Join-Path $root "samples\demo-$Month$suffix"
if (Test-Path $out) {
    if (-not $Force) {
        Write-Host "Demo set already exists: $out   (use -Force to recreate)" -ForegroundColor Yellow
        Start-Process explorer.exe $out
        exit 0
    }
    Remove-Item $out -Recurse -Force
}

$synthArgs = @('-m', 'docengine.synth', $out, '--count', $Count, '--month', $Month)
if ($Hard) { $synthArgs += '--hard' }

Push-Location (Join-Path $root 'docengine')
try {
    & $venvPython @synthArgs
    if ($LASTEXITCODE -ne 0) {
        throw "Receipt generator failed (exit code $LASTEXITCODE). Run scripts\setup.ps1 and try again."
    }
}
finally {
    Pop-Location
}

Write-Host ''
Write-Host "Demo receipts: $out" -ForegroundColor Green
Write-Host 'Create a period for that month in the app and drag the month folder onto the period page.'
Write-Host 'ground_truth.json next to it holds the correct values for every receipt.'
Start-Process explorer.exe $out
