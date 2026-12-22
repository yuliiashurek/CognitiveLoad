using System.Security.Claims;

namespace CognitiveLoad.Application.Accounts;

public interface IAccountService
{
	IReadOnlyDictionary<string, string> Activities { get; }

	/// <summary>
	/// Обробляє операцію «LinkAsync» для облікового запису.
	/// </summary>
	Task<OperationResult> LinkAsync(Guid id, string token, string screen);
	/// <summary>
	/// Повертає доступні напрями діяльності користувача.
	/// </summary>
	Task<OperationResult> DestinationsAsync();
	/// <summary>
	/// Реєструє новий запис і перевіряє передані дані.
	/// </summary>
	Task<OperationResult> RegisterAsync(AccountCommand command);
	/// <summary>
	/// Завершує поточну операцію облікового запису.
	/// </summary>
	Task<OperationResult> CompleteAsync(AccountCommand command);
	/// <summary>
	/// Перевіряє дані входу та створює сеанс користувача.
	/// </summary>
	Task<OperationResult> LoginAsync(AccountCommand command);
	/// <summary>
	/// Обробляє запит на відновлення пароля.
	/// </summary>
	Task<OperationResult> ForgotAsync(AccountCommand command);
	/// <summary>
	/// Установлює новий пароль за токеном відновлення.
	/// </summary>
	Task<OperationResult> ResetAsync(AccountCommand command);
	/// <summary>
	/// Повертає дані поточного користувача.
	/// </summary>
	Task<OperationResult> MeAsync(ClaimsPrincipal p);
	/// <summary>
	/// Оновлює профіль користувача.
	/// </summary>
	Task<OperationResult> ProfileAsync(AccountCommand command, ClaimsPrincipal p);
	/// <summary>
	/// Змінює поточну роль користувача.
	/// </summary>
	Task<OperationResult> RoleAsync(AccountCommand command, ClaimsPrincipal p);
	/// <summary>
	/// Змінює режим роботи користувача.
	/// </summary>
	Task<OperationResult> ModeAsync(AccountCommand command, ClaimsPrincipal p);
	/// <summary>
	/// Змінює пароль користувача.
	/// </summary>
	Task<OperationResult> PasswordAsync(AccountCommand command, ClaimsPrincipal p);
	/// <summary>
	/// Видаляє запис облікового запису.
	/// </summary>
	Task<OperationResult> DeleteAsync(AccountCommand command, ClaimsPrincipal p);
	/// <summary>
	/// Завершує сеанс користувача.
	/// </summary>
	Task<OperationResult> LogoutAsync(ClaimsPrincipal p);
}
