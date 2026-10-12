using System.Security.Claims;
namespace CognitiveLoad.Application.Accounts;
public interface IInvitationService
{
    Task<OperationResult> ListAsync(ClaimsPrincipal p, string? search);
    Task<OperationResult> AllAsync(ClaimsPrincipal p);
    Task<OperationResult> ByIdProfileAsync(Guid id, ClaimsPrincipal p);
    Task<OperationResult> ByIdRemoveAsync(Guid id, ClaimsPrincipal p);
    Task<OperationResult> AddAsync(AccountCommand command, ClaimsPrincipal p);
    Task<OperationResult> InviteAsync(AccountCommand command, ClaimsPrincipal p);
    Task<OperationResult> ByIdResendAsync(Guid id, ClaimsPrincipal p);
    Task<OperationResult> ByIdCancelAsync(Guid id, ClaimsPrincipal p);
    Task<OperationResult> ByIdAsync(Guid id, string token);
    Task<OperationResult> ByIdAcceptAsync(Guid id, AccountCommand command, ClaimsPrincipal p);
}
