using System.Text.Json;
using System.Text.Encodings.Web;
using CognitiveLoad.Application.Analytics;
using CognitiveLoad.Application.Datasets;
using CognitiveLoad.Domain.Telemetry;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Metrics;
using Microsoft.EntityFrameworkCore;

var root = Path.GetFullPath(args[0]);
using var settings = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "src/CognitiveLoad.Api/appsettings.json")));
var options = new DbContextOptionsBuilder<CognitiveLoadDbContext>().UseNpgsql(settings.RootElement.GetProperty("ConnectionStrings").GetProperty("CognitiveLoadDatabase").GetString()).Options;
await using var db = new CognitiveLoadDbContext(options);
db.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
await using var transaction = await db.Database.BeginTransactionAsync();
await db.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY");
var jsonOptions = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
void Output(string section, object? value) => Console.WriteLine(section + " " + JsonSerializer.Serialize(value, jsonOptions));
var recent = await (from session in db.Sessions
    join link in db.ExperimentAccessLinks on session.ExperimentAccessLinkId equals link.Id
    join experiment in db.Experiments on link.ExperimentId equals experiment.Id
    where !session.IsVerification
    orderby session.StartedAt descending
    select new { session.Id, session.StartedAt, session.FinishedAt, session.Status, ExperimentId = experiment.Id,
        experiment.Title, Owner = EF.Property<Guid?>(experiment, "OwnerAccountId"), TrainingEligible = EF.Property<bool>(session,"TrainingEligible") }).Take(6).ToArrayAsync();
Output("RecentSessions", recent.Select(x => new {x.Id,x.StartedAt,x.FinishedAt,Status=x.Status.ToString(),x.ExperimentId,x.Title,x.TrainingEligible}));
var latest = recent.First();
var service = (IExperimentDatasetService)Activator.CreateInstance(typeof(CognitiveLoadDbContext).Assembly.GetType("CognitiveLoad.Infrastructure.Datasets.ExperimentDatasetService")!, db)!;
var dataset = await service.GetAsync(latest.ExperimentId, DatasetPopulation.Normal, default);
var selected = dataset.Rows.Where(x => x.SessionId == latest.Id).OrderBy(x => x.ExecutionOrder).ToArray();
Output("LatestRows", selected.Select(x => new { x.SessionTaskExecutionId,x.ExperimentInterfaceId,x.InterfaceCondition,x.ExecutionOrder,x.StartedAt,x.FinishedAt,x.TaskSuccess,x.TaskResult,x.TechnicalFailure,x.TaskCompletionTime,x.ReferenceActiveTimeMs,x.RelativeTaskCompletionTime,x.WeightedErrorRate,x.RevisitRate,x.InteractionOverhead,x.InactivityRatio,x.RelativeMousePathLength,x.QuadrantGazeDwellDuration,x.GazeMetricMethod,x.GazeMedianIntervalMs,x.GazeObservedCoverage,x.ScreenObservationCoverage,x.GazeEligibleForAnalysis,x.RevisitEligibleForAnalysis,x.MeaningfulActionCount,x.ReferenceActionCount,x.ErrorCount,x.InactivityDuration,x.OutOfAppDuration,x.BrowserEventCount,x.GazeSampleCount,x.ValidGazeSampleCount,x.GazeDwellCount,x.QualityFlags,x.RawNasaTlxScore,x.NasaMentalDemand,x.NasaPhysicalDemand,x.NasaTemporalDemand,x.NasaPerformance,x.NasaEffort,x.NasaFrustration,x.IntegralIndex,x.IntegralIndexMetricCount,x.IntegralIndexStatus,x.IntegralIndexNote,x.TrainingEligible }));
foreach(var row in selected)
{
    var metric = await db.TaskMetricResults.Where(x => x.SessionTaskExecutionId == row.SessionTaskExecutionId && x.AlgorithmVersion == row.MetricAlgorithmVersion).SingleOrDefaultAsync();
    if(metric is null) continue;
    using var inputs = JsonDocument.Parse(metric.InputsJson);
    Output("MetricMetadata",new {row.SessionTaskExecutionId,metric.CalculatedAt,Metadata=inputs.RootElement.EnumerateObject().Where(x => x.Name.StartsWith("Gaze") || x.Name.Contains("Policy") || x.Name == "StepReferences" || x.Name == "OutcomeEvidence").ToDictionary(x=>x.Name,x=>x.Value.Clone())});
    var gaze = await db.Set<GazeSample>().Where(x=>x.SessionTaskExecutionId==row.SessionTaskExecutionId).OrderBy(x=>x.ClientWallClockAt).Select(x=>new {x.ClientWallClockAt,x.RawIsValid,x.CalibratedIsValid,x.IsInsideMeasuredArea,x.InvalidReason}).ToArrayAsync();
    var gaps = gaze.Zip(gaze.Skip(1)).Select(x => (x.Second.ClientWallClockAt-x.First.ClientWallClockAt).TotalMilliseconds).ToArray();
    Output("GazeDiagnostics",new {row.SessionTaskExecutionId,Count=gaze.Length,RawValid=gaze.Count(x=>x.RawIsValid),Inside=gaze.Count(x=>x.IsInsideMeasuredArea==true), InvalidReasons=gaze.Where(x=>!x.RawIsValid).GroupBy(x=>x.InvalidReason??"unspecified").Select(x=>new {Reason=x.Key,Count=x.Count()}),MaximumGapMs=gaps.Length>0?gaps.Max():0,GapsOver1s=gaps.Count(x=>x>1000),GapsOver5s=gaps.Count(x=>x>5000)});
    var dwell = await db.GazeDwellIntervals.Where(x=>x.TaskMetricResultId==metric.Id).ToArrayAsync();
    Output("DwellDiagnostics",new {row.SessionTaskExecutionId,DurationMs=dwell.Sum(x=>x.DurationMs),Quadrants=dwell.GroupBy(x=>x.Quadrant).Select(x=>new {Quadrant=x.Key,Count=x.Count(),DurationMs=x.Sum(x=>x.DurationMs)})});
    var events = await db.Set<BrowserTelemetryEvent>().Where(x=>x.SessionTaskExecutionId==row.SessionTaskExecutionId).ToArrayAsync();
    Output("EventTypes",new {row.SessionTaskExecutionId,Types=events.GroupBy(x=>x.EventType).Select(x=>new {Type=x.Key,Count=x.Count()})});
}
var streams = await db.Set<TelemetryStream>().Where(x=>x.SessionId==latest.Id).ToArrayAsync();
foreach(var stream in streams)
{
    var seq = stream.ProducerType == ProducerType.Browser
        ? await db.Set<BrowserTelemetryEvent>().Where(x=>x.TelemetryStreamId==stream.Id).Select(x=>x.SequenceNumber).Order().ToArrayAsync()
        : await db.Set<GazeSample>().Where(x=>x.TelemetryStreamId==stream.Id).Select(x=>x.SequenceNumber).Order().ToArrayAsync();
    Output("Stream",new {stream.SessionInterfaceExecutionId,Producer=stream.ProducerType.ToString(),stream.ProducerVersion,Status=stream.Status.ToString(),stream.IsIncomplete,stream.DomSnapshotsIncomplete,stream.HighestAcceptedSequence,stream.FinalSequenceNumber,Count=seq.Length,Min=seq.FirstOrDefault(),Max=seq.LastOrDefault(),Gaps=seq.Zip(seq.Skip(1)).Count(x=>x.Second!=x.First+1)});
}
if(latest.Owner is Guid owner)
{
    var allRows = new List<CognitiveLoad.Application.Models.ExperimentDatasetRow>();
    var experimentIds = await db.Experiments.Where(x=>EF.Property<Guid?>(x,"OwnerAccountId")==owner).Select(x=>x.Id).ToArrayAsync();
    foreach(var id in experimentIds) allRows.AddRange((await service.GetAsync(id,DatasetPopulation.Normal,default)).Rows);
    var versions=await db.Set<WorkloadModelVersion>().Where(x=>x.AdministratorId==owner).OrderByDescending(x=>x.CreatedAt).ToArrayAsync();
    Output("RecentTraining",versions.Take(5).Select(x=>new {x.Id,x.MetricCount,x.Status,x.CreatedAt,x.FeatureVersion,x.Reason,x.ValidationJson}));
    foreach(var count in new[]{7,8})
    {
        bool Valid(CognitiveLoad.Application.Models.ExperimentDatasetRow r)=>!r.IsVerification&&!r.TechnicalFailure&&r.FinishedAt.HasValue&&r.IntegralIndexStatus is "awaiting-model" or "versioned" or "insufficient-interface-passages" or "missing-gaze";
        var eligible=allRows.Where(x=>Valid(x)&&x.TrainingEligible&&x.ParticipantAccountId.HasValue&&x.RevisitEligibleForAnalysis==true&&x.RawNasaTlxScore is >=0 and <=100&&RelativeWorkloadModel.Features(x,count,out _)).ToArray();
        var version=versions.FirstOrDefault(x=>x.MetricCount==count&&x.FeatureVersion==RelativeWorkloadModel.FeatureVersion&&x.ValidationJson.Contains(WorkloadTrainingService.TrainingPolicyVersion,StringComparison.Ordinal));
        var seen=version==null?new HashSet<Guid>():(JsonSerializer.Deserialize<Guid[]>(version.SeenExecutionIdsJson)??[]).ToHashSet();
        var unseen=eligible.Count(x=>!seen.Contains(x.SessionTaskExecutionId));
        Output("TrainingCount",new {MetricCount=count,Eligible=eligible.Length,Unseen=unseen,NeededToNextFive=Math.Max(0,5-unseen),LatestRowsEligible=selected.Select(x=>new{x.SessionTaskExecutionId,Eligible=eligible.Any(e=>e.SessionTaskExecutionId==x.SessionTaskExecutionId)})});
    }
}
