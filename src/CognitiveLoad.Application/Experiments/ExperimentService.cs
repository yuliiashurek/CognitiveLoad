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
        experiments.Add(experiment);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return experiment.ToView();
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
            command.ConditionCode);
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
            command.TaskKey);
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
            command.DefaultPresentationOrder);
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
