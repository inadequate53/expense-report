<#
.SYNOPSIS
  Starts the application locally. The API starts and stops DocEngine itself.
.PARAMETER Web
  Also start the Vite dev server (hot reload) in a separate window.
.EXAMPLE
  scripts\dev.ps1          # UI and API on http://127.0.0.1:5080
  scripts\dev.ps1 -Web     # UI with hot reload on http://127.0.0.1:5173
#>
param(
    [switch]$Web
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$webDir = Join-Path $root 'src\web'
$venvPython = Join-Path $root 'docengine\.venv\Scripts\python.exe'

if (-not (Test-Path $venvPython)) {
    Write-Warning 'DocEngine virtualenv not found. Run scripts\setup.ps1 first.'
}

if ($Web) {
    Start-Process -FilePath 'cmd.exe' -ArgumentList '/k', 'npm run dev' -WorkingDirectory $webDir
    Write-Host 'UI (hot reload): http://127.0.0.1:5173' -ForegroundColor Green
}
elseif (-not (Test-Path (Join-Path $root 'src\ExpenseReport.Api\wwwroot\index.html'))) {
    Write-Warning 'Web UI is not built. Run: cd src\web; npm run build   (or use scripts\dev.ps1 -Web)'
}

Write-Host 'App: http://127.0.0.1:5080   (Ctrl+C to stop)' -ForegroundColor Green
dotnet run --project (Join-Path $root 'src\ExpenseReport.Api')
exit $LASTEXITCODE