param(
    [Parameter(Mandatory = $true)][uri]$TargetUrl,
    [string]$ApiOrigin = 'https://localhost:7234',
    [string]$ParticipantOrigin = 'http://localhost:5297'
)
$ErrorActionPreference = 'Stop'
if ($TargetUrl.Scheme -ne 'https' -or $TargetUrl.UserInfo) { throw 'Use a safe HTTPS demo URL without credentials.' }
function Send-ExperimentRequest([string]$Path, [object]$Body) {
    Invoke-RestMethod -Method Post -Uri "$ApiOrigin$Path" -ContentType 'application/json' -Body ($Body | ConvertTo-Json -Depth 10)
}
$experiment = Send-ExperimentRequest '/api/admin/experiments' @{ title = "Raw telemetry manual verification $(Get-Date -Format 'yyyy-MM-dd HH:mm')"; description = 'Real browser + webcam verification; not a synthetic accuracy dataset.' }
$experiment = Send-ExperimentRequest "/api/admin/experiments/$($experiment.id)/interfaces" @{ name = 'HTTPS demo'; startUrl = $TargetUrl.AbsoluteUri; versionLabel = 'manual-verification-v1'; defaultPresentationOrder = 1 }
$interfaceId = $experiment.interfaces[0].id
$experiment = Send-ExperimentRequest "/api/admin/experiments/$($experiment.id)/interfaces/$interfaceId/tasks" @{ title = 'Mouse, click and scroll'; instructions = 'Start this task, open the demo, move the pointer, click a safe element and scroll while the webcam Agent is running. Return here and confirm completion.'; defaultPresentationOrder = 1; completionMode = 1 }
$null = Send-ExperimentRequest "/api/admin/experiments/$($experiment.id)/publish" @{}
$link = Send-ExperimentRequest "/api/admin/experiments/$($experiment.id)/access-links" @{ expiresAt = [DateTimeOffset]::UtcNow.AddHours(2).ToString('O') }
# This is the intentionally returned, shareable experiment bootstrap link, not an Agent credential.
[pscustomobject]@{ ExperimentId = $experiment.id; ParticipantLink = "$ParticipantOrigin/join#access=$($link.rawToken)" }
