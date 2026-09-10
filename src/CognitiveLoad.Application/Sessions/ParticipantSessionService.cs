using CognitiveLoad.Application.Common;
using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;

namespace CognitiveLoad.Application.Sessions;

public sealed class ParticipantSessionService(
    IExperimentRepository experiments,
    ISessionRepository sessions,
    ISessionFactory sessionFactory,
    IAccessTokenService accessTokens,
    IAnonymousCodeGenerator anonymousCodes,
    CognitiveLoad.Application.Telemetry.ISessionAccess sessionAccess,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IParticipantSessionService
{
    public async Task<PublicExperimentView> ValidateAccessAsync(
        string rawToken,
        CancellationToken cancellationToken)
    {
        var grant = await GetUsableGrantAsync(rawToken, cancellationToken);
        return new PublicExperimentView(
            grant.Experiment.Id,
            grant.Experiment.Title,
            grant.Experiment.Description,
            grant.Experiment.Interfaces.Count,
            grant.Experiment.GazeTrackingPolicy,
            grant.AccessLink.ExpiresAt);
    }

    public async Task<StartedSessionView> StartAsync(
        string rawToken,
        StartSessionCommand command,
        CancellationToken cancellationToken)
    {
        var grant = await GetUsableGrantAsync(rawToken, cancellationToken);
        var order = command.InterfacePresentationOrder is { Count: > 0 }
            ? command.InterfacePresentationOrder
            : grant.Experiment.Interfaces
                .OrderBy(item => item.DefaultPresentationOrder)
                .Select(item => item.Id)
                .ToArray();

        var session = sessionFactory.Create(
            grant.Experiment,
            grant.AccessLink,
            anonymousCodes.Generate(),
            order,
            UtcNow());

        sessions.Add(session);
        var credential = sessionAccess.Issue(session.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new StartedSessionView(session.Id, session.Participant.AnonymousCode, session.StartedAt, credential.RawToken, credential.ExpiresAt);
    }

    public async Task<SessionPlanView> GetPlanAsync(
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        var session = await GetRequiredSessionAsync(sessionId, cancellationToken);
        return await MapPlanAsync(session, cancellationToken);
    }

    public Task<SessionPlanView> StartInterfaceAsync(
        Guid sessionId,
        Guid interfaceExecutionId,
        CancellationToken cancellationToken) =>
        MutateAsync(sessionId, session => session.StartInterface(interfaceExecutionId, UtcNow()), cancellationToken);

    public Task<SessionPlanView> TransitionTaskAsync(
        Guid sessionId,
        Guid interfaceExecutionId,
        Guid taskExecutionId,
        TaskExecutionTransition transition,
        CancellationToken cancellationToken) =>
        MutateAsync(sessionId, session =>
        {
            var now = UtcNow();
            switch (transition)
            {
                case TaskExecutionTransition.Start:
                    session.StartTask(interfaceExecutionId, taskExecutionId, now);
                    break;
                case TaskExecutionTransition.Complete:
                    session.CompleteTask(interfaceExecutionId, taskExecutionId, now);
                    break;
                case TaskExecutionTransition.Fail:
                    session.FailTask(interfaceExecutionId, taskExecutionId, now);
                    break;
                case TaskExecutionTransition.Skip:
                    session.SkipTask(interfaceExecutionId, taskExecutionId, now);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(transition), transition, null);
            }
        }, cancellationToken);

    public Task<SessionPlanView> CompleteInterfaceAsync(
        Guid sessionId,
        Guid interfaceExecutionId,
        CancellationToken cancellationToken) =>
        MutateAsync(sessionId, session => session.CompleteInterface(interfaceExecutionId, UtcNow()), cancellationToken);

    public Task<SessionPlanView> CompleteSessionAsync(
        Guid sessionId,
        CancellationToken cancellationToken) =>
        MutateAsync(sessionId, session => session.Complete(UtcNow()), cancellationToken);

    public Task<SessionPlanView> AbandonSessionAsync(
        Guid sessionId,
        CancellationToken cancellationToken) =>
        MutateAsync(sessionId, session => session.Abandon(UtcNow()), cancellationToken);

    private async Task<SessionPlanView> MutateAsync(
        Guid sessionId,
        Action<Session> mutation,
        CancellationToken cancellationToken)
    {
        var session = await GetRequiredSessionAsync(sessionId, cancellationToken);
        mutation(session);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await MapPlanAsync(session, cancellationToken);
    }

    private async Task<AccessLinkGrant> GetUsableGrantAsync(
        string rawToken,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            throw new ResourceNotFoundException("Access link was not found.");
        }

        var grant = await experiments.FindByTokenHashAsync(
            accessTokens.Hash(rawToken),
            cancellationToken)
            ?? throw new ResourceNotFoundException("Access link was not found.");

        if (grant.Experiment.Status != ExperimentStatus.Published
            || !grant.AccessLink.IsUsableAt(UtcNow()))
        {
            throw new PublicAccessUnavailableException("The access link is no longer available.");
        }

        return grant;
    }

    private async Task<Session> GetRequiredSessionAsync(Guid id, CancellationToken cancellationToken) =>
        await sessions.GetAsync(id, cancellationToken)
        ?? throw new ResourceNotFoundException($"Session '{id}' was not found.");

    private async Task<SessionPlanView> MapPlanAsync(
        Session session,
        CancellationToken cancellationToken)
    {
        var experiment = await experiments.GetByAccessLinkIdAsync(
            session.ExperimentAccessLinkId,
            cancellationToken)
            ?? throw new ResourceNotFoundException("The experiment for this session was not found.");

        var interfaces = experiment.Interfaces.ToDictionary(item => item.Id);
        var tasks = experiment.Interfaces.SelectMany(item => item.Tasks).ToDictionary(item => item.Id);

        return new SessionPlanView(
            session.Id,
            session.Participant.AnonymousCode,
            experiment.GazeTrackingPolicy,
            session.Status,
            session.StartedAt,
            session.FinishedAt,
            session.AbandonedAt,
            session.InterfaceExecutions
                .OrderBy(item => item.PresentationOrder)
                .Select(item =>
                {
                    var definition = interfaces[item.ExperimentInterfaceId];
                    return new SessionInterfaceExecutionView(
                        item.Id,
                        item.ExperimentInterfaceId,
                        definition.Name,
                        definition.DeliveryMode,
                        definition.DeliveryMode == InterfaceDeliveryMode.External
                            ? definition.StartUrl
                            : null,
                        definition.DeliveryMode == InterfaceDeliveryMode.Hosted
                            ? $"/run/{item.Id:D}"
                            : null,
                        definition.HostedTemplateKey,
                        definition.VersionLabel,
                        item.PresentationOrder,
                        item.Status,
                        item.StartedAt,
                        item.FinishedAt,
                        item.TaskExecutions
                            .OrderBy(task => task.PresentationOrder)
                            .Select(task =>
                            {
                                var taskDefinition = tasks[task.ExperimentTaskId];
                                return new SessionTaskExecutionView(
                                    task.Id,
                                    task.ExperimentTaskId,
                                    taskDefinition.Title,
                                    taskDefinition.Instructions,
                                    taskDefinition.CompletionMode,
                                    task.PresentationOrder,
                                    task.Status,
                                    task.StartedAt,
                                    task.FinishedAt);
                            })
                            .ToArray());
                })
                .ToArray());
    }

    private DateTimeOffset UtcNow() => timeProvider.GetUtcNow();
}
