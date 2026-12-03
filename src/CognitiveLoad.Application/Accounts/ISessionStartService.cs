using System.Security.Claims;
using CognitiveLoad.Application.Sessions;
namespace CognitiveLoad.Application.Accounts;

public interface ISessionStartService
{
	Task<OperationResult> StartAsync(string raw, StartSessionCommand command, ClaimsPrincipal user,
		CancellationToken cancellationToken);
}
