param([switch]$ValidateOnly)

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[System.Windows.Forms.Application]::EnableVisualStyles()
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$logDirectory = Join-Path $projectRoot 'artifacts\development'
New-Item -ItemType Directory -Force -Path $logDirectory | Out-Null
$workerShell = (Get-Command pwsh.exe -ErrorAction SilentlyContinue).Source
if (-not $workerShell) {
    $bundledShell = Join-Path $env:USERPROFILE '.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
    $workerShell = if (Test-Path -LiteralPath $bundledShell) { $bundledShell } else { 'powershell.exe' }
}
$form = New-Object System.Windows.Forms.Form
$form.Text = 'CognitiveLoad'
$form.ClientSize = New-Object System.Drawing.Size(550, 325)
$form.StartPosition = 'CenterScreen'
$form.FormBorderStyle = 'FixedDialog'
$form.MaximizeBox = $false
$form.Font = New-Object System.Drawing.Font('Segoe UI', 10)

$heading = New-Object System.Windows.Forms.Label
$heading.Text = 'Керування CognitiveLoad'
$heading.Font = New-Object System.Drawing.Font('Segoe UI', 15, [System.Drawing.FontStyle]::Bold)
$heading.SetBounds(22, 18, 505, 35)
$form.Controls.Add($heading)
$status = New-Object System.Windows.Forms.Label
$status.Text = 'Готово до запуску.'
$status.SetBounds(22, 62, 505, 45)
$form.Controls.Add($status)

function Add-Button([string]$text, [int]$x, [int]$y, [int]$width) {
    $button = New-Object System.Windows.Forms.Button
    $button.Text = $text
    $button.SetBounds($x, $y, $width, 38)
    $form.Controls.Add($button)
    return $button
}
$start = Add-Button 'Запустити' 22 113 245
$stop = Add-Button 'Зупинити' 282 113 245
$rebuild = New-Object System.Windows.Forms.CheckBox
$rebuild.Text = 'Перезібрати після змін у коді (довше)'
$rebuild.SetBounds(22, 160, 505, 28)
$form.Controls.Add($rebuild)
$admin = Add-Button 'Адміністратор' 22 199 245
$participant = Add-Button 'Учасник' 282 199 245
$logs = Add-Button 'Відкрити журнали' 22 249 190
$hint = New-Object System.Windows.Forms.Label
$hint.Text = 'Закриття цього вікна не зупиняє систему.'
$hint.SetBounds(225, 252, 302, 50)
$form.Controls.Add($hint)

$script:operation = $null
$script:operationName = ''
function Start-Operation([string]$action) {
    $script:operationName = $action
    $start.Enabled = $false
    $stop.Enabled = $false
    $rebuild.Enabled = $false
    $status.Text = if ($action -eq 'Start') { 'Запуск… Зачекайте, перший запуск може тривати кілька хвилин.' } else { 'Зупинка… Дані залишаться збереженими.' }
    $script:outputLog = Join-Path $logDirectory 'launcher.log'
    $script:errorLog = Join-Path $logDirectory 'launcher.error.log'
    $worker = Join-Path $PSScriptRoot 'manage-development.ps1'
    $arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$worker`" -Action $action"
    if ($action -eq 'Start' -and $rebuild.Checked) { $arguments += ' -Rebuild' }
    try {
        $script:operation = Start-Process -FilePath $workerShell -ArgumentList $arguments -WindowStyle Hidden -WorkingDirectory $projectRoot -RedirectStandardOutput $script:outputLog -RedirectStandardError $script:errorLog -PassThru
        $timer.Start()
    }
    catch {
        $status.Text = 'Не вдалося виконати дію: ' + $_.Exception.Message
        $start.Enabled = $true; $stop.Enabled = $true; $rebuild.Enabled = $true
    }
}
$timer = New-Object System.Windows.Forms.Timer
$timer.Interval = 600
$timer.Add_Tick({
    if ($script:operation -and $script:operation.HasExited) {
        $timer.Stop()
        $start.Enabled = $true; $stop.Enabled = $true; $rebuild.Enabled = $true
        if ($script:operation.ExitCode -eq 0) {
            $status.Text = if ($script:operationName -eq 'Start') { 'Працює. Відкрийте інтерфейс адміністратора або учасника.' } else { 'Усе зупинено. Дані збережені.' }
        }
        else {
            $status.Text = 'Дію не завершено. Відкрийте журнали для пояснення.'
            $details = Get-Content -LiteralPath $script:errorLog -Raw -ErrorAction SilentlyContinue
            [System.Windows.Forms.MessageBox]::Show($details, 'CognitiveLoad — помилка', 'OK', 'Error') | Out-Null
        }
        $script:operation.Dispose()
        $script:operation = $null
    }
})
$start.Add_Click({ Start-Operation 'Start' })
$stop.Add_Click({ Start-Operation 'Stop' })
$admin.Add_Click({ Start-Process 'https://localhost:7073' })
$participant.Add_Click({ Start-Process 'https://localhost:7016/join' })
$logs.Add_Click({ Start-Process explorer.exe -ArgumentList "`"$logDirectory`"" })
$form.Add_FormClosing({
    if ($script:operation -and -not $script:operation.HasExited) {
        $_.Cancel = $true
        [System.Windows.Forms.MessageBox]::Show('Зачекайте завершення поточної дії.', 'CognitiveLoad') | Out-Null
    }
})
if ($ValidateOnly) {
    if ($form.Controls.Count -ne 9) { throw 'Unexpected launcher control count.' }
    if (-not (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'manage-development.ps1'))) { throw 'Missing worker script.' }
    Write-Output 'Launcher initialized successfully; no services were started.'
}
else {
    [System.Windows.Forms.Application]::Run($form)
}
$timer.Dispose()
$form.Dispose()

