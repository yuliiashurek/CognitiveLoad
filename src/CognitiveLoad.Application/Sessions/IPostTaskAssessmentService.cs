using CognitiveLoad.Domain.Sessions;

namespace CognitiveLoad.Application.Sessions;

public sealed record SubmitRawNasaTlxCommand(int MentalDemand, int PhysicalDemand, int TemporalDemand, int Performance,
	int Effort, int Frustration);
public interface IPostTaskAssessmentService
{
	/// <summary>
	/// Зберігає відповіді учасника на опитування.
	/// </summary>
	Task<PostTaskWorkloadAssessment> SubmitAsync(Guid sessionId, Guid taskExecutionId, SubmitRawNasaTlxCommand command,
		CancellationToken cancellationToken);
	/// <summary>
	/// Повертає ідентифікатори завершених завдань.
	/// </summary>
	Task<IReadOnlySet<Guid>> CompletedTaskIdsAsync(Guid sessionId, CancellationToken cancellationToken);
}
