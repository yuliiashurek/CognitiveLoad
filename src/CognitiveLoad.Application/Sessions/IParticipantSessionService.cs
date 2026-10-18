namespace CognitiveLoad.Application.Sessions;

public interface IParticipantSessionService
{
    Task<PublicExperimentView> ValidateAccessAsync(string rawToken, CancellationToken cancellationToken);
    Task<StartedSessionView> StartAsync(string rawToken, StartSessionCommand command, CancellationToken cancellationToken);
    Task<SessionPlanView> GetPlanAsync(Guid sessionId, CancellationToken cancellationToken);
    Task<SessionPlanView> StartInterfaceAsync(Guid sessionId, Guid interfaceExecutionId, CancellationToken cancellationToken);
    Task<SessionPlanView> TransitionTaskAsync(Guid sessionId, Guid interfaceExecutionId, Guid taskExecutionId, TaskExecutionTransition transition, CancellationToken cancellationToken, string? finalStateJson = null);
    Task<SessionPlanView> CompleteInterfaceAsync(Guid sessionId, Guid interfaceExecutionId, CancellationToken cancellationToken);
    Task<SessionPlanView> CompleteSessionAsync(Guid sessionId, CancellationToken cancellationToken);
    Task<SessionPlanView> AbandonSessionAsync(Guid sessionId, CancellationToken cancellationToken);
}
