using System.Text.Json;
using CognitiveLoad.Application.Common;
using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Application.HostedInterfaces;
using CognitiveLoad.Application.Models;
using CognitiveLoad.Domain.Metrics;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Domain.Telemetry;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Metrics;

public sealed class TaskMetricService(
    CognitiveLoadDbContext db,
    IMetricCalculator calculator,
    TimeProvider timeProvider, Microsoft.AspNetCore.Http.IHttpContextAccessor accessor) : ITaskMetricService
{
    public async Task<IReadOnlyList<MetricsReviewSummaryView>> ListRecentAsync(int limit, CancellationToken ct)
    {
        var owner=Guid.TryParse(accessor.HttpContext?.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value,out var ownerId)?ownerId:(Guid?)null;
        var taskIds=db.ExperimentTasks.Join(db.ExperimentInterfaces,t=>t.ExperimentInterfaceId,i=>i.Id,(t,i)=>new {t.Id,i.ExperimentId})
            .Join(db.Experiments,x=>x.ExperimentId,e=>e.Id,(x,e)=>new {x.Id,Owner=EF.Property<Guid?>(e,"OwnerAccountId")})
            .Where(x=>x.Owner==owner).Select(x=>x.Id);
        var rows = await db.SessionTaskExecutions.AsNoTracking()
            .Where(x=>taskIds.Contains(x.ExperimentTaskId))
            .Where(x => x.Status == TaskExecutionStatus.Completed || x.Status == TaskExecutionStatus.Failed)
            .OrderByDescending(x => x.FinishedAt).Take(Math.Clamp(limit, 1, 100))
            .Select(x => new { x.Id, x.ExperimentTaskId, x.SessionInterfaceExecutionId, x.Status, x.FinishedAt })
            .ToListAsync(ct);
        var result = new List<MetricsReviewSummaryView>();
        foreach (var row in rows)
        {
            var task = await db.ExperimentTasks.AsNoTracking().SingleAsync(x => x.Id == row.ExperimentTaskId, ct);
            var interfaceExecution = await db.SessionInterfaceExecutions.AsNoTracking().SingleAsync(x => x.Id == row.SessionInterfaceExecutionId, ct);
            var session = await db.Sessions.AsNoTracking().SingleAsync(x => x.Id == interfaceExecution.SessionId, ct);
            var participant = await db.Participants.AsNoTracking().SingleAsync(x => x.Id == session.ParticipantId, ct);
            result.Add(new(row.Id, participant.AnonymousCode, task.Title, row.Status.ToString(), row.FinishedAt));
        }
        return result;
    }

    public async Task CalculateAsync(Guid taskExecutionId, CancellationToken ct)
    {
        var context = await LoadContextAsync(taskExecutionId, ct);
        if (context.Execution.Status is not (TaskExecutionStatus.Completed or TaskExecutionStatus.Failed)) return;
        var interfaceExecutionId = context.Execution.SessionInterfaceExecutionId;
        if (await db.Set<TelemetryStream>().AsNoTracking().AnyAsync(stream =>
            stream.SessionInterfaceExecutionId == interfaceExecutionId
            && stream.Status != TelemetryStreamStatus.Sealed
            && stream.Status != TelemetryStreamStatus.Revoked, ct)) return;
        var existing = await db.TaskMetricResults.SingleOrDefaultAsync(x => x.SessionTaskExecutionId == taskExecutionId
            && x.AlgorithmVersion == context.Task.MetricAlgorithmVersion, ct);
        if (existing is not null && JsonDocument.Parse(existing.InputsJson).RootElement.TryGetProperty("ContextPolicyVersion", out var policy) && policy.GetInt32() >= 4) return;

        var timeline = await TimelineAsync(taskExecutionId, ct);
        var outcomeEvents = await db.Set<BrowserTelemetryEvent>().AsNoTracking()
            .Where(x => x.SessionTaskExecutionId == taskExecutionId && x.EventType == "state-changed")
            .OrderBy(x => x.SequenceNumber).Select(x => x.Payload).ToListAsync(ct);
        var outcomeEvidence = outcomeEvents.Select(payload => {
            using var doc = JsonDocument.Parse(payload);
            return new { StepId = Text(doc.RootElement, "stepId"), Method = Text(doc.RootElement, "verificationMethod"),
                Similarity = Number(doc.RootElement, "verificationScore") };
        }).Where(x => x.Method != null).ToArray();
        var inferenceFlag = outcomeEvidence.Any(x => x.Method != "reviewed-assertions")
            ? MetricQualityFlag.AutomaticResultInference : MetricQualityFlag.None;
        var pointers = await db.Set<BrowserTelemetryEvent>().AsNoTracking()
            .Where(x => x.SessionTaskExecutionId == taskExecutionId && x.EventType == "pointer")
            .OrderBy(x => x.ClientWallClockAt).ThenBy(x => x.SequenceNumber).ToListAsync(ct);
        var gazeRows = await db.Set<GazeSample>().AsNoTracking()
            .Where(x => x.SessionTaskExecutionId == taskExecutionId)
            .OrderBy(x => x.ClientWallClockAt).ToListAsync(ct);

        var definition = await db.ExperimentInterfaces.AsNoTracking()
            .SingleAsync(x => x.Id == context.Task.ExperimentInterfaceId, ct);
        var survey = SurveyReferenceProtocol.IsSurvey(definition.HostedTemplateKey);
        var artifactKey = definition.HostedTemplateKey ?? $"external:{definition.AllowedOrigin}";
        var artifactVersion = survey ? SurveyReferenceProtocol.ArtifactVersion(definition.VersionLabel) : definition.VersionLabel;
        var reference = await db.ReferenceExecutions.AsNoTracking()
            .Where(x => x.ExperimentTaskId == context.Task.Id && x.ConfirmedAt != null
                && x.ConfirmedAt <= context.Session.StartedAt
                && x.HostedTemplateKey == artifactKey
                && x.InterfaceVersion == artifactVersion)
            .OrderByDescending(x => x.ConfirmedAt).FirstOrDefaultAsync(ct);
        var referenceActions = reference?.ActionCount ?? context.Task.ReferenceMeaningfulActionCount;
        var referenceMouse = reference?.MousePathLength ?? context.Task.ReferenceMousePathLength;
        var referenceCoordinateSystem = reference?.MouseCoordinateSystem ?? MouseCoordinateSystem.NormalizedViewport;

        var protocol = new MetricProtocol(
            referenceActions,
            referenceMouse,
            context.Task.InactivityThresholdMs,
            context.Task.IncludeOutOfAppInInactivity,
            context.Task.MinorErrorWeight,
            context.Task.MajorErrorWeight,
            context.Task.CriticalErrorWeight,
            context.Task.GazeBoundaryHysteresis,
            context.Task.GazeMinimumStableDurationMs,
            context.Task.MetricAlgorithmVersion,
            referenceCoordinateSystem);
        var experiment = await db.Experiments.AsNoTracking().SingleAsync(x => x.Id == definition.ExperimentId, ct);
        var gazeRequested = await db.Set<TelemetryStream>().AnyAsync(x => x.SessionInterfaceExecutionId == interfaceExecutionId && x.ProducerType == ProducerType.EyeTracking, ct);
        var expectGaze = !context.Session.IsVerification && (experiment.GazeTrackingPolicy == GazeTrackingPolicy.Required || gazeRequested);
        var calculation = calculator.Calculate(new(
            context.Execution.StartedAt!.Value,
            context.Execution.FinishedAt,
            context.Execution.Status == TaskExecutionStatus.Completed
                && (survey ? context.Execution.ResultValidity == TaskResultValidity.Success
                    : context.Execution.ResultValidity != TaskResultValidity.IncorrectResult),
            timeline.Any(x => x.EventType == "technical-failure"),
            protocol,
            timeline.Select(ToMetricEvent).ToArray(),
            pointers.Select(ToMouseSample).ToArray(),
            gazeRows.Select(x => new GazeMetricSample(x.ClientWallClockAt, x.RawIsValid && x.CalibratedIsValid == true,
                x.IsInsideMeasuredArea == true, x.MeasuredXNormalized, x.MeasuredYNormalized, x.SequenceNumber)).ToArray(), !context.Session.IsVerification, expectGaze));

        var result = new TaskMetricResult
        {
            Id = existing?.Id ?? Guid.NewGuid(),
            SessionTaskExecutionId = taskExecutionId,
            AlgorithmVersion = protocol.AlgorithmVersion,
            CalculatedAt = timeProvider.GetUtcNow(),
            TaskCompletionTimeMs = calculation.TaskCompletionTimeMs,
            WeightedErrorRate = calculation.WeightedErrorRate,
            TaskSuccess = calculation.TaskSuccess,
            RevisitRate = calculation.RevisitRate,
            InteractionOverhead = calculation.InteractionOverhead,
            InactivityRatio = calculation.InactivityRatio,
            ActualMousePathLength = calculation.ActualMousePathLength,
            ActualMousePathLengthNormalized = calculation.ActualMousePathLengthNormalized,
            RelativeMousePathLength = calculation.RelativeMousePathLength,
            QuadrantGazeDwellMeanMs = calculation.QuadrantGazeDwellMeanMs,
            MeaningfulActionCount = calculation.MeaningfulActionCount,
            WeightedErrorSum = calculation.WeightedErrorSum,
            DerivedCriticalErrorCount = calculation.DerivedCriticalErrorCount,
            StateVisitCount = calculation.StateSequence.Count,
            UniqueStateCount = calculation.StateSequence.Distinct(StringComparer.Ordinal).Count(),
            TotalInactivityMs = calculation.InactivityIntervals.Where(x => x.IncludedInMetric).Sum(x => x.DurationMs),
            TotalOutOfAppMs = calculation.FocusIntervals.Sum(x => x.DurationMs),
            MouseSampleCount = pointers.Count,
            ValidGazeSampleCount = gazeRows.Count(x => x.RawIsValid && x.CalibratedIsValid == true && x.IsInsideMeasuredArea == true),
            InvalidGazeSampleCount = calculation.InvalidGazeSamples,
            OutsideMeasuredAreaGazeSampleCount = calculation.OutsideMeasuredAreaGazeSamples,
            QualityFlags = (long)(calculation.QualityFlags | inferenceFlag),
            InputsJson = JsonSerializer.Serialize(new
            {
                ContextPolicyVersion = 4,
                AutomaticResultPolicy = "screen-v3-optimistic",
                OutcomeEvidence = outcomeEvidence,
                calculation.StateSequence,
                ReferenceMeaningfulActions = protocol.ReferenceMeaningfulActionCount,
                ReferenceMousePath = protocol.ReferenceMousePathLength,
                ReferenceMouseCoordinateSystem = protocol.ReferenceMouseCoordinateSystem.ToString(),
                ReferenceExecutionId = reference?.Id,
                MouseFirst = pointers.FirstOrDefault() is { } first ? Point(first) : null,
                MouseLast = pointers.LastOrDefault() is { } last ? Point(last) : null,
                ViewportWidth = pointers.Select(x => PayloadNumber(x.Payload, "viewportWidth")).FirstOrDefault(x => x is > 0),
                ViewportHeight = pointers.Select(x => PayloadNumber(x.Payload, "viewportHeight")).FirstOrDefault(x => x is > 0),
                DevicePixelRatio = pointers.Select(x => PayloadNumber(x.Payload, "devicePixelRatio")).FirstOrDefault(x => x is > 0)
            })
        };
        if (existing is null) db.Add(result);
        else {
            db.Entry(existing).CurrentValues.SetValues(result);
            db.RemoveRange(await db.Set<TaskInactivityInterval>().Where(x => x.TaskMetricResultId == existing.Id).ToListAsync(ct));
            db.RemoveRange(await db.Set<TaskFocusInterval>().Where(x => x.TaskMetricResultId == existing.Id).ToListAsync(ct));
            db.RemoveRange(await db.Set<GazeDwellInterval>().Where(x => x.TaskMetricResultId == existing.Id).ToListAsync(ct));
        }
        db.AddRange(calculation.InactivityIntervals.Select(x => new TaskInactivityInterval
        {
            TaskMetricResultId = result.Id, StartedAt = x.StartedAt, FinishedAt = x.FinishedAt,
            DurationMs = x.DurationMs, Type = x.InactivityType!.Value, IncludedInMetric = x.IncludedInMetric
        }));
        db.AddRange(calculation.FocusIntervals.Select(x => new TaskFocusInterval
        {
            TaskMetricResultId = result.Id, StartedAt = x.StartedAt, FinishedAt = x.FinishedAt, DurationMs = x.DurationMs
        }));
        db.AddRange(calculation.GazeDwellIntervals.Select(x => new GazeDwellInterval
        {
            TaskMetricResultId = result.Id, StartedAt = x.StartedAt, FinishedAt = x.FinishedAt,
            DurationMs = x.DurationMs, Quadrant = x.Quadrant!
        }));
        await db.SaveChangesAsync(ct);
    }

    public async Task<MetricsReviewView> GetReviewAsync(Guid taskExecutionId, MetricsReviewQuery query, CancellationToken ct)
    {
        await CalculateAsync(taskExecutionId, ct);
        var context = await LoadContextAsync(taskExecutionId, ct);
        var result = await db.TaskMetricResults.AsNoTracking().SingleOrDefaultAsync(x =>
            x.SessionTaskExecutionId == taskExecutionId && x.AlgorithmVersion == context.Task.MetricAlgorithmVersion, ct)
            ?? throw new ResourceNotFoundException("Metrics are available after the task reaches a terminal state.");
        var fullTimeline = await TimelineAsync(taskExecutionId, ct);
        var timeline = fullTimeline;
        if (!string.IsNullOrWhiteSpace(query.EventType)) timeline = timeline.Where(x => x.EventType == query.EventType).ToList();
        if (!string.IsNullOrWhiteSpace(query.LogicalStateId)) timeline = timeline.Where(x => x.LogicalStateId == query.LogicalStateId).ToList();
        if (query.ErrorsOnly) timeline = timeline.Where(x => x.EventType == "error").ToList();
        if (query.MouseEvents) timeline = timeline.Where(x => x.EventType is "pointer" or "click" or "scroll").ToList();
        if (query.GazeEvents) timeline = timeline.Where(x => x.EventType == "gaze-sample").ToList();
        if (query.FocusEvents) timeline = timeline.Where(x => x.EventType is "focus-lost" or "focus-restored" or "visibility-changed").ToList();
        var page = Math.Max(1, query.Page); var size = Math.Clamp(query.PageSize, 1, 500);
        var rawPage = timeline.Skip((page - 1) * size).Take(size).Select(ToView).ToArray();
        var flags = (MetricQualityFlag)result.QualityFlags;
        var inactivity = await db.TaskInactivityIntervals.AsNoTracking().Where(x => x.TaskMetricResultId == result.Id).OrderBy(x => x.StartedAt).ToListAsync(ct);
        var focus = await db.TaskFocusIntervals.AsNoTracking().Where(x => x.TaskMetricResultId == result.Id).OrderBy(x => x.StartedAt).ToListAsync(ct);
        var dwell = await db.GazeDwellIntervals.AsNoTracking().Where(x => x.TaskMetricResultId == result.Id).OrderBy(x => x.StartedAt).ToListAsync(ct);
        var metrics = FormulaViews(result, context.Task, fullTimeline, dwell, flags);
        var aggregateResults = await db.TaskMetricResults.AsNoTracking()
            .Where(x => db.SessionTaskExecutions.Any(e => e.Id == x.SessionTaskExecutionId && e.ExperimentTaskId == context.Task.Id
                && db.SessionInterfaceExecutions.Any(i => i.Id == e.SessionInterfaceExecutionId
                    && db.Sessions.Any(s => s.Id == i.SessionId && !s.IsVerification))))
            .Select(x => new { x.TaskSuccess, x.QualityFlags }).ToListAsync(ct);
        var eligibleResults = aggregateResults.Where(x => !((MetricQualityFlag)x.QualityFlags).HasFlag(MetricQualityFlag.TechnicalFailure)).ToArray();
        var successes = eligibleResults.Count(x => x.TaskSuccess);
        return new MetricsReviewView(
            new(context.Session.Id, context.Participant.AnonymousCode, context.Experiment.Title, context.Task.Title,
                taskExecutionId, context.Execution.StartedAt, context.Execution.FinishedAt, result.TaskSuccess,
                flags.HasFlag(MetricQualityFlag.TechnicalFailure) ? "TechnicalFailure" : context.Execution.Status.ToString(),
                context.Task.Id),
            new(context.Task.Instructions, ReferenceInt(result.InputsJson, "ReferenceMeaningfulActions"), ReferenceDouble(result.InputsJson, "ReferenceMousePath"),
                ReferenceString(result.InputsJson, "ReferenceMouseCoordinateSystem"),
                context.Task.InactivityThresholdMs, context.Task.IncludeOutOfAppInInactivity,
                new Dictionary<string, int> { ["Minor"] = context.Task.MinorErrorWeight, ["Major"] = context.Task.MajorErrorWeight, ["Critical"] = context.Task.CriticalErrorWeight },
                context.Task.ExpectedResultJson, context.Task.ReferenceStateRouteJson, context.Task.MetricAlgorithmVersion,
                context.Task.GazeBoundaryHysteresis, context.Task.GazeMinimumStableDurationMs),
            new(page, size, timeline.Count, rawPage), metrics,
            inactivity.Select(x => new MetricIntervalView(x.StartedAt, x.FinishedAt, x.DurationMs, x.Type.ToString(), x.IncludedInMetric)).ToArray(),
            focus.Select(x => new MetricIntervalView(x.StartedAt, x.FinishedAt, x.DurationMs, "OutOfApp", false)).ToArray(),
            dwell.Select(x => new MetricIntervalView(x.StartedAt, x.FinishedAt, x.DurationMs, x.Quadrant, true)).ToArray(),
            JsonDocument.Parse(result.InputsJson).RootElement.GetProperty("StateSequence").EnumerateArray().Select(x => x.GetString()!).ToArray(),
            result.MouseSampleCount, result.ValidGazeSampleCount, result.InvalidGazeSampleCount,
            result.OutsideMeasuredAreaGazeSampleCount,
            calculator.TaskCompletionRate(eligibleResults.Select(x => x.TaskSuccess).ToArray()),
            successes, eligibleResults.Length, result.CalculatedAt);
    }

    private async Task<MetricContext> LoadContextAsync(Guid id, CancellationToken ct)
    {
        var execution = await db.SessionTaskExecutions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new ResourceNotFoundException($"Task execution '{id}' was not found.");
        var interfaceExecution = await db.SessionInterfaceExecutions.AsNoTracking().SingleAsync(x => x.Id == execution.SessionInterfaceExecutionId, ct);
        var session = await db.Sessions.AsNoTracking().SingleAsync(x => x.Id == interfaceExecution.SessionId, ct);
        var participant = await db.Participants.AsNoTracking().SingleAsync(x => x.Id == session.ParticipantId, ct);
        var access = await db.ExperimentAccessLinks.AsNoTracking().SingleAsync(x => x.Id == session.ExperimentAccessLinkId, ct);
        var experiment = await db.Experiments.AsNoTracking().SingleAsync(x => x.Id == access.ExperimentId, ct);
        var task = await db.ExperimentTasks.AsNoTracking().SingleAsync(x => x.Id == execution.ExperimentTaskId, ct);
        return new(execution, session, participant, experiment, task);
    }

    private async Task<List<TimelineRow>> TimelineAsync(Guid id, CancellationToken ct)
    {
        var browser = await db.Set<BrowserTelemetryEvent>().AsNoTracking().Where(x => x.SessionTaskExecutionId == id)
            .OrderBy(x => x.ClientWallClockAt).ThenBy(x => x.SequenceNumber).ToListAsync(ct);
        var hasScreenVisits = browser.Any(x => {
            using var doc = JsonDocument.Parse(x.Payload);
            return Text(doc.RootElement, "logicalStateId")?.StartsWith("screen:", StringComparison.Ordinal) == true;
        });
        var rows = browser.Select(x =>
        {
            using var doc = JsonDocument.Parse(x.Payload); var root = doc.RootElement;
            var eventType = x.EventType == "page-navigation" ? "state-changed" : x.EventType;
            var state = Text(root, "logicalStateId") ?? (!hasScreenVisits && x.EventType == "page-navigation" ? Text(root, "pageKey") : null);
            if (!hasScreenVisits && state is null && x.EventType == "state-changed" && Text(root, "kind") is "reference-step-checkpoint" or "participant-step-completed" && Text(root, "stepId") is { } step) state = "step:" + step;
            return new TimelineRow(x.ClientWallClockAt, eventType, state, Text(root, "relatedElement") ?? Element(root),
                Text(root, "valueCategory"), Number(root, "clientX"), Number(root, "clientY"), Number(root, "pageX"), Number(root, "pageY"),
                Number(root, "scrollX"), Number(root, "scrollY"), null, Text(root, "focusState"), Text(root, "severity"),
                Number(root, "weight"), Text(root, "description"), x.SequenceNumber);
        }).ToList();
        var legacyIds = ExternalReferenceActions.LegacyClicks(browser).Select(x => (x.ClientWallClockAt, x.SequenceNumber)).ToHashSet();
        rows.AddRange(rows.Where(x => x.EventType == "click" && x.Sequence.HasValue && legacyIds.Contains((x.Timestamp, x.Sequence.Value)))
            .Select(x => x with { EventType = "meaningful-interaction" }).ToArray());
        var gaze = await db.Set<GazeSample>().AsNoTracking().Where(x => x.SessionTaskExecutionId == id).OrderBy(x => x.ClientWallClockAt).ThenBy(x => x.SequenceNumber).ToListAsync(ct);
        rows.AddRange(gaze.Select(x => new TimelineRow(x.ClientWallClockAt, "gaze-sample", null, null, null, null, null, null, null,
            x.ScrollX, x.ScrollY, x.Zone2x2 is null ? null : ZoneName(x.Zone2x2), null, null, null, null, x.SequenceNumber)));
        return rows.OrderBy(x => x.Timestamp).ToList();
    }

    private static MetricTimelineEvent ToMetricEvent(TimelineRow x) => new(x.Timestamp, x.EventType, x.LogicalStateId,
        Enum.TryParse<ErrorSeverity>(x.ErrorSeverity, true, out var severity) ? severity : null, x.Sequence ?? 0);
    private static MouseMetricSample ToMouseSample(BrowserTelemetryEvent x)
    {
        using var doc = JsonDocument.Parse(x.Payload);
        return new(x.ClientWallClockAt, Number(doc.RootElement, "clientX") ?? double.NaN,
            Number(doc.RootElement, "clientY") ?? double.NaN, x.SequenceNumber,
            Number(doc.RootElement, "normalizedX"), Number(doc.RootElement, "normalizedY"),
            Number(doc.RootElement, "viewportWidth"), Number(doc.RootElement, "viewportHeight"),
            Number(doc.RootElement, "devicePixelRatio"));
    }
    private static object Point(BrowserTelemetryEvent x) { var p = ToMouseSample(x); return new
        { p.Timestamp, p.X, p.Y, p.NormalizedX, p.NormalizedY, p.ViewportWidth, p.ViewportHeight, p.DevicePixelRatio }; }
    private static string? Text(JsonElement root, string name) => root.TryGetProperty(name, out var x) && x.ValueKind == JsonValueKind.String ? x.GetString() : null;
    private static double? Number(JsonElement root, string name) => root.TryGetProperty(name, out var x) && x.ValueKind == JsonValueKind.Number && x.TryGetDouble(out var value) ? value : null;
    private static double? PayloadNumber(string payload, string name)
    {
        using var document = JsonDocument.Parse(payload);
        return Number(document.RootElement, name);
    }
    private static string? Element(JsonElement root) => root.TryGetProperty("element", out var x) && x.TryGetProperty("elementInstanceId", out var id) ? id.GetString() : null;
    private static string ZoneName(string zone) => zone switch { "0:0" => "Q1", "1:0" => "Q2", "0:1" => "Q3", "1:1" => "Q4", _ => zone };
    private static RawTimelineItemView ToView(TimelineRow x) => new(x.Timestamp, x.EventType, x.LogicalStateId, x.Target, x.Value,
        x.ClientX, x.ClientY, x.PageX, x.PageY, x.ScrollX, x.ScrollY, x.GazeQuadrant, x.FocusState, x.ErrorSeverity,
        x.ErrorWeight, x.Description, x.Sequence);

    private static FormulaMetricView[] FormulaViews(TaskMetricResult r, CognitiveLoad.Domain.Experiments.ExperimentTask task,
        IReadOnlyList<TimelineRow> timeline, IReadOnlyList<GazeDwellInterval> dwell, MetricQualityFlag flags)
    {
        var referenceActions = ReferenceInt(r.InputsJson, "ReferenceMeaningfulActions");
        var referenceMouse = ReferenceDouble(r.InputsJson, "ReferenceMousePath");
        return
    [
        Metric("Task completion time", r.TaskCompletionTimeMs, "T = t_end - t_start", $"{r.TaskCompletionTimeMs} ms", new(){{"elapsedMs",r.TaskCompletionTimeMs}}, Names(flags, MetricQualityFlag.InvalidDuration)),
        Metric("Weighted error rate", r.WeightedErrorRate, "ER_w = Σw_j / N_a", $"{r.WeightedErrorSum} / {r.MeaningfulActionCount}", new(){{"minorCount",timeline.Count(x=>x.EventType=="error"&&x.ErrorSeverity=="Minor")},{"minorWeight",task.MinorErrorWeight},{"majorCount",timeline.Count(x=>x.EventType=="error"&&x.ErrorSeverity=="Major")},{"majorWeight",task.MajorErrorWeight},{"criticalCount",timeline.Count(x=>x.EventType=="error"&&x.ErrorSeverity=="Critical")+r.DerivedCriticalErrorCount},{"derivedCriticalCount",r.DerivedCriticalErrorCount},{"criticalWeight",task.CriticalErrorWeight},{"weightedErrorSum",r.WeightedErrorSum},{"meaningfulActions",r.MeaningfulActionCount}}, Names(flags, MetricQualityFlag.ZeroMeaningfulActions)),
        Metric("Task success", r.TaskSuccess ? 1 : 0, "S_i ∈ {0,1}", r.TaskSuccess ? "1" : "0", new(){{"success",r.TaskSuccess?1:0}}, Names(flags, MetricQualityFlag.TechnicalFailure, MetricQualityFlag.AutomaticResultInference)),
        Metric("Revisit rate", r.RevisitRate, "R = (V - U) / V", $"({r.StateVisitCount} - {r.UniqueStateCount}) / {r.StateVisitCount}", new(){{"V",r.StateVisitCount},{"U",r.UniqueStateCount}}, Names(flags, MetricQualityFlag.NoLogicalStateVisits)),
        Metric("Interaction overhead", r.InteractionOverhead, "IO = (N_actual - N_ref) / N_ref", $"({r.MeaningfulActionCount} - {referenceActions}) / {referenceActions}", new(){{"actual",r.MeaningfulActionCount},{"reference",referenceActions}}, Names(flags, MetricQualityFlag.MissingOrInvalidReferenceActionCount, MetricQualityFlag.ActualActionsBelowReference)),
        Metric("Inactivity ratio", r.InactivityRatio, "T_inactive = Σ max(0, gap_j - θ); IR = T_inactive / T", $"{r.TotalInactivityMs} / {r.TaskCompletionTimeMs}", new(){{"thresholdMs",task.InactivityThresholdMs},{"excessInactivityMs",r.TotalInactivityMs},{"elapsedMs",r.TaskCompletionTimeMs}}, Names(flags, MetricQualityFlag.InvalidDuration)),
        Metric("Relative mouse path length", r.RelativeMousePathLength, "L_rel = (L_norm - L_ref_norm) / L_ref_norm", $"({r.ActualMousePathLengthNormalized} - {referenceMouse}) / {referenceMouse}", new(){{"sampleCount",r.MouseSampleCount},{"actualNormalized",r.ActualMousePathLengthNormalized},{"referenceNormalized",referenceMouse},{"actualRawCssPx",r.ActualMousePathLength}}, Names(flags, MetricQualityFlag.MissingOrInvalidReferenceMousePathLength, MetricQualityFlag.InvalidMouseCoordinates, MetricQualityFlag.InsufficientMouseData, MetricQualityFlag.MissingMouseViewportMetadata)),
        Metric("Quadrant gaze dwell duration", r.QuadrantGazeDwellMeanMs, "D_mean = Σd_j / n", $"{dwell.Sum(x=>x.DurationMs)} / {dwell.Count}", new(){{"dwellSumMs",dwell.Sum(x=>x.DurationMs)},{"dwellCount",dwell.Count},{"validSamples",r.ValidGazeSampleCount},{"invalidSamples",r.InvalidGazeSampleCount},{"outsideSamples",r.OutsideMeasuredAreaGazeSampleCount}}, Names(flags, MetricQualityFlag.InsufficientGazeData, MetricQualityFlag.InvalidGazeData))
    ];
    }
    private static int? ReferenceInt(string json, string name) => (int?)ReferenceDouble(json, name);
    private static double? ReferenceDouble(string json, string name)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            && value.TryGetDouble(out var number) ? number : null;
    }
    private static string? ReferenceString(string json, string name)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;
    }
    private static FormulaMetricView Metric(string name, double? value, string formula, string calculation, Dictionary<string,double?> inputs, string[] flags) => new(name,value,formula,calculation,inputs,flags);
    private static string[] Names(MetricQualityFlag actual, params MetricQualityFlag[] relevant) =>
        relevant.Where(x => actual.HasFlag(x)).Select(x => x.ToString()).ToArray();

    private sealed record MetricContext(SessionTaskExecution Execution, CognitiveLoad.Domain.Sessions.Session Session,
        CognitiveLoad.Domain.Sessions.Participant Participant, CognitiveLoad.Domain.Experiments.Experiment Experiment,
        CognitiveLoad.Domain.Experiments.ExperimentTask Task);
    private sealed record TimelineRow(DateTimeOffset Timestamp, string EventType, string? LogicalStateId, string? Target,
        string? Value, double? ClientX, double? ClientY, double? PageX, double? PageY, double? ScrollX, double? ScrollY,
        string? GazeQuadrant, string? FocusState, string? ErrorSeverity, double? ErrorWeight, string? Description, long? Sequence);
}
