namespace CognitiveLoad.Application.Sessions;

public interface IConditionOrderAssignment
{
    Task<long> NextOrdinalAsync(Guid experimentId, CancellationToken cancellationToken);
}
