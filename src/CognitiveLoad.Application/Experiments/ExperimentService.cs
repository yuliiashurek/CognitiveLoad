using CognitiveLoad.Application.Common;
using CognitiveLoad.Application.HostedInterfaces;
using CognitiveLoad.Domain.Common;
using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.Application.Experiments;

public sealed class ExperimentService(
    IExperimentRepository experiments,
    IAccessTokenService accessTokens,
    IHostedTemplateRegistry hostedTemplates,
    IReferenceSetupService referenceSetup,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IExperimentService
{
    public async Task<ExperimentView> CreateAsync(
        CreateExperimentCommand command,
        CancellationToken cancellationToken)
    {
        var experiment = Experiment.Create(command.Title, command.Description, UtcNow(), command.IsPilot, command.RequiresPostTaskAssessment);
        experiment.SetParticipationPolicy(command.IsPublic, command.AllowRepeatParticipation);
        experiments.Add(experiment);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return experiment.ToView();
    }

    public async Task<ExperimentView> UpdateAsync(
        Guid id,
        UpdateExperimentCommand command,
        CancellationToken cancellationToken)
    {
        var experiment = await GetRequiredAsync(id, cancellationToken);
        experiment.UpdateDetails(command.Title, command.Description);
        experiment.SetParticipationPolicy(command.IsPublic, command.AllowRepeatParticipation);
        experiment.SetGazeTrackingPolicy(command.GazeTrackingPolicy);
        experiment.SetPostTaskAssessmentPolicy(command.PostTaskAssessmentPolicy);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return experiment.ToView();
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        _ = await GetRequiredAsync(id, cancellationToken);
        await experiments.DeleteGraphAsync(id, cancellationToken);
    }

    public async Task<ExperimentView> GetAsync(Guid id, CancellationToken cancellationToken) =>
        (await GetRequiredAsync(id, cancellationToken)).ToView();

    public async Task<IReadOnlyList<ExperimentSummaryView>> ListAsync(
        CancellationToken cancellationToken)
    {
        var items = await experiments.ListAsync(cancellationToken);
        return items.Select(item => new ExperimentSummaryView(
            item.Id,
            item.Title,
            item.Status,
            item.CreatedAt,
            item.Interfaces.Count)).ToArray();
    }

    public async Task<ExperimentView> AddInterfaceAsync(
        Guid experimentId,
        AddExperimentInterfaceCommand command,
        CancellationToken cancellationToken)
    {
        var experiment = await GetRequiredAsync(experimentId, cancellationToken);
        EnsureSupportedTemplate(command);
        experiment.AddInterface(
            command.Name,
            command.Description,
            command.DeliveryMode,
            command.StartUrl,
            command.HostedTemplateKey,
            command.VersionLabel,
            command.DefaultPresentationOrder,
            command.ConditionCode,
            command.AllowedOrigin,
            command.TrackingEnabled);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return experiment.ToView();
    }

    public async Task<ExperimentView> AddTaskAsync(
        Guid experimentId,
        Guid interfaceId,
        AddExperimentTaskCommand command,
        CancellationToken cancellationToken)
    {
        var experiment = await GetRequiredAsync(experimentId, cancellationToken);
        experiment.AddTask(
            interfaceId,
            command.Title,
            command.Instructions,
            command.DefaultPresentationOrder,
            command.CompletionMode,
            command.ReferenceMeaningfulActionCount,
            command.ReferenceMousePathLength,
            command.InactivityThresholdMs,
            command.IncludeOutOfAppInInactivity,
            command.MinorErrorWeight,
            command.MajorErrorWeight,
            command.CriticalErrorWeight,
            command.GazeBoundaryHysteresis,
            command.GazeMinimumStableDurationMs,
            command.ReferenceStateRouteJson,
            command.ExpectedResultJson,
            command.MetricAlgorithmVersion,
            command.TaskKey,
            command.CompletionRuleType,
            command.CompletionRuleJson,
            command.SignificantActionsJson,
            command.ErrorDefinitionsJson,
            command.InstructionMode);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return experiment.ToView();
    }

    public async Task<ExperimentView> AddTaskStepAsync(Guid experimentId, Guid taskId,
        UpsertExperimentTaskStepCommand command, CancellationToken cancellationToken)
    {
        var experiment = await GetRequiredAsync(experimentId, cancellationToken);
        experiment.AddTaskStep(taskId, command.Order, command.Instruction, command.IsRequired);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return experiment.ToView();
    }

    public async Task<ExperimentView> UpdateTaskStepAsync(Guid experimentId, Guid taskId, Guid stepId,
        UpsertExperimentTaskStepCommand command, CancellationToken cancellationToken)
    {
        var experiment = await GetRequiredAsync(experimentId, cancellationToken);
        experiment.UpdateTaskStep(taskId, stepId, command.Order, command.Instruction, command.IsRequired);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return experiment.ToView();
    }

    public async Task<ExperimentView> DeleteTaskStepAsync(Guid experimentId, Guid taskId, Guid stepId,
        CancellationToken cancellationToken)
    {
        var experiment = await GetRequiredAsync(experimentId, cancellationToken);
        experiment.RemoveTaskStep(taskId, stepId);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return experiment.ToView();
    }

    public async Task<ExperimentView> ReviseTaskPresentationAsync(Guid experimentId, Guid taskId,
        ReviseExperimentTaskPresentationCommand command, CancellationToken cancellationToken)
    {
        var experiment = await GetRequiredAsync(experimentId, cancellationToken);
        experiment.ReviseTaskPresentation(taskId, command.Title, command.Instructions, command.StepInstructions);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return experiment.ToView();
    }

    public async Task<ExperimentView> UpdateInterfaceAsync(
        Guid experimentId,
        Guid interfaceId,
        AddExperimentInterfaceCommand command,
        CancellationToken cancellationToken)
    {
        EnsureSupportedTemplate(command);
        var experiment = await GetRequiredAsync(experimentId, cancellationToken);
        experiment.UpdateInterface(
            interfaceId,
            command.Name,
            command.Description,
            command.DeliveryMode,
            command.StartUrl,
            command.HostedTemplateKey,
            command.VersionLabel,
            command.DefaultPresentationOrder,
            command.AllowedOrigin,
            command.TrackingEnabled);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return experiment.ToView();
    }

    public async Task<ExperimentView> SetGazeTrackingPolicyAsync(
        Guid experimentId,
        SetGazeTrackingPolicyCommand command,
        CancellationToken cancellationToken)
    {
        var experiment = await GetRequiredAsync(experimentId, cancellationToken);
        experiment.SetGazeTrackingPolicy(command.Policy);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return experiment.ToView();
    }

    public async Task<ExperimentView> SetPostTaskAssessmentPolicyAsync(
        Guid experimentId,
        SetPostTaskAssessmentPolicyCommand command,
        CancellationToken cancellationToken)
    {
        var experiment = await GetRequiredAsync(experimentId, cancellationToken);
        experiment.SetPostTaskAssessmentPolicy(command.Policy);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return experiment.ToView();
    }

    public async Task<ExperimentView> PublishAsync(
        Guid experimentId,
        CancellationToken cancellationToken)
    {
        var experiment = await GetRequiredAsync(experimentId, cancellationToken);
        experiment.Publish(UtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return experiment.ToView();
    }

    public async Task<CreatedAccessLinkView> CreateAccessLinkAsync(
        Guid experimentId,
        CreateAccessLinkCommand command,
        CancellationToken cancellationToken)
    {
        var experiment = await GetRequiredAsync(experimentId, cancellationToken);
        if (!command.IsVerification || experiment.Interfaces.Any(x => x.DeliveryMode == InterfaceDeliveryMode.Hosted))
            await referenceSetup.EnsureExperimentReadyAsync(experimentId, cancellationToken);
        var rawToken = accessTokens.Generate();
        var link = experiment.IssueAccessLink(
            accessTokens.Hash(rawToken),
            UtcNow(),
            command.ExpiresAt,
            command.IsVerification);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new CreatedAccessLinkView(
            link.Id,
            experiment.Id,
            rawToken,
            link.CreatedAt,
            link.ExpiresAt,
            link.IsVerification);
    }

    public async Task<ExperimentView> CloseAsync(
        Guid experimentId,
        CancellationToken cancellationToken)
    {
        var experiment = await GetRequiredAsync(experimentId, cancellationToken);
        experiment.Close(UtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return experiment.ToView();
    }

    private async Task<Experiment> GetRequiredAsync(Guid id, CancellationToken cancellationToken) =>
        await experiments.GetAsync(id, cancellationToken)
        ?? throw new ResourceNotFoundException($"Experiment '{id}' was not found.");

    private DateTimeOffset UtcNow() => timeProvider.GetUtcNow();

    private void EnsureSupportedTemplate(AddExperimentInterfaceCommand command)
    {
        if (command.DeliveryMode == InterfaceDeliveryMode.Hosted
            && (command.HostedTemplateKey is null
                || hostedTemplates.Find(command.HostedTemplateKey) is null))
        {
            throw new DomainRuleViolationException(
                $"Hosted template '{command.HostedTemplateKey}' is not registered.");
        }
    }
}
