using System.Security.Claims;
namespace CognitiveLoad.Application.Accounts;
public interface IAccountService
{
    IReadOnlyDictionary<string,string> Activities { get; }
    Task<OperationResult> LinkAsync(Guid id, string token, string screen);
    Task<OperationResult> DestinationsAsync();
    Task<OperationResult> RegisterAsync(AccountCommand command);
    Task<OperationResult> CompleteAsync(AccountCommand command);
    Task<OperationResult> LoginAsync(AccountCommand command);
    Task<OperationResult> ForgotAsync(AccountCommand command);
    Task<OperationResult> ResetAsync(AccountCommand command);
    Task<OperationResult> MeAsync(ClaimsPrincipal p);
    Task<OperationResult> ProfileAsync(AccountCommand command, ClaimsPrincipal p);
    Task<OperationResult> RoleAsync(AccountCommand command, ClaimsPrincipal p);
    Task<OperationResult> ModeAsync(AccountCommand command, ClaimsPrincipal p);
    Task<OperationResult> PasswordAsync(AccountCommand command, ClaimsPrincipal p);
    Task<OperationResult> DeleteAsync(AccountCommand command, ClaimsPrincipal p);
    Task<OperationResult> LogoutAsync(ClaimsPrincipal p);
}
