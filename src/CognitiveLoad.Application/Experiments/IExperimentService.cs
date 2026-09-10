namespace CognitiveLoad.Application.Experiments;

public interface IExperimentService
{
    Task<ExperimentView> CreateAsync(CreateExperimentCommand command, CancellationToken cancellationToken);
    Task<ExperimentView> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<ExperimentSummaryView>> ListAsync(CancellationToken cancellationToken);
    Task<ExperimentView> AddInterfaceAsync(Guid experimentId, AddExperimentInterfaceCommand command, CancellationToken cancellationToken);
    Task<ExperimentView> UpdateInterfaceAsync(Guid experimentId, Guid interfaceId, AddExperimentInterfaceCommand command, CancellationToken cancellationToken);
    Task<ExperimentView> SetGazeTrackingPolicyAsync(Guid experimentId, SetGazeTrackingPolicyCommand command, CancellationToken cancellationToken);
    Task<ExperimentView> AddTaskAsync(Guid experimentId, Guid interfaceId, AddExperimentTaskCommand command, CancellationToken cancellationToken);
    Task<ExperimentView> PublishAsync(Guid experimentId, CancellationToken cancellationToken);
    Task<CreatedAccessLinkView> CreateAccessLinkAsync(Guid experimentId, CreateAccessLinkCommand command, CancellationToken cancellationToken);
    Task<ExperimentView> CloseAsync(Guid experimentId, CancellationToken cancellationToken);
}
