using System.Security.Claims;

namespace CognitiveLoad.Application.Accounts;

public interface IInvitationService
{
	/// <summary>
	/// Повертає дані поточного компонента.
	/// </summary>
	Task<OperationResult> ListAsync(ClaimsPrincipal p, string? search);
	/// <summary>
	/// Повертає дані поточного компонента.
	/// </summary>
	Task<OperationResult> AllAsync(ClaimsPrincipal p);
	/// <summary>
	/// Повертає профіль вибраного користувача.
	/// </summary>
	Task<OperationResult> ByIdProfileAsync(Guid id, ClaimsPrincipal p);
	/// <summary>
	/// Видаляє вибраного користувача зі списку.
	/// </summary>
	Task<OperationResult> ByIdRemoveAsync(Guid id, ClaimsPrincipal p);
	/// <summary>
	/// Додає запис поточного компонента.
	/// </summary>
	Task<OperationResult> AddAsync(AccountCommand command, ClaimsPrincipal p);
	/// <summary>
	/// Обробляє операцію «InviteAsync» для поточного компонента.
	/// </summary>
	Task<OperationResult> InviteAsync(AccountCommand command, ClaimsPrincipal p);
	/// <summary>
	/// Повторно надсилає вибране запрошення.
	/// </summary>
	Task<OperationResult> ByIdResendAsync(Guid id, ClaimsPrincipal p);
	/// <summary>
	/// Скасовує вибране запрошення.
	/// </summary>
	Task<OperationResult> ByIdCancelAsync(Guid id, ClaimsPrincipal p);
	/// <summary>
	/// Повертає запис за ідентифікатором.
	/// </summary>
	Task<OperationResult> ByIdAsync(Guid id, string token);
	/// <summary>
	/// Приймає вибране запрошення.
	/// </summary>
	Task<OperationResult> ByIdAcceptAsync(Guid id, AccountCommand command, ClaimsPrincipal p);
}
