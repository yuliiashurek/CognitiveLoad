using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.Application.Experiments;

public sealed record CreateExperimentCommand(string Title, string? Description, bool IsPilot = false, bool RequiresPostTaskAssessment = false, bool IsPublic = false, bool AllowRepeatParticipation = false);

public sealed record UpdateExperimentCommand(
    string Title,
    string? Description,
    GazeTrackingPolicy GazeTrackingPolicy,
    PostTaskAssessmentPolicy PostTaskAssessmentPolicy, bool IsPublic = false, bool AllowRepeatParticipation = false);

public sealed record AddExperimentInterfaceCommand(
    string Name,
    string? Description,
    InterfaceDeliveryMode DeliveryMode,
    string? StartUrl,
    string? HostedTemplateKey,
    string VersionLabel,
    int DefaultPresentationOrder,
    string? ConditionCode = null,
    string? AllowedOrigin = null,
    bool TrackingEnabled = true);

public sealed record AddExperimentTaskCommand(
    string Title,
    string Instructions,
    int DefaultPresentationOrder,
    TaskCompletionMode CompletionMode,
    int? ReferenceMeaningfulActionCount = null,
    double? ReferenceMousePathLength = null,
    int InactivityThresholdMs = 3000,
    bool IncludeOutOfAppInInactivity = false,
    int MinorErrorWeight = 1,
    int MajorErrorWeight = 2,
    int CriticalErrorWeight = 3,
    double GazeBoundaryHysteresis = 0.03,
    int GazeMinimumStableDurationMs = 150,
    string ReferenceStateRouteJson = "[]",
    string ExpectedResultJson = "{}",
    string MetricAlgorithmVersion = "1.0",
    string? TaskKey = null,
    TaskCompletionRuleType CompletionRuleType = TaskCompletionRuleType.Manual,
    string CompletionRuleJson = "{}",
    string SignificantActionsJson = "[]",
    string ErrorDefinitionsJson = "[]",
    TaskInstructionMode InstructionMode = TaskInstructionMode.FullTask);

public sealed record UpsertExperimentTaskStepCommand(int Order, string Instruction, bool IsRequired = true);
public sealed record ExperimentTaskStepView(Guid Id, int Order, string Instruction, bool IsRequired);
public sealed record ReviseExperimentTaskPresentationCommand(
    string Title,
    string Instructions,
    IReadOnlyDictionary<Guid, string> StepInstructions);

public sealed record CreateAccessLinkCommand(DateTimeOffset? ExpiresAt, bool IsVerification = false);
public sealed record SetGazeTrackingPolicyCommand(GazeTrackingPolicy Policy);
public sealed record SetPostTaskAssessmentPolicyCommand(PostTaskAssessmentPolicy Policy);

public sealed record ExperimentTaskView(
    Guid Id,
    string Title,
    string Instructions,
    int DefaultPresentationOrder,
    TaskCompletionMode CompletionMode,
    int? ReferenceMeaningfulActionCount,
    double? ReferenceMousePathLength,
    int InactivityThresholdMs,
    bool IncludeOutOfAppInInactivity,
    int MinorErrorWeight,
    int MajorErrorWeight,
    int CriticalErrorWeight,
    double GazeBoundaryHysteresis,
    int GazeMinimumStableDurationMs,
    string ReferenceStateRouteJson,
    string ExpectedResultJson,
    string MetricAlgorithmVersion,
    string? TaskKey,
    TaskCompletionRuleType CompletionRuleType,
    string CompletionRuleJson,
    string SignificantActionsJson,
    string ErrorDefinitionsJson,
    TaskInstructionMode InstructionMode,
    IReadOnlyList<ExperimentTaskStepView> Steps);

public sealed record ExperimentInterfaceView(
    Guid Id,
    string Name,
    string? Description,
    InterfaceDeliveryMode DeliveryMode,
    string? StartUrl,
    string? HostedTemplateKey,
    string VersionLabel,
    int DefaultPresentationOrder,
    IReadOnlyList<ExperimentTaskView> Tasks,
    string? ConditionCode,
    string? AllowedOrigin,
    bool TrackingEnabled);

public sealed record ExperimentView(
    Guid Id,
    string Title,
    string? Description,
    ExperimentStatus Status,
    GazeTrackingPolicy GazeTrackingPolicy,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? ClosedAt,
    IReadOnlyList<ExperimentInterfaceView> Interfaces,
    bool IsPilot,
    bool RequiresPostTaskAssessment,
    PostTaskAssessmentPolicy PostTaskAssessmentPolicy, bool IsPublic = false, bool AllowRepeatParticipation = false);

public sealed record ExperimentSummaryView(
    Guid Id,
    string Title,
    ExperimentStatus Status,
    DateTimeOffset CreatedAt,
    int InterfaceCount);

public sealed record CreatedAccessLinkView(
    Guid Id,
    Guid ExperimentId,
    string RawToken,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt,
    bool IsVerification = false);

internal static class ExperimentMappings
{
    public static ExperimentView ToView(this Experiment experiment) => new(
        experiment.Id,
        experiment.Title,
        experiment.Description,
        experiment.Status,
        experiment.GazeTrackingPolicy,
        experiment.CreatedAt,
        experiment.PublishedAt,
        experiment.ClosedAt,
        experiment.Interfaces
            .OrderBy(item => item.DefaultPresentationOrder)
            .Select(item => new ExperimentInterfaceView(
                item.Id,
                item.Name,
                item.Description,
                item.DeliveryMode,
                item.StartUrl,
                item.HostedTemplateKey,
                item.VersionLabel,
                item.DefaultPresentationOrder,
                item.Tasks
                    .OrderBy(task => task.DefaultPresentationOrder)
                    .Select(task => new ExperimentTaskView(
                        task.Id,
                        task.Title,
                        task.Instructions,
                        task.DefaultPresentationOrder,
                        task.CompletionMode,
                        task.ReferenceMeaningfulActionCount,
                        task.ReferenceMousePathLength,
                        task.InactivityThresholdMs,
                        task.IncludeOutOfAppInInactivity,
                        task.MinorErrorWeight,
                        task.MajorErrorWeight,
                        task.CriticalErrorWeight,
                        task.GazeBoundaryHysteresis,
                        task.GazeMinimumStableDurationMs,
                        task.ReferenceStateRouteJson,
                        task.ExpectedResultJson,
                        task.MetricAlgorithmVersion,
                        task.TaskKey,
                        task.CompletionRuleType,
                        task.CompletionRuleJson,
                        task.SignificantActionsJson,
                        task.ErrorDefinitionsJson,
                        task.InstructionMode,
                        task.Steps.OrderBy(step => step.Order)
                            .Select(step => new ExperimentTaskStepView(step.Id, step.Order, step.Instruction, step.IsRequired))
                            .ToArray()))
                    .ToArray(),
                item.ConditionCode,
                item.AllowedOrigin,
                item.TrackingEnabled))
            .ToArray(),
        experiment.IsPilot,
        experiment.RequiresPostTaskAssessment,
        experiment.PostTaskAssessmentPolicy, experiment.IsPublic, experiment.AllowRepeatParticipation);
}
