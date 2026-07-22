param(
    [string]$WslDistro = "Ubuntu",
    [int]$DatabasePort = 55432
)

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$drive = $repoRoot.Substring(0, 1).ToLowerInvariant()
$rest = $repoRoot.Substring(2).Replace("\", "/")
$wslRepo = "/mnt/$drive$rest"
$composeCommand = "cd '$wslRepo' && POSTGRES_PORT=$DatabasePort docker compose -p order-service-tests"

try {
    wsl -d $WslDistro -- sh -lc "$composeCommand up -d --wait db"
    $env:ORDERSERVICE_TEST_CONNECTION_STRING = "Host=localhost;Port=$DatabasePort;Database=orderservice_test;Username=orderservice;Password=orderservice"
    dotnet test (Join-Path $repoRoot "OrderService.slnx")
    if ($LASTEXITCODE -ne 0) { throw "dotnet test failed with exit code $LASTEXITCODE" }
}
finally {
    Remove-Item Env:ORDERSERVICE_TEST_CONNECTION_STRING -ErrorAction SilentlyContinue
    wsl -d $WslDistro -- sh -lc "$composeCommand down -v"
}
