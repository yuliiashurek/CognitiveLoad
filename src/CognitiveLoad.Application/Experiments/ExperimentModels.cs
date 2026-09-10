using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.Application.Experiments;

public sealed record CreateExperimentCommand(string Title, string? Description);

public sealed record AddExperimentInterfaceCommand(
    string Name,
    string? Description,
    InterfaceDeliveryMode DeliveryMode,
    string? StartUrl,
    string? HostedTemplateKey,
    string VersionLabel,
    int DefaultPresentationOrder);

public sealed record AddExperimentTaskCommand(
    string Title,
    string Instructions,
    int DefaultPresentationOrder,
    TaskCompletionMode CompletionMode);

public sealed record CreateAccessLinkCommand(DateTimeOffset? ExpiresAt);
public sealed record SetGazeTrackingPolicyCommand(GazeTrackingPolicy Policy);

public sealed record ExperimentTaskView(
    Guid Id,
    string Title,
    string Instructions,
    int DefaultPresentationOrder,
    TaskCompletionMode CompletionMode);

public sealed record ExperimentInterfaceView(
    Guid Id,
    string Name,
    string? Description,
    InterfaceDeliveryMode DeliveryMode,
    string? StartUrl,
    string? HostedTemplateKey,
    string VersionLabel,
    int DefaultPresentationOrder,
    IReadOnlyList<ExperimentTaskView> Tasks);

public sealed record ExperimentView(
    Guid Id,
    string Title,
    string? Description,
    ExperimentStatus Status,
    GazeTrackingPolicy GazeTrackingPolicy,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? ClosedAt,
    IReadOnlyList<ExperimentInterfaceView> Interfaces);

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
    DateTimeOffset? ExpiresAt);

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
                        task.CompletionMode))
                    .ToArray()))
            .ToArray());
}
