using System.Security.Claims;

namespace CognitiveLoad.Application.Accounts;

public interface IParticipantAccountService
{
	/// <summary>
	/// Повертає запрошення поточного користувача.
	/// </summary>
	Task<OperationResult> InvitationsAsync(ClaimsPrincipal user);
	/// <summary>
	/// Приймає запрошення до участі.
	/// </summary>
	Task<OperationResult> InvitationsByIdAcceptAsync(Guid id, ClaimsPrincipal user);
	/// <summary>
	/// Відхиляє запрошення до участі.
	/// </summary>
	Task<OperationResult> InvitationsByIdDeclineAsync(Guid id, ClaimsPrincipal user);
	/// <summary>
	/// Повертає доступні користувачу експерименти.
	/// </summary>
	Task<OperationResult> ExperimentsAsync(ClaimsPrincipal user);
	/// <summary>
	/// Надає доступ до проходження експерименту.
	/// </summary>
	Task<OperationResult> ExperimentsByIdEnterAsync(Guid id, ClaimsPrincipal user);
}
