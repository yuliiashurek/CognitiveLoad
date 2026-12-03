namespace CognitiveLoad.Application.Analytics;

public interface IWorkloadTrainingSignal
{
	void NotifyDataChanged();
}

public sealed record WorkloadVersionView(Guid Id, int MetricCount, string FeatureVersion, string Status,
	Guid? PreviousVersionId, DateTimeOffset CreatedAt, string Reason, string ValidationJson, string ModelJson,
	int ProcessedPassages, int TrainingPassages);
public interface IWorkloadTrainingService
{
	Task RunAsync(CancellationToken ct);
	Task<IReadOnlyList<WorkloadVersionView>> HistoryAsync(Guid administratorId, CancellationToken ct);
}
