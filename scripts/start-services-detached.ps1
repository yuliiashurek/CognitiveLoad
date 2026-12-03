[CmdletBinding()]
param([switch]$Worker)

$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $Worker) {
    # WMI owns the launcher so the services outlive the terminal or automation session.
    $shellPath = (Get-Process -Id $PID).Path
    $command = '"' + $shellPath + '" -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File "' + $PSCommandPath + '" -Worker'
    $result = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = $command }
    if ($result.ReturnValue -ne 0) { throw "Could not start services: $($result.ReturnValue)" }
    Write-Output "Independent launcher PID $($result.ProcessId)"
    exit
}

$env:ASPNETCORE_ENVIRONMENT = 'Development'
$logDirectory = Join-Path $projectRoot 'artifacts\development'
New-Item -ItemType Directory -Force -Path $logDirectory | Out-Null
foreach ($service in @(
    @{ Name = 'Api'; Urls = 'https://localhost:7234;http://localhost:5258' },
    @{ Name = 'AdminWeb'; Urls = 'https://localhost:7073' },
    @{ Name = 'ParticipantWeb'; Urls = 'https://localhost:7016' }
)) {
    $name = $service.Name
    $serviceDirectory = Join-Path $projectRoot ('src\CognitiveLoad.' + $name)
    $executable = Join-Path $serviceDirectory ('bin\Debug\net10.0\CognitiveLoad.' + $name + '.exe')
    if (Get-Process -Name ('CognitiveLoad.' + $name) -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -eq $executable }) { continue }
    Start-Process -FilePath $executable -WindowStyle Hidden -WorkingDirectory $serviceDirectory `
        -ArgumentList @('--urls', $service.Urls) `
        -RedirectStandardOutput (Join-Path $logDirectory ($name + '-restart.log')) `
        -RedirectStandardError (Join-Path $logDirectory ($name + '-restart.error.log'))
}
