using System.Security.Claims;

namespace CognitiveLoad.Application.Accounts;

public sealed record ParticipantGroupCommand(string Name, string? Description, IReadOnlyList<Guid> ParticipantIds);
public interface IParticipantGroupService
{
	Task<OperationResult> ListAsync(ClaimsPrincipal user);
	Task<OperationResult> SaveAsync(Guid? id, ParticipantGroupCommand command, ClaimsPrincipal user);
	Task<OperationResult> RemoveAsync(Guid id, ClaimsPrincipal user);
	Task<OperationResult> ExperimentAsync(Guid experimentId, ClaimsPrincipal user);
	Task<OperationResult> AssignAsync(Guid experimentId, IReadOnlyList<Guid> groupIds, ClaimsPrincipal user);
}
