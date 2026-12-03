using System.Text.Json;
using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Infrastructure.Metrics;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

// Explicitly scoped, dry run by default. Reassesses gaze quality without reselecting references.
if (args.Length < 2 || !Guid.TryParse(args[1], out var experimentId))
    throw new ArgumentException("Usage: RefreshGazeQuality <repository-root> <experiment-id> [--apply]");
var root = Path.GetFullPath(args[0]);
using var settings = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "src/CognitiveLoad.Api/appsettings.json")));
var connection = settings.RootElement.GetProperty("ConnectionStrings").GetProperty("CognitiveLoadDatabase").GetString();
var options = new DbContextOptionsBuilder<CognitiveLoadDbContext>().UseNpgsql(connection).Options;
await using var lookup = new CognitiveLoadDbContext(options);
var owner = await lookup.Experiments.Where(x => x.Id == experimentId).Select(x => EF.Property<Guid?>(x, "OwnerAccountId")).SingleAsync()
    ?? throw new InvalidOperationException("Experiment has no administrator.");
var metrics = await (from metric in lookup.TaskMetricResults.AsNoTracking()
    join task in lookup.SessionTaskExecutions on metric.SessionTaskExecutionId equals task.Id
    join definition in lookup.ExperimentTasks on task.ExperimentTaskId equals definition.Id
    join face in lookup.ExperimentInterfaces on definition.ExperimentInterfaceId equals face.Id
    join experiment in lookup.Experiments on face.ExperimentId equals experiment.Id
    where EF.Property<Guid?>(experiment, "OwnerAccountId") == owner && metric.ValidGazeSampleCount > 0
        && metric.AlgorithmVersion == definition.MetricAlgorithmVersion
    select metric).ToArrayAsync();
var ids = metrics.Where(x => {
    using var doc = JsonDocument.Parse(x.InputsJson);
    return doc.RootElement.TryGetProperty("GazeQualityPolicy", out var gaze) && gaze.GetString() != CaptureQuality.PolicyVersion;
}).Select(x => x.Id).ToArray();
Console.WriteLine($"Selected {ids.Length} metric results for gaze-quality reassessment. Apply={args.Contains("--apply")}");
if (!args.Contains("--apply")) return;
var changed = 0;
foreach (var id in ids)
{
    await using var db = new CognitiveLoadDbContext(options);
    var metric = await db.TaskMetricResults.SingleAsync(x => x.Id == id);
    var context = await (from task in db.SessionTaskExecutions
        join execution in db.SessionInterfaceExecutions on task.SessionInterfaceExecutionId equals execution.Id
        join session in db.Sessions on execution.SessionId equals session.Id
        join definition in db.ExperimentTasks on task.ExperimentTaskId equals definition.Id
        join face in db.ExperimentInterfaces on definition.ExperimentInterfaceId equals face.Id
        join experiment in db.Experiments on face.ExperimentId equals experiment.Id
        where task.Id == metric.SessionTaskExecutionId
        select new { task.StartedAt, task.FinishedAt, session.IsVerification, ExecutionId = execution.Id, experiment.GazeTrackingPolicy }).SingleAsync();
    if (context.StartedAt is null || context.FinishedAt is null || await db.Set<CognitiveLoad.Domain.Telemetry.TelemetryStream>()
        .AnyAsync(x => x.SessionInterfaceExecutionId == context.ExecutionId && x.Status != CognitiveLoad.Domain.Telemetry.TelemetryStreamStatus.Sealed
            && x.Status != CognitiveLoad.Domain.Telemetry.TelemetryStreamStatus.Revoked)) continue;
    var samples = await db.Set<CognitiveLoad.Domain.Telemetry.GazeSample>().AsNoTracking()
        .Where(x => x.SessionTaskExecutionId == metric.SessionTaskExecutionId)
        .Select(x => new GazeMetricSample(x.ClientWallClockAt, x.RawIsValid && x.CalibratedIsValid == true,
            x.IsInsideMeasuredArea == true, x.MeasuredXNormalized, x.MeasuredYNormalized, x.SequenceNumber)).ToArrayAsync();
    var expected = !context.IsVerification && (context.GazeTrackingPolicy == CognitiveLoad.Domain.Experiments.GazeTrackingPolicy.Required
        || await db.Set<CognitiveLoad.Domain.Telemetry.TelemetryStream>().AnyAsync(x => x.SessionInterfaceExecutionId == context.ExecutionId
            && x.ProducerType == CognitiveLoad.Domain.Telemetry.ProducerType.EyeTracking));
    var assessment = GazeQualityRefresh.Evaluate(metric.InputsJson, metric.QualityFlags,
        CaptureQuality.Gaze(samples, context.StartedAt.Value, context.FinishedAt.Value), expected);
    db.Entry(metric).CurrentValues.SetValues(new { assessment.InputsJson, assessment.QualityFlags, CalculatedAt = DateTimeOffset.UtcNow });
    await db.SaveChangesAsync();
    changed++;
}
Console.WriteLine($"Gaze-quality reassessment complete. Updated={changed}; skipped={ids.Length-changed}.");
