namespace CognitiveLoad.Application.Sessions;

public interface IConditionOrderAssignment
{
	/// <summary>
	/// Визначає наступний номер проходження для розподілу умов.
	/// </summary>
	Task<long> NextOrdinalAsync(Guid experimentId, CancellationToken cancellationToken);
}
