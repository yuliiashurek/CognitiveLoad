namespace CognitiveLoad.Application.Experiments;

public sealed record ReferenceMousePoint(double X, double Y, double NormalizedX, double NormalizedY,
    double ViewportWidth, double ViewportHeight, double DevicePixelRatio, double OffsetMs, bool BreakBefore = false);
public sealed record RecordReferenceCommand(string ActualFinalStateJson,
    IReadOnlyList<string> SignificantActions, IReadOnlyList<string> NavigationStates,
    IReadOnlyList<ReferenceMousePoint> MouseTrajectory);

public sealed record ReferenceSetupView(Guid ExperimentId, Guid ExperimentTaskId, Guid ExperimentInterfaceId,
    string TaskTitle, string TaskInstructions, string? HostedTemplateKey, string InterfaceVersion,
    string ReferenceProtocolVersion, string ExpectedFinalStateJson,
    bool ExpectedFinalStateConfigured, bool SignificantActionsConfigured,
    bool ErrorRulesConfigured, bool NavigationStatesConfigured, int InactivityThresholdMs,
    bool Ready, string Status, Guid? ReferenceExecutionId, int? ReferenceActionCount,
    double? ReferenceMousePathLength, string? MouseCoordinateSystem, double? RawMousePathLength,
    int? ViewportWidth, int? ViewportHeight, double? DevicePixelRatio,
    DateTimeOffset? RecordedAt, DateTimeOffset? ConfirmedAt,
    IReadOnlyList<string> SignificantActionSequence, IReadOnlyList<string> NavigationSequence,
    string? ActualFinalStateJson,
    IReadOnlyList<ExternalReferenceStepStatusView>? StepStatuses = null);

public sealed record ExternalReferenceStepStatusView(Guid TaskStepId, int Order, string Instruction,
    string Status, int ReadyPathCount, bool HasConfirmedSignature);

public sealed record ExternalTaskStepRuntimeView(Guid Id, int Order, string Instruction, bool IsRequired,
    string? CompletionSignatureJson, int? CompletionSignatureVersion, double? CompletionSignatureConfidence);

public interface IReferenceSetupService
{
    Task<ReferenceSetupView> GetAsync(Guid taskId, CancellationToken ct);
    Task<ReferenceSetupView> RecordAsync(Guid taskId, RecordReferenceCommand command, CancellationToken ct);
    Task<ReferenceSetupView> RecordFromExecutionAsync(Guid taskId, Guid sessionTaskExecutionId, CancellationToken ct);
    Task<ReferenceSetupView> ConfirmAsync(Guid taskId, Guid referenceExecutionId, CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<ExternalTaskStepRuntimeView>>> GetRuntimeStepsAsync(
        IReadOnlyCollection<Guid> taskIds, CancellationToken ct);
    Task<bool?> EvaluateParticipantExecutionAsync(Guid sessionTaskExecutionId, CancellationToken ct);
    Task EnsureExperimentReadyAsync(Guid experimentId, CancellationToken ct);
}
