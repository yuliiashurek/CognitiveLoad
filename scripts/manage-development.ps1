[CmdletBinding()]
param([Parameter(Mandatory = $true)][ValidateSet('Start', 'Stop')][string]$Action, [switch]$Rebuild)
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Set-Location $projectRoot

function Get-ProjectServices {
    Get-CimInstance Win32_Process | Where-Object {
        $_.Name -in @('CognitiveLoad.Api.exe', 'CognitiveLoad.AdminWeb.exe', 'CognitiveLoad.ParticipantWeb.exe') -and
        $_.ExecutablePath -like "$projectRoot\src\*"
    }
}

if ($Action -eq 'Stop') {
    Get-ProjectServices | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
    docker compose stop postgres
    if ($LASTEXITCODE -ne 0) { throw 'Не вдалося зупинити базу даних. Перевірте Docker Desktop.' }
    Write-Output 'CognitiveLoad зупинено. Дані збережені.'
    exit 0
}

$running = @(Get-ProjectServices)
if ($running.Count -gt 0) {
    throw 'Компоненти вже працюють. Натисніть «Зупинити» перед повторним запуском.'
}
foreach ($tool in @('docker', 'dotnet', 'npm')) {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { throw "Не знайдено $tool. Перевірте встановлені залежності." }
}
$dockerDesktop = Join-Path $env:ProgramFiles 'Docker\Docker\Docker Desktop.exe'
if (-not (Get-Process -Name 'Docker Desktop' -ErrorAction SilentlyContinue) -and (Test-Path -LiteralPath $dockerDesktop)) {
    Start-Process -FilePath $dockerDesktop -WindowStyle Hidden
}
$ready = $false
for ($attempt = 0; $attempt -lt 45; $attempt++) {
    # Suppress Docker's startup diagnostics until its engine is ready.
    $previousPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    docker info --format '{{.ServerVersion}}' *> $null
    $dockerExit = $LASTEXITCODE
    $ErrorActionPreference = $previousPreference
    if ($dockerExit -eq 0) { $ready = $true; break }
    Start-Sleep -Seconds 2
}
if (-not $ready) { throw 'Docker не готовий. Відкрийте Docker Desktop, дочекайтеся запуску рушія та повторіть.' }

$missingBuild = @('Api', 'AdminWeb', 'ParticipantWeb') | Where-Object {
    -not (Test-Path -LiteralPath (Join-Path $projectRoot "src\CognitiveLoad.$_\bin\Debug\net10.0\CognitiveLoad.$_.dll"))
}
& (Join-Path $PSScriptRoot 'start-development.ps1') -SkipBuild:(-not ($Rebuild -or $missingBuild.Count -gt 0))

$servicesReady = $false
for ($attempt = 0; $attempt -lt 30; $attempt++) {
    $portsReady = 0
    foreach ($port in @(7234, 7073, 7016)) {
        $client = New-Object System.Net.Sockets.TcpClient
        try { if ($client.ConnectAsync('localhost', $port).Wait(500) -and $client.Connected) { $portsReady++ } }
        catch { }
        finally { $client.Dispose() }
    }
    if ($portsReady -eq 3) { $servicesReady = $true; break }
    Start-Sleep -Seconds 1
}
if (-not $servicesReady) { throw 'Не всі компоненти запустилися. Відкрийте журнали; перед наступною спробою натисніть «Зупинити».' }
Write-Output 'CognitiveLoad запущено. Інтерфейси доступні у браузері.'
