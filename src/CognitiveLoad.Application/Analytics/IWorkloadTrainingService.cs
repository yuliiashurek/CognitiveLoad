namespace CognitiveLoad.Application.Analytics;

public interface IWorkloadTrainingSignal
{
	/// <summary>
	/// Повідомляє про появу даних для перевірки необхідності перенавчання.
	/// </summary>
	void NotifyDataChanged();
}

public sealed record WorkloadVersionView(Guid Id, int MetricCount, string FeatureVersion, string Status,
	Guid? PreviousVersionId, DateTimeOffset CreatedAt, string Reason, string ValidationJson, string ModelJson,
	int ProcessedPassages, int TrainingPassages);
public interface IWorkloadTrainingService
{
	/// <summary>
	/// Виконує заплановану обробку даних.
	/// </summary>
	Task RunAsync(CancellationToken ct);
	/// <summary>
	/// Повертає історію навчання та перевірки моделей.
	/// </summary>
	Task<IReadOnlyList<WorkloadVersionView>> HistoryAsync(Guid administratorId, CancellationToken ct);
}
