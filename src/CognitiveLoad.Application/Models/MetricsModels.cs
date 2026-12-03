namespace CognitiveLoad.Application.Models;

public sealed record MetricsReviewQuery(int Page = 1, int PageSize = 100, string? EventType = null,
	string? LogicalStateId = null, bool ErrorsOnly = false, bool MouseEvents = false, bool GazeEvents = false,
	bool FocusEvents = false);

public sealed record MetricExecutionView(Guid SessionId, string ParticipantCode, string Experiment, string Task,
	Guid SessionTaskExecutionId, DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt, bool TaskSuccess,
	string TechnicalStatus, Guid ExperimentTaskId = default);

public sealed record MetricTaskConfigurationView(string Instruction, int? ReferenceMeaningfulActionCount,
	double? ReferenceMousePathLength, string? ReferenceMouseCoordinateSystem, int InactivityThresholdMs,
	bool IncludeOutOfAppInInactivity, IReadOnlyDictionary<string, int> SeverityWeights, string ExpectedResultJson,
	string ReferenceStateRouteJson, string MetricAlgorithmVersion, double GazeBoundaryHysteresis,
	int GazeMinimumStableDurationMs);

public sealed record RawTimelineItemView(DateTimeOffset Timestamp, string EventType, string? LogicalStateId,
	string? Target, string? Value, double? ClientX, double? ClientY, double? PageX, double? PageY, double? ScrollX,
	double? ScrollY, string? GazeQuadrant, string? FocusState, string? ErrorSeverity, double? ErrorWeight,
	string? Description, long? SequenceNumber);

public sealed record RawTimelinePageView(int Page, int PageSize, int TotalCount,
	IReadOnlyList<RawTimelineItemView> Items);

public sealed record FormulaMetricView(string Name, double? Value, string Formula, string Calculation,
	IReadOnlyDictionary<string, double?> Inputs, IReadOnlyList<string> QualityFlags);

public sealed record MetricIntervalView(DateTimeOffset StartedAt, DateTimeOffset FinishedAt, double DurationMs,
	string Type, bool IncludedInMetric);

public sealed record MetricsReviewView(MetricExecutionView Execution, MetricTaskConfigurationView TaskConfiguration,
	RawTimelinePageView RawTimeline, IReadOnlyList<FormulaMetricView> Metrics,
	IReadOnlyList<MetricIntervalView> InactivityIntervals, IReadOnlyList<MetricIntervalView> FocusIntervals,
	IReadOnlyList<MetricIntervalView> GazeDwellIntervals, IReadOnlyList<string> StateSequence, int MouseSampleCount,
	int ValidGazeSampleCount, int InvalidGazeSampleCount, int OutsideMeasuredAreaGazeSampleCount,
	double? TaskCompletionRate, int TaskCompletionRateNumerator, int TaskCompletionRateDenominator,
	DateTimeOffset CalculatedAt, IReadOnlyList<StepReferenceMetricView>? StepReferences = null);

public sealed record StepReferenceMetricView(Guid StepId, int Order, string Instruction, Guid? ReferencePathId,
	int? PathIndex, double? Similarity, int? ReferenceActions, double? ReferenceMousePath,
	int? ActualActions, double? ActualMousePath, double? InteractionOverhead, double? RelativeMousePath,
	double? DurationMs, string Status, double? ReferenceActiveTimeMs = null);

public sealed record MetricsReviewSummaryView(Guid SessionTaskExecutionId, string ParticipantCode, string Task,
	string Status, DateTimeOffset? FinishedAt);
