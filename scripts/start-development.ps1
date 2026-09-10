[CmdletBinding()]
param([switch]$SkipBuild)

$ErrorActionPreference = "Stop"
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path

Push-Location $projectRoot
try {
    docker compose up -d postgres
    if (-not $SkipBuild) {
        Push-Location (Join-Path $projectRoot "src\CognitiveLoad.ParticipantWeb\ClientApp")
        try { npm run build } finally { Pop-Location }
        dotnet build CognitiveLoad.sln
    }

    $services = @(
        @{ Name = "API"; Project = "src/CognitiveLoad.Api" },
        @{ Name = "Participant"; Project = "src/CognitiveLoad.ParticipantWeb" },
        @{ Name = "Admin"; Project = "src/CognitiveLoad.AdminWeb" }
    )
    foreach ($service in $services) {
        $command = "Set-Location -LiteralPath '$projectRoot'; `$Host.UI.RawUI.WindowTitle='CognitiveLoad $($service.Name)'; dotnet run --project '$($service.Project)' --launch-profile https --no-build"
        Start-Process powershell.exe -WorkingDirectory $projectRoot -ArgumentList "-NoExit", "-Command", $command
    }

    Write-Host "CognitiveLoad development services are starting." -ForegroundColor Green
    Write-Host "Admin:       https://localhost:7073"
    Write-Host "Participant: https://localhost:7016/join"
    Write-Host "API ready:   https://localhost:7234/health/ready"
    Start-Sleep -Seconds 3
    Start-Process "https://localhost:7073"
}
finally { Pop-Location }
