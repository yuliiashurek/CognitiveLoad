using System.Text.Json;
using Npgsql;

var root = Path.GetFullPath(args[0]);
var sessionId = Guid.Parse("704020db-9bc4-4e2b-af57-9de2f7a19c5f");
var experimentId = Guid.Parse("f1d56a4e-c503-4864-880a-e7e4a7f9f46b");
using var settings = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "src/CognitiveLoad.Api/appsettings.json")));
await using var connection = new NpgsqlConnection(settings.RootElement.GetProperty("ConnectionStrings").GetProperty("CognitiveLoadDatabase").GetString());
await connection.OpenAsync();
await using var transaction = await connection.BeginTransactionAsync();
async Task<int> Execute(string sql)
{
    await using var cmd = new NpgsqlCommand(sql, connection, transaction);
    cmd.Parameters.AddWithValue("session",sessionId); cmd.Parameters.AddWithValue("experiment",experimentId);
    return await cmd.ExecuteNonQueryAsync();
}
async Task<string> Scalar(string sql)
{
    await using var cmd = new NpgsqlCommand(sql, connection, transaction);
    cmd.Parameters.AddWithValue("session",sessionId); cmd.Parameters.AddWithValue("experiment",experimentId);
    return Convert.ToString(await cmd.ExecuteScalarAsync())!;
}
await Execute("SET LOCAL lock_timeout='5s'; SET LOCAL statement_timeout='30s';");
var eligible = await Scalar("SELECT count(*) FROM sessions s JOIN experiment_access_links l ON l.id=s.experiment_access_link_id WHERE s.id=@session AND l.experiment_id=@experiment AND NOT s.is_verification AND s.status=1 AND (s.started_at AT TIME ZONE 'Europe/Kyiv')::date=DATE '2026-11-18'");
if(eligible!="1") throw new InvalidOperationException("Target is not today's unfinished participant session; nothing deleted.");
var latest = await Scalar("SELECT s.id::text FROM sessions s JOIN experiment_access_links l ON l.id=s.experiment_access_link_id WHERE l.experiment_id=@experiment AND NOT s.is_verification ORDER BY s.started_at DESC LIMIT 1");
if(latest != sessionId.ToString()) throw new InvalidOperationException("A newer session exists; nothing deleted.");
await Execute("SELECT id FROM sessions WHERE id=@session FOR UPDATE");
await Execute("CREATE TEMP TABLE delete_tasks ON COMMIT DROP AS SELECT t.id FROM session_task_executions t JOIN session_interface_executions i ON i.id=t.session_interface_execution_id WHERE i.session_id=@session; CREATE TEMP TABLE delete_streams ON COMMIT DROP AS SELECT id FROM telemetry_streams WHERE session_id=@session; CREATE TEMP TABLE delete_participant ON COMMIT DROP AS SELECT participant_id AS id FROM sessions WHERE id=@session;");
if(await Scalar("SELECT count(*) FROM workload_model_versions v WHERE EXISTS(SELECT 1 FROM delete_tasks t WHERE v.\"SeenExecutionIdsJson\"::jsonb @> jsonb_build_array(t.id::text))") != "0")
    throw new InvalidOperationException("This session was already used in a training attempt; nothing deleted.");
var metricIds = "SELECT id FROM task_metric_results WHERE session_task_execution_id IN (SELECT id FROM delete_tasks)";
var targets = new (string Table,string Where)[]
{
    ("task_inactivity_intervals",$"task_metric_result_id IN ({metricIds})"),
    ("task_focus_intervals",$"task_metric_result_id IN ({metricIds})"),
    ("gaze_dwell_intervals",$"task_metric_result_id IN ({metricIds})"),
    ("browser_telemetry_events","telemetry_stream_id IN (SELECT id FROM delete_streams) OR session_task_execution_id IN (SELECT id FROM delete_tasks)"),
    ("gaze_samples","telemetry_stream_id IN (SELECT id FROM delete_streams) OR session_task_execution_id IN (SELECT id FROM delete_tasks)"),
    ("dom_feature_snapshots","telemetry_stream_id IN (SELECT id FROM delete_streams)"),
    ("clock_probe_observations","telemetry_stream_id IN (SELECT id FROM delete_streams)"),
    ("telemetry_producer_credentials","telemetry_stream_id IN (SELECT id FROM delete_streams)"),
    ("telemetry_clock_epochs","telemetry_stream_id IN (SELECT id FROM delete_streams)"),
    ("telemetry_streams","id IN (SELECT id FROM delete_streams)"),
    ("calibration_runs","session_id=@session"),
    ("session_access_credentials","session_id=@session"),
    ("post_task_workload_assessments","session_task_execution_id IN (SELECT id FROM delete_tasks)"),
    ("session_task_step_results","session_task_execution_id IN (SELECT id FROM delete_tasks)"),
    ("workload_predictions","\"SessionTaskExecutionId\" IN (SELECT id FROM delete_tasks)"),
    ("task_metric_results","session_task_execution_id IN (SELECT id FROM delete_tasks)"),
    ("session_task_executions","id IN (SELECT id FROM delete_tasks)"),
    ("session_interface_executions","session_id=@session"),
    ("sessions","id=@session"),
    ("participants","id IN (SELECT id FROM delete_participant) AND NOT EXISTS(SELECT 1 FROM sessions WHERE participant_id=participants.id)")
};
var protectedBefore = await Scalar("SELECT jsonb_build_object('other_sessions', (SELECT jsonb_agg(id ORDER BY id) FROM sessions WHERE id<>@session),'references',(SELECT jsonb_agg(to_jsonb(r) ORDER BY r.id) FROM reference_executions r))::text");
var backup = new Dictionary<string,JsonElement>();
foreach(var (table,where) in targets)
{
    var data=await Scalar($"SELECT coalesce(jsonb_agg(to_jsonb(t)),'[]'::jsonb)::text FROM {table} t WHERE {where.Replace("participants.","t.")}");
    using var doc=JsonDocument.Parse(data); backup[table]=doc.RootElement.Clone();
}
var backupFolder = Path.Combine(root,".artifacts","session-deletion");
Directory.CreateDirectory(backupFolder);
await File.WriteAllTextAsync(Path.Combine(backupFolder,sessionId+"-before.json"),JsonSerializer.Serialize(backup));
foreach(var (table,where) in targets)
{
    var count=await Execute($"DELETE FROM {table} WHERE {where}");
    if(count>0) Console.WriteLine($"{table}: {count}");
}
var protectedAfter = await Scalar("SELECT jsonb_build_object('other_sessions', (SELECT jsonb_agg(id ORDER BY id) FROM sessions WHERE id<>@session),'references',(SELECT jsonb_agg(to_jsonb(r) ORDER BY r.id) FROM reference_executions r))::text");
if(protectedBefore != protectedAfter) throw new InvalidOperationException("Unexpected change outside target session; rolling back.");
if(await Scalar("SELECT count(*) FROM sessions WHERE id=@session")!="0") throw new InvalidOperationException("Session still exists; rolling back.");
await transaction.CommitAsync();
Console.WriteLine("Deleted only requested session; prior sessions and reference recordings unchanged.");

