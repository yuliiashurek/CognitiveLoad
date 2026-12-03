using System.Text.Json;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Metrics;
using Microsoft.EntityFrameworkCore;
using var config = JsonDocument.Parse(File.ReadAllText("src/CognitiveLoad.Api/appsettings.json"));
var connection = Environment.GetEnvironmentVariable("ConnectionStrings__CognitiveLoadDatabase") ?? config.RootElement.GetProperty("ConnectionStrings").GetProperty("CognitiveLoadDatabase").GetString()!;
await using var db = new CognitiveLoadDbContext(new DbContextOptionsBuilder<CognitiveLoadDbContext>().UseNpgsql(connection).Options);
var versions=await db.Set<WorkloadModelVersion>().AsNoTracking().Where(x=>x.Status!="LegacyPreserved").OrderByDescending(x=>x.CreatedAt).ToArrayAsync();
foreach(var v in versions) Console.WriteLine(JsonSerializer.Serialize(new {v.Id,v.MetricCount,v.Status,v.CreatedAt,v.ValidationJson,Train=JsonSerializer.Deserialize<Guid[]>(v.TrainingExecutionIdsJson)!.Length,Seen=JsonSerializer.Deserialize<Guid[]>(v.SeenExecutionIdsJson)!.Length}));
