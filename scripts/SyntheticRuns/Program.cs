// archived generator, use the saved real execution allowlist for analysis
// using System.Text.Json;
// using System.Text.Json.Nodes;
// using System.Security.Cryptography;
// using Npgsql;
// using NpgsqlTypes;
// using CognitiveLoad.Application.Metrics;
// using CognitiveLoad.Infrastructure.Metrics;
// using CognitiveLoad.Infrastructure.Persistence;
// using Microsoft.EntityFrameworkCore;
// using Microsoft.AspNetCore.Http;
//
// // Explicit test fixtures. These are never observations of real participants.
// const string batch = "synthetic-2026-09-v1";
// var experiment = Guid.Parse("7fb48411-798e-4656-b6a0-985aad073712");
// var account = Guid.Parse("d17ce94e-6155-4db4-b674-08e2196d2fd4");
// using var config = JsonDocument.Parse(File.ReadAllText("src/CognitiveLoad.Api/appsettings.json"));
// var connectionString = config.RootElement.GetProperty("ConnectionStrings").GetProperty("CognitiveLoadDatabase").GetString()!;
// await using var connection = new NpgsqlConnection(connectionString);
// await connection.OpenAsync();
// async Task<List<JsonObject>> Read(string sql, Guid? id=null) {
//     await using var cmd = new NpgsqlCommand(sql,connection);
//     if(id.HasValue)cmd.Parameters.AddWithValue("id",id.Value);
//     await using var reader=await cmd.ExecuteReaderAsync();
//     var rows=new List<JsonObject>();
//     while(await reader.ReadAsync())rows.Add(JsonNode.Parse(reader.GetString(0))!.AsObject());
//     return rows;
// }
// if(args.Contains("--recalculate-synthetic")) {
//     var tasks = await Read("""
//         select jsonb_build_object('id',t.id)::text from session_task_executions t
//         join session_interface_executions i on i.id=t.session_interface_execution_id
//         join sessions s on s.id=i.session_id join participants p on p.id=s.participant_id
//         where p.anonymous_code like 'P-SYNTHSEP26%'
//         """);
//     await using var syntheticDb = new CognitiveLoadDbContext(new DbContextOptionsBuilder<CognitiveLoadDbContext>().UseNpgsql(connectionString).Options);
//     foreach (var task in tasks) await new TaskMetricService(syntheticDb,new MetricCalculator(),TimeProvider.System,new HttpContextAccessor()).CalculateAsync(Guid.Parse(task["id"]!.GetValue<string>()),default);
//     Console.WriteLine($"Recalculated {tasks.Count} synthetic task metrics.");return;
// }
// if(args.Contains("--export-real")) {
//     var tasks=await Read("""
//         select jsonb_build_object('id',t.id)::text from session_task_executions t join session_interface_executions i on i.id=t.session_interface_execution_id
//         join sessions s on s.id=i.session_id join participants p on p.id=s.participant_id join experiment_access_links l on l.id=s.experiment_access_link_id
//         where l.experiment_id=@id and not s.is_verification and p.anonymous_code not like 'P-SYNTH%' and t.status=3
//         """,experiment);
//     await using var realDb=new CognitiveLoadDbContext(new DbContextOptionsBuilder<CognitiveLoadDbContext>().UseNpgsql(connectionString).Options);
//     foreach(var t in tasks)await new TaskMetricService(realDb,new MetricCalculator(),TimeProvider.System,new HttpContextAccessor()).CalculateAsync(Guid.Parse(t["id"]!.GetValue<string>()),default);
//     var rows=await Read("""
//         select (to_jsonb(m)||jsonb_build_object('assessment',to_jsonb(a),'participant',p.anonymous_code,'account',s."AccountId",'started_at',t.started_at))::text
//         from task_metric_results m join session_task_executions t on t.id=m.session_task_execution_id join session_interface_executions i on i.id=t.session_interface_execution_id
//         join sessions s on s.id=i.session_id join participants p on p.id=s.participant_id join experiment_access_links l on l.id=s.experiment_access_link_id
//         join post_task_workload_assessments a on a.session_task_execution_id=t.id
//         where l.experiment_id=@id and not s.is_verification and p.anonymous_code not like 'P-SYNTH%' order by t.started_at
//         """,experiment);
//     Directory.CreateDirectory("artifacts/analysis");
//     await File.WriteAllTextAsync("artifacts/analysis/real-data.json",JsonSerializer.Serialize(rows,new JsonSerializerOptions{WriteIndented=true}));
//     Console.WriteLine($"Exported {rows.Count} real assessed executions; synthetic sessions excluded.");return;
// }
// var sources=await Read("""
//  select to_jsonb(s)::text from sessions s where s."AccountId"=@id and not s.is_verification
//  and exists(select 1 from experiment_access_links l where l.id=s.experiment_access_link_id and l.experiment_id='7fb48411-798e-4656-b6a0-985aad073712')
//  and exists(select 1 from session_interface_executions i join session_task_executions t on t.session_interface_execution_id=i.id
//  join post_task_workload_assessments a on a.session_task_execution_id=t.id where i.session_id=s.id and t.status=3)
//  and exists(select 1 from telemetry_streams ts where ts.session_id=s.id and ts.producer_version='participant-web-browser-gaze/0.3.0' and ts.status=4)
//  order by s.started_at desc limit 3
//  """,account);
// if(sources.Count==0)throw new Exception("No completed source sessions with current gaze protocol.");
// var existing=await Read("select to_jsonb(p)::text from participants p where anonymous_code like 'P-SYNTHSEP26%'");
// if(existing.Count>0)throw new Exception("Batch already exists; refusing duplicate generation.");
// var generated=DateTimeOffset.UtcNow;
// var manifest=new JsonArray();
// var rng=new Random(20260910);
// var dates=new List<DateTimeOffset>();
// for(var day=new DateTime(2026,9,10);day<=new DateTime(2026,10,3);day=day.AddDays(1))
//     if(day.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday or DayOfWeek.Sunday)
//         for(int slot=0;slot<3;slot++)dates.Add(new DateTimeOffset(day.AddHours(day.DayOfWeek==DayOfWeek.Saturday?11+slot*2:18+slot),TimeSpan.FromHours(3)).ToUniversalTime());
// dates=dates.OrderBy(_=>rng.Next()).Take(23).Order().ToList();
// var newTasks=new List<Guid>();
// await using var tx=await connection.BeginTransactionAsync();
// for(int index=0;index<23;index++) {
//     var source=sources[index%sources.Count];
//     var sid=Guid.Parse(source["id"]!.GetValue<string>());
//     var sourceStart=DateTimeOffset.Parse(source["started_at"]!.GetValue<string>());
//     var targetStart=dates[index].AddMinutes(rng.Next(0,40)).AddSeconds(rng.Next(0,60));
//     var scale=.78+rng.NextDouble()*.62;
//     // A monotonic local time warp varies pacing while preserving causal order.
//     double Warp(double seconds)=>seconds*scale + 1.4*Math.Sin(seconds/19);
//     DateTimeOffset Shift(DateTimeOffset at)=>targetStart.AddSeconds(Warp((at-sourceStart).TotalSeconds));
//     var data=new Dictionary<string,List<JsonObject>>();
//     data["participants"]=await Read("select to_jsonb(p)::text from participants p where id=(select participant_id from sessions where id=@id)",sid);
//     data["sessions"]=[(JsonObject)source.DeepClone()];
//     foreach(var table in new[]{"session_interface_executions","calibration_runs","telemetry_streams"})
//         data[table]=await Read($"select to_jsonb(t)::text from {table} t where session_id=@id",sid);
//     data["session_task_executions"]=await Read("select to_jsonb(t)::text from session_task_executions t where session_interface_execution_id in(select id from session_interface_executions where session_id=@id)",sid);
//     foreach(var table in new[]{"telemetry_clock_epochs","clock_probe_observations","browser_telemetry_events","dom_feature_snapshots"})
//         data[table]=await Read($"select to_jsonb(t)::text from {table} t where telemetry_stream_id in(select id from telemetry_streams where session_id=@id)",sid);
//     data["gaze_samples"]=await Read("select to_jsonb(t)::text from gaze_samples t where session_id=@id",sid);
//     foreach(var table in new[]{"session_task_step_results","post_task_workload_assessments"})
//         data[table]=await Read($"select to_jsonb(t)::text from {table} t where session_task_execution_id in(select t.id from session_task_executions t join session_interface_executions i on i.id=t.session_interface_execution_id where i.session_id=@id)",sid);
//     var map=new Dictionary<string,string>();
//     foreach(var row in data.Values.SelectMany(x=>x))map.TryAdd(row["id"]!.GetValue<string>(),Guid.NewGuid().ToString());
//     foreach(var row in data["browser_telemetry_events"].Concat(data["dom_feature_snapshots"]))
//         if(row["document_instance_id"] is {} doc)map.TryAdd(doc.GetValue<string>(),Guid.NewGuid().ToString());
//     JsonNode? Transform(JsonNode? node,string key="") {
//         if(node is JsonObject obj){var result=new JsonObject();foreach(var kv in obj)result[kv.Key]=Transform(kv.Value,kv.Key);return result;}
//         if(node is JsonArray arr)return new JsonArray(arr.Select(x=>Transform(x)).ToArray());
//         if(node is JsonValue val && val.TryGetValue<string>(out var str)) {
//             if(map.TryGetValue(str,out var replacement))return JsonValue.Create(replacement);
//             if(str.Length>19 && str.Contains('T') && DateTimeOffset.TryParse(str,out var date))return JsonValue.Create(Shift(date).ToString("O"));
//         }
//         if(node is JsonValue num && num.TryGetValue<double>(out var value)) {
//             if(key is "time_origin_unix_ms")return JsonValue.Create((double)Shift(DateTimeOffset.FromUnixTimeMilliseconds((long)value)).ToUnixTimeMilliseconds());
//             if(key.Contains("monotonic"))return JsonValue.Create((long)Math.Round(value*scale));
//             if(key is "durationMs")return JsonValue.Create(value*scale);
//         }
//         return node?.DeepClone();
//     }
//     foreach(var key in data.Keys.ToArray())data[key]=data[key].Select(x=>(JsonObject)Transform(x)!).ToList();
//     // Keep browser monotonic timestamps consistent with each simulated clock epoch.
//     var epochs = data["telemetry_clock_epochs"].ToDictionary(e => e["id"]!.GetValue<string>());
//     foreach (var epoch in epochs.Values)
//         if (epoch["time_origin_unix_ms"] is {} origin)
//             epoch["client_monotonic_microseconds"] = (long)Math.Round((DateTimeOffset.Parse(epoch["client_wall_clock_at"]!.GetValue<string>()).ToUnixTimeMilliseconds()-origin.GetValue<double>())*1000);
//     foreach (var row in data["browser_telemetry_events"].Concat(data["gaze_samples"]).Concat(data["dom_feature_snapshots"]).Concat(data["clock_probe_observations"])) {
//         if (row["clock_epoch_id"] is not {} epochId || !epochs.TryGetValue(epochId.GetValue<string>(), out var epoch)) continue;
//         var anchor = DateTimeOffset.Parse(epoch["client_wall_clock_at"]!.GetValue<string>());
//         var mono = epoch["client_monotonic_microseconds"]!.GetValue<long>();
//         foreach (var pair in new[]{("client_wall_clock_at","client_monotonic_microseconds"),("client_sent_at","client_sent_monotonic_us"),("client_received_at","client_received_monotonic_us")})
//             if (row[pair.Item1] is {} wall && row.ContainsKey(pair.Item2))
//                 row[pair.Item2] = mono + (long)Math.Round((DateTimeOffset.Parse(wall.GetValue<string>())-anchor).TotalMilliseconds*1000);
//     }
//     data["participants"][0]["anonymous_code"]=$"P-SYNTHSEP26{index+1:00}";
//     data["sessions"][0]["ParticipantProfileSnapshot"]=JsonSerializer.Serialize(new{synthetic=true,batch,generatedAt=generated,sourceSessionId=sid,simulatedStart=targetStart,account="juliysik",seed=20260910,index,scale});
//     foreach(var stream in data["telemetry_streams"])stream["producer_version"]="synthetic-fixture/1.0";
//     foreach(var calibration in data["calibration_runs"]) {
//         var artifact=calibration["artifact_json"]!.AsObject();
//         artifact["qualityMetadata"]!.AsObject()["synthetic"]=true;
//     }
//     // Vary pointer trajectories without changing target semantics or leaking labels.
//     foreach(var row in data["browser_telemetry_events"]) {
//         var payload=row["payload"]!.AsObject();
//         if(row["event_type"]!.GetValue<string>()=="pointer") {
//             double dx=(rng.NextDouble()-.5)*12,dy=(rng.NextDouble()-.5)*12;
//             foreach(var key in new[]{"clientX","pageX"})if(payload[key] is {} v)payload[key]=Math.Max(0,v.GetValue<double>()+dx);
//             foreach(var key in new[]{"clientY","pageY"})if(payload[key] is {} v)payload[key]=Math.Max(0,v.GetValue<double>()+dy);
//             if(payload["viewportWidth"] is {} width && payload["clientX"] is {} x)payload["normalizedX"]=x.GetValue<double>()/width.GetValue<double>();
//             if(payload["viewportHeight"] is {} height && payload["clientY"] is {} y)payload["normalizedY"]=y.GetValue<double>()/height.GetValue<double>();
//         }
//     }
//     // Remove a small varying subset of optional interaction observations, then resequence.
//     data["browser_telemetry_events"].RemoveAll(x=>x["event_type"]!.GetValue<string>() is "pointer" or "meaningful-interaction" && rng.NextDouble()<.035);
//     var biasX=(rng.NextDouble()-.5)*.12;var biasY=(rng.NextDouble()-.5)*.12;
//     foreach(var row in data["gaze_samples"]) {
//         if(row["screen_x_normalized"] is not {} px || row["screen_y_normalized"] is not {} py)continue;
//         var x=px.GetValue<double>()+biasX+(rng.NextDouble()-.5)*.025;
//         var y=py.GetValue<double>()+biasY+(rng.NextDouble()-.5)*.025;
//         row["screen_x_normalized"]=x;row["screen_y_normalized"]=y;
//         var calibration = data["calibration_runs"].Single(c => c["id"]!.GetValue<string>() == row["calibration_run_id"]!.GetValue<string>());
//         var artifact = calibration["artifact_json"]!;
//         var a = artifact["xCoefficients"]!.AsArray().Select(v => v!.GetValue<double>()).ToArray();
//         var b = artifact["yCoefficients"]!.AsArray().Select(v => v!.GetValue<double>()).ToArray();
//         var determinant = a[1] * b[2] - b[1] * a[2];
//         row["gaze_yaw_radians"] = ((x-a[0])*b[2] - (y-b[0])*a[2]) / determinant;
//         row["gaze_pitch_radians"] = (a[1]*(y-b[0]) - b[1]*(x-a[0])) / determinant;
//         var mx=Math.Clamp(x,0,1);var my=Math.Clamp(y,0,1);
//         var inside=Math.Sqrt(Math.Pow(x-mx,2)+Math.Pow(y-my,2))<=.15 && row["raw_is_valid"]!.GetValue<bool>();
//         row["is_inside_measured_area"]=inside;row["measured_x_normalized"]=inside?JsonValue.Create(mx):null;row["measured_y_normalized"]=inside?JsonValue.Create(my):null;
//         row["zone2x2"]=inside?$"{(mx>=.5?1:0)}:{(my>=.5?1:0)}":null;
//         row["zone3x3"]=inside?$"{Math.Min(2,(int)(mx*3))}:{Math.Min(2,(int)(my*3))}":null;
//     }
//     foreach(var table in new[]{"browser_telemetry_events","gaze_samples","dom_feature_snapshots"})
//         foreach(var group in data[table].GroupBy(x=>x["telemetry_stream_id"]!.GetValue<string>())) {
//             long seq=0;foreach(var row in group.OrderBy(x=>x["client_wall_clock_at"]!.GetValue<string>()))row["sequence_number"]=++seq;
//             var stream=data["telemetry_streams"].Single(x=>x["id"]!.GetValue<string>()==group.Key);
//             if(table=="dom_feature_snapshots") {stream["highest_accepted_dom_snapshot_sequence"]=seq;stream["final_dom_snapshot_sequence_number"]=seq;}
//             else {stream["highest_accepted_sequence"]=seq;stream["final_sequence_number"]=seq;}
//         }
//     foreach(var assessment in data["post_task_workload_assessments"]) {
//         var center=15+rng.Next(70);var scores=new List<int>();
//         foreach(var field in new[]{"mental_demand","physical_demand","temporal_demand","performance","effort","frustration"}) {
//             var score=Math.Clamp(center+rng.Next(-18,19),0,100);assessment[field]=score;scores.Add(score);
//         }
//         assessment["raw_score"]=scores.Average(); // Synthetic labels independent of metrics; never fit an empirical formula on these.
//     }
//     foreach(var table in new[]{"participants","sessions","session_interface_executions","session_task_executions","calibration_runs","telemetry_streams","telemetry_clock_epochs","clock_probe_observations","browser_telemetry_events","dom_feature_snapshots","gaze_samples","session_task_step_results","post_task_workload_assessments"}) {
//         foreach(var row in data[table])if(row.ContainsKey("content_hash")){row.Remove("content_hash");row["content_hash"]=Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(row.ToJsonString())));}
//         if(data[table].Count==0)continue;
//         await using var insert=new NpgsqlCommand($"insert into {table} select * from jsonb_populate_recordset(null::{table},@rows)",connection,tx);
//         insert.Parameters.AddWithValue("rows",NpgsqlDbType.Jsonb,JsonSerializer.Serialize(data[table]));
//         await insert.ExecuteNonQueryAsync();
//     }
//     newTasks.AddRange(data["session_task_executions"].Select(x=>Guid.Parse(x["id"]!.GetValue<string>())));
//     manifest.Add(new JsonObject{["sessionId"]=map[sid.ToString()],["sourceSessionId"]=sid.ToString(),["participant"]=$"P-SYNTHSEP26{index+1:00}",["simulatedStart"]=targetStart.ToString("O"),["timeScale"]=scale});
//     Console.WriteLine($"Prepared synthetic {index+1}/23");
// }
// await tx.CommitAsync();
// Directory.CreateDirectory("artifacts/synthetic");
// await File.WriteAllTextAsync("artifacts/synthetic/manifest.json",new JsonObject{["batch"]=batch,["generatedAt"]=generated.ToString("O"),["sessions"]=manifest}.ToJsonString(new(){WriteIndented=true}));
// await using var db=new CognitiveLoadDbContext(new DbContextOptionsBuilder<CognitiveLoadDbContext>().UseNpgsql(connectionString).Options);
// foreach(var id in newTasks)await new TaskMetricService(db,new MetricCalculator(),TimeProvider.System,new HttpContextAccessor()).CalculateAsync(id,default);
// Console.WriteLine($"Committed {manifest.Count} explicitly synthetic sessions; metrics calculated from generated telemetry.");
