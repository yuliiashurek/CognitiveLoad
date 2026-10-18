# only the saved IDs, коди учасників для відбору не використовуємо
$ErrorActionPreference = 'Stop'
$analysisRoot = Join-Path $PSScriptRoot '../artifacts/analysis'
$saved = Get-Content (Join-Path $analysisRoot 'real-execution-allowlist.json') -Raw | ConvertFrom-Json
$ids = @($saved.executions | Where-Object assessed | ForEach-Object { "'$([Guid]$_.session_task_execution_id)'" })
if ($ids.Count -eq 0) { throw 'The real execution allowlist is empty.' }
$sql = @"
select coalesce(jsonb_agg(to_jsonb(m) || jsonb_build_object('participant',p.anonymous_code,'assessment',to_jsonb(a)) order by t.started_at),'[]'::jsonb)
from task_metric_results m
join session_task_executions t on t.id=m.session_task_execution_id
join session_interface_executions i on i.id=t.session_interface_execution_id
join sessions s on s.id=i.session_id
join participants p on p.id=s.participant_id
join post_task_workload_assessments a on a.session_task_execution_id=t.id
where t.id in ($($ids -join ','));
"@
$result = $sql | docker compose exec -T postgres psql -U cognitive_load -d cognitive_load -v ON_ERROR_STOP=1 -At
if ($LASTEXITCODE -ne 0) { throw 'Database export failed.' }
$rows = $result | ConvertFrom-Json
if (@($rows).Count -ne $ids.Count) { throw 'Some allowlisted executions are missing.' }
[System.IO.File]::WriteAllText((Join-Path $analysisRoot 'real-data-current.json'), ($result -join "`n"), [System.Text.UTF8Encoding]::new($false))
Write-Host "Exported $($ids.Count) allowlisted real executions."
