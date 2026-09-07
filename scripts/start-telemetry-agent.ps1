param(
    [ValidateRange(640, 16000)][int]$ScreenWidth = 1536,
    [ValidateRange(480, 16000)][int]$ScreenHeight = 864,
    [int]$ScreenX = 0,
    [int]$ScreenY = 0,
    [ValidateRange(0, 20)][int]$CameraIndex = 0
)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
Push-Location $projectRoot
try {
    Write-Host 'Temporary telemetry bootstrap: paste the scoped bundle ONLY into the hidden prompt below.'
    Write-Host "Calibration canvas: ${ScreenWidth}x${ScreenHeight}, origin ($ScreenX,$ScreenY). Check this matches your monitor."
    dotnet run --project src/CognitiveLoad.TrackingAgent --no-build -- `
        --TrackingAgent:TelemetryEnabled=true `
        "--TrackingAgent:CalibrationScreenWidth=$ScreenWidth" `
        "--TrackingAgent:CalibrationScreenHeight=$ScreenHeight" `
        "--TrackingAgent:CalibrationScreenX=$ScreenX" `
        "--TrackingAgent:CalibrationScreenY=$ScreenY" `
        "--TrackingAgent:CameraIndex=$CameraIndex"
    if ($LASTEXITCODE -ne 0) { throw 'Tracking Agent stopped with an error. Numeric outbox is preserved.' }
} finally { Pop-Location }
