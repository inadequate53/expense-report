<#
.SYNOPSIS
  First-time setup: checks tools, creates the DocEngine virtualenv,
  restores and builds .NET projects, installs and builds the web UI.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\setup.ps1
#>
param(
    [switch]$SkipWeb
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function Invoke-Step {
    param([string]$Title, [scriptblock]$Action)
    Write-Host "==> $Title" -ForegroundColor Cyan
    & $Action
    if ($LASTEXITCODE -ne 0) {
        throw "Step failed: $Title (exit code $LASTEXITCODE)"
    }
}

function Assert-Command {
    param([string]$Name, [string]$Hint)
    if (-not (Get-Command $Name -ErrorAction SilentlyContinue)) {
        throw "'$Name' not found. $Hint"
    }
}

function Find-Python {
    $candidates = @(@('py', '-3.12'), @('py', '-3.13'), @('python'))
    foreach ($candidate in $candidates) {
        $exe = $candidate[0]
        $pyArgs = @($candidate | Select-Object -Skip 1)
        if (-not (Get-Command $exe -ErrorAction SilentlyContinue)) { continue }
        $version = & $exe @pyArgs -c "import sys; print('%d.%d' % sys.version_info[:2])" 2>$null
        if ($LASTEXITCODE -eq 0 -and $version -and ([version]$version -ge [version]'3.12')) {
            return , $candidate
        }
    }
    return $null
}

Assert-Command 'dotnet' 'Install .NET 10 SDK: https://dotnet.microsoft.com/download'
$dotnetVersion = (& dotnet --version)
if ([int]($dotnetVersion.Split('.')[0]) -lt 10) {
    throw ".NET SDK 10 or newer is required (found $dotnetVersion)."
}

$python = Find-Python
if ($null -eq $python) {
    throw 'Python 3.12+ not found. Install it from https://www.python.org/downloads/ (check "Add to PATH").'
}
$pythonExe = $python[0]
$pythonArgs = @($python | Select-Object -Skip 1)

$docengine = Join-Path $root 'docengine'
$venvPython = Join-Path $docengine '.venv\Scripts\python.exe'

if (-not (Test-Path $venvPython)) {
    Invoke-Step 'Creating DocEngine virtualenv' { & $pythonExe @pythonArgs -m venv (Join-Path $docengine '.venv') }
}
Invoke-Step 'Upgrading pip' { & $venvPython -m pip install --upgrade pip --quiet }
Push-Location $docengine
try {
    Invoke-Step 'Installing DocEngine dependencies' { & $venvPython -m pip install -e '.[dev]' --quiet }
    # OCR models (~30 MB) are downloaded once so the first recognition does not wait for them.
    Invoke-Step 'Downloading OCR models' { & $venvPython -m docengine.extract.ocr --warmup }
    # Build of the API reinstalls DocEngine dependencies when pyproject.toml is newer than this mark.
    New-Item -ItemType File -Force (Join-Path $docengine '.venv\.installed-pyproject') | Out-Null
}
finally {
    Pop-Location
}

Push-Location $root
try {
    Invoke-Step 'Restoring .NET packages' { dotnet restore ExpenseReport.slnx }
    Invoke-Step 'Building .NET solution' { dotnet build ExpenseReport.slnx --no-restore }
}
finally {
    Pop-Location
}

if (-not $SkipWeb) {
    Assert-Command 'npm' 'Install Node.js 22 LTS: https://nodejs.org'
    Push-Location (Join-Path $root 'src\web')
    try {
        Invoke-Step 'Installing web dependencies' { npm install --no-fund --no-audit }
        Invoke-Step 'Building web UI' { npm run build }
    }
    finally {
        Pop-Location
    }
}

Write-Host ''
Write-Host 'Setup complete. Start the app with: scripts\dev.ps1' -ForegroundColor Green