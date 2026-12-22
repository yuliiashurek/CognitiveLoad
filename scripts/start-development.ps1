[CmdletBinding()]
param([switch]$SkipBuild)

$ErrorActionPreference = "Stop"
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$previousGatewayKey = $env:Gateway__Key
$previousWebGatewayKey = $env:Api__GatewayKey

Push-Location $projectRoot
try {
    docker compose up -d postgres
    if ($LASTEXITCODE -ne 0) { throw 'PostgreSQL startup failed.' }
    if (-not $SkipBuild) {
        Push-Location (Join-Path $projectRoot "src\CognitiveLoad.ParticipantWeb\ClientApp")
        try { npm run build; if ($LASTEXITCODE -ne 0) { throw 'Participant client build failed.' } } finally { Pop-Location }
        Push-Location (Join-Path $projectRoot 'browser-extension')
        try { npm run build; if ($LASTEXITCODE -ne 0) { throw 'Browser extension build failed.' } } finally { Pop-Location }
        $solution = if (Test-Path -LiteralPath 'CognitiveLoad.sln') { 'CognitiveLoad.sln' } else { 'CognitiveLoad.App.slnx' }
        dotnet build $solution
        if ($LASTEXITCODE -ne 0) { throw 'Solution build failed.' }
    }

    $services = @(
        @{ Name = "API"; Project = "src/CognitiveLoad.Api" },
        @{ Name = "Participant"; Project = "src/CognitiveLoad.ParticipantWeb" },
        @{ Name = "Admin"; Project = "src/CognitiveLoad.AdminWeb" }
    )
    # A local server-only credential ensures direct browser requests to the API fail.
    if ([string]::IsNullOrWhiteSpace($env:Gateway__Key)) {
        $env:Gateway__Key = [Guid]::NewGuid().ToString('N') + [Guid]::NewGuid().ToString('N')
    }
    $env:Api__GatewayKey = $env:Gateway__Key
    $logDirectory = Join-Path $projectRoot 'artifacts\development'
    New-Item -ItemType Directory -Force -Path $logDirectory | Out-Null
    foreach ($service in $services) {
        Start-Process dotnet -WindowStyle Hidden -WorkingDirectory $projectRoot `
            -ArgumentList @('run', '--project', $service.Project, '--launch-profile', 'https', '--no-build') `
            -RedirectStandardOutput (Join-Path $logDirectory "$($service.Name).log") `
            -RedirectStandardError (Join-Path $logDirectory "$($service.Name).error.log")
    }

    Write-Host "CognitiveLoad development services are starting." -ForegroundColor Green
    Write-Host "Admin:       https://localhost:7073"
    Write-Host "Participant: https://localhost:7016/join"
    Write-Host "API ready:   https://localhost:7234/health/ready"
    Write-Host "Logs:        $logDirectory"
    Start-Sleep -Seconds 3
    Start-Process "https://localhost:7073"
}
finally {
    $env:Gateway__Key = $previousGatewayKey
    $env:Api__GatewayKey = $previousWebGatewayKey
    Pop-Location
}
