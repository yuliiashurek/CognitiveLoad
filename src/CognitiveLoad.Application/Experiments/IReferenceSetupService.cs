namespace CognitiveLoad.Application.Experiments;

public record ReferenceMousePoint(double X, double Y, double NormalizedX, double NormalizedY,
	double ViewportWidth, double ViewportHeight, double DevicePixelRatio, double OffsetMs, bool BreakBefore = false);
public sealed record RecordReferenceCommand(string ActualFinalStateJson, IReadOnlyList<string> SignificantActions,
	IReadOnlyList<string> NavigationStates, IReadOnlyList<ReferenceMousePoint> MouseTrajectory);
public record ReferenceSetupView(Guid ExperimentId, Guid ExperimentTaskId, Guid ExperimentInterfaceId,
	string TaskTitle, string TaskInstructions, string? HostedTemplateKey, string InterfaceVersion,
	string ReferenceProtocolVersion, string ExpectedFinalStateJson, bool ExpectedFinalStateConfigured,
	bool SignificantActionsConfigured, bool ErrorRulesConfigured, bool NavigationStatesConfigured,
	int InactivityThresholdMs, bool Ready, string Status, Guid? ReferenceExecutionId, int? ReferenceActionCount,
	double? ReferenceMousePathLength, string? MouseCoordinateSystem, double? RawMousePathLength, int? ViewportWidth,
	int? ViewportHeight, double? DevicePixelRatio, DateTimeOffset? RecordedAt, DateTimeOffset? ConfirmedAt,
	IReadOnlyList<string> SignificantActionSequence, IReadOnlyList<string> NavigationSequence,
	string? ActualFinalStateJson, IReadOnlyList<ExternalReferenceStepStatusView>? StepStatuses = null);
public record ExternalReferenceStepStatusView(Guid TaskStepId, int Order, string Instruction, string Status,
	int ReadyPathCount, bool HasConfirmedSignature);
public record ExternalTaskStepRuntimeView(Guid Id, int Order, string Instruction, bool IsRequired,
	string? CompletionSignatureJson, int? CompletionSignatureVersion, double? CompletionSignatureConfidence);
public interface IReferenceSetupService
{
	/// <summary>
	/// Повертає дані еталонного проходження.
	/// </summary>
	Task<ReferenceSetupView> GetAsync(Guid taskId, CancellationToken ct);
	/// <summary>
	/// Зберігає вимірювання та стан еталонного проходження.
	/// </summary>
	Task<ReferenceSetupView> RecordAsync(Guid taskId, RecordReferenceCommand command, CancellationToken ct);
	/// <summary>
	/// Створює еталон на основі записаного проходження.
	/// </summary>
	Task<ReferenceSetupView> RecordFromExecutionAsync(Guid taskId, Guid sessionTaskExecutionId, CancellationToken ct);
	/// <summary>
	/// Підтверджує готовність запису до використання.
	/// </summary>
	Task<ReferenceSetupView> ConfirmAsync(Guid taskId, Guid referenceExecutionId, CancellationToken ct);
	/// <summary>
	/// Повертає кроки завдання для поточного проходження.
	/// </summary>
	Task<IReadOnlyDictionary<Guid,
		IReadOnlyList<ExternalTaskStepRuntimeView>>> GetRuntimeStepsAsync(IReadOnlyCollection<Guid> taskIds,
		CancellationToken ct);
	/// <summary>
	/// Перевіряє результат проходження учасника.
	/// </summary>
	Task<bool?> EvaluateParticipantExecutionAsync(Guid sessionTaskExecutionId, CancellationToken ct);
	/// <summary>
	/// Перевіряє готовність експерименту до публікації.
	/// </summary>
	Task EnsureExperimentReadyAsync(Guid experimentId, CancellationToken ct);
}
