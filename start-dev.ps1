# Tek komutla PostgreSQL 16 + Backend (.NET 8) + Frontend (React Vite) baslatici
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

# Refresh PATH from Machine and User environment variables
$machinePath = [Environment]::GetEnvironmentVariable("PATH", "Machine")
$userPath = [Environment]::GetEnvironmentVariable("PATH", "User")
$env:PATH = "$machinePath;$userPath"

$dotnetExe = if (Test-Path "C:\Program Files\dotnet\dotnet.exe") { "C:\Program Files\dotnet\dotnet.exe" } else { "dotnet" }
$npmCmd = if (Test-Path "C:\Program Files\nodejs\npm.cmd") { "C:\Program Files\nodejs\npm.cmd" } else { "npm.cmd" }

Write-Host "=== AltinKur Canli Kur Takip Sistemi Baslatiliyor ===" -ForegroundColor Cyan

# 1. PostgreSQL
$pgScript = Join-Path $root "scripts\start-postgres.ps1"
if (Test-Path "C:\Program Files\PostgreSQL\16\bin\pg_ctl.exe") {
    Write-Host "[1/3] Yerel PostgreSQL 16 kontrol ediliyor / baslatiliyor..." -ForegroundColor Yellow
    & powershell -ExecutionPolicy Bypass -File $pgScript
} elseif (Get-Command docker -ErrorAction SilentlyContinue) {
    Write-Host "[1/3] PostgreSQL Docker konteyneri baslatiliyor..." -ForegroundColor Yellow
    Push-Location $root
    docker compose up -d
    Pop-Location
} else {
    Write-Host "[1/3] Yerel PostgreSQL servisinizin localhost:5432 uzerinde calistigindan emin olun." -ForegroundColor DarkYellow
}

# 2. Frontend dependencies
$frontendPath = Join-Path $root "frontend"
if (-not (Test-Path (Join-Path $frontendPath "node_modules"))) {
    Write-Host "[2/3] Frontend bagimliliklari kuruluyor (npm install)..." -ForegroundColor Yellow
    Push-Location $frontendPath
    & $npmCmd install
    Pop-Location
} else {
    Write-Host "[2/3] Frontend bagimliliklari hazir." -ForegroundColor Green
}

# 3. Launch Backend and Frontend
Write-Host "[3/3] Backend (http://localhost:5050) ve Frontend (http://localhost:5173) baslatiliyor..." -ForegroundColor Green

$backendPath = Join-Path $root "backend"
Start-Process powershell -ArgumentList "-NoExit", "-ExecutionPolicy", "Bypass", "-Command", "`$env:PATH = [Environment]::GetEnvironmentVariable('PATH','Machine') + ';' + [Environment]::GetEnvironmentVariable('PATH','User'); Set-Location '$backendPath'; & '$dotnetExe' run --launch-profile http"
Start-Process powershell -ArgumentList "-NoExit", "-ExecutionPolicy", "Bypass", "-Command", "`$env:PATH = [Environment]::GetEnvironmentVariable('PATH','Machine') + ';' + [Environment]::GetEnvironmentVariable('PATH','User'); Set-Location '$frontendPath'; & '$npmCmd' run dev"

Write-Host "Hazir! Arayuz: http://localhost:5173 | API & Swagger: http://localhost:5050/swagger" -ForegroundColor Green
