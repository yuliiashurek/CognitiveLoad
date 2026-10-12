using System.Security.Claims;
namespace CognitiveLoad.Application.Accounts;
public interface IParticipantAccountService
{
    Task<OperationResult> InvitationsAsync(ClaimsPrincipal user);
    Task<OperationResult> InvitationsByIdAcceptAsync(Guid id, ClaimsPrincipal user);
    Task<OperationResult> InvitationsByIdDeclineAsync(Guid id, ClaimsPrincipal user);
    Task<OperationResult> ExperimentsAsync(ClaimsPrincipal user);
    Task<OperationResult> ExperimentsByIdEnterAsync(Guid id, ClaimsPrincipal user);
}
