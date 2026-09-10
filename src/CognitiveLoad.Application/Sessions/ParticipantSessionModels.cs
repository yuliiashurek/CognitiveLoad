using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;
using System.Text.Json.Serialization;

namespace CognitiveLoad.Application.Sessions;

public sealed record PublicExperimentView(
    Guid ExperimentId,
    string Title,
    string? Description,
    int InterfaceCount,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] GazeTrackingPolicy GazeTrackingPolicy,
    DateTimeOffset? AccessExpiresAt);

public sealed record StartSessionCommand(IReadOnlyList<Guid>? InterfacePresentationOrder);

public sealed record StartedSessionView(Guid SessionId, string AnonymousCode, DateTimeOffset StartedAt, string SessionAccessToken, DateTimeOffset ExpiresAt);

public sealed record SessionTaskExecutionView(
    Guid ExecutionId,
    Guid ExperimentTaskId,
    string Title,
    string Instructions,
    TaskCompletionMode CompletionMode,
    int PresentationOrder,
    TaskExecutionStatus Status,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt);

public sealed record SessionInterfaceExecutionView(
    Guid ExecutionId,
    Guid ExperimentInterfaceId,
    string Name,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] InterfaceDeliveryMode DeliveryMode,
    string? ExternalStartUrl,
    string? HostedRunPath,
    string? HostedTemplateKey,
    string VersionLabel,
    int PresentationOrder,
    InterfaceExecutionStatus Status,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    IReadOnlyList<SessionTaskExecutionView> Tasks);

public sealed record SessionPlanView(
    Guid SessionId,
    string AnonymousCode,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] GazeTrackingPolicy GazeTrackingPolicy,
    SessionStatus Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    DateTimeOffset? AbandonedAt,
    IReadOnlyList<SessionInterfaceExecutionView> Interfaces);

public enum TaskExecutionTransition
{
    Start,
    Complete,
    Fail,
    Skip
}
