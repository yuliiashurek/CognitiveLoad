using A = CognitiveLoad.Application.Models;
using C = CognitiveLoad.Contracts;

namespace CognitiveLoad.Api.Mapping;

internal static class TransportMapping
{

	#region Публічні методи

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.TelemetryStreamView ToApplication(C.TelemetryStreamView value)
	{
		return new(value.ProducerStreamId, value.SessionInterfaceExecutionId, value.ProducerType, value.Status,
			value.HighestAcceptedSequence, value.IsIncomplete, value.HighestAcceptedDomSnapshotSequence,
			value.DomSnapshotsIncomplete);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.TelemetryStreamView ToContract(A.TelemetryStreamView value)
	{
		return new(value.ProducerStreamId, value.SessionInterfaceExecutionId, value.ProducerType, value.Status,
			value.HighestAcceptedSequence, value.IsIncomplete, value.HighestAcceptedDomSnapshotSequence,
			value.DomSnapshotsIncomplete);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.LatestGazeView ToApplication(C.LatestGazeView value)
	{
		return new(value.GazeSampleId, value.SessionTaskExecutionId, value.ScreenXNormalized, value.ScreenYNormalized,
			value.ClientWallClockAt);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.LatestGazeView ToContract(A.LatestGazeView value)
	{
		return new(value.GazeSampleId, value.SessionTaskExecutionId, value.ScreenXNormalized, value.ScreenYNormalized,
			value.ClientWallClockAt);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.StreamRegistration ToApplication(C.StreamRegistration value)
	{
		return new(value.ProducerStreamId, value.ProducerType, value.ProducerVersion);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.StreamRegistration ToContract(A.StreamRegistration value)
	{
		return new(value.ProducerStreamId, value.ProducerType, value.ProducerVersion);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.ProducerConnection ToApplication(C.ProducerConnection value)
	{
		return new(value.SessionId, value.SessionInterfaceExecutionId, value.ProducerStreamId, value.ProducerType,
			value.RawToken, value.ExpiresAt);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.ProducerConnection ToContract(A.ProducerConnection value)
	{
		return new(value.SessionId, value.SessionInterfaceExecutionId, value.ProducerStreamId, value.ProducerType,
			value.RawToken, value.ExpiresAt);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.EpochRegistration ToApplication(C.EpochRegistration value)
	{
		return new(value.Id, value.Kind, value.ClientWallClockAt, value.ClientMonotonicMicroseconds,
			value.TimeOriginUnixMs);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.EpochRegistration ToContract(A.EpochRegistration value)
	{
		return new(value.Id, value.Kind, value.ClientWallClockAt, value.ClientMonotonicMicroseconds,
			value.TimeOriginUnixMs);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.ClockProbeRequest ToApplication(C.ClockProbeRequest value)
	{
		return new(value.Id, value.ClockEpochId, value.ClientSentAt, value.ClientSentMonotonicUs);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.ClockProbeRequest ToContract(A.ClockProbeRequest value)
	{
		return new(value.Id, value.ClockEpochId, value.ClientSentAt, value.ClientSentMonotonicUs);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.ClockProbeReply ToApplication(C.ClockProbeReply value)
	{
		return new(value.Id, value.ServerReceivedAt, value.ServerSentAt);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.ClockProbeReply ToContract(A.ClockProbeReply value)
	{
		return new(value.Id, value.ServerReceivedAt, value.ServerSentAt);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.ClockProbeAck ToApplication(C.ClockProbeAck value)
	{
		return new(value.ClientReceivedAt, value.ClientReceivedMonotonicUs);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.ClockProbeAck ToContract(A.ClockProbeAck value)
	{
		return new(value.ClientReceivedAt, value.ClientReceivedMonotonicUs);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.BrowserItem ToApplication(C.BrowserItem value)
	{
		return new(value.Id, value.SequenceNumber, value.ClockEpochId, value.DocumentInstanceId,
			value.ClientWallClockAt, value.ClientMonotonicMicroseconds, value.EventType, value.SchemaVersion,
			value.Payload, value.SessionTaskExecutionId);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.BrowserItem ToContract(A.BrowserItem value)
	{
		return new(value.Id, value.SequenceNumber, value.ClockEpochId, value.DocumentInstanceId,
			value.ClientWallClockAt, value.ClientMonotonicMicroseconds, value.EventType, value.SchemaVersion,
			value.Payload, value.SessionTaskExecutionId);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.GazeItem ToApplication(C.GazeItem value)
	{
		return new(value.Id, value.SequenceNumber, value.ClockEpochId, value.ClientWallClockAt,
			value.ClientMonotonicMicroseconds, value.FrameSequenceNumber, value.GazeYawRadians, value.GazePitchRadians,
			value.FaceConfidence, value.RawIsValid, value.InvalidReason, value.InferenceLatencyMs,
			value.CalibrationRunId, value.ScreenXNormalized, value.ScreenYNormalized, value.CalibratedIsValid,
			value.Zone2x2, value.Zone3x3, value.SessionTaskExecutionId, value.MeasuredXNormalized,
			value.MeasuredYNormalized, value.IsInsideMeasuredArea, value.ViewportWidth, value.ViewportHeight,
			value.ScrollX, value.ScrollY);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.GazeItem ToContract(A.GazeItem value)
	{
		return new(value.Id, value.SequenceNumber, value.ClockEpochId, value.ClientWallClockAt,
			value.ClientMonotonicMicroseconds, value.FrameSequenceNumber, value.GazeYawRadians, value.GazePitchRadians,
			value.FaceConfidence, value.RawIsValid, value.InvalidReason, value.InferenceLatencyMs,
			value.CalibrationRunId, value.ScreenXNormalized, value.ScreenYNormalized, value.CalibratedIsValid,
			value.Zone2x2, value.Zone3x3, value.SessionTaskExecutionId, value.MeasuredXNormalized,
			value.MeasuredYNormalized, value.IsInsideMeasuredArea, value.ViewportWidth, value.ViewportHeight,
			value.ScrollX, value.ScrollY);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.BrowserBatch ToApplication(C.BrowserBatch value)
	{
		return new(value.Items.Select(ToApplication).ToArray());
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.BrowserBatch ToContract(A.BrowserBatch value)
	{
		return new(value.Items.Select(ToContract).ToArray());
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.DomFeatureSnapshotItem ToApplication(C.DomFeatureSnapshotItem value)
	{
		return new(value.Id, value.SequenceNumber, value.ClockEpochId, value.DocumentInstanceId,
			value.ClientWallClockAt, value.ClientMonotonicMicroseconds, value.Origin, value.PageKey, value.Trigger,
			value.SchemaVersion, value.ExtractorVersion, value.Fingerprint, value.DevicePixelRatio,
			value.ExtractionDurationMs, value.Coverage, value.Features);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.DomFeatureSnapshotItem ToContract(A.DomFeatureSnapshotItem value)
	{
		return new(value.Id, value.SequenceNumber, value.ClockEpochId, value.DocumentInstanceId,
			value.ClientWallClockAt, value.ClientMonotonicMicroseconds, value.Origin, value.PageKey, value.Trigger,
			value.SchemaVersion, value.ExtractorVersion, value.Fingerprint, value.DevicePixelRatio,
			value.ExtractionDurationMs, value.Coverage, value.Features);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.DomFeatureSnapshotBatch ToApplication(C.DomFeatureSnapshotBatch value)
	{
		return new(value.Items.Select(ToApplication).ToArray());
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.DomFeatureSnapshotBatch ToContract(A.DomFeatureSnapshotBatch value)
	{
		return new(value.Items.Select(ToContract).ToArray());
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.GazeBatch ToApplication(C.GazeBatch value)
	{
		return new(value.Items.Select(ToApplication).ToArray());
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.GazeBatch ToContract(A.GazeBatch value)
	{
		return new(value.Items.Select(ToContract).ToArray());
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.BatchAcknowledgement ToApplication(C.BatchAcknowledgement value)
	{
		return new(value.AcceptedCount, value.DuplicateCount, value.HighestAcceptedSequence, value.Directive);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.BatchAcknowledgement ToContract(A.BatchAcknowledgement value)
	{
		return new(value.AcceptedCount, value.DuplicateCount, value.HighestAcceptedSequence, value.Directive);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.DomFeatureBatchAcknowledgement ToApplication(C.DomFeatureBatchAcknowledgement value)
	{
		return new(value.AcceptedCount, value.DuplicateCount, value.HighestAcceptedSnapshotSequence, value.Directive);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.DomFeatureBatchAcknowledgement ToContract(A.DomFeatureBatchAcknowledgement value)
	{
		return new(value.AcceptedCount, value.DuplicateCount, value.HighestAcceptedSnapshotSequence, value.Directive);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.StreamAcknowledgement ToApplication(C.StreamAcknowledgement value)
	{
		return new(value.Status, value.Directive, value.HighestAcceptedSequence,
			value.HighestAcceptedDomSnapshotSequence);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.StreamAcknowledgement ToContract(A.StreamAcknowledgement value)
	{
		return new(value.Status, value.Directive, value.HighestAcceptedSequence,
			value.HighestAcceptedDomSnapshotSequence);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.SealRequest ToApplication(C.SealRequest value)
	{
		return new(value.FinalSequenceNumber, value.IsIncomplete, value.FinalDomSnapshotSequenceNumber,
			value.DomSnapshotsIncomplete);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.SealRequest ToContract(A.SealRequest value)
	{
		return new(value.FinalSequenceNumber, value.IsIncomplete, value.FinalDomSnapshotSequenceNumber,
			value.DomSnapshotsIncomplete);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.CalibrationArtifact ToApplication(C.CalibrationArtifact value)
	{
		return new(value.Id, value.ModelType, value.GazeModelId, value.GazeModelSha256, value.PreprocessingVersion,
			value.XCoefficients, value.YCoefficients, value.FeatureOrder, value.ScreenWidth, value.ScreenHeight,
			value.ScreenX, value.ScreenY, value.Mirrored, value.ClientCreatedAt, value.QualityMetadata);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.CalibrationArtifact ToContract(A.CalibrationArtifact value)
	{
		return new(value.Id, value.ModelType, value.GazeModelId, value.GazeModelSha256, value.PreprocessingVersion,
			value.XCoefficients, value.YCoefficients, value.FeatureOrder, value.ScreenWidth, value.ScreenHeight,
			value.ScreenX, value.ScreenY, value.Mirrored, value.ClientCreatedAt, value.QualityMetadata);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.MetricsReviewQuery ToApplication(C.MetricsReviewQuery value)
	{
		return new(value.Page, value.PageSize, value.EventType, value.LogicalStateId, value.ErrorsOnly,
			value.MouseEvents, value.GazeEvents, value.FocusEvents);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.MetricsReviewQuery ToContract(A.MetricsReviewQuery value)
	{
		return new(value.Page, value.PageSize, value.EventType, value.LogicalStateId, value.ErrorsOnly,
			value.MouseEvents, value.GazeEvents, value.FocusEvents);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.MetricExecutionView ToApplication(C.MetricExecutionView value)
	{
		return new(value.SessionId, value.ParticipantCode, value.Experiment, value.Task, value.SessionTaskExecutionId,
			value.StartedAt, value.FinishedAt, value.TaskSuccess, value.TechnicalStatus, value.ExperimentTaskId);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.MetricExecutionView ToContract(A.MetricExecutionView value)
	{
		return new(value.SessionId, value.ParticipantCode, value.Experiment, value.Task, value.SessionTaskExecutionId,
			value.StartedAt, value.FinishedAt, value.TaskSuccess, value.TechnicalStatus, value.ExperimentTaskId);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.MetricTaskConfigurationView ToApplication(C.MetricTaskConfigurationView value)
	{
		return new(value.Instruction, value.ReferenceMeaningfulActionCount, value.ReferenceMousePathLength,
			value.ReferenceMouseCoordinateSystem, value.InactivityThresholdMs, value.IncludeOutOfAppInInactivity,
			value.SeverityWeights, value.ExpectedResultJson, value.ReferenceStateRouteJson,
			value.MetricAlgorithmVersion, value.GazeBoundaryHysteresis, value.GazeMinimumStableDurationMs);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.MetricTaskConfigurationView ToContract(A.MetricTaskConfigurationView value)
	{
		return new(value.Instruction, value.ReferenceMeaningfulActionCount, value.ReferenceMousePathLength,
			value.ReferenceMouseCoordinateSystem, value.InactivityThresholdMs, value.IncludeOutOfAppInInactivity,
			value.SeverityWeights, value.ExpectedResultJson, value.ReferenceStateRouteJson,
			value.MetricAlgorithmVersion, value.GazeBoundaryHysteresis, value.GazeMinimumStableDurationMs);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.RawTimelineItemView ToApplication(C.RawTimelineItemView value)
	{
		return new(value.Timestamp, value.EventType, value.LogicalStateId, value.Target, value.Value, value.ClientX,
			value.ClientY, value.PageX, value.PageY, value.ScrollX, value.ScrollY, value.GazeQuadrant, value.FocusState,
			value.ErrorSeverity, value.ErrorWeight, value.Description, value.SequenceNumber);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.RawTimelineItemView ToContract(A.RawTimelineItemView value)
	{
		return new(value.Timestamp, value.EventType, value.LogicalStateId, value.Target, value.Value, value.ClientX,
			value.ClientY, value.PageX, value.PageY, value.ScrollX, value.ScrollY, value.GazeQuadrant, value.FocusState,
			value.ErrorSeverity, value.ErrorWeight, value.Description, value.SequenceNumber);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.RawTimelinePageView ToApplication(C.RawTimelinePageView value)
	{
		return new(value.Page, value.PageSize, value.TotalCount, value.Items.Select(ToApplication).ToArray());
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.RawTimelinePageView ToContract(A.RawTimelinePageView value)
	{
		return new(value.Page, value.PageSize, value.TotalCount, value.Items.Select(ToContract).ToArray());
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.FormulaMetricView ToApplication(C.FormulaMetricView value)
	{
		return new(value.Name, value.Value, value.Formula, value.Calculation, value.Inputs, value.QualityFlags);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.FormulaMetricView ToContract(A.FormulaMetricView value)
	{
		return new(value.Name, value.Value, value.Formula, value.Calculation, value.Inputs, value.QualityFlags);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.MetricIntervalView ToApplication(C.MetricIntervalView value)
	{
		return new(value.StartedAt, value.FinishedAt, value.DurationMs, value.Type, value.IncludedInMetric);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.MetricIntervalView ToContract(A.MetricIntervalView value)
	{
		return new(value.StartedAt, value.FinishedAt, value.DurationMs, value.Type, value.IncludedInMetric);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.MetricsReviewView ToApplication(C.MetricsReviewView value)
	{
		return new(ToApplication(value.Execution), ToApplication(value.TaskConfiguration),
			ToApplication(value.RawTimeline), value.Metrics.Select(ToApplication).ToArray(),
			value.InactivityIntervals.Select(ToApplication).ToArray(),
			value.FocusIntervals.Select(ToApplication).ToArray(),
			value.GazeDwellIntervals.Select(ToApplication).ToArray(), value.StateSequence, value.MouseSampleCount,
			value.ValidGazeSampleCount, value.InvalidGazeSampleCount, value.OutsideMeasuredAreaGazeSampleCount,
			value.TaskCompletionRate, value.TaskCompletionRateNumerator, value.TaskCompletionRateDenominator,
			value.CalculatedAt, value.StepReferences?.Select(ToApplication).ToArray());
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.MetricsReviewView ToContract(A.MetricsReviewView value)
	{
		return new(ToContract(value.Execution), ToContract(value.TaskConfiguration), ToContract(value.RawTimeline),
			value.Metrics.Select(ToContract).ToArray(), value.InactivityIntervals.Select(ToContract).ToArray(),
			value.FocusIntervals.Select(ToContract).ToArray(), value.GazeDwellIntervals.Select(ToContract).ToArray(),
			value.StateSequence, value.MouseSampleCount, value.ValidGazeSampleCount, value.InvalidGazeSampleCount,
			value.OutsideMeasuredAreaGazeSampleCount, value.TaskCompletionRate, value.TaskCompletionRateNumerator,
			value.TaskCompletionRateDenominator, value.CalculatedAt, value.StepReferences?.Select(ToContract)
				.ToArray());
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.StepReferenceMetricView ToApplication(C.StepReferenceMetricView value)
	{
		return new(value.StepId, value.Order, value.Instruction, value.ReferencePathId, value.PathIndex,
			value.Similarity, value.ReferenceActions, value.ReferenceMousePath, value.ActualActions,
			value.ActualMousePath, value.InteractionOverhead, value.RelativeMousePath, value.DurationMs, value.Status);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.StepReferenceMetricView ToContract(A.StepReferenceMetricView value)
	{
		return new(value.StepId, value.Order, value.Instruction, value.ReferencePathId, value.PathIndex,
			value.Similarity, value.ReferenceActions, value.ReferenceMousePath, value.ActualActions,
			value.ActualMousePath, value.InteractionOverhead, value.RelativeMousePath, value.DurationMs, value.Status);
	}

	/// <summary>
	/// Перетворює транспортні дані на модель застосунку.
	/// </summary>
	public static A.MetricsReviewSummaryView ToApplication(C.MetricsReviewSummaryView value)
	{
		return new(value.SessionTaskExecutionId, value.ParticipantCode, value.Task, value.Status, value.FinishedAt);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.MetricsReviewSummaryView ToContract(A.MetricsReviewSummaryView value)
	{
		return new(value.SessionTaskExecutionId, value.ParticipantCode, value.Task, value.Status, value.FinishedAt);
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.ExperimentDatasetPreview ToContract(A.ExperimentDatasetPreview value)
	{
		return new(value.ParticipantCount, value.ExecutionCount, value.CompletedCount, value.TechnicalFailureCount,
			value.WithQualityFlagsCount, value.AssessmentCompletedCount, value.Rows.Select(ToContract).ToArray());
	}

	/// <summary>
	/// Перетворює внутрішню модель на транспортний контракт.
	/// </summary>
	public static C.ExperimentDatasetRow ToContract(A.ExperimentDatasetRow value)
	{
		return new()
		{
			InterfaceName = value.InterfaceName,
			TaskTitle = value.TaskTitle,
			Steps = value.Steps.Select(SelectToContract).ToArray(),
			ParticipantAge = value.ParticipantAge,
			ParticipantActivity = value.ParticipantActivity,
			ParticipantId = value.ParticipantId,
			SessionId = value.SessionId,
			IsVerification = value.IsVerification,
			AnonymousCode = value.AnonymousCode,
			SessionTaskExecutionId = value.SessionTaskExecutionId,
			ExperimentId = value.ExperimentId,
			ExperimentInterfaceId = value.ExperimentInterfaceId,
			InterfaceCondition = value.InterfaceCondition,
			ExperimentTaskId = value.ExperimentTaskId,
			TaskKey = value.TaskKey,
			ExecutionOrder = value.ExecutionOrder,
			IsPilot = value.IsPilot,
			StartedAt = value.StartedAt,
			FinishedAt = value.FinishedAt,
			TaskSuccess = value.TaskSuccess,
			TaskResult = value.TaskResult,
			TechnicalFailure = value.TechnicalFailure,
			TaskCompletionTime = value.TaskCompletionTime,
			WeightedErrorRate = value.WeightedErrorRate,
			RevisitRate = value.RevisitRate,
			InteractionOverhead = value.InteractionOverhead,
			InactivityRatio = value.InactivityRatio,
			RelativeMousePathLength = value.RelativeMousePathLength,
			QuadrantGazeDwellDuration = value.QuadrantGazeDwellDuration,
			GazeMetricMethod = value.GazeMetricMethod,
			GazeMedianIntervalMs = value.GazeMedianIntervalMs,
			MeasurementContextPolicyVersion = value.MeasurementContextPolicyVersion,
			GazeClampedSampleCount = value.GazeClampedSampleCount,
			GazeObservedCoverage = value.GazeObservedCoverage,
			GazeP90IntervalMs = value.GazeP90IntervalMs,
			ScreenObservationCoverage = value.ScreenObservationCoverage,
			GazeEligibleForAnalysis = value.GazeEligibleForAnalysis,
			RevisitEligibleForAnalysis = value.RevisitEligibleForAnalysis,
			MetricAlgorithmVersion = value.MetricAlgorithmVersion,
			MeaningfulActionCount = value.MeaningfulActionCount,
			ErrorCount = value.ErrorCount,
			MinorErrorCount = value.MinorErrorCount,
			MajorErrorCount = value.MajorErrorCount,
			CriticalErrorCount = value.CriticalErrorCount,
			TotalStateVisits = value.TotalStateVisits,
			UniqueStateVisits = value.UniqueStateVisits,
			InactivityDuration = value.InactivityDuration,
			OutOfAppDuration = value.OutOfAppDuration,
			MouseSampleCount = value.MouseSampleCount,
			ActualMousePathLength = value.ActualMousePathLength,
			ReferenceMousePathLength = value.ReferenceMousePathLength,
			ActualMousePathLengthNormalized = value.ActualMousePathLengthNormalized,
			ReferenceMousePathLengthNormalized = value.ReferenceMousePathLengthNormalized,
			ActualMousePathLengthPx = value.ActualMousePathLengthPx,
			MouseCoordinateSystem = value.MouseCoordinateSystem,
			ViewportWidth = value.ViewportWidth,
			ViewportHeight = value.ViewportHeight,
			DevicePixelRatio = value.DevicePixelRatio,
			ReferenceActionCount = value.ReferenceActionCount,
			ReferenceExecutionId = value.ReferenceExecutionId,
			BrowserEventCount = value.BrowserEventCount,
			GazeSampleCount = value.GazeSampleCount,
			ValidGazeSampleCount = value.ValidGazeSampleCount,
			GazeDwellCount = value.GazeDwellCount,
			QualityFlags = value.QualityFlags,
			NasaMentalDemand = value.NasaMentalDemand,
			NasaPhysicalDemand = value.NasaPhysicalDemand,
			NasaTemporalDemand = value.NasaTemporalDemand,
			NasaPerformance = value.NasaPerformance,
			NasaEffort = value.NasaEffort,
			NasaFrustration = value.NasaFrustration,
			RawNasaTlxScore = value.RawNasaTlxScore,
			IntegralIndex = value.IntegralIndex,
			IntegralIndexDifference = value.IntegralIndexDifference,
			IntegralIndexMetricCount = value.IntegralIndexMetricCount,
			IntegralIndexVersion = value.IntegralIndexVersion,
			IntegralIndexStatus = value.IntegralIndexStatus,
			IntegralIndexNote = value.IntegralIndexNote,
			AssessmentVersion = value.AssessmentVersion
		};
	}

	#endregion


	#region Приватні методи

	private static C.ExperimentStepMetric SelectToContract(A.ExperimentStepMetric x)
	{
		return new C.ExperimentStepMetric(x.StepId, x.Order, x.Instruction, x.DurationMs, x.ActualActions,
			x.InteractionOverhead, x.RelativeMousePath, x.ReferenceActiveTimeMs, x.Status);
	}

	#endregion
}
