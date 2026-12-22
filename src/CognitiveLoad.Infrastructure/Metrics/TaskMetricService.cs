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

public class TaskMetricService(CognitiveLoadDbContext db, IMetricCalculator calculator, TimeProvider timeProvider,
	Microsoft.AspNetCore.Http.IHttpContextAccessor accessor,
	CognitiveLoad.Application.Analytics.IWorkloadTrainingSignal? training = null) : ITaskMetricService
{
	private sealed record MetricContext(SessionTaskExecution Execution, CognitiveLoad.Domain.Sessions.Session Session,
		CognitiveLoad.Domain.Sessions.Participant Participant, CognitiveLoad.Domain.Experiments.Experiment Experiment,
		CognitiveLoad.Domain.Experiments.ExperimentTask Task);
	private record TimelineRow(DateTimeOffset Timestamp, string EventType, string? LogicalStateId,
		string? Target, string? Value, double? ClientX, double? ClientY, double? PageX, double? PageY, double? ScrollX,
		double? ScrollY, string? GazeQuadrant, string? FocusState, string? ErrorSeverity, double? ErrorWeight,
		string? Description, long? Sequence);

	#region Публічні методи

	/// <summary>
	/// Повертає останні результати обчислень.
	/// </summary>
	public async Task<IReadOnlyList<MetricsReviewSummaryView>> ListRecentAsync(int limit, CancellationToken ct)
	{
		var owner = Guid.TryParse(accessor.HttpContext?.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value,
			out var ownerId) ? ownerId : (Guid? )null;
		var taskIds = db.ExperimentTasks.Join(db.ExperimentInterfaces, t => t.ExperimentInterfaceId, i => i.Id,
			(t, i) => new { t.Id, i.ExperimentId }).Join(db.Experiments, x => x.ExperimentId, e => e.Id, (x,
			e) => new { x.Id, Owner = EF.Property<Guid?>(e,
			"OwnerAccountId") }).Where(x => x.Owner == owner).Select(x => x.Id);
		var rows = await db.SessionTaskExecutions.AsNoTracking().Where(x => taskIds.Contains(x.ExperimentTaskId))
			.Where(x => x.Status == TaskExecutionStatus.Completed || x.Status == TaskExecutionStatus.Failed)
			.OrderByDescending(x => x.FinishedAt).Take(Math.Clamp(limit,
			1, 100)).Select(x => new { x.Id, x.ExperimentTaskId, x.SessionInterfaceExecutionId, x.Status,
				x.FinishedAt }).ToListAsync(ct);
		var result = new List<MetricsReviewSummaryView>();
		foreach (var row in rows)
		{
			var task = await db.ExperimentTasks.AsNoTracking().SingleAsync(x => x.Id == row.ExperimentTaskId, ct);
			var interfaceExecution = await db.SessionInterfaceExecutions.AsNoTracking()
				.SingleAsync(x => x.Id == row.SessionInterfaceExecutionId,
				ct);
			var session = await db.Sessions.AsNoTracking().SingleAsync(x => x.Id == interfaceExecution.SessionId, ct);
			var participant = await db.Participants.AsNoTracking().SingleAsync(x => x.Id == session.ParticipantId, ct);
			result.Add(new(row.Id, participant.AnonymousCode, task.Title, row.Status.ToString(), row.FinishedAt));
		}

		return result;
	}

	/// <summary>
	/// Обчислює результат поведінкових показників.
	/// </summary>
	public Task CalculateAsync(Guid taskExecutionId, CancellationToken ct)
	{
		return CalculateAsync(taskExecutionId, ct, null);
	}

	/// <summary>
	/// Обчислює результат поведінкових показників.
	/// </summary>
	public async Task CalculateAsync(Guid taskExecutionId, CancellationToken ct, Guid? explicitRetrospectiveReferenceId)
	{
		var context = await LoadContextAsync(taskExecutionId, ct);
		if (context.Execution.Status is not (TaskExecutionStatus.Completed or TaskExecutionStatus.Failed))
		{
			return;
		}

		var interfaceExecutionId = context.Execution.SessionInterfaceExecutionId;
		if (await db.Set<TelemetryStream>().AsNoTracking()
			.AnyAsync(stream => stream.SessionInterfaceExecutionId == interfaceExecutionId
			&& stream.Status != TelemetryStreamStatus.Sealed && stream.Status != TelemetryStreamStatus.Revoked,
			ct))
		{
			return;
		}

		var existing = await db.TaskMetricResults.SingleOrDefaultAsync(x => x.SessionTaskExecutionId == taskExecutionId
			&& x.AlgorithmVersion == context.Task.MetricAlgorithmVersion,
			ct);
		if (existing is not null && JsonDocument.Parse(existing.InputsJson)
			.RootElement.TryGetProperty("ContextPolicyVersion",
			out var policy) && policy.GetInt32() >= 11)
		{
			var refreshed = false;
			if (!GazeQualityRefresh.IsCurrent(existing.InputsJson))
			{
				var samples = await db.Set<GazeSample>().AsNoTracking()
					.Where(x => x.SessionTaskExecutionId == taskExecutionId)
					.Select(x => new GazeMetricSample(x.ClientWallClockAt,
					x.RawIsValid && x.CalibratedIsValid == true, x.IsInsideMeasuredArea == true, x.MeasuredXNormalized,
					x.MeasuredYNormalized, x.SequenceNumber)).ToArrayAsync(ct);
				var expected = !context.Session.IsVerification
					&& (context.Experiment.GazeTrackingPolicy == GazeTrackingPolicy.Required
					|| await db.Set<TelemetryStream>()
					.AnyAsync(x => x.SessionInterfaceExecutionId == interfaceExecutionId
					&& x.ProducerType == ProducerType.EyeTracking,
					ct));
				await GazeQualityRefresh.RecalculateAsync(db, existing, samples, context.Execution.StartedAt!.Value,
					context.Execution.FinishedAt!.Value, new(null,
					null, context.Task.InactivityThresholdMs, context.Task.IncludeOutOfAppInInactivity,
					GazeBoundaryHysteresis: context.Task.GazeBoundaryHysteresis,
					GazeMinimumStableDurationMs: context.Task.GazeMinimumStableDurationMs), expected,
						timeProvider.GetUtcNow(), ct);
				refreshed = true;
			}

			if (!RevisitQualityRefresh.IsCurrent(existing.InputsJson))
			{
				await RefreshRevisitAsync(existing, context, ct);
				refreshed = true;
			}

			if (refreshed)
			{
				await db.SaveChangesAsync(ct);
				training?.NotifyDataChanged();
			}

			return;
		}

		var timeline = await TimelineAsync(taskExecutionId, ct);
		var outcomeEvents = await db.Set<BrowserTelemetryEvent>().AsNoTracking()
			.Where(x => x.SessionTaskExecutionId == taskExecutionId && x.EventType == "state-changed")
			.OrderBy(x => x.SequenceNumber).Select(x => x.Payload).ToListAsync(ct);
		var outcomeEvidence = outcomeEvents.Select(payload =>
		{
			using var doc = JsonDocument.Parse(payload);
			return new
			{
				StepId = Text(doc.RootElement, "stepId"),
				Method = Text(doc.RootElement, "verificationMethod"),
				Similarity = Number(doc.RootElement, "verificationScore")
			};
		}).Where(x => x.Method != null).ToArray();
		var currentMeasurement = await db.Set<BrowserTelemetryEvent>().AsNoTracking()
			.Where(x => x.EventType == "document-start" && db.Set<TelemetryStream>()
			.Any(stream => stream.Id == x.TelemetryStreamId
			&& stream.SessionInterfaceExecutionId == interfaceExecutionId)).Select(x => x.Payload).ToListAsync(ct);
		var legacyMeasurement = !currentMeasurement.Any(AnyCalculate);
		var inferenceFlag = outcomeEvidence.Any(x => x.Method != "reviewed-assertions") ? MetricQualityFlag.AutomaticResultInference : MetricQualityFlag.None;
		var pointers = await db.Set<BrowserTelemetryEvent>().AsNoTracking()
			.Where(x => x.SessionTaskExecutionId == taskExecutionId && x.EventType == "pointer")
			.OrderBy(x => x.ClientWallClockAt).ThenBy(x => x.SequenceNumber).ToListAsync(ct);
		var gazeRows = await db.Set<GazeSample>().AsNoTracking()
			.Where(x => x.SessionTaskExecutionId == taskExecutionId).OrderBy(x => x.ClientWallClockAt).ToListAsync(ct);
		var definition = await db.ExperimentInterfaces.AsNoTracking()
			.SingleAsync(x => x.Id == context.Task.ExperimentInterfaceId,
			ct);
		var survey = SurveyReferenceProtocol.IsSurvey(definition.HostedTemplateKey);
		var artifactKey = definition.HostedTemplateKey ?? $"external:{definition.AllowedOrigin}";
		var artifactVersion = survey ? SurveyReferenceProtocol.ArtifactVersion(definition.VersionLabel) : definition.VersionLabel + "|measurement-2";
		Guid? retrospectiveReferenceId = explicitRetrospectiveReferenceId;
		if (existing is not null)
		{
			using var saved = JsonDocument.Parse(existing.InputsJson);
			if (saved.RootElement.TryGetProperty("RetrospectiveReferenceExecutionId", out var chosen)
				&& chosen.ValueKind == JsonValueKind.String && chosen.TryGetGuid(out var chosenId))
			{
				retrospectiveReferenceId ??= chosenId;
			}
		}

		var reference = await db.ReferenceExecutions.AsNoTracking()
			.Where(x => x.ExperimentTaskId == context.Task.Id && x.ConfirmedAt != null
			&& (x.ConfirmedAt <= context.Session.StartedAt || x.Id == retrospectiveReferenceId)
			&& x.HostedTemplateKey == artifactKey && x.InterfaceVersion == artifactVersion)
			.OrderByDescending(x => x.ConfirmedAt).ThenByDescending(x => x.RecordedAt).ThenBy(x => x.Id)
			.FirstOrDefaultAsync(ct);
		var referenceActions = reference?.ActionCount ?? context.Task.ReferenceMeaningfulActionCount;
		var referenceMouse = reference?.MousePathLength ?? context.Task.ReferenceMousePathLength;
		var referenceCoordinateSystem = reference?.MouseCoordinateSystem ?? MouseCoordinateSystem.NormalizedViewport;
		IReadOnlyList<StepReferenceMetric> stepMetrics = [];
		if (definition.DeliveryMode == InterfaceDeliveryMode.External && !context.Session.IsVerification)
		{
			var steps = await db.ExperimentTaskSteps.AsNoTracking()
				.Where(x => x.ExperimentTaskId == context.Task.Id).OrderBy(x => x.Order).ToListAsync(ct);
			if (steps.Count > 0)
			{
				var referenceId = reference?.Id ?? Guid.Empty;
				var paths = await db.ReferenceStepPaths.AsNoTracking()
					.Where(x => x.ReferenceExecutionId == referenceId && x.Status == ReferencePathStatus.Ready)
					.ToListAsync(ct);
				var endsSource = paths;
				System.ArgumentNullException.ThrowIfNull(endsSource, "source");
				var endsItems = new List<DateTimeOffset>();
				foreach (var item2 in endsSource)
				{
					if (!(item2.FinishedAt.HasValue))
					{
						continue;
					}

					var selectedItem = item2.FinishedAt!.Value;
					endsItems.Add(selectedItem);
				}

				var ends = endsItems.ToArray();
				var checkpointEvents = await db.Set<BrowserTelemetryEvent>().AsNoTracking()
					.Where(x => x.EventType == "state-changed" && ends.Contains(x.ClientWallClockAt)
					&& db.SessionTaskExecutions.Any(t => t.Id == x.SessionTaskExecutionId
					&& t.ExperimentTaskId == context.Task.Id)).ToListAsync(ct);
				var sources = checkpointEvents.Where(WhereCalculate).Select(GetSessionTaskExecutionId).Distinct()
					.ToArray();
				var referenceEvents = await db.Set<BrowserTelemetryEvent>().AsNoTracking()
					.Where(x => sources.Contains(x.SessionTaskExecutionId)).ToListAsync(ct);
				var actualEvents = await db.Set<BrowserTelemetryEvent>().AsNoTracking()
					.Where(x => x.SessionTaskExecutionId == taskExecutionId).ToListAsync(ct);
				stepMetrics = StepReferenceComparison.Calculate(steps, paths, actualEvents, referenceEvents,
					context.Execution.StartedAt!.Value, context.Execution.FinishedAt!.Value, calculator,
					new(referenceActions,
					referenceMouse, context.Task.InactivityThresholdMs, context.Task.IncludeOutOfAppInInactivity));
				var complete = stepMetrics.All(AllCalculate);
				referenceActions = complete ? stepMetrics.Sum(GetValue) : null;
				referenceMouse = complete && stepMetrics.All(GetHasValue) ? stepMetrics.Sum(GetValue2) : null;
			}
		}

		var protocol = new MetricProtocol(referenceActions, referenceMouse, context.Task.InactivityThresholdMs,
			context.Task.IncludeOutOfAppInInactivity, context.Task.MinorErrorWeight, context.Task.MajorErrorWeight,
			context.Task.CriticalErrorWeight, context.Task.GazeBoundaryHysteresis,
			context.Task.GazeMinimumStableDurationMs, context.Task.MetricAlgorithmVersion, referenceCoordinateSystem);
		var experiment = await db.Experiments.AsNoTracking().SingleAsync(x => x.Id == definition.ExperimentId, ct);
		var gazeRequested = await db.Set<TelemetryStream>()
			.AnyAsync(x => x.SessionInterfaceExecutionId == interfaceExecutionId
			&& x.ProducerType == ProducerType.EyeTracking,
			ct);
		var expectGaze = !context.Session.IsVerification
			&& (experiment.GazeTrackingPolicy == GazeTrackingPolicy.Required || gazeRequested);
		var gazeSampling = MetricCalculator.GazeSampling(gazeRows.Where(x => x.ClientWallClockAt >= context.Execution.StartedAt
			&& x.ClientWallClockAt <= context.Execution.FinishedAt).Select(SelectCalculate).ToArray());
		var calculation = calculator.Calculate(new(context.Execution.StartedAt!.Value, context.Execution.FinishedAt,
			context.Execution.Status == TaskExecutionStatus.Completed
				&& (survey ? context.Execution.ResultValidity == TaskResultValidity.Success : context.Execution.ResultValidity != TaskResultValidity.IncorrectResult),
			timeline.Any(AnyCalculate2), protocol, timeline.Select(ToMetricEvent).ToArray(),
			pointers.Select(ToMouseSample).ToArray(), gazeRows.Select(SelectCalculate2).ToArray(),
			(!context.Session.IsVerification || retrospectiveReferenceId.HasValue) && !legacyMeasurement, expectGaze,
			IncorrectResult: context.Execution.ResultValidity == TaskResultValidity.IncorrectResult));
		if (stepMetrics.Count > 0)
		{
			var actualActions = stepMetrics.All(GetHasValue2) ? stepMetrics.Sum(GetValue3) : (int? )null;
			var actualMouse = stepMetrics.All(GetHasValue3) ? stepMetrics.Sum(GetValue4) : (double? )null;
			calculation = calculation with
			{
				InteractionOverhead = referenceActions > 0
					&& actualActions.HasValue ? (actualActions.Value - referenceActions.Value) / (double)referenceActions.Value : null,
				ActualMousePathLengthNormalized = actualMouse,
				RelativeMousePathLength = referenceMouse > 0
					&& actualMouse.HasValue ? (actualMouse.Value - referenceMouse.Value) / referenceMouse.Value : null,
				QualityFlags = calculation.QualityFlags | (actualMouse is null ? MetricQualityFlag.InsufficientMouseData : MetricQualityFlag.None)
			};
		}

		var gazeQuality = CaptureQuality.Gaze(gazeRows.Select(SelectCalculate2).ToArray(),
			context.Execution.StartedAt!.Value, context.Execution.FinishedAt!.Value, calculation.FocusIntervals,
			protocol);
		var screenHealth = await ScreenHealthAsync(taskExecutionId, context.Execution.StartedAt.Value,
			context.Execution.FinishedAt.Value, ct);
		var screenCoverage = screenHealth.Coverage;
		var external = definition.HostedTemplateKey is null;
		var revisitObservation = RevisitObservation.Evaluate(calculation.StateSequence, external, screenCoverage,
			screenHealth.NavigationAnchorsAvailable);
		var revisitEligible = revisitObservation.Eligible;
		var measurementFlags = (expectGaze
			&& !gazeQuality.Eligible ? MetricQualityFlag.LowGazeCoverage : MetricQualityFlag.None) | (!revisitEligible ? MetricQualityFlag.IncompleteScreenObservation : MetricQualityFlag.None);
		var result = new TaskMetricResult
		{
			Id = existing?.Id ?? Guid.NewGuid(),
			SessionTaskExecutionId = taskExecutionId,
			AlgorithmVersion = protocol.AlgorithmVersion,
			CalculatedAt = timeProvider.GetUtcNow(),
			TaskCompletionTimeMs = calculation.TaskCompletionTimeMs,
			WeightedErrorRate = calculation.WeightedErrorRate,
			TaskSuccess = calculation.TaskSuccess,
			RevisitRate = revisitObservation.Rate,
			InteractionOverhead = calculation.InteractionOverhead,
			InactivityRatio = calculation.InactivityRatio,
			ActualMousePathLength = calculation.ActualMousePathLength,
			ActualMousePathLengthNormalized = calculation.ActualMousePathLengthNormalized,
			RelativeMousePathLength = calculation.RelativeMousePathLength,
			QuadrantGazeDwellMeanMs = calculation.QuadrantGazeDwellMeanMs,
			MeaningfulActionCount = calculation.MeaningfulActionCount,
			WeightedErrorSum = calculation.WeightedErrorSum,
			DerivedCriticalErrorCount = calculation.DerivedCriticalErrorCount,
			StateVisitCount = revisitObservation.States.Count,
			UniqueStateCount = revisitObservation.States.Distinct(StringComparer.Ordinal).Count(),
			TotalInactivityMs = calculation.InactivityIntervals.Where(GetIncludedInMetric).Sum(GetDurationMs),
			TotalOutOfAppMs = calculation.FocusIntervals.Sum(GetDurationMs),
			MouseSampleCount = pointers.Count,
			ValidGazeSampleCount = gazeRows.Count(CountCalculate),
			InvalidGazeSampleCount = calculation.InvalidGazeSamples,
			OutsideMeasuredAreaGazeSampleCount = calculation.OutsideMeasuredAreaGazeSamples,
			QualityFlags = (long)(calculation.QualityFlags | measurementFlags | inferenceFlag | (legacyMeasurement ? MetricQualityFlag.LegacyMeasurementProtocol : MetricQualityFlag.None)),
			InputsJson = JsonSerializer.Serialize(new { ContextPolicyVersion = 11,
				ReferenceActiveTimeMs = stepMetrics.Count > 0
				&& stepMetrics.All(AllCalculate2) ? stepMetrics.Sum(GetValue5) : (double? )null,
				ReferencePathPolicy = stepMetrics.Count > 0 ? "closest-per-step-v1" : "task-reference-v1",
				StepReferences = stepMetrics,
				ReferenceComparedActions = stepMetrics.Count > 0 ? (stepMetrics.All(GetHasValue2) ? stepMetrics.Sum(GetValue3) : (int? )null) : calculation.MeaningfulActionCount,
				GazeClampedSampleCount = gazeRows.Count(CountCalculate2),
				GazeQualityPolicy = CaptureQuality.PolicyVersion, GazeEligibleForAnalysis = expectGaze
				&& gazeQuality.Eligible, GazeObservedCoverage = gazeQuality.Coverage,
				GazeP90IntervalMs = gazeQuality.P90IntervalMs,
				RevisitPolicy = "navigation-only-v3; legacy-v2-page-only",
				RevisitEligibleForAnalysis = revisitEligible, ScreenObservationCoverage = screenCoverage,
				CompletionAttemptPolicy = "per-step-first-two-minor-third-onward-major-v1",
				GazeEstimationPolicy = MetricCalculator.GazeEstimationPolicyVersion,
				GazeBoundaryHysteresis = protocol.GazeBoundaryHysteresis,
				GazeMinimumStableDurationMs = protocol.GazeMinimumStableDurationMs,
				GazeMedianIntervalMs = gazeSampling.MedianIntervalMs, GazeMaximumGapMs = gazeSampling.MaximumGapMs,
				MeasurementProtocol = legacyMeasurement ? "legacy" : "measurement-2",
				AutomaticResultPolicy = "reviewed-result-v2", OutcomeEvidence = outcomeEvidence,
				calculation.StateSequence, ReferenceMeaningfulActions = protocol.ReferenceMeaningfulActionCount,
				ReferenceMousePath = protocol.ReferenceMousePathLength,
				ReferenceMouseCoordinateSystem = protocol.ReferenceMouseCoordinateSystem.ToString(),
				ReferenceExecutionId = reference?.Id, RetrospectiveReferenceExecutionId = retrospectiveReferenceId,
				MouseFirst = pointers.FirstOrDefault()is { } first ? Point(first) : null,
				MouseLast = pointers.LastOrDefault()is { } last ? Point(last) : null,
				ViewportWidth = pointers.Select(SelectCalculate4).FirstOrDefault(FirstOrDefaultCalculate),
				ViewportHeight = pointers.Select(SelectCalculate5).FirstOrDefault(FirstOrDefaultCalculate),
				DevicePixelRatio = pointers.Select(SelectCalculate6).FirstOrDefault(FirstOrDefaultCalculate) })
		};
		var gazeAssessment = GazeQualityRefresh.Evaluate(result.InputsJson, result.QualityFlags, gazeQuality,
			expectGaze);
		var revisitAssessment = RevisitQualityRefresh.Evaluate(gazeAssessment.InputsJson, gazeAssessment.QualityFlags,
			calculation.StateSequence, external, screenCoverage, screenHealth.NavigationAnchorsAvailable);
		if (existing is null)
		{
			db.Add(result);
		}
		else
		{
			db.Entry(existing).CurrentValues.SetValues(result);
			db.RemoveRange(await db.Set<TaskInactivityInterval>().Where(x => x.TaskMetricResultId == existing.Id)
				.ToListAsync(ct));
			db.RemoveRange(await db.Set<TaskFocusInterval>().Where(x => x.TaskMetricResultId == existing.Id)
				.ToListAsync(ct));
			db.RemoveRange(await db.Set<GazeDwellInterval>().Where(x => x.TaskMetricResultId == existing.Id)
				.ToListAsync(ct));
		}

		db.Entry(existing ?? result).CurrentValues.SetValues(new { revisitAssessment.InputsJson,
			revisitAssessment.QualityFlags });
		db.AddRange(calculation.InactivityIntervals.Select(x => new TaskInactivityInterval { TaskMetricResultId = result.Id,
			StartedAt = x.StartedAt, FinishedAt = x.FinishedAt, DurationMs = x.DurationMs,
			Type = x.InactivityType!.Value, IncludedInMetric = x.IncludedInMetric }));
		db.AddRange(calculation.FocusIntervals.Select(x => new TaskFocusInterval { TaskMetricResultId = result.Id,
			StartedAt = x.StartedAt, FinishedAt = x.FinishedAt, DurationMs = x.DurationMs }));
		db.AddRange(calculation.GazeDwellIntervals.Select(x => new GazeDwellInterval { TaskMetricResultId = result.Id,
			StartedAt = x.StartedAt, FinishedAt = x.FinishedAt, DurationMs = x.DurationMs, Quadrant = x.Quadrant! }));
		var attemptsPolicy = new CompletionAttemptPolicy();
		var attemptEvents = await db.Set<BrowserTelemetryEvent>().AsNoTracking()
			.Where(x => x.SessionTaskExecutionId == taskExecutionId
			&& x.ClientWallClockAt >= context.Execution.StartedAt
			&& x.ClientWallClockAt <= context.Execution.FinishedAt).OrderBy(x => x.ClientWallClockAt)
			.ThenBy(x => x.SequenceNumber).ToListAsync(ct);
		foreach (var item in attemptEvents)
		{
			attemptsPolicy.Classify(item.EventType, item.Payload);
		}

		foreach (var step in await db.SessionTaskStepResults.Where(x => x.SessionTaskExecutionId == taskExecutionId)
			.ToListAsync(ct))
		{
			var selected = stepMetrics.SingleOrDefault(x => x.StepId == step.ExperimentTaskStepId);
			if (selected is not null)
			{
				db.Entry(step).Property(x => x.ClosestReferenceStepPathId).CurrentValue = selected.ReferencePathId;
				db.Entry(step).Property(x => x.PathSimilarity).CurrentValue = selected.Similarity;
			}

			var count = attemptsPolicy.Attempts.GetValueOrDefault(step.ExperimentTaskStepId);
			db.Entry(step).Property(x => x.FailedCompletionAttempts).CurrentValue = count;
			db.Entry(step).Property(x => x.AutomaticErrorSeverity).CurrentValue = Math.Max(step.AutomaticErrorSeverity,
				count >= 3 ? 2 : count > 0 ? 1 : 0);
		}

		await db.SaveChangesAsync(ct);
		training?.NotifyDataChanged();
	}

	/// <summary>
	/// Повертає дані для перевірки результатів оцінювання.
	/// </summary>
	public async Task<MetricsReviewView> GetReviewAsync(Guid taskExecutionId, MetricsReviewQuery query,
		CancellationToken ct)
	{
		await CalculateAsync(taskExecutionId, ct);
		var context = await LoadContextAsync(taskExecutionId, ct);
		var result = await db.TaskMetricResults.AsNoTracking()
			.SingleOrDefaultAsync(x => x.SessionTaskExecutionId == taskExecutionId
			&& x.AlgorithmVersion == context.Task.MetricAlgorithmVersion,
			ct) ?? throw new ResourceNotFoundException("Metrics are available after the task reaches a terminal state.");
		var fullTimeline = await TimelineAsync(taskExecutionId, ct);
		var timeline = fullTimeline;
		if (!string.IsNullOrWhiteSpace(query.EventType))
		{
			timeline = timeline.Where(x => x.EventType == query.EventType).ToList();
		}

		if (!string.IsNullOrWhiteSpace(query.LogicalStateId))
		{
			timeline = timeline.Where(x => x.LogicalStateId == query.LogicalStateId).ToList();
		}

		if (query.ErrorsOnly)
		{
			timeline = timeline.Where(WhereGetReview).ToList();
		}

		if (query.MouseEvents)
		{
			timeline = timeline.Where(WhereGetReview2).ToList();
		}

		if (query.GazeEvents)
		{
			timeline = timeline.Where(WhereGetReview3).ToList();
		}

		if (query.FocusEvents)
		{
			timeline = timeline.Where(WhereGetReview4).ToList();
		}

		var page = Math.Max(1, query.Page);
		var size = Math.Clamp(query.PageSize, 1, 500);
		var rawPage = timeline.Skip((page - 1) * size).Take(size).Select(ToView).ToArray();
		var flags = (MetricQualityFlag)result.QualityFlags;
		var inactivity = await db.TaskInactivityIntervals.AsNoTracking()
			.Where(x => x.TaskMetricResultId == result.Id).OrderBy(x => x.StartedAt).ToListAsync(ct);
		var focus = await db.TaskFocusIntervals.AsNoTracking().Where(x => x.TaskMetricResultId == result.Id)
			.OrderBy(x => x.StartedAt).ToListAsync(ct);
		var dwell = await db.GazeDwellIntervals.AsNoTracking().Where(x => x.TaskMetricResultId == result.Id)
			.OrderBy(x => x.StartedAt).ToListAsync(ct);
		var metrics = FormulaViews(result, context.Task, fullTimeline, dwell, flags, context.Execution.StartedAt);
		var aggregateResults = await db.TaskMetricResults.AsNoTracking()
			.Where(x => db.SessionTaskExecutions.Any(e => e.Id == x.SessionTaskExecutionId
			&& e.ExperimentTaskId == context.Task.Id
			&& db.SessionInterfaceExecutions.Any(i => i.Id == e.SessionInterfaceExecutionId
			&& db.Sessions.Any(s => s.Id == i.SessionId && !s.IsVerification)))).Select(x => new { x.TaskSuccess,
			x.QualityFlags }).ToListAsync(ct);
		var eligibleResults = aggregateResults.Where(x => !((MetricQualityFlag)x.QualityFlags)
			.HasFlag(MetricQualityFlag.TechnicalFailure)).ToArray();
		var successes = eligibleResults.Count(x => x.TaskSuccess);
		return new MetricsReviewView(new(context.Session.Id, context.Participant.AnonymousCode,
			context.Experiment.Title, context.Task.Title, taskExecutionId, context.Execution.StartedAt,
			context.Execution.FinishedAt, result.TaskSuccess,
			flags.HasFlag(MetricQualityFlag.TechnicalFailure) ? "TechnicalFailure" : context.Execution.Status.ToString(),
			context.Task.Id), new(context.Task.Instructions, ReferenceInt(result.InputsJson,
			"ReferenceMeaningfulActions"), ReferenceDouble(result.InputsJson,
			"ReferenceMousePath"), ReferenceString(result.InputsJson,
			"ReferenceMouseCoordinateSystem"), context.Task.InactivityThresholdMs,
				context.Task.IncludeOutOfAppInInactivity, new Dictionary<string,
				int> { ["Minor"] = context.Task.MinorErrorWeight, ["Major"] = context.Task.MajorErrorWeight,
				["Critical"] = context.Task.CriticalErrorWeight }, context.Task.ExpectedResultJson,
				context.Task.ReferenceStateRouteJson, context.Task.MetricAlgorithmVersion,
				context.Task.GazeBoundaryHysteresis, context.Task.GazeMinimumStableDurationMs), new(page,
			size, timeline.Count, rawPage), metrics, inactivity.Select(SelectGetReview).ToArray(),
				focus.Select(SelectGetReview2).ToArray(), dwell.Select(SelectGetReview3).ToArray(),
				JsonDocument.Parse(result.InputsJson).RootElement.GetProperty("StateSequence").EnumerateArray()
				.Select(SelectGetReview4).ToArray(), result.MouseSampleCount, result.ValidGazeSampleCount,
				result.InvalidGazeSampleCount, result.OutsideMeasuredAreaGazeSampleCount,
				calculator.TaskCompletionRate(eligibleResults.Select(x => x.TaskSuccess).ToArray()), successes,
				eligibleResults.Length, result.CalculatedAt, ReadStepReferences(result.InputsJson));
	}

	// Під час цього службового оновлення не перераховуємо еталони та інші показники.
	/// <summary>
	/// Оновлює оцінку придатності спостереження за повторними відвідуваннями.
	/// </summary>
	public async Task<bool> RefreshRevisitAsync(Guid taskExecutionId, CancellationToken ct)
	{
		var context = await LoadContextAsync(taskExecutionId, ct);
		if (context.Execution.Status is not (TaskExecutionStatus.Completed or TaskExecutionStatus.Failed)
			|| context.Execution.StartedAt is null || context.Execution.FinishedAt is null)
		{
			return false;
		}

		if (await db.Set<TelemetryStream>().AsNoTracking()
			.AnyAsync(x => x.SessionInterfaceExecutionId == context.Execution.SessionInterfaceExecutionId
			&& x.Status != TelemetryStreamStatus.Sealed && x.Status != TelemetryStreamStatus.Revoked,
			ct))
		{
			return false;
		}

		var existing = await db.TaskMetricResults.SingleOrDefaultAsync(x => x.SessionTaskExecutionId == taskExecutionId
			&& x.AlgorithmVersion == context.Task.MetricAlgorithmVersion,
			ct);
		if (existing is null || RevisitQualityRefresh.IsCurrent(existing.InputsJson))
		{
			return false;
		}

		await RefreshRevisitAsync(existing, context, ct);
		await db.SaveChangesAsync(ct);
		training?.NotifyDataChanged();
		return true;
	}

	#endregion


	#region Приватні методи

	private static IReadOnlyList<StepReferenceMetricView> ReadStepReferences(string json)
	{
		using var document = JsonDocument.Parse(json);
		return document.RootElement.TryGetProperty("StepReferences",
			out var steps) ? JsonSerializer.Deserialize<StepReferenceMetricView[]>(steps.GetRawText()) ?? [] : [];
	}

	private async Task<MetricContext> LoadContextAsync(Guid id, CancellationToken ct)
	{
		var execution = await db.SessionTaskExecutions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id,
			ct) ?? throw new ResourceNotFoundException($"Task execution '{id}' was not found.");
		var interfaceExecution = await db.SessionInterfaceExecutions.AsNoTracking()
			.SingleAsync(x => x.Id == execution.SessionInterfaceExecutionId,
			ct);
		var session = await db.Sessions.AsNoTracking().SingleAsync(x => x.Id == interfaceExecution.SessionId, ct);
		var participant = await db.Participants.AsNoTracking().SingleAsync(x => x.Id == session.ParticipantId, ct);
		var access = await db.ExperimentAccessLinks.AsNoTracking()
			.SingleAsync(x => x.Id == session.ExperimentAccessLinkId,
			ct);
		var experiment = await db.Experiments.AsNoTracking().SingleAsync(x => x.Id == access.ExperimentId, ct);
		var task = await db.ExperimentTasks.AsNoTracking().SingleAsync(x => x.Id == execution.ExperimentTaskId, ct);
		return new(execution, session, participant, experiment, task);
	}

	private async Task RefreshRevisitAsync(TaskMetricResult existing, MetricContext context, CancellationToken ct)
	{
		var navigationTimeline = await TimelineAsync(context.Execution.Id, ct);
		var definition = await db.ExperimentInterfaces.AsNoTracking()
			.SingleAsync(x => x.Id == context.Task.ExperimentInterfaceId,
			ct);
		var health = await ScreenHealthAsync(context.Execution.Id, context.Execution.StartedAt!.Value,
			context.Execution.FinishedAt!.Value, ct);
		var assessment = RevisitQualityRefresh.Evaluate(existing.InputsJson, existing.QualityFlags,
			navigationTimeline.Where(x => x.EventType == "state-changed"
				&& x.Timestamp >= context.Execution.StartedAt && x.Timestamp <= context.Execution.FinishedAt
				&& x.LogicalStateId != null).Select(SelectRefreshRevisit),
			definition.HostedTemplateKey is null, health.Coverage, health.NavigationAnchorsAvailable);
		db.Entry(existing).CurrentValues.SetValues(new { assessment.InputsJson, assessment.QualityFlags,
			RevisitRate = assessment.Observation.Rate, StateVisitCount = assessment.Observation.States.Count,
			UniqueStateCount = assessment.Observation.States.Distinct(StringComparer.Ordinal).Count(),
			CalculatedAt = timeProvider.GetUtcNow() });
	}

	private async Task<(double Coverage, bool? NavigationAnchorsAvailable)> ScreenHealthAsync(Guid taskId,
		DateTimeOffset start, DateTimeOffset end, CancellationToken ct)
	{
		var events = await db.Set<BrowserTelemetryEvent>().AsNoTracking()
			.Where(x => x.SessionTaskExecutionId == taskId && x.EventType == "state-changed"
			&& x.ClientWallClockAt >= start && x.ClientWallClockAt <= end).Select(x => new { x.ClientWallClockAt,
			x.Payload }).ToArrayAsync(ct);
		var health = events.Select(x =>
		{
			using var doc = JsonDocument.Parse(x.Payload);
			var root = doc.RootElement;
			var observed = Text(root, "kind") == "screen-observer-health" && (!root.TryGetProperty("documentVisible",
				out var visible) || visible.ValueKind != JsonValueKind.False);
			// До версії v4 події стану збору надсилалися лише за наявності вибраних орієнтирів навігації.
			var anchors = !root.TryGetProperty("navigationAnchorsAvailable", out var value)
				|| value.ValueKind == JsonValueKind.True;
			return new
			{
				x.ClientWallClockAt,
				Observed = observed,
				Anchors = anchors
			};
		}).Where(x => x.Observed).ToArray();
		return (CaptureQuality.ScreenCoverage(health.Select(x => x.ClientWallClockAt), start, end),
			health.Length == 0 ? null : health.All(x => x.Anchors));
	}

	private async Task<List<TimelineRow>> TimelineAsync(Guid id, CancellationToken ct)
	{
		var browser = await db.Set<BrowserTelemetryEvent>().AsNoTracking()
			.Where(x => x.SessionTaskExecutionId == id).OrderBy(x => x.ClientWallClockAt)
			.ThenBy(x => x.SequenceNumber).ToListAsync(ct);
		var hasScreenVisits = browser.Any(AnyTimeline);
		var hasV2 = browser.Any(AnyTimeline2);
		var hasV3 = browser.Any(AnyTimeline3);
		string? lastNavigation = null;
		var attempts = new CompletionAttemptPolicy();
		var rows = browser.Select(x =>
		{
			using var doc = JsonDocument.Parse(x.Payload);
			var root = doc.RootElement;
			var eventType = x.EventType == "page-navigation" ? "state-changed" : x.EventType;
			var severity = attempts.Classify(x.EventType, x.Payload);
			if (severity is not null)
			{
				eventType = "error";
			}

			var pageEvent = x.EventType is "document-start" or "page-navigation";
			var state = Text(root, "logicalStateId") ?? (!hasScreenVisits && pageEvent ? PageState(root) : null);
			if (!hasScreenVisits && state is null && x.EventType == "state-changed" && Text(root,
				"kind")is "reference-step-checkpoint" or "participant-step-completed" && Text(root,
				"stepId")is { } step)
			{
				state = "step:" + step;
			}

			if (hasScreenVisits && state?.StartsWith("screen", StringComparison.Ordinal) != true)
			{
				state = null;
			}

			if (hasV2 || hasV3)
			{
				// У версії v2 хеші поєднували діалоги та заголовки з навігацією. Відокремити їх
				// після запису неможливо, тому враховуємо лише зафіксовані зміни сторінок.
				state = hasV3 ? (Text(root, "logicalStateId")?.StartsWith("screen-v3:") == true ? Text(root,
					"logicalStateId") : null) : (pageEvent ? PageState(root) : null);
				if (state is not null)
				{
					if (state == lastNavigation)
					{
						state = null;
					}
					else
					{
						lastNavigation = state;
						eventType = "state-changed";
					}
				}
			}
			else if (!hasScreenVisits && pageEvent && state is not null)
			{
				if (state == lastNavigation)
				{
					state = null;
				}
				else
				{
					lastNavigation = state;
					eventType = "state-changed";
				}
			}

			return new TimelineRow(x.ClientWallClockAt, eventType, state, Text(root,
				"relatedElement") ?? Element(root), Text(root,
				"valueCategory"), Number(root,
				"clientX"), Number(root,
				"clientY"), Number(root,
				"pageX"), Number(root,
				"pageY"), Number(root,
				"scrollX"), Number(root,
				"scrollY"), null, Text(root,
				"focusState"), severity, Number(root,
				"weight"), Text(root,
				"description"), x.SequenceNumber);
		}).ToList();
		var legacyIds = ExternalReferenceActions.LegacyClicks(browser).Select(SelectTimeline).ToHashSet();
		rows.AddRange(rows.Where(x => x.EventType == "click" && x.Sequence.HasValue
			&& legacyIds.Contains((x.Timestamp, x.Sequence.Value))).Select(SelectTimeline2).ToArray());
		var gaze = await db.Set<GazeSample>().AsNoTracking().Where(x => x.SessionTaskExecutionId == id)
			.OrderBy(x => x.ClientWallClockAt).ThenBy(x => x.SequenceNumber).ToListAsync(ct);
		rows.AddRange(gaze.Select(SelectTimeline3));
		return rows.OrderBy(GetTimestamp).ToList();
	}

	private static string? PageState(JsonElement payload)
	{
		return Text(payload, "pageKey")is { Length: > 0 } page ? "page:" + (Text(payload,
			"origin") ?? "unknown-origin") + ":" + page : null;
	}

	private static MetricTimelineEvent ToMetricEvent(TimelineRow x)
	{
		return new(x.Timestamp, x.EventType, x.LogicalStateId, Enum.TryParse<ErrorSeverity>(x.ErrorSeverity, true,
			out var severity) ? severity : null, x.Sequence ?? 0);
	}

	private static MouseMetricSample ToMouseSample(BrowserTelemetryEvent x)
	{
		using var doc = JsonDocument.Parse(x.Payload);
		return new(x.ClientWallClockAt, Number(doc.RootElement, "clientX") ?? double.NaN, Number(doc.RootElement,
			"clientY") ?? double.NaN, x.SequenceNumber, Number(doc.RootElement,
			"normalizedX"), Number(doc.RootElement,
			"normalizedY"), Number(doc.RootElement,
			"viewportWidth"), Number(doc.RootElement,
			"viewportHeight"), Number(doc.RootElement,
			"devicePixelRatio"), x.DocumentInstanceId.ToString());
	}

	private static object Point(BrowserTelemetryEvent x)
	{
		var p = ToMouseSample(x);
		return new
		{
			p.Timestamp,
			p.X,
			p.Y,
			p.NormalizedX,
			p.NormalizedY,
			p.ViewportWidth,
			p.ViewportHeight,
			p.DevicePixelRatio
		};
	}

	private static string? Text(JsonElement root, string name)
	{
		return root.TryGetProperty(name, out var x) && x.ValueKind == JsonValueKind.String ? x.GetString() : null;
	}

	private static double? Number(JsonElement root, string name)
	{
		return root.TryGetProperty(name, out var x) && x.ValueKind == JsonValueKind.Number
			&& x.TryGetDouble(out var value) ? value : null;
	}

	private static double? PayloadNumber(string payload, string name)
	{
		using var document = JsonDocument.Parse(payload);
		return Number(document.RootElement, name);
	}

	private static string? Element(JsonElement root)
	{
		return root.TryGetProperty("element", out var x) && x.TryGetProperty("elementInstanceId",
			out var id) ? id.GetString() : null;
	}

	private static string ZoneName(string zone)
	{
		return zone switch
		{
			"0:0" => "Q1",
			"1:0" => "Q2",
			"0:1" => "Q3",
			"1:1" => "Q4",
			_ => zone
		};
	}

	private static RawTimelineItemView ToView(TimelineRow x)
	{
		return new(x.Timestamp, x.EventType, x.LogicalStateId, x.Target, x.Value, x.ClientX, x.ClientY, x.PageX,
			x.PageY, x.ScrollX, x.ScrollY, x.GazeQuadrant, x.FocusState, x.ErrorSeverity, x.ErrorWeight, x.Description,
			x.Sequence);
	}

	private static FormulaMetricView[] FormulaViews(TaskMetricResult r,
		CognitiveLoad.Domain.Experiments.ExperimentTask task, IReadOnlyList<TimelineRow> timeline,
		IReadOnlyList<GazeDwellInterval> dwell, MetricQualityFlag flags, DateTimeOffset? startedAt)
	{
		var referenceActions = ReferenceInt(r.InputsJson, "ReferenceMeaningfulActions");
		var comparedActions = ReferenceInt(r.InputsJson, "ReferenceComparedActions") ?? r.MeaningfulActionCount;
		var referenceMouse = ReferenceDouble(r.InputsJson, "ReferenceMousePath");
		var confirmedAt = timeline.LastOrDefault(LastOrDefaultFormulaViews)?.Timestamp;
		double? timeToObservedResult = startedAt.HasValue && confirmedAt.HasValue
			&& confirmedAt >= startedAt ? (confirmedAt.Value - startedAt.Value).TotalMilliseconds : null;
		return[Metric("Raw click count", timeline.Count(CountFormulaViews), "N_click = count(click)",
			"Recorded clicks inside the measured area", new() { { "clicks", timeline.Count(CountFormulaViews) } },
				[]), Metric("Meaningful action count",
			r.MeaningfulActionCount, "N_a = count(meaningful-interaction)", "Committed logical actions",
			new() { { "actions", r.MeaningfulActionCount } }, []), Metric("Time to last confirmed step result",
			timeToObservedResult, "T_observed = last_confirmed_result - start",
			"Observed stable result; excludes subsequent finish-button delay",
			new() { { "elapsedMs", timeToObservedResult } }, []), Metric("Task completion time",
				r.TaskCompletionTimeMs, "T = t_end - t_start", $"{r.TaskCompletionTimeMs} ms", new() { { "elapsedMs",
				r.TaskCompletionTimeMs } }, Names(flags,
			MetricQualityFlag.InvalidDuration)), Metric("Weighted error rate", r.WeightedErrorRate,
				"ER_w = Σw_j / N_a", $"{r.WeightedErrorSum} / {r.MeaningfulActionCount}", new() { { "minorCount",
				timeline.Count(CountFormulaViews3) }, { "minorWeight", task.MinorErrorWeight }, { "majorCount",
				timeline.Count(CountFormulaViews4) }, { "majorWeight", task.MajorErrorWeight }, { "criticalCount",
				timeline.Count(CountFormulaViews5) + r.DerivedCriticalErrorCount }, { "derivedCriticalCount",
				r.DerivedCriticalErrorCount }, { "criticalWeight", task.CriticalErrorWeight }, { "weightedErrorSum",
				r.WeightedErrorSum }, { "meaningfulActions", r.MeaningfulActionCount } }, Names(flags,
			MetricQualityFlag.ZeroMeaningfulActions)), Metric("Task success", r.TaskSuccess ? 1 : 0, "S_i ∈ {0,1}",
				r.TaskSuccess ? "1" : "0", new() { { "success", r.TaskSuccess ? 1 : 0 } }, Names(flags,
			MetricQualityFlag.TechnicalFailure, MetricQualityFlag.AutomaticResultInference)),
				Metric("Спостережені повернення", r.StateVisitCount - r.UniqueStateCount, "V - U",
				"Повторне відвідування сторінки або навігаційної вкладки; для старого screen-v2 доступні лише сторінки",
				new(), Names(flags,
			MetricQualityFlag.IncompleteScreenObservation)), Metric("Revisit rate", r.RevisitRate, "R = (V - U) / V",
				$"({r.StateVisitCount} - {r.UniqueStateCount}) / {r.StateVisitCount}", new() { { "V",
				r.StateVisitCount }, { "U", r.UniqueStateCount } }, Names(flags,
			MetricQualityFlag.NoLogicalStateVisits, MetricQualityFlag.IncompleteScreenObservation)),
				Metric("Interaction overhead", r.InteractionOverhead, "IO = (N_actual - N_ref) / N_ref",
				$"({comparedActions} - {referenceActions}) / {referenceActions}", new() { { "actual",
				comparedActions }, { "reference", referenceActions } }, Names(flags,
			MetricQualityFlag.MissingOrInvalidReferenceActionCount, MetricQualityFlag.ActualActionsBelowReference)),
				Metric("Inactivity ratio", r.InactivityRatio,
				"T_inactive = Σ max(0, input_gap_j - θ); IR = T_inactive / T",
				$"{r.TotalInactivityMs} / {r.TaskCompletionTimeMs}", new() { { "thresholdMs",
				task.InactivityThresholdMs }, { "excessInactivityMs", r.TotalInactivityMs }, { "elapsedMs",
				r.TaskCompletionTimeMs } }, Names(flags,
			MetricQualityFlag.InvalidDuration)), Metric("Relative mouse path length", r.RelativeMousePathLength,
				"L_rel = (L_norm - L_ref_norm) / L_ref_norm",
				$"({r.ActualMousePathLengthNormalized} - {referenceMouse}) / {referenceMouse}",
				new() { { "sampleCount", r.MouseSampleCount }, { "actualNormalized",
				r.ActualMousePathLengthNormalized }, { "referenceNormalized", referenceMouse }, { "actualRawCssPx",
				r.ActualMousePathLength } }, Names(flags,
			MetricQualityFlag.MissingOrInvalidReferenceMousePathLength, MetricQualityFlag.InvalidMouseCoordinates,
			MetricQualityFlag.InsufficientMouseData, MetricQualityFlag.MissingMouseViewportMetadata,
			MetricQualityFlag.DiscontinuousMouseData)), Metric("Покриття спостереження екранів",
				ReferenceDouble(r.InputsJson,
			"ScreenObservationCoverage"), "observed / task duration",
				"Для зовнішнього сайту потрібно ≥ 80%; за меншого покриття повернення є лише частковим спостереженням",
				new(), Names(flags,
			MetricQualityFlag.IncompleteScreenObservation)), Metric("Покриття погляду", ReferenceDouble(r.InputsJson,
			"GazeObservedCoverage"), "valid adjacent intervals ≤ 250 ms / task duration",
				"Мінімум 50% покриття й 30 придатних зразків; 50–70% — обмежене покриття. Медіана ≤ 200 мс, P90 ≤ 250 мс. Пропуски понад 250 мс не заповнюються.",
				new(), Names(flags,
			MetricQualityFlag.LowGazeCoverage, MetricQualityFlag.PartialGazeCoverage)),
				Metric("Gaze sampling interval", ReferenceDouble(r.InputsJson,
			"GazeMedianIntervalMs"), "median(t[i+1] - t[i])", "Milliseconds between recorded samples",
				new() { { "medianMs", ReferenceDouble(r.InputsJson,
			"GazeMedianIntervalMs") } }, Names(flags,
			MetricQualityFlag.LowFrequencyGazeEstimate)),
				Metric(flags.HasFlag(MetricQualityFlag.LowFrequencyGazeEstimate) ? "Estimated gaze interval coverage" : "Observed gaze interval coverage",
				r.TaskCompletionTimeMs is> 0
				&& r.ValidGazeSampleCount > 0 ? dwell.Sum(GetDurationMs3) / r.TaskCompletionTimeMs.Value : null,
				"coverage = sum(intervals) / task_time",
				flags.HasFlag(MetricQualityFlag.LowFrequencyGazeEstimate) ? "Coarse estimate between consecutive valid samples in the same quadrant; excludes focus loss and long gaps" : "No interpolation across gaps over 250 ms",
				new() { { "intervalMs", dwell.Sum(GetDurationMs3) }, { "taskMs", r.TaskCompletionTimeMs },
				{ "maximumGapMs", ReferenceDouble(r.InputsJson,
			"GazeMaximumGapMs") } }, Names(flags,
			MetricQualityFlag.DiscontinuousGazeData, MetricQualityFlag.LowFrequencyGazeEstimate)),
				Metric(flags.HasFlag(MetricQualityFlag.LowFrequencyGazeEstimate) ? "Estimated quadrant residence duration (low frequency)" : "Quadrant gaze dwell duration",
				r.QuadrantGazeDwellMeanMs, "D_mean = Σd_j / n", $"{dwell.Sum(GetDurationMs3)} / {dwell.Count}",
				new() { { "dwellSumMs", dwell.Sum(GetDurationMs3) }, { "dwellCount", dwell.Count }, { "validSamples",
				r.ValidGazeSampleCount }, { "invalidSamples", r.InvalidGazeSampleCount }, { "outsideSamples",
				r.OutsideMeasuredAreaGazeSampleCount } }, Names(flags,
			MetricQualityFlag.InsufficientGazeData, MetricQualityFlag.InvalidGazeData,
			MetricQualityFlag.DiscontinuousGazeData, MetricQualityFlag.LowFrequencyGazeEstimate))];
	}

	private static int? ReferenceInt(string json, string name)
	{
		return (int? )ReferenceDouble(json, name);
	}

	private static double? ReferenceDouble(string json, string name)
	{
		using var document = JsonDocument.Parse(json);
		return document.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
			&& value.TryGetDouble(out var number) ? number : null;
	}

	private static string? ReferenceString(string json, string name)
	{
		using var document = JsonDocument.Parse(json);
		return document.RootElement.TryGetProperty(name, out var value)
			&& value.ValueKind == JsonValueKind.String ? value.GetString() : null;
	}

	private static FormulaMetricView Metric(string name, double? value, string formula, string calculation,
		Dictionary<string, double?> inputs, string[] flags)
	{
		return new(name, value, formula, calculation, inputs, flags);
	}

	private static string[] Names(MetricQualityFlag actual, params MetricQualityFlag[] relevant)
	{
		return relevant.Where(x => actual.HasFlag(x)).Select(SelectNames).ToArray();
	}

	private bool AnyCalculate(string payload)
	{
		using var doc = JsonDocument.Parse(payload);
		return Text(doc.RootElement, "kind") == "measurement-2";
	}

	private bool WhereCalculate(BrowserTelemetryEvent x)
	{
		return StepReferenceComparison.Kind(x) == "reference-step-checkpoint";
	}

	private Guid? GetSessionTaskExecutionId(BrowserTelemetryEvent x)
	{
		return x.SessionTaskExecutionId;
	}

	private bool AllCalculate(StepReferenceMetric x)
	{
		return x.ReferencePathId.HasValue && x.ActualActions.HasValue;
	}

	private int GetValue(StepReferenceMetric x)
	{
		return x.ReferenceActions!.Value;
	}

	private bool GetHasValue(StepReferenceMetric x)
	{
		return x.ReferenceMousePath.HasValue;
	}

	private double GetValue2(StepReferenceMetric x)
	{
		return x.ReferenceMousePath!.Value;
	}

	private GazeMetricSample SelectCalculate(GazeSample x)
	{
		return new GazeMetricSample(x.ClientWallClockAt, false, false, null, null);
	}

	private bool AnyCalculate2(TimelineRow x)
	{
		return x.EventType == "technical-failure";
	}

	private GazeMetricSample SelectCalculate2(GazeSample x)
	{
		return new GazeMetricSample(x.ClientWallClockAt, x.RawIsValid && x.CalibratedIsValid == true,
			x.IsInsideMeasuredArea == true, x.MeasuredXNormalized, x.MeasuredYNormalized, x.SequenceNumber);
	}

	private bool GetHasValue2(StepReferenceMetric x)
	{
		return x.ActualActions.HasValue;
	}

	private int GetValue3(StepReferenceMetric x)
	{
		return x.ActualActions!.Value;
	}

	private bool GetHasValue3(StepReferenceMetric x)
	{
		return x.ActualMousePath.HasValue;
	}

	private double GetValue4(StepReferenceMetric x)
	{
		return x.ActualMousePath!.Value;
	}

	private bool GetIncludedInMetric(CalculatedInterval x)
	{
		return x.IncludedInMetric;
	}

	private double GetDurationMs(CalculatedInterval x)
	{
		return x.DurationMs;
	}

	private bool CountCalculate(GazeSample x)
	{
		return x.RawIsValid && x.CalibratedIsValid == true && x.IsInsideMeasuredArea == true;
	}

	private bool AllCalculate2(StepReferenceMetric x)
	{
		return x.ReferenceActiveTimeMs is> 0;
	}

	private double GetValue5(StepReferenceMetric x)
	{
		return x.ReferenceActiveTimeMs!.Value;
	}

	private bool CountCalculate2(GazeSample x)
	{
		return x.IsInsideMeasuredArea == true && (x.ScreenXNormalized < 0 || x.ScreenXNormalized > 1
			|| x.ScreenYNormalized < 0 || x.ScreenYNormalized > 1);
	}

	private double? SelectCalculate4(BrowserTelemetryEvent x)
	{
		return PayloadNumber(x.Payload, "viewportWidth");
	}

	private bool FirstOrDefaultCalculate(double? x)
	{
		return x is> 0;
	}

	private double? SelectCalculate5(BrowserTelemetryEvent x)
	{
		return PayloadNumber(x.Payload, "viewportHeight");
	}

	private double? SelectCalculate6(BrowserTelemetryEvent x)
	{
		return PayloadNumber(x.Payload, "devicePixelRatio");
	}

	private bool WhereGetReview(TimelineRow x)
	{
		return x.EventType == "error";
	}

	private bool WhereGetReview2(TimelineRow x)
	{
		return x.EventType is "pointer" or "click" or "scroll";
	}

	private bool WhereGetReview3(TimelineRow x)
	{
		return x.EventType == "gaze-sample";
	}

	private bool WhereGetReview4(TimelineRow x)
	{
		return x.EventType is "focus-lost" or "focus-restored" or "visibility-changed";
	}

	private MetricIntervalView SelectGetReview(TaskInactivityInterval x)
	{
		var result1 = x.StartedAt;
		var result2 = x.FinishedAt;
		var result3 = x.DurationMs;
		var convertedString = x.Type.ToString();
		return new MetricIntervalView(result1, result2, result3, convertedString, x.IncludedInMetric);
	}

	private MetricIntervalView SelectGetReview2(TaskFocusInterval x)
	{
		return new MetricIntervalView(x.StartedAt, x.FinishedAt, x.DurationMs, "OutOfApp", false);
	}

	private MetricIntervalView SelectGetReview3(GazeDwellInterval x)
	{
		return new MetricIntervalView(x.StartedAt, x.FinishedAt, x.DurationMs, x.Quadrant, true);
	}

	private string SelectGetReview4(JsonElement x)
	{
		return x.GetString()!;
	}

	private string SelectRefreshRevisit(TimelineRow x)
	{
		return x.LogicalStateId!;
	}

	private bool AnyTimeline(BrowserTelemetryEvent x)
	{
		using var doc = JsonDocument.Parse(x.Payload);
		return Text(doc.RootElement, "logicalStateId")?.StartsWith("screen", StringComparison.Ordinal) == true;
	}

	private bool AnyTimeline2(BrowserTelemetryEvent x)
	{
		using var d = JsonDocument.Parse(x.Payload);
		return Text(d.RootElement, "logicalStateId")?.StartsWith("screen-v2:") == true;
	}

	private bool AnyTimeline3(BrowserTelemetryEvent x)
	{
		using var d = JsonDocument.Parse(x.Payload);
		return Text(d.RootElement, "logicalStateId")?.StartsWith("screen-v3:") == true;
	}

	private (DateTimeOffset ClientWallClockAt, long SequenceNumber) SelectTimeline(BrowserTelemetryEvent x)
	{
		return (x.ClientWallClockAt, x.SequenceNumber);
	}

	private TimelineRow SelectTimeline2(TimelineRow x)
	{
		return x with
		{
			EventType = "meaningful-interaction"
		};
	}

	private TimelineRow SelectTimeline3(GazeSample x)
	{
		return new TimelineRow(x.ClientWallClockAt, "gaze-sample", null, null, null, null, null, null, null, x.ScrollX,
			x.ScrollY, x.Zone2x2 is null ? null : ZoneName(x.Zone2x2), null, null, null, null, x.SequenceNumber);
	}

	private DateTimeOffset GetTimestamp(TimelineRow x)
	{
		return x.Timestamp;
	}

	private static bool LastOrDefaultFormulaViews(TimelineRow x)
	{
		return x.EventType == "result-confirmed";
	}

	private static bool CountFormulaViews(TimelineRow x)
	{
		return x.EventType == "click";
	}

	private static bool CountFormulaViews3(TimelineRow x)
	{
		return x.EventType == "error" && x.ErrorSeverity == "Minor";
	}

	private static bool CountFormulaViews4(TimelineRow x)
	{
		return x.EventType == "error" && x.ErrorSeverity == "Major";
	}

	private static bool CountFormulaViews5(TimelineRow x)
	{
		return x.EventType == "error" && x.ErrorSeverity == "Critical";
	}

	private static double GetDurationMs3(GazeDwellInterval x)
	{
		return x.DurationMs;
	}

	private static string SelectNames(MetricQualityFlag x)
	{
		return x.ToString();
	}

	#endregion
}
