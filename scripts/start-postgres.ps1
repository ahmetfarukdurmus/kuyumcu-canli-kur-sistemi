$ErrorActionPreference = "Stop"

$pgBin = "C:\Program Files\PostgreSQL\16\bin"
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$pgData = Join-Path $root ".pgdata"
$pgLog = Join-Path $root ".pgdata.log"

if (-not (Test-Path (Join-Path $pgBin "pg_ctl.exe"))) {
    throw "PostgreSQL 16 bulunamadi: $pgBin"
}

& (Join-Path $pgBin "pg_isready.exe") -h localhost -p 5432 | Out-Null
if ($LASTEXITCODE -eq 0) {
    Write-Host "PostgreSQL zaten localhost:5432 uzerinde calisiyor." -ForegroundColor Green
} else {
    if (-not (Test-Path (Join-Path $pgData "PG_VERSION"))) {
        Write-Host "PostgreSQL 16 veri dizini olusturuluyor: $pgData" -ForegroundColor Yellow
        $pwFile = Join-Path $root ".pg_init_pw.tmp"
        [System.IO.File]::WriteAllText($pwFile, "postgres", (New-Object System.Text.UTF8Encoding($false)))
        try {
            & (Join-Path $pgBin "initdb.exe") -D $pgData -U postgres --pwfile="$pwFile" -E UTF8 --locale=C --auth=scram-sha-256
            if ($LASTEXITCODE -ne 0) {
                throw "initdb basarisiz oldu (kod: $LASTEXITCODE)"
            }
        } finally {
            if (Test-Path $pwFile) { Remove-Item $pwFile -Force }
        }
    }

    Write-Host "PostgreSQL 16 baslatiliyor (localhost:5432)..." -ForegroundColor Yellow
    & (Join-Path $pgBin "pg_ctl.exe") -D $pgData -l $pgLog -o "-p 5432" start
    if ($LASTEXITCODE -ne 0) {
        throw "pg_ctl start basarisiz oldu (kod: $LASTEXITCODE)"
    }
}

# Verify connection and ensure database kuyumcu_kur_db exists
$env:PGPASSWORD = "postgres"
$dbExists = & (Join-Path $pgBin "psql.exe") -h localhost -p 5432 -U postgres -tAc "SELECT 1 FROM pg_database WHERE datname='kuyumcu_kur_db'"
if ($dbExists -ne "1") {
    Write-Host "Veritabani 'kuyumcu_kur_db' olusturuluyor..." -ForegroundColor Yellow
    & (Join-Path $pgBin "createdb.exe") -h localhost -p 5432 -U postgres kuyumcu_kur_db
    if ($LASTEXITCODE -ne 0) {
        throw "createdb basarisiz oldu (kod: $LASTEXITCODE)"
    }
}

& (Join-Path $pgBin "psql.exe") -h localhost -p 5432 -U postgres -d kuyumcu_kur_db -c "SELECT version(), current_database();"
Write-Host "PostgreSQL 16 hazir ve kuyumcu_kur_db baglantisi dogrulandi." -ForegroundColor Green
