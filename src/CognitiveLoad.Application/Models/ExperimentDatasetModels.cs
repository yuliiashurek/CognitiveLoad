namespace CognitiveLoad.Application.Models;

public sealed class ExperimentDatasetRow
{
	public string? InterfaceName { get; init; }
	public string? TaskTitle { get; init; }
	public IReadOnlyList<ExperimentStepMetric> Steps { get; init; } = [];
	public double? ReferenceActiveTimeMs { get; init; }
	public double? RelativeTaskCompletionTime { get; init; }
	public Guid? ParticipantAccountId { get; init; }
	public bool TrainingEligible { get; init; }
	public Guid ParticipantId
	{
		get; init;
	}
	public int? ParticipantAge
	{
		get; init;
	}
	public string? ParticipantActivity
	{
		get; init;
	}
	public Guid SessionId
	{
		get; init;
	}
	public bool IsVerification
	{
		get; init;
	}
	public string? AnonymousCode
	{
		get; init;
	}
	public Guid SessionTaskExecutionId
	{
		get; init;
	}
	public Guid ExperimentId
	{
		get; init;
	}
	public Guid ExperimentInterfaceId
	{
		get; init;
	}
	public string InterfaceCondition { get; init; } = "";
	public Guid ExperimentTaskId
	{
		get; init;
	}
	public string TaskKey { get; init; } = "";
	public int ExecutionOrder
	{
		get; init;
	}
	public bool IsPilot
	{
		get; init;
	}
	public DateTimeOffset? StartedAt
	{
		get; init;
	}
	public DateTimeOffset? FinishedAt
	{
		get; init;
	}
	public bool? TaskSuccess
	{
		get; init;
	}
	public string? TaskResult
	{
		get; init;
	}
	public bool TechnicalFailure
	{
		get; init;
	}
	public double? TaskCompletionTime
	{
		get; init;
	}
	public double? WeightedErrorRate
	{
		get; init;
	}
	public double? RevisitRate
	{
		get; init;
	}
	public double? InteractionOverhead
	{
		get; init;
	}
	public double? InactivityRatio
	{
		get; init;
	}
	public double? RelativeMousePathLength
	{
		get; init;
	}
	public double? QuadrantGazeDwellDuration
	{
		get; init;
	}
	public string? GazeMetricMethod
	{
		get; init;
	}
	public double? GazeMedianIntervalMs
	{
		get; init;
	}
	public double? GazeObservedCoverage
	{
		get; init;
	}
	public double? GazeP90IntervalMs
	{
		get; init;
	}
	public double? ScreenObservationCoverage
	{
		get; init;
	}
	public bool? GazeEligibleForAnalysis
	{
		get; init;
	}
	public bool? RevisitEligibleForAnalysis
	{
		get; init;
	}
	public int? MeasurementContextPolicyVersion
	{
		get; init;
	}
	public int? GazeClampedSampleCount
	{
		get; init;
	}
	public string? MetricAlgorithmVersion
	{
		get; init;
	}
	public int? MeaningfulActionCount
	{
		get; init;
	}
	public int ErrorCount
	{
		get; init;
	}
	public int MinorErrorCount
	{
		get; init;
	}
	public int MajorErrorCount
	{
		get; init;
	}
	public int CriticalErrorCount
	{
		get; init;
	}
	public int? TotalStateVisits
	{
		get; init;
	}
	public int? UniqueStateVisits
	{
		get; init;
	}
	public double? InactivityDuration
	{
		get; init;
	}
	public double? OutOfAppDuration
	{
		get; init;
	}
	public int? MouseSampleCount
	{
		get; init;
	}
	public double? ActualMousePathLength
	{
		get; init;
	}
	public double? ReferenceMousePathLength
	{
		get; init;
	}
	public double? ActualMousePathLengthNormalized
	{
		get; init;
	}
	public double? ReferenceMousePathLengthNormalized
	{
		get; init;
	}
	public double? ActualMousePathLengthPx
	{
		get; init;
	}
	public string? MouseCoordinateSystem
	{
		get; init;
	}
	public double? ViewportWidth
	{
		get; init;
	}
	public double? ViewportHeight
	{
		get; init;
	}
	public double? DevicePixelRatio
	{
		get; init;
	}
	public int? ReferenceActionCount
	{
		get; init;
	}
	public Guid? ReferenceExecutionId
	{
		get; init;
	}
	public int BrowserEventCount
	{
		get; init;
	}
	public int GazeSampleCount
	{
		get; init;
	}
	public int? ValidGazeSampleCount
	{
		get; init;
	}
	public int GazeDwellCount
	{
		get; init;
	}
	public string QualityFlags { get; init; } = "";
	public int? NasaMentalDemand
	{
		get; init;
	}
	public int? NasaPhysicalDemand
	{
		get; init;
	}
	public int? NasaTemporalDemand
	{
		get; init;
	}
	public int? NasaPerformance
	{
		get; init;
	}
	public int? NasaEffort
	{
		get; init;
	}
	public int? NasaFrustration
	{
		get; init;
	}
	public double? RawNasaTlxScore
	{
		get; init;
	}
	public double? IntegralIndex
	{
		get; set;
	}
	public double? IntegralIndexDifference
	{
		get; set;
	}
	public int IntegralIndexMetricCount
	{
		get; set;
	}
	public string? IntegralIndexVersion
	{
		get; set;
	}
	public string? IntegralIndexStatus
	{
		get; set;
	}
	public string? IntegralIndexNote
	{
		get; set;
	}
	public string? AssessmentVersion
	{
		get; init;
	}
}

public sealed record ExperimentStepMetric(Guid StepId, int Order, string Instruction, double? DurationMs,
	int? ActualActions, double? InteractionOverhead, double? RelativeMousePath, double? ReferenceActiveTimeMs,
	string Status);

public sealed record ExperimentDatasetPreview(int ParticipantCount, int ExecutionCount, int CompletedCount,
	int TechnicalFailureCount, int WithQualityFlagsCount, int AssessmentCompletedCount,
	IReadOnlyList<ExperimentDatasetRow> Rows);
