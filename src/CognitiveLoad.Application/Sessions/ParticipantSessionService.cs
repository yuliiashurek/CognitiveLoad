using CognitiveLoad.Application.Common;
using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Application.HostedInterfaces;

namespace CognitiveLoad.Application.Sessions;

public sealed class ParticipantSessionService(
    IExperimentRepository experiments,
    ISessionRepository sessions,
    ISessionFactory sessionFactory,
    IAccessTokenService accessTokens,
    IAnonymousCodeGenerator anonymousCodes,
    CognitiveLoad.Application.Telemetry.ISessionAccess sessionAccess,
    ITaskMetricService metrics,
    IPostTaskAssessmentService assessments,
    IConditionOrderAssignment conditionOrders,
    IReferenceSetupService referenceSetup,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IParticipantSessionService
{
    public async Task<PublicExperimentView> ValidateAccessAsync(
        string rawToken,
        CancellationToken cancellationToken)
    {
        var grant = await GetUsableGrantAsync(rawToken, cancellationToken);
        if (!grant.AccessLink.IsVerification)
            await referenceSetup.EnsureExperimentReadyAsync(grant.Experiment.Id, cancellationToken);
        return new PublicExperimentView(
            grant.Experiment.Id,
            grant.Experiment.Title,
            grant.Experiment.Description,
            grant.Experiment.Interfaces.Count,
            grant.AccessLink.IsVerification ? GazeTrackingPolicy.Disabled : grant.Experiment.GazeTrackingPolicy,
            grant.AccessLink.ExpiresAt);
    }

    public async Task<StartedSessionView> StartAsync(
        string rawToken,
        StartSessionCommand command,
        CancellationToken cancellationToken)
    {
        var grant = await GetUsableGrantAsync(rawToken, cancellationToken);
        if (!grant.AccessLink.IsVerification)
            await referenceSetup.EnsureExperimentReadyAsync(grant.Experiment.Id, cancellationToken);
        var conditionInterfaces = grant.Experiment.Interfaces
            .OrderBy(item => item.DefaultPresentationOrder).ToArray();
        var isCounterbalanced = !grant.AccessLink.IsVerification && conditionInterfaces.Length >= 2
            && conditionInterfaces.All(item => item.ConditionCode is not null);
        var order = !isCounterbalanced && command.InterfacePresentationOrder is { Count: > 0 }
            ? command.InterfacePresentationOrder
            : conditionInterfaces.Select(item => item.Id).ToArray();
        if (isCounterbalanced)
            order = ConditionOrderPlanner.Assign(conditionInterfaces,
                await conditionOrders.NextOrdinalAsync(grant.Experiment.Id, cancellationToken));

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

    public async Task<SessionPlanView> TransitionTaskAsync(
        Guid sessionId,
        Guid interfaceExecutionId,
        Guid taskExecutionId,
        TaskExecutionTransition transition,
        CancellationToken cancellationToken,
        string? finalStateJson = null)
    {
        TaskResultValidity? resultValidity = null;
        if (transition == TaskExecutionTransition.Complete)
        {
            var current = await GetRequiredSessionAsync(sessionId, cancellationToken);
            var experiment = await experiments.GetByAccessLinkIdAsync(current.ExperimentAccessLinkId, cancellationToken)
                ?? throw new ResourceNotFoundException("Experiment was not found.");
            var task = experiment.Interfaces.SelectMany(item => item.Tasks)
                .Single(item => item.Id == current.InterfaceExecutions
                    .Single(x => x.Id == interfaceExecutionId).TaskExecutions
                    .Single(x => x.Id == taskExecutionId).ExperimentTaskId);
            var definition = experiment.Interfaces.Single(x => x.Id == task.ExperimentInterfaceId);
            if (definition.DeliveryMode == InterfaceDeliveryMode.External && task.Steps.Count > 0)
            {
                var completedIds = ParseCompletedStepIds(finalStateJson);
                resultValidity = task.Steps.Where(x => x.IsRequired).All(x => completedIds.Contains(x.Id))
                    ? TaskResultValidity.Success : TaskResultValidity.IncorrectResult;
            }
            if (SurveyReferenceProtocol.IsSurvey(definition.HostedTemplateKey))
            {
                if (string.IsNullOrWhiteSpace(finalStateJson))
                    throw new CognitiveLoad.Domain.Common.DomainRuleViolationException("Survey final state is required.");
                resultValidity = SurveyReferenceProtocol.MatchesExpected(task.ExpectedResultJson, finalStateJson)
                    ? TaskResultValidity.Success : TaskResultValidity.IncorrectResult;
            }
        }
        var plan = await MutateAsync(sessionId, session =>
        {
            var now = UtcNow();
            switch (transition)
            {
                case TaskExecutionTransition.Start:
                    session.StartTask(interfaceExecutionId, taskExecutionId, now);
                    break;
                case TaskExecutionTransition.Complete:
                    session.CompleteTask(interfaceExecutionId, taskExecutionId, now, resultValidity, finalStateJson);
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
        if (transition is TaskExecutionTransition.Complete or TaskExecutionTransition.Fail)
            await metrics.CalculateAsync(taskExecutionId, cancellationToken);
        return plan;
    }

    public async Task<SessionPlanView> CompleteInterfaceAsync(
        Guid sessionId,
        Guid interfaceExecutionId,
        CancellationToken cancellationToken)
    {
        await EnsureRequiredAssessmentsAsync(sessionId, interfaceExecutionId, cancellationToken);
        var plan = await MutateAsync(sessionId, session => session.CompleteInterface(interfaceExecutionId, UtcNow()), cancellationToken);
        foreach (var task in plan.Interfaces.Single(item => item.ExecutionId == interfaceExecutionId).Tasks
            .Where(item => item.Status is TaskExecutionStatus.Completed or TaskExecutionStatus.Failed))
        {
            if (plan.IsVerification && plan.Interfaces.Single(item => item.ExecutionId == interfaceExecutionId).DeliveryMode == InterfaceDeliveryMode.External
                && task.Status == TaskExecutionStatus.Completed)
                await referenceSetup.RecordFromExecutionAsync(task.ExperimentTaskId, task.ExecutionId, cancellationToken);
            if (!plan.IsVerification)
                await referenceSetup.EvaluateParticipantExecutionAsync(task.ExecutionId, cancellationToken);
            await metrics.CalculateAsync(task.ExecutionId, cancellationToken);
        }
        return plan;
    }

    public async Task<SessionPlanView> CompleteSessionAsync(
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        var session = await GetRequiredSessionAsync(sessionId, cancellationToken);
        foreach (var execution in session.InterfaceExecutions)
            await EnsureRequiredAssessmentsAsync(sessionId, execution.Id, cancellationToken);
        return await MutateAsync(sessionId, item => item.Complete(UtcNow()), cancellationToken);
    }

    private async Task EnsureRequiredAssessmentsAsync(Guid sessionId, Guid interfaceExecutionId, CancellationToken cancellationToken)
    {
        var session = await GetRequiredSessionAsync(sessionId, cancellationToken);
        var experiment = await experiments.GetByAccessLinkIdAsync(session.ExperimentAccessLinkId, cancellationToken)
            ?? throw new ResourceNotFoundException("Experiment was not found.");
        if (session.IsVerification || !experiment.RequiresPostTaskAssessment) return;
        var execution = session.InterfaceExecutions.Single(item => item.Id == interfaceExecutionId);
        var completed = await assessments.CompletedTaskIdsAsync(sessionId, cancellationToken);
        if (execution.TaskExecutions.Any(task => task.Status == TaskExecutionStatus.Completed && !completed.Contains(task.Id)))
            throw new CognitiveLoad.Domain.Common.DomainRuleViolationException("Post-task assessment is required before continuing.");
    }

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
        var completedAssessments = experiment.RequiresPostTaskAssessment
            ? await assessments.CompletedTaskIdsAsync(session.Id, cancellationToken)
            : (IReadOnlySet<Guid>)new HashSet<Guid>();
        var runtimeSteps = await referenceSetup.GetRuntimeStepsAsync(tasks.Keys.ToArray(), cancellationToken);

        return new SessionPlanView(
            session.Id,
            session.Participant.AnonymousCode,
            session.IsVerification ? GazeTrackingPolicy.Disabled : experiment.GazeTrackingPolicy,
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
                                    task.FinishedAt,
                                    completedAssessments.Contains(task.Id),
                                    taskDefinition.TaskKey,
                                    task.ResultValidity,
                                    taskDefinition.CompletionRuleType,
                                    taskDefinition.CompletionRuleJson,
                                    taskDefinition.SignificantActionsJson,
                                    taskDefinition.ErrorDefinitionsJson,
                                    taskDefinition.InstructionMode,
                                    runtimeSteps.GetValueOrDefault(taskDefinition.Id, Array.Empty<ExternalTaskStepRuntimeView>()));
                            })
                            .ToArray(),
                        definition.ConditionCode,
                        definition.AllowedOrigin,
                        definition.TrackingEnabled);
                })
                .ToArray(),
            !session.IsVerification && experiment.RequiresPostTaskAssessment,
            experiment.IsPilot,
            session.IsVerification,
            experiment.Id,
            experiment.PostTaskAssessmentPolicy);
    }

    private DateTimeOffset UtcNow() => timeProvider.GetUtcNow();

    private static HashSet<Guid> ParseCompletedStepIds(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("completedStepIds", out var values)
                || values.ValueKind != System.Text.Json.JsonValueKind.Array) return [];
            return values.EnumerateArray().Select(x => Guid.TryParse(x.GetString(), out var id) ? id : Guid.Empty)
                .Where(x => x != Guid.Empty).ToHashSet();
        }
        catch (System.Text.Json.JsonException) { return []; }
    }
}
