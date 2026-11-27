# =============================================================================
# BankHack AI Agent (152-FZ) - Local Windows Startup (.NET 9)
# =============================================================================

$ErrorActionPreference = 'Stop'
$RepoRoot = $PSScriptRoot
Set-Location $RepoRoot

$envFile = Join-Path $RepoRoot ".env"
if (Test-Path $envFile) {
    Get-Content $envFile | ForEach-Object {
        $line = $_.Trim()
        if (-not $line -or $line.StartsWith('#')) { return }
        $idx = $line.IndexOf('=')
        if ($idx -gt 0) {
            $k = $line.Substring(0, $idx).Trim()
            $v = $line.Substring($idx + 1).Trim().Trim('"').Trim("'")
            [Environment]::SetEnvironmentVariable($k, $v, 'Process')
        }
    }
    Write-Host "[ENV] Loaded variables from .env" -ForegroundColor Gray
}

Write-Host "`nBuilding TeaMate.slnx..." -ForegroundColor Cyan
dotnet build TeaMate.slnx -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) {
    Write-Error "Build failed. Fix compilation errors before starting."
    exit 1
}

Write-Host "Starting BankHack AI Gateway on http://localhost:8088 ..." -ForegroundColor Yellow
Start-Process -FilePath "dotnet" `
    -ArgumentList "run --project src/TeaMate.AiGateway.Api -c Release --no-build --urls http://localhost:8088" `
    -WorkingDirectory $RepoRoot `
    -WindowStyle Hidden

Start-Sleep -Seconds 3
try {
    $res = Invoke-RestMethod -Uri "http://localhost:8088/health" -TimeoutSec 3 -ErrorAction Stop
    Write-Host "  [OK] BankHack AI Gateway (:8088) -> ONLINE ($($res.status), $($res.compliance))" -ForegroundColor Green
} catch {
    Write-Host "  [WAIT] BankHack AI Gateway (:8088) -> Starting up..." -ForegroundColor Yellow
}
