using System.Text.Json;
using CognitiveLoad.Application.Analytics;
using CognitiveLoad.Application.Datasets;
using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Metrics;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

if (args.Length < 2) throw new ArgumentException("Usage: RefreshObservationQuality <project-root> <experiment-id> [--apply] [--train]");
var root = Path.GetFullPath(args[0]);
var experimentId = Guid.Parse(args[1]);
var apply = args.Contains("--apply");
using var settings = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "src/CognitiveLoad.Api/appsettings.json")));
var options = new DbContextOptionsBuilder<CognitiveLoadDbContext>().UseNpgsql(settings.RootElement.GetProperty("ConnectionStrings").GetProperty("CognitiveLoadDatabase").GetString()).Options;
await using var lookup = new CognitiveLoadDbContext(options);
var owner = await lookup.Experiments.Where(x => x.Id == experimentId).Select(x => EF.Property<Guid?>(x, "OwnerAccountId")).SingleAsync()
    ?? throw new InvalidOperationException("Experiment has no owner.");
var metrics = await (from metric in lookup.TaskMetricResults.AsNoTracking()
    join task in lookup.SessionTaskExecutions on metric.SessionTaskExecutionId equals task.Id
    join execution in lookup.SessionInterfaceExecutions on task.SessionInterfaceExecutionId equals execution.Id
    join session in lookup.Sessions on execution.SessionId equals session.Id
    join definition in lookup.ExperimentTasks on task.ExperimentTaskId equals definition.Id
    join face in lookup.ExperimentInterfaces on definition.ExperimentInterfaceId equals face.Id
    join experiment in lookup.Experiments on face.ExperimentId equals experiment.Id
    where EF.Property<Guid?>(experiment, "OwnerAccountId") == owner && !session.IsVerification
        && metric.AlgorithmVersion == definition.MetricAlgorithmVersion
    select metric).ToArrayAsync();
var selected = metrics.Where(x => !RevisitQualityRefresh.IsCurrent(x.InputsJson)).ToArray();
Console.WriteLine($"Selected={selected.Length}; Apply={apply}");
if (!apply) return;
if (selected.Length > 0)
{
    Directory.CreateDirectory(Path.Combine(root, "tmp"));
    await File.WriteAllTextAsync(Path.Combine(root, "tmp", "observation-quality-before-" + DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss") + ".json"), JsonSerializer.Serialize(selected));
}
var changed = 0;
foreach (var metric in selected)
{
    await using var db = new CognitiveLoadDbContext(options);
    var service = new TaskMetricService(db, new MetricCalculator(), TimeProvider.System, new HttpContextAccessor());
    if (await service.RefreshRevisitAsync(metric.SessionTaskExecutionId, default)) changed++;
}
Console.WriteLine($"Refreshed={changed}; Skipped={selected.Length - changed}");
var datasets = (IExperimentDatasetService)Activator.CreateInstance(typeof(CognitiveLoadDbContext).Assembly.GetType("CognitiveLoad.Infrastructure.Datasets.ExperimentDatasetService")!, lookup)!;
if (args.Contains("--train")) await new WorkloadTrainingService(lookup, datasets).RunAsync(default);
var allRows = new List<CognitiveLoad.Application.Models.ExperimentDatasetRow>();
foreach (var id in await lookup.Experiments.Where(x => EF.Property<Guid?>(x, "OwnerAccountId") == owner).Select(x => x.Id).ToArrayAsync())
    allRows.AddRange((await datasets.GetAsync(id, DatasetPopulation.Normal, default)).Rows);
var versions = await lookup.Set<WorkloadModelVersion>().AsNoTracking().Where(x => x.AdministratorId == owner).OrderByDescending(x => x.CreatedAt).ToArrayAsync();
foreach (var count in new[] { 7, 8 })
{
    var eligible = allRows.Where(r => !r.IsVerification && !r.TechnicalFailure && r.FinishedAt.HasValue
        && r.IntegralIndexStatus is "awaiting-model" or "versioned" or "insufficient-interface-passages" or "missing-gaze"
        && r.TrainingEligible && r.ParticipantAccountId.HasValue && r.RawNasaTlxScore is >= 0 and <= 100
        && RelativeWorkloadModel.Features(r, count, out _)).ToArray();
    var latest = versions.FirstOrDefault(x => x.MetricCount == count && x.FeatureVersion == RelativeWorkloadModel.FeatureVersion
        && x.ValidationJson.Contains(WorkloadTrainingService.TrainingPolicyVersion, StringComparison.Ordinal));
    var seen = latest is null ? new HashSet<Guid>() : (JsonSerializer.Deserialize<Guid[]>(latest.SeenExecutionIdsJson) ?? []).ToHashSet();
    var unseen = eligible.Count(x => !seen.Contains(x.SessionTaskExecutionId));
    Console.WriteLine(JsonSerializer.Serialize(new { MetricCount = count, Eligible = eligible.Length, Unseen = unseen, Needed = Math.Max(0, 5 - unseen) }));
}
var recent = allRows.Where(x => x.ExperimentId == experimentId).OrderByDescending(x => x.FinishedAt).Take(4);
foreach (var row in recent) Console.WriteLine(JsonSerializer.Serialize(new { row.SessionTaskExecutionId, row.FinishedAt,
    row.TaskSuccess, row.RevisitRate, row.TotalStateVisits, row.RevisitEligibleForAnalysis, row.ScreenObservationCoverage,
    row.GazeEligibleForAnalysis, row.QuadrantGazeDwellDuration, row.IntegralIndexMetricCount, row.IntegralIndexStatus }));
