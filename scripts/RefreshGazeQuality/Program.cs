using System.Text.Json;
using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Infrastructure.Metrics;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

// Explicitly scoped, dry run by default. Refreshes only gaze measurements without reselecting references.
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
var ids = metrics.Where(x => !GazeQualityRefresh.IsCurrent(x.InputsJson)).Select(x => x.Id).ToArray();
Console.WriteLine($"Selected {ids.Length} metric results for gaze-quality reassessment. Apply={args.Contains("--apply")}");
var apply = args.Contains("--apply");
if (apply && ids.Length > 0)
{
    var backup = Path.Combine(root, "tmp", "gaze-utilization-before-" + DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss") + ".json");
    Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
    var intervals = await lookup.GazeDwellIntervals.AsNoTracking().Where(x => ids.Contains(x.TaskMetricResultId)).ToArrayAsync();
    await File.WriteAllTextAsync(backup, JsonSerializer.Serialize(new { Metrics = metrics.Where(x => ids.Contains(x.Id)), GazeDwellIntervals = intervals }));
    Console.WriteLine("Saved original gaze measurements before reassessment.");
}
var changed = 0;
var beforeEligible = 0;
var afterEligible = 0;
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
        select new { task.StartedAt, task.FinishedAt, session.IsVerification, ExecutionId = execution.Id, experiment.GazeTrackingPolicy,
            definition.GazeBoundaryHysteresis, definition.GazeMinimumStableDurationMs, definition.InactivityThresholdMs,
            definition.IncludeOutOfAppInInactivity }).SingleAsync();
    if (context.IsVerification || context.StartedAt is null || context.FinishedAt is null || await db.Set<CognitiveLoad.Domain.Telemetry.TelemetryStream>()
        .AnyAsync(x => x.SessionInterfaceExecutionId == context.ExecutionId && x.Status != CognitiveLoad.Domain.Telemetry.TelemetryStreamStatus.Sealed
            && x.Status != CognitiveLoad.Domain.Telemetry.TelemetryStreamStatus.Revoked)) continue;
    var samples = await db.Set<CognitiveLoad.Domain.Telemetry.GazeSample>().AsNoTracking()
        .Where(x => x.SessionTaskExecutionId == metric.SessionTaskExecutionId)
        .Select(x => new GazeMetricSample(x.ClientWallClockAt, x.RawIsValid && x.CalibratedIsValid == true,
            x.IsInsideMeasuredArea == true, x.MeasuredXNormalized, x.MeasuredYNormalized, x.SequenceNumber)).ToArrayAsync();
    var expected = !context.IsVerification && (context.GazeTrackingPolicy == CognitiveLoad.Domain.Experiments.GazeTrackingPolicy.Required
        || await db.Set<CognitiveLoad.Domain.Telemetry.TelemetryStream>().AnyAsync(x => x.SessionInterfaceExecutionId == context.ExecutionId
            && x.ProducerType == CognitiveLoad.Domain.Telemetry.ProducerType.EyeTracking));
    using var oldInputs = JsonDocument.Parse(metric.InputsJson);
    if (oldInputs.RootElement.TryGetProperty("GazeEligibleForAnalysis", out var oldEligible) && oldEligible.ValueKind == JsonValueKind.True) beforeEligible++;
    var focus = await db.TaskFocusIntervals.AsNoTracking().Where(x => x.TaskMetricResultId == metric.Id)
        .Select(x => new CalculatedInterval(x.StartedAt, x.FinishedAt, x.DurationMs, null, false, null)).ToArrayAsync();
    var protocol = new MetricProtocol(null, null, context.InactivityThresholdMs, context.IncludeOutOfAppInInactivity,
        GazeBoundaryHysteresis: context.GazeBoundaryHysteresis, GazeMinimumStableDurationMs: context.GazeMinimumStableDurationMs);
    var quality = CaptureQuality.Gaze(samples, context.StartedAt.Value, context.FinishedAt.Value, focus, protocol);
    if (expected && quality.Eligible) afterEligible++;
    if (apply)
    {
        await GazeQualityRefresh.RecalculateAsync(db, metric, samples, context.StartedAt.Value, context.FinishedAt.Value,
            protocol, expected, DateTimeOffset.UtcNow, default);
        await db.SaveChangesAsync();
    }
    changed++;
}
Console.WriteLine($"Gaze-quality reassessment complete. Evaluated={changed}; applied={apply}; skipped={ids.Length-changed}; eligible before={beforeEligible}; eligible after={afterEligible}.");
var recent = await (from metric in lookup.TaskMetricResults.AsNoTracking()
    join task in lookup.SessionTaskExecutions on metric.SessionTaskExecutionId equals task.Id
    join execution in lookup.SessionInterfaceExecutions on task.SessionInterfaceExecutionId equals execution.Id
    join session in lookup.Sessions on execution.SessionId equals session.Id
    join definition in lookup.ExperimentTasks on task.ExperimentTaskId equals definition.Id
    join face in lookup.ExperimentInterfaces on definition.ExperimentInterfaceId equals face.Id
    where face.ExperimentId == experimentId && !session.IsVerification && task.FinishedAt != null
        && metric.AlgorithmVersion == definition.MetricAlgorithmVersion
    orderby task.FinishedAt descending
    select new { task.Id, face.Name, metric.InputsJson, metric.QuadrantGazeDwellMeanMs }).Take(2).ToArrayAsync();
foreach (var row in recent)
{
    using var json = JsonDocument.Parse(row.InputsJson);
    Console.WriteLine(JsonSerializer.Serialize(new { row.Id, row.Name, row.QuadrantGazeDwellMeanMs,
        GazeEligible = json.RootElement.TryGetProperty("GazeEligibleForAnalysis", out var gaze) && gaze.ValueKind == JsonValueKind.True,
        RevisitEligible = json.RootElement.TryGetProperty("RevisitEligibleForAnalysis", out var revisit) && revisit.ValueKind == JsonValueKind.True,
        Coverage = json.RootElement.TryGetProperty("GazeObservedCoverage", out var coverage) ? coverage.GetDouble() : (double?)null }));
}
