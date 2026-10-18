using CognitiveLoad.Application.Analytics;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using CognitiveLoad.Application.Common;
using CognitiveLoad.Application.Datasets;
using CognitiveLoad.Application.Models;
using CognitiveLoad.Domain.Metrics;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Domain.Telemetry;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Datasets;

internal sealed class ExperimentDatasetService(CognitiveLoadDbContext db) : IExperimentDatasetService
{
    public async Task<ExperimentDatasetPreview> GetAsync(Guid experimentId, DatasetPopulation population, CancellationToken ct)
    {
        var experiment = await db.Experiments.AsNoTracking().AsSplitQuery()
            .Include(x => x.Interfaces).ThenInclude(x => x.Tasks)
            .SingleOrDefaultAsync(x => x.Id == experimentId, ct)
            ?? throw new ResourceNotFoundException("Experiment was not found.");
        if (population == DatasetPopulation.Pilot && !experiment.IsPilot
            || population == DatasetPopulation.Main && experiment.IsPilot)
            return new(0, 0, 0, 0, 0, 0, []);

        var sessionRows = await db.Sessions.AsNoTracking()
            .Where(s => db.ExperimentAccessLinks.Any(link => link.Id == s.ExperimentAccessLinkId
                && link.ExperimentId == experimentId)
                && (population != DatasetPopulation.Normal || !s.IsVerification)
                && (population != DatasetPopulation.Verification || s.IsVerification))
            .ToListAsync(ct);
        var sessionIds = sessionRows.Select(x => x.Id).ToArray();
        var profiles = await db.Sessions.AsNoTracking().Where(x => sessionIds.Contains(x.Id))
            .Select(x => new { x.Id, Profile = EF.Property<string>(x, "ParticipantProfileSnapshot") })
            .ToDictionaryAsync(x => x.Id, x => x.Profile, ct);
        var calibrations = await db.Set<CalibrationRun>().AsNoTracking()
            .Where(x => sessionIds.Contains(x.SessionId))
            .Select(x => new { x.SessionId, x.ClientCreatedAt }).ToListAsync(ct);
        var participantIds = sessionRows.Select(x => x.ParticipantId).ToArray();
        var participants = await db.Participants.AsNoTracking().Where(x => participantIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.AnonymousCode, ct);
        var executions = await db.SessionInterfaceExecutions.AsNoTracking()
            .Where(x => sessionIds.Contains(x.SessionId)).ToListAsync(ct);
        var executionIds = executions.Select(x => x.Id).ToArray();
        var tasks = await db.SessionTaskExecutions.AsNoTracking()
            .Where(x => executionIds.Contains(x.SessionInterfaceExecutionId))
            .OrderBy(x => x.Id).ToListAsync(ct);
        var taskIds = tasks.Select(x => x.Id).ToArray();
        var metricRows = await db.TaskMetricResults.AsNoTracking()
            .Where(x => taskIds.Contains(x.SessionTaskExecutionId)).ToListAsync(ct);
        var assessments = await db.PostTaskWorkloadAssessments.AsNoTracking()
            .Where(x => taskIds.Contains(x.SessionTaskExecutionId)).ToListAsync(ct);
        var eventRows = await db.Set<BrowserTelemetryEvent>().AsNoTracking()
            .Where(x => x.SessionTaskExecutionId.HasValue && taskIds.Contains(x.SessionTaskExecutionId.Value)
                && (x.EventType == "error" || x.EventType == "technical-failure" || x.EventType == "state-changed"))
            .OrderBy(x => x.ClientWallClockAt).ThenBy(x => x.SequenceNumber)
            .Select(x => new { x.SessionTaskExecutionId, x.EventType, x.Payload }).ToListAsync(ct);
        var browserCounts = await db.Set<BrowserTelemetryEvent>().AsNoTracking()
            .Where(x => x.SessionTaskExecutionId.HasValue && taskIds.Contains(x.SessionTaskExecutionId.Value))
            .GroupBy(x => x.SessionTaskExecutionId!.Value)
            .Select(group => new { Id = group.Key, Count = group.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, ct);
        var gazeCounts = await db.Set<GazeSample>().AsNoTracking()
            .Where(x => x.SessionTaskExecutionId.HasValue && taskIds.Contains(x.SessionTaskExecutionId.Value))
            .GroupBy(x => x.SessionTaskExecutionId!.Value)
            .Select(group => new { Id = group.Key, Count = group.Count() }).ToDictionaryAsync(x => x.Id, x => x.Count, ct);
        var metricIds = metricRows.Select(x => x.Id).ToArray();
        var dwellCounts = await db.GazeDwellIntervals.AsNoTracking()
            .Where(x => metricIds.Contains(x.TaskMetricResultId))
            .GroupBy(x => x.TaskMetricResultId)
            .Select(group => new { Id = group.Key, Count = group.Count() }).ToDictionaryAsync(x => x.Id, x => x.Count, ct);

        var sessionById = sessionRows.ToDictionary(x => x.Id);
        var executionById = executions.ToDictionary(x => x.Id);
        var interfaceById = experiment.Interfaces.ToDictionary(x => x.Id);
        var taskById = experiment.Interfaces.SelectMany(x => x.Tasks).ToDictionary(x => x.Id);
        var assessmentByTask = assessments.ToDictionary(x => x.SessionTaskExecutionId);
        var eventsByTask = eventRows.GroupBy(x => x.SessionTaskExecutionId!.Value).ToDictionary(x => x.Key, x => x.ToArray());
        var rows = new List<ExperimentDatasetRow>(tasks.Count);
        foreach (var taskExecution in tasks)
        {
            var interfaceExecution = executionById[taskExecution.SessionInterfaceExecutionId];
            var session = sessionById[interfaceExecution.SessionId];
            var definition = taskById[taskExecution.ExperimentTaskId];
            var interfaceDefinition = interfaceById[interfaceExecution.ExperimentInterfaceId];
            var metric = metricRows.SingleOrDefault(x => x.SessionTaskExecutionId == taskExecution.Id
                && x.AlgorithmVersion == definition.MetricAlgorithmVersion);
            assessmentByTask.TryGetValue(taskExecution.Id, out var assessment);
            eventsByTask.TryGetValue(taskExecution.Id, out var events);
            events ??= [];
            var attempts = new CognitiveLoad.Infrastructure.Metrics.CompletionAttemptPolicy();
            var severities = events.Select(x => attempts.Classify(x.EventType, x.Payload)).Where(x => x is not null).ToArray();
            var technicalFailure = events.Any(x => x.EventType == "technical-failure")
                || ((MetricQualityFlag)(metric?.QualityFlags ?? 0)).HasFlag(MetricQualityFlag.TechnicalFailure);
            var flags = (MetricQualityFlag)(metric?.QualityFlags ?? 0);
            if (technicalFailure) flags |= MetricQualityFlag.TechnicalFailure;
            int? age = null;
            string? activity = null;
            if (profiles.GetValueOrDefault(session.Id) is { Length: > 0 } profile)
            {
                try
                {
                    using var document = JsonDocument.Parse(profile);
                    if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("Age", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)) age = number;
                    if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("Activity", out var activityValue) && activityValue.ValueKind == JsonValueKind.String) activity = activityValue.GetString();
                }
                catch (JsonException) { }
            }
            var row = new ExperimentDatasetRow
            {
                ParticipantId = session.ParticipantId,
                ParticipantAge = age,
                ParticipantActivity = activity,
                AnonymousCode = participants.GetValueOrDefault(session.ParticipantId),
                SessionId = session.Id,
                IsVerification = session.IsVerification,
                SessionTaskExecutionId = taskExecution.Id,
                ExperimentId = experiment.Id,
                ExperimentInterfaceId = interfaceExecution.ExperimentInterfaceId,
                InterfaceCondition = interfaceDefinition.ConditionCode ?? interfaceDefinition.Name,
                ExperimentTaskId = definition.Id,
                TaskKey = definition.TaskKey ?? definition.Id.ToString("D"),
                ExecutionOrder = interfaceExecution.PresentationOrder,
                IsPilot = experiment.IsPilot,
                StartedAt = taskExecution.StartedAt,
                FinishedAt = taskExecution.FinishedAt,
                TaskSuccess = metric?.TaskSuccess,
                TaskResult = taskExecution.ResultValidity?.ToString()
                    ?? (taskExecution.Status is TaskExecutionStatus.Pending or TaskExecutionStatus.InProgress
                        ? session.Status == SessionStatus.Abandoned ? "Abandoned" : "Incomplete"
                        : taskExecution.Status.ToString()),
                TechnicalFailure = technicalFailure,
                TaskCompletionTime = metric?.TaskCompletionTimeMs,
                WeightedErrorRate = metric?.WeightedErrorRate,
                RevisitRate = metric?.RevisitRate,
                InteractionOverhead = metric?.InteractionOverhead,
                InactivityRatio = metric?.InactivityRatio,
                RelativeMousePathLength = metric?.RelativeMousePathLength,
                QuadrantGazeDwellDuration = metric?.QuadrantGazeDwellMeanMs,
                GazeMetricMethod = metric is null ? null : flags.HasFlag(MetricQualityFlag.LowFrequencyGazeEstimate)
                    ? "coarse-residence-estimate-v1" : "observed-dwell-250ms",
                GazeMedianIntervalMs = metric is null ? null : ReadInputDouble(metric.InputsJson, "GazeMedianIntervalMs"),
                GazeObservedCoverage = metric is null ? null : ReadInputDouble(metric.InputsJson, "GazeObservedCoverage"),
                GazeP90IntervalMs = metric is null ? null : ReadInputDouble(metric.InputsJson, "GazeP90IntervalMs"),
                ScreenObservationCoverage = metric is null ? null : ReadInputDouble(metric.InputsJson, "ScreenObservationCoverage"),
                GazeEligibleForAnalysis = metric is null ? null : ReadInputBool(metric.InputsJson, "GazeEligibleForAnalysis"),
                RevisitEligibleForAnalysis = metric is null ? null : ReadInputBool(metric.InputsJson, "RevisitEligibleForAnalysis"),
                MeasurementContextPolicyVersion = metric is null ? null : (int?)ReadInputDouble(metric.InputsJson, "ContextPolicyVersion"),
                GazeClampedSampleCount = metric is null ? null : (int?)ReadInputDouble(metric.InputsJson, "GazeClampedSampleCount"),
                MetricAlgorithmVersion = metric?.AlgorithmVersion,
                MeaningfulActionCount = metric?.MeaningfulActionCount,
                ErrorCount = severities.Length + (metric?.DerivedCriticalErrorCount ?? 0),
                MinorErrorCount = severities.Count(x => x == "Minor"),
                MajorErrorCount = severities.Count(x => x == "Major"),
                CriticalErrorCount = severities.Count(x => x == "Critical") + (metric?.DerivedCriticalErrorCount ?? 0),
                TotalStateVisits = metric?.StateVisitCount,
                UniqueStateVisits = metric?.UniqueStateCount,
                InactivityDuration = metric?.TotalInactivityMs,
                OutOfAppDuration = metric?.TotalOutOfAppMs,
                MouseSampleCount = metric?.MouseSampleCount,
                ActualMousePathLength = metric?.ActualMousePathLength,
                ReferenceMousePathLength = metric is null ? null : ReadInputDouble(metric.InputsJson, "ReferenceMousePath"),
                ActualMousePathLengthNormalized = metric?.ActualMousePathLengthNormalized,
                ReferenceMousePathLengthNormalized = metric is null ? null : ReadInputDouble(metric.InputsJson, "ReferenceMousePath"),
                ActualMousePathLengthPx = metric?.ActualMousePathLength,
                MouseCoordinateSystem = metric is null ? null : ReadInputString(metric.InputsJson, "ReferenceMouseCoordinateSystem"),
                ViewportWidth = metric is null ? null : ReadInputDouble(metric.InputsJson, "ViewportWidth"),
                ViewportHeight = metric is null ? null : ReadInputDouble(metric.InputsJson, "ViewportHeight"),
                DevicePixelRatio = metric is null ? null : ReadInputDouble(metric.InputsJson, "DevicePixelRatio"),
                ReferenceActionCount = metric is null ? null : (int?)ReadInputDouble(metric.InputsJson, "ReferenceMeaningfulActions"),
                ReferenceExecutionId = metric is null ? null : ReadInputGuid(metric.InputsJson, "ReferenceExecutionId"),
                BrowserEventCount = browserCounts.GetValueOrDefault(taskExecution.Id),
                GazeSampleCount = gazeCounts.GetValueOrDefault(taskExecution.Id),
                ValidGazeSampleCount = metric?.ValidGazeSampleCount,
                GazeDwellCount = metric is null ? 0 : dwellCounts.GetValueOrDefault(metric.Id),
                QualityFlags = flags == MetricQualityFlag.None ? "" : flags.ToString(),
                NasaMentalDemand = assessment?.MentalDemand,
                NasaPhysicalDemand = assessment?.PhysicalDemand,
                NasaTemporalDemand = assessment?.TemporalDemand,
                NasaPerformance = assessment?.Performance,
                NasaEffort = assessment?.Effort,
                NasaFrustration = assessment?.Frustration,
                RawNasaTlxScore = assessment?.RawScore,
                AssessmentVersion = assessment?.AssessmentVersion
            };
            var index = IntegralWorkloadIndex.Calculate(row, session.IsVerification
                ? CognitiveLoad.Domain.Experiments.GazeTrackingPolicy.Disabled : experiment.GazeTrackingPolicy,
                calibrations.Any(x => x.SessionId == session.Id && x.ClientCreatedAt <= (taskExecution.FinishedAt ?? DateTimeOffset.MinValue)),
                taskExecution.Status == TaskExecutionStatus.Completed);
            row.IntegralIndex = index.Score;
            row.IntegralIndexDifference = index.Difference;
            row.IntegralIndexMetricCount = index.MetricCount;
            row.IntegralIndexVersion = index.Version;
            row.IntegralIndexStatus = index.Status;
            row.IntegralIndexNote = index.Note;
            if (session.IsVerification) row.IntegralIndexNote += " Розрахунок для еталонного виконання без погляду.";
            if (metric is not null && ReadInputGuid(metric.InputsJson, "RetrospectiveReferenceExecutionId") is not null)
                row.IntegralIndexNote += " Еталон застосовано ретроспективно.";
            rows.Add(row);
        }
        var ordered = rows.OrderBy(x => x.SessionId).ThenBy(x => x.ExecutionOrder).ToArray();
        return new(sessionRows.Select(x => x.ParticipantId).Distinct().Count(), ordered.Length,
            tasks.Count(x => x.Status == TaskExecutionStatus.Completed),
            ordered.Count(x => x.TechnicalFailure), ordered.Count(x => x.QualityFlags.Length > 0),
            ordered.Count(x => x.AssessmentVersion is not null), ordered);
    }

    public async Task<byte[]> ExportCsvAsync(Guid experimentId, DatasetPopulation population, CancellationToken ct, Guid[]? executionIds = null)
    {
        var rows = (await GetAsync(experimentId, population, ct)).Rows;
        return ExperimentDatasetCsv.Write(executionIds is {Length: > 0} ? rows.Where(x => executionIds.Contains(x.SessionTaskExecutionId)).ToArray() : rows);
    }

    private static string? ReadSeverity(string payload)
    {
        try
        {
            using var json = JsonDocument.Parse(payload);
            return json.RootElement.TryGetProperty("severity", out var value) ? value.GetString() : null;
        }
        catch (JsonException) { return null; }
    }

    private static bool? ReadInputBool(string json, string name)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;
    }
    private static double? ReadInputDouble(string json, string name)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.Number
            && item.TryGetDouble(out var value) ? value : null;
    }
    private static Guid? ReadInputGuid(string json, string name)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.String
            && item.TryGetGuid(out var value) ? value : null;
    }
    private static string? ReadInputString(string json, string name)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.String
            ? item.GetString() : null;
    }
}

public static class ExperimentDatasetCsv
{
    // Semicolon is the spreadsheet delimiter expected by Excel in Ukrainian/European locales.
    private const char Delimiter = ';';
    private static readonly string[] Columns =
    [
        nameof(ExperimentDatasetRow.ParticipantAge), nameof(ExperimentDatasetRow.ParticipantActivity), nameof(ExperimentDatasetRow.ParticipantId), nameof(ExperimentDatasetRow.AnonymousCode), nameof(ExperimentDatasetRow.SessionId),
        nameof(ExperimentDatasetRow.IsVerification),
        nameof(ExperimentDatasetRow.SessionTaskExecutionId), nameof(ExperimentDatasetRow.ExperimentId),
        nameof(ExperimentDatasetRow.ExperimentInterfaceId), nameof(ExperimentDatasetRow.InterfaceCondition),
        nameof(ExperimentDatasetRow.ExperimentTaskId), nameof(ExperimentDatasetRow.TaskKey),
        nameof(ExperimentDatasetRow.ExecutionOrder), nameof(ExperimentDatasetRow.IsPilot),
        nameof(ExperimentDatasetRow.StartedAt), nameof(ExperimentDatasetRow.FinishedAt),
        nameof(ExperimentDatasetRow.TaskSuccess), nameof(ExperimentDatasetRow.TaskResult), nameof(ExperimentDatasetRow.TechnicalFailure),
        nameof(ExperimentDatasetRow.TaskCompletionTime), nameof(ExperimentDatasetRow.WeightedErrorRate),
        nameof(ExperimentDatasetRow.RevisitRate), nameof(ExperimentDatasetRow.InteractionOverhead),
        nameof(ExperimentDatasetRow.InactivityRatio), nameof(ExperimentDatasetRow.RelativeMousePathLength),
        nameof(ExperimentDatasetRow.QuadrantGazeDwellDuration), nameof(ExperimentDatasetRow.MetricAlgorithmVersion),
        nameof(ExperimentDatasetRow.MeaningfulActionCount), nameof(ExperimentDatasetRow.ErrorCount),
        nameof(ExperimentDatasetRow.MinorErrorCount), nameof(ExperimentDatasetRow.MajorErrorCount),
        nameof(ExperimentDatasetRow.CriticalErrorCount), nameof(ExperimentDatasetRow.TotalStateVisits),
        nameof(ExperimentDatasetRow.UniqueStateVisits), nameof(ExperimentDatasetRow.InactivityDuration),
        nameof(ExperimentDatasetRow.OutOfAppDuration), nameof(ExperimentDatasetRow.MouseSampleCount),
        nameof(ExperimentDatasetRow.ActualMousePathLength), nameof(ExperimentDatasetRow.ReferenceMousePathLength),
        nameof(ExperimentDatasetRow.ActualMousePathLengthNormalized), nameof(ExperimentDatasetRow.ReferenceMousePathLengthNormalized),
        nameof(ExperimentDatasetRow.ActualMousePathLengthPx), nameof(ExperimentDatasetRow.MouseCoordinateSystem),
        nameof(ExperimentDatasetRow.ViewportWidth), nameof(ExperimentDatasetRow.ViewportHeight), nameof(ExperimentDatasetRow.DevicePixelRatio),
        nameof(ExperimentDatasetRow.ReferenceActionCount), nameof(ExperimentDatasetRow.ReferenceExecutionId),
        nameof(ExperimentDatasetRow.BrowserEventCount),
        nameof(ExperimentDatasetRow.GazeSampleCount), nameof(ExperimentDatasetRow.ValidGazeSampleCount),
        nameof(ExperimentDatasetRow.GazeDwellCount), nameof(ExperimentDatasetRow.GazeMetricMethod),
        nameof(ExperimentDatasetRow.GazeMedianIntervalMs), nameof(ExperimentDatasetRow.MeasurementContextPolicyVersion), nameof(ExperimentDatasetRow.GazeClampedSampleCount), nameof(ExperimentDatasetRow.GazeObservedCoverage), nameof(ExperimentDatasetRow.GazeP90IntervalMs), nameof(ExperimentDatasetRow.ScreenObservationCoverage), nameof(ExperimentDatasetRow.GazeEligibleForAnalysis), nameof(ExperimentDatasetRow.RevisitEligibleForAnalysis), nameof(ExperimentDatasetRow.QualityFlags),
        nameof(ExperimentDatasetRow.NasaMentalDemand), nameof(ExperimentDatasetRow.NasaPhysicalDemand),
        nameof(ExperimentDatasetRow.NasaTemporalDemand), nameof(ExperimentDatasetRow.NasaPerformance),
        nameof(ExperimentDatasetRow.NasaEffort), nameof(ExperimentDatasetRow.NasaFrustration),
        nameof(ExperimentDatasetRow.RawNasaTlxScore), nameof(ExperimentDatasetRow.IntegralIndex),
        nameof(ExperimentDatasetRow.IntegralIndexDifference), nameof(ExperimentDatasetRow.IntegralIndexMetricCount),
        nameof(ExperimentDatasetRow.IntegralIndexVersion), nameof(ExperimentDatasetRow.IntegralIndexStatus),
        nameof(ExperimentDatasetRow.IntegralIndexNote), nameof(ExperimentDatasetRow.AssessmentVersion)
    ];

    public static byte[] Write(IReadOnlyList<ExperimentDatasetRow> rows)
    {
        var properties = Columns.Select(name => typeof(ExperimentDatasetRow).GetProperty(name)
            ?? throw new InvalidOperationException($"CSV property {name} was not found.")).ToArray();
        var builder = new StringBuilder();
        builder.AppendLine(string.Join(Delimiter, Columns));
        foreach (var row in rows)
            builder.AppendLine(string.Join(Delimiter, properties.Select(property => Cell(property.GetValue(row)))));
        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        return [.. encoding.GetPreamble(), .. encoding.GetBytes(builder.ToString())];
    }

    private static string Cell(object? value)
    {
        if (value is null) return "";
        var text = value switch
        {
            DateTimeOffset timestamp => timestamp.ToString("O", CultureInfo.InvariantCulture),
            bool boolean => boolean ? "true" : "false",
            IFormattable formatted => formatted.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? ""
        };
        return text.IndexOfAny([Delimiter, ',', '"', '\r', '\n']) >= 0
            ? $"\"{text.Replace("\"", "\"\"")}\"" : text;
    }
}
