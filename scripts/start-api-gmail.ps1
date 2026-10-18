[CmdletBinding()]
param(
    [string]$Email = 'yuliiashurekop@gmail.com',
    [switch]$ResetPassword
)

$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$project = Join-Path $projectRoot 'src\CognitiveLoad.Api\CognitiveLoad.Api.csproj'
$credentialDirectory = Join-Path $projectRoot '.local'
$credentialPath = Join-Path $credentialDirectory 'gmail-smtp.credential.xml'
$settings = @{
    Mail__Transport = 'Smtp'
    Mail__Host = 'smtp.gmail.com'
    Mail__Port = '587'
    Mail__Username = $Email
    Mail__From = $Email
}
$previous = @{}
$password = $null
$passwordPointer = [IntPtr]::Zero

try {
    Write-Host 'Building the API before asking for the password...'
    & dotnet build $project --no-restore --verbosity quiet
    if ($LASTEXITCODE -ne 0) { throw 'API build failed. Password has not been requested.' }

    Write-Host "Gmail sender: $Email"
    $credential = $null
    if ((Test-Path -LiteralPath $credentialPath) -and -not $ResetPassword) {
        try {
            $credential = Import-Clixml -LiteralPath $credentialPath
            if ($credential -isnot [System.Management.Automation.PSCredential]) {
                throw 'The saved file does not contain a credential.'
            }
        }
        catch {
            throw 'The saved Gmail password could not be read. Run this script with -ResetPassword to save it again.'
        }
        if ($credential.UserName -ne $Email) {
            $credential.Password.Dispose()
            $credential = $null
        }
    }
    if ($null -eq $credential) {
        Write-Host 'Enter the Google app password. It will be encrypted for this Windows user and saved in .local (ignored by Git).'
        $password = Read-Host 'Gmail app password' -AsSecureString
        if ($password.Length -eq 0) { throw 'The password is empty.' }
        $credential = [System.Management.Automation.PSCredential]::new($Email, $password)
        New-Item -ItemType Directory -Path $credentialDirectory -Force | Out-Null
        $credential | Export-Clixml -LiteralPath $credentialPath
        Write-Host 'Gmail password saved.'
    }
    else {
        $password = $credential.Password
        Write-Host 'Using the saved Gmail password.'
    }
    $passwordPointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($password)
    $settings['Mail__Password'] = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($passwordPointer).Replace(' ', '')
    if ([string]::IsNullOrWhiteSpace($settings['Mail__Password'])) { throw 'The password is empty.' }

    foreach ($key in $settings.Keys) {
        $previous[$key] = [Environment]::GetEnvironmentVariable($key, 'Process')
        [Environment]::SetEnvironmentVariable($key, $settings[$key], 'Process')
    }
    Write-Host 'Starting the API with Gmail SMTP. Press Ctrl+C to stop.'
    & dotnet run --project $project --launch-profile https --no-build
}
finally {
    foreach ($key in $previous.Keys) { [Environment]::SetEnvironmentVariable($key, $previous[$key], 'Process') }
    $settings.Remove('Mail__Password')
    if ($passwordPointer -ne [IntPtr]::Zero) { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($passwordPointer) }
    if ($null -ne $password) { $password.Dispose() }
    $credential = $null
}
