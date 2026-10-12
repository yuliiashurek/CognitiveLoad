namespace CognitiveLoad.Application.Accounts;
public interface IAccountAccessService
{
    Task<bool> HasProfileAsync(Guid accountId, CancellationToken ct);
    Task<bool> OwnsResourcesAsync(Guid owner, Guid? experimentId, Guid? taskId, Guid? taskExecutionId, CancellationToken ct);
}
