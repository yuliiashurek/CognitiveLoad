using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using System.Text;
using Npgsql;
using NpgsqlTypes;

const string experiment = "7fb48411-798e-4656-b6a0-985aad073712";
const string keptSession = "7a2bdb14-da11-4b17-9261-eadafa90dc96";
const string keptReference = "e6a28993-faab-4a92-9c63-5f0129f1c3eb";
var apply = args.Contains("--apply");
using var config = JsonDocument.Parse(File.ReadAllText("src/CognitiveLoad.Api/appsettings.json"));
await using var connection = new NpgsqlConnection(config.RootElement.GetProperty("ConnectionStrings").GetProperty("CognitiveLoadDatabase").GetString());
await connection.OpenAsync();
async Task<List<JsonObject>> Read(string sql, Guid? id = null)
{
	await using var cmd = new NpgsqlCommand(sql, connection);
	if (id.HasValue)
	{
		cmd.Parameters.AddWithValue("id", id.Value);
	}
	await using var reader = await cmd.ExecuteReaderAsync();
	var result = new List<JsonObject>();
	while (await reader.ReadAsync())
		result.Add(JsonNode.Parse(reader.GetString(0))!.AsObject());
	return result;
}
DateTimeOffset Time(JsonObject row, string key) => DateTimeOffset.Parse(row[key]!.GetValue<string>());
var sessions = await Read(
	"select to_jsonb(s)||jsonb_build_object('code',p.anonymous_code) from sessions s join participants p on p.id=s.participant_id");
var oldManifest = JsonNode.Parse(await File.ReadAllTextAsync("artifacts/passages/manifest.json"))!;
var ageManifest = JsonNode.Parse(await File.ReadAllTextAsync("artifacts/passages/age-scenarios-manifest.json"))!;
var groups = new Dictionary<int, List<string>>
{
	[25] = oldManifest["sessions"]!.AsArray().Select(s => s!["sessionId"]!.GetValue<string>()).ToList(),
	[15] = ageManifest["sessions"]!.AsArray().Where(s => s!["age"]!.GetValue<int>() == 15).Select(
		s => s!["sessionId"]!.GetValue<string>()).ToList(),
	[35] = ageManifest["sessions"]!.AsArray().Where(s => s!["age"]!.GetValue<int>() == 35).Select(
		s => s!["sessionId"]!.GetValue<string>()).ToList()
};
var in_registry = groups.Values.SelectMany(x => x).ToHashSet();
if (in_registry.Count != 43)
{
	throw new Exception("Unexpected scenario scope.");
}
var occupied = sessions.Where(s => !in_registry.Contains(s["id"]!.GetValue<string>()) && s["finished_at"] is not null)
	.Select(s => (Start: Time(s, "started_at"), End: Time(s, "finished_at"))).ToList();
var batches = new[]{(15,"2026-09-11T18:04:00+03:00",4),(15,"2026-09-12T11:13:00+03:00",3),(15,"2026-09-13T18:08:00+03:00",3),
	(35,"2026-09-18T18:17:00+03:00",4),(35,"2026-09-19T11:06:00+03:00",3),(35,"2026-09-20T18:12:00+03:00",3),
	(25,"2026-09-25T18:11:00+03:00",4),(25,"2026-09-26T11:08:00+03:00",4),(25,"2026-09-27T18:14:00+03:00",4),
	(25,"2026-10-02T18:06:00+03:00",4),(25,"2026-10-03T11:17:00+03:00",4),(25,"2026-10-04T18:09:00+03:00",3)};
var positions = new Dictionary<int, int> { { 15, 0 }, { 25, 0 }, { 35, 0 } };
var plan = new JsonArray();
var rng = new Random(20261018);
foreach (var (age, start, count) in batches)
{
	var cursor = DateTimeOffset.Parse(start);
	for (int n = 0; n < count; n++)
	{
		var id = groups[age][positions[age]++];
		var s = sessions.Single(s => s["id"]!.GetValue<string>() == id);
		var oldStart = Time(s, "started_at");
		var duration = Time(s, "finished_at") - oldStart;
		while (true)
		{
			var collisions = occupied.Where(
				o => cursor < o.End.AddMinutes(5) && cursor + duration > o.Start.AddMinutes(-5)).ToList();
			if (collisions.Count == 0)
			{
				break;
			}
			cursor = collisions.Max(o => o.End).AddMinutes(7);
		}
		plan.Add(
			new JsonObject { ["id"] = id, ["code"] = s["code"]!.DeepClone(), ["age"] = age, ["oldStart"] = oldStart.ToString(
				"O"), ["oldEnd"] = Time(s, "finished_at").ToString("O"), ["newStart"] = cursor.ToUniversalTime().ToString(
					"O"), ["newEnd"] = (cursor + duration).ToUniversalTime().ToString("O") });
		occupied.Add((cursor, cursor + duration));
		cursor += duration + TimeSpan.FromMinutes(rng.Next(5, 13)) + TimeSpan.FromSeconds(rng.Next(60));
	}
}
var referenceSession = sessions.Single(s => s["id"]!.GetValue<string>() == keptSession);
var refStart = DateTimeOffset.Parse("2026-09-10T17:30:00+03:00");
plan.Add(new JsonObject { ["id"] = keptSession, ["code"] = referenceSession["code"]!.DeepClone(), ["oldStart"] = Time(
	referenceSession, "started_at").ToString("O"), ["oldEnd"] = Time(referenceSession, "finished_at").ToString("O"), [
		"newStart"] = refStart.ToUniversalTime().ToString("O"), ["newEnd"] = (refStart + (Time(referenceSession,
			"finished_at") - Time(referenceSession, "started_at"))).ToUniversalTime().ToString("O"), ["reason"] = "Demonstration chronology; original timestamps retained in this audit" });
var deletions = await Read(
	$"select to_jsonb(s)||jsonb_build_object('code',p.anonymous_code) from sessions s join participants p on p.id=s.participant_id where s.is_verification and s.id<>'{keptSession}' and exists(select 1 from session_interface_executions i join experiment_interfaces e on e.id=i.experiment_interface_id where i.session_id=s.id and e.experiment_id='{experiment}')");
if (deletions.Count != 4)
{
	throw new Exception("Unexpected reference deletion scope.");
}
var report = new JsonObject { ["applied"] = false, ["purpose"] = "Scenario schedule and explicitly redated reference, not original observation times", [
	"changes"] = plan, ["deletedReferenceSessions"] = JsonSerializer.SerializeToNode(deletions.Select(s => new { id = s["id"]!.GetValue<string>(), code = s["code"]!.GetValue<string>() })) };
await File.WriteAllTextAsync("artifacts/analysis/schedule-adjustment.json", report.ToJsonString(new() { WriteIndented = true }));
Console.WriteLine($"Prepared {plan.Count} time shifts and {deletions.Count} old reference sessions for removal.");
if (!apply)
{
	return;
}
await using var tx = await connection.BeginTransactionAsync();
var taskScope = "session_task_execution_id in(select t.id from session_task_executions t join session_interface_executions i on i.id=t.session_interface_execution_id where i.session_id=@id)";
var streamScope = "telemetry_stream_id in(select id from telemetry_streams where session_id=@id)";
var metricScope = $"task_metric_result_id in(select id from task_metric_results where {taskScope})";
var tables = new Dictionary<string, string>
{
	["sessions"] = "id=@id",
	["session_interface_executions"] = "session_id=@id",
	["session_task_executions"] = "session_interface_execution_id in(select id from session_interface_executions where session_id=@id)",
	["calibration_runs"] = "session_id=@id",
	["telemetry_streams"] = "session_id=@id",
	["session_access_credentials"] = "session_id=@id",
	["telemetry_clock_epochs"] = streamScope,
	["clock_probe_observations"] = "clock_epoch_id in(select id from telemetry_clock_epochs where " + streamScope + ")",
	["browser_telemetry_events"] = streamScope,
	["dom_feature_snapshots"] = streamScope,
	["telemetry_producer_credentials"] = streamScope,
	["gaze_samples"] = "session_id=@id",
	["session_task_step_results"] = taskScope,
	["post_task_workload_assessments"] = taskScope,
	["task_metric_results"] = taskScope,
	["gaze_dwell_intervals"] = metricScope,
	["task_focus_intervals"] = metricScope,
	["task_inactivity_intervals"] = metricScope
};
JsonNode? Shift(JsonNode? node, TimeSpan delta, string key = "")
{
	if (key is "inputs_json" or "ParticipantProfileSnapshot")
	{
		return node?.DeepClone();
	}
	if (node is JsonObject obj)
	{
		var result = new JsonObject();
		foreach (var kv in obj)
			result[kv.Key] = Shift(kv.Value, delta, kv.Key);
		return result;
	}
	if (node is JsonArray array)
	{
		return new JsonArray(array.Select(v => Shift(v, delta)).ToArray());
	}
	if (node is JsonValue v && v.TryGetValue<string>(out var value))
	{
		if (value.Length > 19 && value[4] == '-' && value.Contains('T') && DateTimeOffset.TryParse(value, out var date))
		{
			return JsonValue.Create((date + delta).ToString("O"));
		}
		if (value.StartsWith('{') || value.StartsWith('['))
		{
			try
			{
				return JsonValue.Create(Shift(JsonNode.Parse(value), delta)!.ToJsonString());
			}
			catch (JsonException) { }
		}
	}
	if (key == "time_origin_unix_ms" && node is JsonValue number && number.TryGetValue<double>(out var d))
	{
		return JsonValue.Create(d + delta.TotalMilliseconds);
	}
	return node?.DeepClone();
}
async Task Update(string table, List<JsonObject> rows, TimeSpan delta)
{
	if (rows.Count == 0)
	{
		return;
	}
	var changed = rows.Select(r => (JsonObject)Shift(r, delta)!).ToList();
	foreach (var r in changed)
	if (r.ContainsKey("content_hash"))
	{
		r.Remove("content_hash");
		r["content_hash"] = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(r.ToJsonString())));
	}
	var columns = rows[0].Select(k => k.Key).Where(k => k != "id").ToList();
	var assignments = string.Join(',', columns.Select(c => $"\"{c}\"=r.\"{c}\""));
	await using var cmd = new NpgsqlCommand(
		$"update {table} t set {assignments} from jsonb_populate_recordset(null::{table},@rows) r where t.id=r.id",
		connection, tx);
	cmd.Parameters.AddWithValue("rows", NpgsqlDbType.Jsonb, JsonSerializer.Serialize(changed));
	if (await cmd.ExecuteNonQueryAsync() != rows.Count)
	{
		throw new Exception("Row count changed.");
	}
}
foreach (var change in plan)
{
	var id = Guid.Parse(change!["id"]!.GetValue<string>());
	var delta = DateTimeOffset.Parse(change["newStart"]!.GetValue<string>()) - DateTimeOffset.Parse(
		change["oldStart"]!.GetValue<string>());
	foreach (var (table, scope) in tables)
		await Update(table, await Read($"select to_jsonb(t)::text from {table} t where {scope}", id), delta);
	if (id.ToString() == keptSession)
	{
		await Update("reference_executions", await Read($"select to_jsonb(r)::text from reference_executions r where id='{keptReference}'"), delta);
		await Update("reference_step_paths", await Read(
			$"select to_jsonb(r)::text from reference_step_paths r where reference_execution_id='{keptReference}'"),
			delta);
		await Update("reference_checkpoints", await Read(
			$"select to_jsonb(r)::text from reference_checkpoints r where reference_step_path_id in(select id from reference_step_paths where reference_execution_id='{keptReference}')"),
			delta);
	}
	Console.WriteLine($"Shifted {change["code"]}");
}
async Task Delete(string table, string where, Guid id) { await using var cmd = new NpgsqlCommand(
	$"delete from {table} where {where}", connection, tx); cmd.Parameters.AddWithValue("id", id); await cmd.ExecuteNonQueryAsync(); }
foreach (var session in deletions)
{
	var id = Guid.Parse(session["id"]!.GetValue<string>());
	foreach (var table in new[] { "gaze_dwell_intervals", "task_focus_intervals", "task_inactivity_intervals", "task_metric_results", "post_task_workload_assessments", "session_task_step_results", "browser_telemetry_events", "gaze_samples", "dom_feature_snapshots", "clock_probe_observations", "telemetry_producer_credentials", "telemetry_clock_epochs", "telemetry_streams", "calibration_runs", "session_access_credentials", "session_task_executions", "session_interface_executions", "sessions" })
		await Delete(table, tables[table], id);
}
var oldReferences = $"reference_execution_id in(select r.id from reference_executions r join experiment_tasks t on t.id=r.experiment_task_id join experiment_interfaces i on i.id=t.experiment_interface_id where i.experiment_id='{experiment}' and r.id<>'{keptReference}')";
var results = await Read(
	$"select to_jsonb(s)::text from session_task_step_results s where closest_reference_step_path_id in(select id from reference_step_paths where {oldReferences})");
var currentPaths = await Read(
	$"select to_jsonb(p)::text from reference_step_paths p where reference_execution_id='{keptReference}' and status=3");
var compare = typeof(CognitiveLoad.Infrastructure.Metrics.TaskMetricService).Assembly.GetType(
	"CognitiveLoad.Infrastructure.Experiments.ReferenceSetupService")!
	.GetMethod("SemanticPathSimilarity",
		System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
string JsonText(JsonNode n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : n.ToJsonString();
var comparisonAudit = new JsonArray();
foreach (var result in results)
{
	var closest = currentPaths.Where(
		p => p["experiment_task_step_id"]!.ToString() == result["experiment_task_step_id"]!.ToString())
		.Select(p => new { Path = p, Score = (double)compare.Invoke(null, new object[] { JsonText(result["actual_semantic_path_json"]!), JsonText(p["semantic_actions_json"]!) })! }).OrderByDescending(p => p.Score).FirstOrDefault()
		?? throw new Exception("Current reference has no matching ready step.");
	comparisonAudit.Add(new JsonObject { ["resultId"] = result["id"]!.DeepClone(), ["oldPath"] = result[
		"closest_reference_step_path_id"]!.DeepClone(), ["oldSimilarity"] = result["path_similarity"]?.DeepClone(), [
			"newPath"] = closest.Path["id"]!.DeepClone(), ["newSimilarity"] = closest.Score });
	result["closest_reference_step_path_id"] = closest.Path["id"]!.DeepClone();
	result["path_similarity"] = closest.Score;
}
await Update("session_task_step_results", results, TimeSpan.Zero);
report["recomputedStepComparisons"] = comparisonAudit;
await Delete("reference_checkpoints",
	$"reference_step_path_id in(select id from reference_step_paths where {oldReferences})", Guid.Empty);
await Delete("reference_step_paths", oldReferences, Guid.Empty);
await Delete("reference_executions",
	$"id<>'{keptReference}' and experiment_task_id in(select t.id from experiment_tasks t join experiment_interfaces i on i.id=t.experiment_interface_id where i.experiment_id='{experiment}')",
	Guid.Empty);
await tx.CommitAsync();
report["applied"] = true;
await File.WriteAllTextAsync("artifacts/analysis/schedule-adjustment.json", report.ToJsonString(new() { WriteIndented = true }));
Console.WriteLine("Committed schedule and reference cleanup.");
