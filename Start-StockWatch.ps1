$ErrorActionPreference = 'Stop'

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
        npm.cmd ci
        if ($LASTEXITCODE -ne 0) { throw 'Frontend dependency installation failed.' }
        npm.cmd run build
        if ($LASTEXITCODE -ne 0) { throw 'Frontend build failed.' }
    }
    finally {
        Pop-Location
    }

    dotnet run --project backend/StockWatch.Api --launch-profile http
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
finally {
    Pop-Location
}
