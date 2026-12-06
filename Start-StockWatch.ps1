param([switch]$Groww)
$ErrorActionPreference = 'Stop'
$previousToken = $env:Groww__AccessToken

Push-Location $PSScriptRoot
try {
    if (-not $env:ConnectionStrings__StockWatch) {
        docker compose up -d --wait db
        if ($LASTEXITCODE -ne 0) {
            throw 'Could not start PostgreSQL. Start Docker Desktop or set ConnectionStrings__StockWatch for an existing PostgreSQL server.'
        }
    }

    Push-Location frontend
    try {
        $installedLock = Get-Item node_modules/.package-lock.json -ErrorAction SilentlyContinue
        $projectLock = Get-Item package-lock.json
        if (!$installedLock -or $installedLock.LastWriteTimeUtc -lt $projectLock.LastWriteTimeUtc) {
            npm.cmd ci
            if ($LASTEXITCODE -ne 0) {
                throw 'Frontend dependency installation failed. If Vite is running, stop it before retrying.'
            }
        }
        npm.cmd run build
        if ($LASTEXITCODE -ne 0) { throw 'Frontend build failed.' }
    }
    finally {
        Pop-Location
    }

    if ($Groww) {
        $credential = Read-Host 'Groww access token' -AsSecureString
        if ($credential.Length -eq 0) { throw 'A Groww access token is required.' }
        $env:Groww__AccessToken = [Net.NetworkCredential]::new('', $credential).Password
    }
    dotnet run --project backend/StockWatch.Api --launch-profile http
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
finally {
    $env:Groww__AccessToken = $previousToken
    Pop-Location
}
