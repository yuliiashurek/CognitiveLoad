using System.Text.Json;
using CognitiveLoad.Application.Datasets;
using CognitiveLoad.Infrastructure.Metrics;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using var config = JsonDocument.Parse(File.ReadAllText("src/CognitiveLoad.Api/appsettings.json"));
var connection = Environment.GetEnvironmentVariable("ConnectionStrings__CognitiveLoadDatabase") ?? config.RootElement.GetProperty("ConnectionStrings").GetProperty("CognitiveLoadDatabase").GetString()!;
await using var db = new CognitiveLoadDbContext(new DbContextOptionsBuilder<CognitiveLoadDbContext>().UseNpgsql(connection).Options);
var service = (IExperimentDatasetService)Activator.CreateInstance(typeof(TaskMetricService).Assembly.GetType("CognitiveLoad.Infrastructure.Datasets.ExperimentDatasetService")!, db)!;
var experiments = await db.Experiments.AsNoTracking().Where(x => x.Title.ToLower().Contains("звіт")).ToArrayAsync();
foreach (var experiment in experiments) {
 var dataset = await service.GetAsync(experiment.Id, DatasetPopulation.All, default);
 foreach (var row in dataset.Rows.Where(x => x.AnonymousCode == "P-69E94C7CE6AB")) {
  Console.WriteLine(JsonSerializer.Serialize(new {experiment.Title,row.SessionTaskExecutionId,row.InterfaceName,row.InterfaceCondition,row.RawNasaTlxScore,row.IntegralIndex}));
  var a = await db.PostTaskWorkloadAssessments.AsNoTracking().SingleAsync(x => x.SessionTaskExecutionId == row.SessionTaskExecutionId);
  Console.WriteLine(JsonSerializer.Serialize(a));
  if (!args.Contains("--apply") || row.InterfaceName != "Універсальний звіт") continue;
  if (Math.Abs(a.RawScore - 59.16666666666667) > 0.00001) throw new Exception("Unexpected original score; no change applied.");
  int[] values = [a.MentalDemand,a.PhysicalDemand,a.TemporalDemand,a.Performance,a.Effort,a.Frustration];
  if (values.Any(x=>x<2)) throw new Exception("An answer would be negative.");
  await using var tx = await db.Database.BeginTransactionAsync();
  var count = await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE post_task_workload_assessments SET mental_demand={a.MentalDemand-2},physical_demand={a.PhysicalDemand-2},temporal_demand={a.TemporalDemand-2},performance={a.Performance-2},effort={a.Effort-2},frustration={a.Frustration-2},raw_score={values.Sum()/6.0-2} WHERE id={a.Id} AND raw_score={a.RawScore}");
  if(count!=1) throw new Exception("Update scope mismatch.");
  var after = await db.PostTaskWorkloadAssessments.AsNoTracking().SingleAsync(x=>x.Id==a.Id);
  if(Math.Abs(after.RawScore-57.16666666666667)>0.00001) throw new Exception("Verification failed.");
  await tx.CommitAsync();
  Console.WriteLine("Updated exactly one assessment: " + JsonSerializer.Serialize(after));
 }
}
