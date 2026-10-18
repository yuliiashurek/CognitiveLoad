using CognitiveLoad.Domain.Sessions;

namespace CognitiveLoad.Application.Sessions;

public sealed record SubmitRawNasaTlxCommand(int MentalDemand, int PhysicalDemand, int TemporalDemand,
    int Performance, int Effort, int Frustration);

public interface IPostTaskAssessmentService
{
    Task<PostTaskWorkloadAssessment> SubmitAsync(Guid sessionId, Guid taskExecutionId,
        SubmitRawNasaTlxCommand command, CancellationToken cancellationToken);
    Task<IReadOnlySet<Guid>> CompletedTaskIdsAsync(Guid sessionId, CancellationToken cancellationToken);
}
