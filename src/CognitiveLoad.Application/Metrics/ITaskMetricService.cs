using CognitiveLoad.Contracts;

namespace CognitiveLoad.Application.Metrics;

public interface ITaskMetricService
{
    Task CalculateAsync(Guid sessionTaskExecutionId, CancellationToken cancellationToken);
    Task<MetricsReviewView> GetReviewAsync(Guid sessionTaskExecutionId, MetricsReviewQuery query, CancellationToken cancellationToken);
    Task<IReadOnlyList<MetricsReviewSummaryView>> ListRecentAsync(int limit, CancellationToken cancellationToken);
}
