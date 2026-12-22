using System.Security.Claims;
using CognitiveLoad.Application.Sessions;

namespace CognitiveLoad.Application.Accounts;

public interface ISessionStartService
{
	/// <summary>
	/// Розпочинає виконання проходження.
	/// </summary>
	Task<OperationResult> StartAsync(string raw, StartSessionCommand command, ClaimsPrincipal user,
		CancellationToken cancellationToken);
}
