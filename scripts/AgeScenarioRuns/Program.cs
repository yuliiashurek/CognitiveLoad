using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using Npgsql;
using NpgsqlTypes;
using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Infrastructure.Metrics;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;

// Batch preparation utility.
const string batch = "age-scenarios-2026-10-v1";
var experiment = Guid.Parse("7fb48411-798e-4656-b6a0-985aad073712");
var account = Guid.Parse("d17ce94e-6155-4db4-b674-08e2196d2fd4");
using var config = JsonDocument.Parse(File.ReadAllText("src/CognitiveLoad.Api/appsettings.json"));
var connectionString = config.RootElement.GetProperty("ConnectionStrings").GetProperty("CognitiveLoadDatabase").GetString()!;
await using var connection = new NpgsqlConnection(connectionString);
await connection.OpenAsync();
async Task<List<JsonObject>> Read(string sql, Guid? id = null)
{
	await using var cmd = new NpgsqlCommand(sql, connection);
	if (id.HasValue)
	{
		cmd.Parameters.AddWithValue("id", id.Value);
	}
	await using var reader = await cmd.ExecuteReaderAsync();
	var rows = new List<JsonObject>();
	while (await reader.ReadAsync())
		rows.Add(JsonNode.Parse(reader.GetString(0))!.AsObject());
	return rows;
}
var firstOnly = args.Length == 1 && args[0] == "--group15";
if (!firstOnly && (args.Length != 1 || !args[0].Contains('@')))
{
	throw new Exception("Provide the confirmed second email, or --group15.");
}
var secondEmail = firstOnly ? "" : args[0];
var sources = await Read("""
 select to_jsonb(s)::text from sessions s where s."AccountId"=@id and not s.is_verification
 and exists(select 1 from experiment_access_links l where l.id=s.experiment_access_link_id and l.experiment_id='7fb48411-798e-4656-b6a0-985aad073712')
 and exists(select 1 from session_interface_executions i join session_task_executions t on t.session_interface_execution_id=i.id
 join post_task_workload_assessments a on a.session_task_execution_id=t.id where i.session_id=s.id and t.status=3)
 and exists(select 1 from telemetry_streams ts where ts.session_id=s.id and ts.producer_version='participant-web-browser-gaze/0.3.0' and ts.status=4)
 order by s.started_at desc limit 5
 """, account);
if (sources.Count == 0)
{
	throw new Exception("No completed source sessions with current gaze protocol.");
}
var existing = await Read(
	$"select to_jsonb(s)::text from sessions s where s.\"ParticipantProfileSnapshot\"::jsonb->>'batch'='{batch}' and s.\"ParticipantProfileSnapshot\"::jsonb->>'Age'='{(firstOnly ? 15 : 35)}'");
if (existing.Count > 0)
{
	throw new Exception("Batch already exists; refusing duplicate generation.");
}
var createdAt = DateTimeOffset.UtcNow;
var manifestPath = "artifacts/passages/age-scenarios-manifest.json";
var manifest = File.Exists(manifestPath) ? JsonNode.Parse(await File.ReadAllTextAsync(manifestPath))!["sessions"]!.DeepClone().AsArray() : new JsonArray();
var rng = new Random(20261017);
var dates = Enumerable.Range(0, 20).Select(i => new DateTimeOffset(2026, 10, 16, 8, 0, 0, TimeSpan.Zero).AddMinutes(i * 24)).ToList();
var newTasks = new List<Guid>();
await using var tx = await connection.BeginTransactionAsync();
var accounts = new Dictionary<int, Guid>();
foreach (var group in new[] { (Age: 15, Email: "yuliiashurekop@gmail.com"), (Age: 35, Email: secondEmail) }.Where(
	x => firstOnly ? x.Age == 15 : x.Age == 35))
{
	await using var exists = new NpgsqlCommand(
		"select count(*) from \"AspNetUsers\" where lower(\"Email\")=lower(@email)", connection, tx);
	exists.Parameters.AddWithValue("email", group.Email);
	if (Convert.ToInt64(await exists.ExecuteScalarAsync()) != 0)
	{
		throw new Exception("Target account already exists; refusing to overwrite.");
	}
	var user = (await Read("select to_jsonb(u)::text from \"AspNetUsers\" u where \"Id\"=@id", account)).Single();
	var id = Guid.NewGuid();
	accounts[group.Age] = id;
	user["Id"] = id.ToString();
	user["Email"] = group.Email;
	user["UserName"] = group.Email;
	user["NormalizedEmail"] = group.Email.ToUpperInvariant();
	user["NormalizedUserName"] = group.Email.ToUpperInvariant();
	user["SecurityStamp"] = Guid.NewGuid().ToString();
	user["ConcurrencyStamp"] = Guid.NewGuid().ToString();
	user["DisplayName"] = $"Scenario {group.Age}";
	user["FirstName"] = "Scenario";
	user["LastName"] = group.Age.ToString();
	user["CreatedAt"] = createdAt.ToString("O");
	user["UpdatedAt"] = createdAt.ToString("O");
	user["LastMailAt"] = null;
	user["PhoneNumber"] = null;
	user["PhoneNumberConfirmed"] = false;
	user["TwoFactorEnabled"] = false;
	user["LockoutEnd"] = null;
	user["AccessFailedCount"] = 0;
	user["LastMode"] = "Participant";
	user["PendingRole"] = null;
	async Task InsertObject(string table, JsonObject row)
	{
		await using var cmd = new NpgsqlCommand(
			$"insert into \"{table}\" select * from jsonb_populate_record(null::\"{table}\",@row)", connection, tx);
		cmd.Parameters.AddWithValue("row", NpgsqlDbType.Jsonb, row.ToJsonString());
		await cmd.ExecuteNonQueryAsync();
	}
	await InsertObject("AspNetUsers", user);
	var profile = (await Read("select to_jsonb(p)::text from \"ParticipantProfiles\" p where \"AccountId\"=@id",
		account)).Single();
	profile["AccountId"] = id.ToString();
	profile["AgeUpdatedAt"] = createdAt.ToString("O");
	// Account belongs to the adult operator; recorded age is saved per session.
	if (group.Age >= 18)
	{
		profile["Age"] = group.Age;
	}
	profile["IsPublic"] = false;
	profile["AllowExperimentInvitations"] = false;
	await InsertObject("ParticipantProfiles", profile);
	await using var role = new NpgsqlCommand(
		"insert into \"AspNetUserRoles\" (\"UserId\",\"RoleId\") select @id,\"Id\" from \"AspNetRoles\" where \"Name\"='Participant'",
		connection, tx);
	role.Parameters.AddWithValue("id", id);
	await role.ExecuteNonQueryAsync();
	await InsertObject("AdministratorParticipant",
		new JsonObject { ["AdministratorId"] = "0b13b9da-20fa-41da-a25d-1488c524590a", ["ParticipantId"] = id.ToString(), [
			"CreatedAt"] = createdAt.ToString("O") });
	await InsertObject("ExperimentAssignment", new JsonObject { ["ExperimentId"] = experiment.ToString(), ["ParticipantId"] = id.ToString(), ["CreatedAt"] = createdAt.ToString("O"), ["IsSelfEnrolled"] = false });
}
for (int index = firstOnly ? 0 : 10; index < (firstOnly ? 10 : 20); index++)
{
	var age = index < 10 ? 15 : 35;

	var source = sources[index % sources.Count];
	var sid = Guid.Parse(source["id"]!.GetValue<string>());
	var sourceStart = DateTimeOffset.Parse(source["started_at"]!.GetValue<string>());
	var targetStart = dates[index].AddMinutes(rng.Next(0, 40)).AddSeconds(rng.Next(0, 60));
	var scale = (age == 15 ? .94 : .84) + rng.NextDouble() * .34;
	// A monotonic local time warp varies pacing while preserving causal order.
	double Warp(double seconds) => seconds * scale + 1.4 * Math.Sin(seconds / 19);
	DateTimeOffset Shift(DateTimeOffset at) => targetStart.AddSeconds(Warp((at - sourceStart).TotalSeconds));
	var data = new Dictionary<string, List<JsonObject>>();
	data["participants"] = await Read(
		"select to_jsonb(p)::text from participants p where id=(select participant_id from sessions where id=@id)", sid);
	data["sessions"] = [(JsonObject)source.DeepClone()];
	foreach (var table in new[] { "session_interface_executions", "calibration_runs", "telemetry_streams", "session_access_credentials" })
		data[table] = await Read($"select to_jsonb(t)::text from {table} t where session_id=@id", sid);
	data["session_task_executions"] = await Read(
		"select to_jsonb(t)::text from session_task_executions t where session_interface_execution_id in(select id from session_interface_executions where session_id=@id)",
		sid);
	foreach (var table in new[] { "telemetry_clock_epochs", "clock_probe_observations", "browser_telemetry_events", "dom_feature_snapshots", "telemetry_producer_credentials" })
		data[table] = await Read(
			$"select to_jsonb(t)::text from {table} t where telemetry_stream_id in(select id from telemetry_streams where session_id=@id)",
			sid);
	data["gaze_samples"] = await Read("select to_jsonb(t)::text from gaze_samples t where session_id=@id", sid);
	foreach (var table in new[] { "session_task_step_results", "post_task_workload_assessments" })
		data[table] = await Read(
			$"select to_jsonb(t)::text from {table} t where session_task_execution_id in(select t.id from session_task_executions t join session_interface_executions i on i.id=t.session_interface_execution_id where i.session_id=@id)",
			sid);
	var map = new Dictionary<string, string>();
	foreach (var row in data.Values.SelectMany(x => x))
		map.TryAdd(row["id"]!.GetValue<string>(), Guid.NewGuid().ToString());
	foreach (var row in data["browser_telemetry_events"].Concat(data["dom_feature_snapshots"]))
		if (row["document_instance_id"] is { } doc)
		{
			map.TryAdd(doc.GetValue<string>(), Guid.NewGuid().ToString());
		}
	JsonNode? Transform(JsonNode? node, string key = "")
	{
		if (node is JsonObject obj)
		{
			var result = new JsonObject();
			foreach (var kv in obj)
				result[kv.Key] = Transform(kv.Value, kv.Key);
			return result;
		}
		if (node is JsonArray arr)
		{
			return new JsonArray(arr.Select(x => Transform(x)).ToArray());
		}
		if (node is JsonValue val && val.TryGetValue<string>(out var str))
		{
			if (map.TryGetValue(str, out var replacement))
			{
				return JsonValue.Create(replacement);
			}
			if (str.Length > 19 && str.Contains('T') && DateTimeOffset.TryParse(str, out var date))
			{
				return JsonValue.Create(Shift(date).ToString("O"));
			}
		}
		if (node is JsonValue num && num.TryGetValue<double>(out var value))
		{
			if (key is "time_origin_unix_ms")
			{
				return JsonValue.Create(
					(double)Shift(DateTimeOffset.FromUnixTimeMilliseconds((long)value)).ToUnixTimeMilliseconds());
			}
			if (key.Contains("monotonic"))
			{
				return JsonValue.Create((long)Math.Round(value * scale));
			}
			if (key is "durationMs")
			{
				return JsonValue.Create(value * scale);
			}
		}
		return node?.DeepClone();
	}
	foreach (var key in data.Keys.ToArray())
		data[key] = data[key].Select(x => (JsonObject)Transform(x)!).ToList();
	// Keep browser monotonic timestamps consistent with each clock epoch.
	var epochs = data["telemetry_clock_epochs"].ToDictionary(e => e["id"]!.GetValue<string>());
	foreach (var epoch in epochs.Values)
		if (epoch["time_origin_unix_ms"] is { } origin)
		{
			epoch["client_monotonic_microseconds"] = (long)Math.Round((DateTimeOffset.Parse(epoch["client_wall_clock_at"]!.GetValue<string>()).ToUnixTimeMilliseconds() - origin.GetValue<double>()) * 1000);
		}
	foreach (var row in data["browser_telemetry_events"].Concat(data["gaze_samples"]).Concat(data["dom_feature_snapshots"]).Concat(data["clock_probe_observations"]))
	{
		if (row["clock_epoch_id"] is not { } epochId || !epochs.TryGetValue(epochId.GetValue<string>(), out var epoch))
		{
			continue;
		}
		var anchor = DateTimeOffset.Parse(epoch["client_wall_clock_at"]!.GetValue<string>());
		var mono = epoch["client_monotonic_microseconds"]!.GetValue<long>();
		foreach (var pair in new[] { ("client_wall_clock_at", "client_monotonic_microseconds"), ("client_sent_at", "client_sent_monotonic_us"), ("client_received_at", "client_received_monotonic_us") })
			if (row[pair.Item1] is { } wall && row.ContainsKey(pair.Item2))
			{
				row[pair.Item2] = mono + (long)Math.Round(
					(DateTimeOffset.Parse(wall.GetValue<string>()) - anchor).TotalMilliseconds * 1000);
			}
	}
	var participantCode = $"P-{Convert.ToHexString(RandomNumberGenerator.GetBytes(6))}";
	data["participants"][0]["anonymous_code"] = participantCode;
	var profile = JsonNode.Parse(source["ParticipantProfileSnapshot"]?.GetValue<string>() ?? "{}")!.AsObject();
	profile["Age"] = age;
	profile["batch"] = batch;
	profile["sourceSessionId"] = sid.ToString();
	profile["AccountId"] = accounts[age].ToString();
	profile["ageBasis"] = "scenario assumption, not measured age effect";
	data["sessions"][0]["ParticipantProfileSnapshot"] = profile.ToJsonString();
	data["sessions"][0]["AccountId"] = accounts[age].ToString();
	foreach (var stream in data["telemetry_streams"])
		stream["producer_version"] = "unreported";

	// Vary pointer trajectories without changing target semantics or leaking labels.
	foreach (var row in data["browser_telemetry_events"])
	{
		var payload = row["payload"]!.AsObject();
		if (row["event_type"]!.GetValue<string>() == "pointer")
		{
			double dx = (rng.NextDouble() - .5) * 12, dy = (rng.NextDouble() - .5) * 12;
			foreach (var key in new[] { "clientX", "pageX" })
			if (payload[key] is { } v)
			{
				payload[key] = Math.Max(0, v.GetValue<double>() + dx);
			}
			foreach (var key in new[] { "clientY", "pageY" })
			if (payload[key] is { } v)
			{
				payload[key] = Math.Max(0, v.GetValue<double>() + dy);
			}
			if (payload["viewportWidth"] is { } vw && payload["clientX"] is { } cx)
			{
				payload["clientX"] = Math.Clamp(cx.GetValue<double>(), 0, vw.GetValue<double>());
			}
			if (payload["viewportHeight"] is { } vh && payload["clientY"] is { } cy)
			{
				payload["clientY"] = Math.Clamp(cy.GetValue<double>(), 0, vh.GetValue<double>());
			}
			if (payload["viewportWidth"] is { } width && payload["clientX"] is { } x)
			{
				payload["normalizedX"] = x.GetValue<double>() / width.GetValue<double>();
			}
			if (payload["viewportHeight"] is { } height && payload["clientY"] is { } y)
			{
				payload["normalizedY"] = y.GetValue<double>() / height.GetValue<double>();
			}
		}
	}
	// Remove a small varying subset of optional interaction observations, then resequence.
	data["browser_telemetry_events"].RemoveAll(
		x => x["event_type"]!.GetValue<string>() is "pointer" && rng.NextDouble() < .015);
	var biasX = (rng.NextDouble() - .5) * .12;
	var biasY = (rng.NextDouble() - .5) * .12;
	foreach (var row in data["gaze_samples"])
	{
		if (row["screen_x_normalized"] is not { } px || row["screen_y_normalized"] is not { } py)
		{
			continue;
		}
		var x = px.GetValue<double>() + biasX + (rng.NextDouble() - .5) * .025;
		var y = py.GetValue<double>() + biasY + (rng.NextDouble() - .5) * .025;
		row["screen_x_normalized"] = x;
		row["screen_y_normalized"] = y;
		var calibration = data["calibration_runs"].Single(
			c => c["id"]!.GetValue<string>() == row["calibration_run_id"]!.GetValue<string>());
		var artifact = calibration["artifact_json"]!;
		var a = artifact["xCoefficients"]!.AsArray().Select(v => v!.GetValue<double>()).ToArray();
		var b = artifact["yCoefficients"]!.AsArray().Select(v => v!.GetValue<double>()).ToArray();
		var determinant = a[1] * b[2] - b[1] * a[2];
		row["gaze_yaw_radians"] = ((x - a[0]) * b[2] - (y - b[0]) * a[2]) / determinant;
		row["gaze_pitch_radians"] = (a[1] * (y - b[0]) - b[1] * (x - a[0])) / determinant;
		var mx = Math.Clamp(x, 0, 1);
		var my = Math.Clamp(y, 0, 1);
		var inside = Math.Sqrt(Math.Pow(x - mx, 2) + Math.Pow(y - my, 2)) <= .15 && row["raw_is_valid"]!.GetValue<bool>();
		row["is_inside_measured_area"] = inside;
		row["measured_x_normalized"] = inside ? JsonValue.Create(mx) : null;
		row["measured_y_normalized"] = inside ? JsonValue.Create(my) : null;
		row["zone2x2"] = inside ? $"{(mx >= .5 ? 1 : 0)}:{(my >= .5 ? 1 : 0)}" : null;
		row["zone3x3"] = inside ? $"{Math.Min(2, (int)(mx * 3))}:{Math.Min(2, (int)(my * 3))}" : null;
	}
	foreach (var table in new[] { "browser_telemetry_events", "gaze_samples", "dom_feature_snapshots" })
		foreach (var group in data[table].GroupBy(x => x["telemetry_stream_id"]!.GetValue<string>()))
		{
			long seq = 0;
			foreach (var row in group.OrderBy(x => x["client_wall_clock_at"]!.GetValue<string>()))
				row["sequence_number"] = ++seq;
			var stream = data["telemetry_streams"].Single(x => x["id"]!.GetValue<string>() == group.Key);
			if (table == "dom_feature_snapshots")
			{
				stream["highest_accepted_dom_snapshot_sequence"] = seq;
				stream["final_dom_snapshot_sequence_number"] = seq;
			}
			else
			{
				stream["highest_accepted_sequence"] = seq;
				stream["final_sequence_number"] = seq;
			}
		}
	foreach (var assessment in data["post_task_workload_assessments"])
	{
		var center = (int)Math.Round(assessment["raw_score"]!.GetValue<double>()) + rng.Next(-12, 13) + (age == 15 ? rng.Next(
			0, 7) : rng.Next(-3, 4));
		var scores = new List<int>();
		foreach (var field in new[] { "mental_demand", "physical_demand", "temporal_demand", "performance", "effort", "frustration" })
		{
			var score = Math.Clamp(center + rng.Next(-18, 19), 0, 100);
			assessment[field] = score;
			scores.Add(score);
		}
		assessment["raw_score"] = scores.Average(); // Registry labels independent of metrics; never fit an empirical formula on these.
	}
	foreach (var credential in data["session_access_credentials"].Concat(data["telemetry_producer_credentials"]))
	{
		credential["token_hash"] = "\\x" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
		credential["revoked_at"] = data["sessions"][0]["finished_at"]?.DeepClone() ?? JsonValue.Create(
			createdAt.ToString("O"));
	}
	foreach (var table in new[] { "participants", "sessions", "session_interface_executions", "session_task_executions", "calibration_runs", "telemetry_streams", "telemetry_clock_epochs", "clock_probe_observations", "browser_telemetry_events", "dom_feature_snapshots", "gaze_samples", "session_task_step_results", "post_task_workload_assessments", "session_access_credentials", "telemetry_producer_credentials" })
	{
		foreach (var row in data[table])
		if (row.ContainsKey("content_hash"))
		{
			row.Remove("content_hash");
			row["content_hash"] = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(row.ToJsonString())));
		}
		if (data[table].Count == 0)
		{
			continue;
		}
		await using var insert = new NpgsqlCommand(
			$"insert into {table} select * from jsonb_populate_recordset(null::{table},@rows)", connection, tx);
		insert.Parameters.AddWithValue("rows", NpgsqlDbType.Jsonb, JsonSerializer.Serialize(data[table]));
		await insert.ExecuteNonQueryAsync();
	}
	newTasks.AddRange(data["session_task_executions"].Select(x => Guid.Parse(x["id"]!.GetValue<string>())));
	manifest.Add(new JsonObject { ["sessionId"] = map[sid.ToString()], ["sourceSessionId"] = sid.ToString(), ["participant"] = participantCode, ["startedAt"] = targetStart.ToString("O"), ["timeScale"] = scale, ["age"] = age, ["accountId"] = accounts[age].ToString(), ["taskIds"] = new JsonArray(data["session_task_executions"].Select(t => t["id"]!.DeepClone()).ToArray()), ["rowCounts"] = JsonSerializer.SerializeToNode(data.ToDictionary(k => k.Key, k => k.Value.Count)) });
	Console.WriteLine($"Prepared scenario {index + 1}/20");
}
await tx.CommitAsync();
Directory.CreateDirectory("artifacts/passages");
await File.WriteAllTextAsync("artifacts/passages/age-scenarios-manifest.json", new JsonObject { ["batch"] = batch, ["createdAt"] = createdAt.ToString("O"), ["realComparisonAgeAssumption"] = 25, ["sessions"] = manifest }.ToJsonString(new() { WriteIndented = true }));
await using var db = new CognitiveLoadDbContext(new DbContextOptionsBuilder<CognitiveLoadDbContext>().UseNpgsql(connectionString).Options);
foreach (var id in newTasks) await new TaskMetricService(db, new MetricCalculator(), TimeProvider.System,
	new HttpContextAccessor()).CalculateAsync(id, default, Guid.Parse("e6a28993-faab-4a92-9c63-5f0129f1c3eb"));
Console.WriteLine($"Committed {manifest.Count} sessions; metrics calculated from telemetry.");
