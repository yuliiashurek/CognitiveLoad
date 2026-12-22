using System.Security.Claims;
using CognitiveLoad.Application.Accounts;
using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.Application.Experiments;

public sealed record DefinitionStep(Guid? Id, string Instruction, bool IsRequired = true);
public sealed record DefinitionTask(Guid? Id, string Title, string Instructions, TaskInstructionMode InstructionMode,
	IReadOnlyList<DefinitionStep> Steps);
public record DefinitionInterface(Guid? Id, string Name, InterfaceDeliveryMode DeliveryMode, string? StartUrl,
	string? HostedTemplateKey, IReadOnlyList<DefinitionTask> Tasks);
public sealed record ExperimentDefinition(string Title, string? Description, GazeTrackingPolicy GazeTrackingPolicy,
	bool RequiresPostTaskAssessment, bool IsPublic, bool AllowRepeatParticipation,
	IReadOnlyList<DefinitionInterface> Interfaces, string? TextChangeMode = null);
public sealed record ApplyDefinitionRequest(ExperimentDefinition Definition, string? ConfirmationToken);
public interface IExperimentDefinitionService
{
	/// <summary>
	/// Формує попередній перегляд змін налаштувань експерименту.
	/// </summary>
	Task<OperationResult> PreviewAsync(Guid id, ExperimentDefinition definition, ClaimsPrincipal user,
		CancellationToken ct);
	/// <summary>
	/// Застосовує зміни до переданих даних.
	/// </summary>
	Task<OperationResult> ApplyAsync(Guid? id, ApplyDefinitionRequest request, ClaimsPrincipal user,
		CancellationToken ct);
}
