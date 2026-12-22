using System.Security.Claims;

namespace CognitiveLoad.Application.Accounts;

public interface IExperimentAudienceService
{
	/// <summary>
	/// Повертає налаштування аудиторії експерименту.
	/// </summary>
	Task<OperationResult> AudienceAsync(Guid experimentId);
	/// <summary>
	/// Повертає налаштування аудиторії експерименту.
	/// </summary>
	Task<OperationResult> AudienceAsync(Guid experimentId, AudienceCommand command);
	/// <summary>
	/// Повертає список учасників.
	/// </summary>
	Task<OperationResult> ParticipantsAsync(Guid experimentId);
}
