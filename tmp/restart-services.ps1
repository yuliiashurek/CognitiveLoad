$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$logDirectory = Join-Path $projectRoot 'artifacts\development'
foreach ($service in @(
    @{ Name = 'Api'; Urls = 'https://localhost:7234;http://localhost:5258' },
    @{ Name = 'AdminWeb'; Urls = 'https://localhost:7073' },
    @{ Name = 'ParticipantWeb'; Urls = 'https://localhost:7016' }
)) {
    $name = $service.Name
    $serviceDirectory = Join-Path $projectRoot ('src\CognitiveLoad.' + $name)
    $executable = Join-Path $serviceDirectory ('bin\Debug\net10.0\CognitiveLoad.' + $name + '.exe')
    $process = Start-Process -FilePath $executable -WindowStyle Hidden -WorkingDirectory $serviceDirectory `
        -ArgumentList @('--urls', $service.Urls) `
        -RedirectStandardOutput (Join-Path $logDirectory ($name + '-restart.log')) `
        -RedirectStandardError (Join-Path $logDirectory ($name + '-restart.error.log')) -PassThru
    Write-Output ($name + ' PID ' + $process.Id)
}
