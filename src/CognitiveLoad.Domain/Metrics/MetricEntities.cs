namespace CognitiveLoad.Domain.Metrics;

public sealed class TaskMetricResult
{
	public Guid Id { get; init; } = Guid.NewGuid();
	public Guid SessionTaskExecutionId
	{
		get; init;
	}
	public string AlgorithmVersion { get; init; } = "1.0";
	public DateTimeOffset CalculatedAt
	{
		get; init;
	}
	public double? TaskCompletionTimeMs
	{
		get; init;
	}
	public double? WeightedErrorRate
	{
		get; init;
	}
	public bool TaskSuccess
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
	public double ActualMousePathLength
	{
		get; init;
	}
	public double? ActualMousePathLengthNormalized
	{
		get; init;
	}
	public double? RelativeMousePathLength
	{
		get; init;
	}
	public double? QuadrantGazeDwellMeanMs
	{
		get; init;
	}
	public int MeaningfulActionCount
	{
		get; init;
	}
	public int WeightedErrorSum
	{
		get; init;
	}
	public int DerivedCriticalErrorCount
	{
		get; init;
	}
	public int StateVisitCount
	{
		get; init;
	}
	public int UniqueStateCount
	{
		get; init;
	}
	public double TotalInactivityMs
	{
		get; init;
	}
	public double TotalOutOfAppMs
	{
		get; init;
	}
	public int MouseSampleCount
	{
		get; init;
	}
	public int ValidGazeSampleCount
	{
		get; init;
	}
	public int InvalidGazeSampleCount
	{
		get; init;
	}
	public int OutsideMeasuredAreaGazeSampleCount
	{
		get; init;
	}
	public long QualityFlags
	{
		get; init;
	}
	public string InputsJson { get; init; } = "{}";
}

public sealed class TaskInactivityInterval
{
	public Guid Id { get; init; } = Guid.NewGuid();
	public Guid TaskMetricResultId
	{
		get; init;
	}
	public DateTimeOffset StartedAt
	{
		get; init;
	}
	public DateTimeOffset FinishedAt
	{
		get; init;
	}
	public double DurationMs
	{
		get; init;
	}
	public InactivityIntervalType Type
	{
		get; init;
	}
	public bool IncludedInMetric
	{
		get; init;
	}
}

public sealed class TaskFocusInterval
{
	public Guid Id { get; init; } = Guid.NewGuid();
	public Guid TaskMetricResultId
	{
		get; init;
	}
	public DateTimeOffset StartedAt
	{
		get; init;
	}
	public DateTimeOffset FinishedAt
	{
		get; init;
	}
	public double DurationMs
	{
		get; init;
	}
}

public sealed class GazeDwellInterval
{
	public Guid Id { get; init; } = Guid.NewGuid();
	public Guid TaskMetricResultId
	{
		get; init;
	}
	public string Quadrant { get; init; } = "";
	public DateTimeOffset StartedAt
	{
		get; init;
	}
	public DateTimeOffset FinishedAt
	{
		get; init;
	}
	public double DurationMs
	{
		get; init;
	}
}
