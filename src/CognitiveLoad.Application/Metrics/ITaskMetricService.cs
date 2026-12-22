using CognitiveLoad.Application.Models;

namespace CognitiveLoad.Application.Metrics;

public interface ITaskMetricService
{
	/// <summary>
	/// Обчислює результат поведінкових показників.
	/// </summary>
	Task CalculateAsync(Guid sessionTaskExecutionId, CancellationToken cancellationToken);
	/// <summary>
	/// Повертає дані для перевірки результатів оцінювання.
	/// </summary>
	Task<MetricsReviewView> GetReviewAsync(Guid sessionTaskExecutionId, MetricsReviewQuery query,
		CancellationToken cancellationToken);
	/// <summary>
	/// Повертає останні результати обчислень.
	/// </summary>
	Task<IReadOnlyList<MetricsReviewSummaryView>> ListRecentAsync(int limit, CancellationToken cancellationToken);
}
