using System.Security.Claims;

namespace CognitiveLoad.Application.Accounts;

public record ParticipantGroupCommand(string Name, string? Description, IReadOnlyList<Guid> ParticipantIds);
public interface IParticipantGroupService
{
	/// <summary>
	/// Повертає дані групи учасників.
	/// </summary>
	Task<OperationResult> ListAsync(ClaimsPrincipal user);
	/// <summary>
	/// Зберігає зміни групи учасників.
	/// </summary>
	Task<OperationResult> SaveAsync(Guid? id, ParticipantGroupCommand command, ClaimsPrincipal user);
	/// <summary>
	/// Видаляє запис групи учасників.
	/// </summary>
	Task<OperationResult> RemoveAsync(Guid id, ClaimsPrincipal user);
	/// <summary>
	/// Обробляє операцію «ExperimentAsync» для групи учасників.
	/// </summary>
	Task<OperationResult> ExperimentAsync(Guid experimentId, ClaimsPrincipal user);
	/// <summary>
	/// Визначає призначення та порядок групи учасників.
	/// </summary>
	Task<OperationResult> AssignAsync(Guid experimentId, IReadOnlyList<Guid> groupIds, ClaimsPrincipal user);
}
