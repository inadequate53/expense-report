<#
.SYNOPSIS
  Runs all checks: .NET tests, DocEngine tests and linter, web typecheck and linter.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$failed = @()

function Invoke-Check {
    param([string]$Title, [string]$Directory, [scriptblock]$Action)
    Write-Host "==> $Title" -ForegroundColor Cyan
    Push-Location $Directory
    try {
        & $Action
        if ($LASTEXITCODE -ne 0) { $script:failed += $Title }
    }
    finally {
        Pop-Location
    }
}

$venvPython = Join-Path $root 'docengine\.venv\Scripts\python.exe'

Invoke-Check '.NET tests' $root { dotnet test ExpenseReport.slnx }
Invoke-Check 'DocEngine tests' (Join-Path $root 'docengine') { & $venvPython -m pytest -q }
Invoke-Check 'DocEngine lint' (Join-Path $root 'docengine') { & $venvPython -m ruff check . }
Invoke-Check 'Web typecheck' (Join-Path $root 'src\web') { npm run typecheck }
Invoke-Check 'Web lint' (Join-Path $root 'src\web') { npm run lint }

Write-Host ''
if ($failed.Count -gt 0) {
    Write-Host ('Failed: ' + ($failed -join ', ')) -ForegroundColor Red
    exit 1
}
Write-Host 'All checks passed.' -ForegroundColor Green