namespace CognitiveLoad.Application.Experiments;

public interface IExperimentService
{
    Task<ExperimentView> CreateAsync(CreateExperimentCommand command, CancellationToken cancellationToken);
    Task<ExperimentView> UpdateAsync(Guid id, UpdateExperimentCommand command, CancellationToken cancellationToken);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken);
    Task<ExperimentView> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<ExperimentSummaryView>> ListAsync(CancellationToken cancellationToken);
    Task<ExperimentView> AddInterfaceAsync(Guid experimentId, AddExperimentInterfaceCommand command, CancellationToken cancellationToken);
    Task<ExperimentView> UpdateInterfaceAsync(Guid experimentId, Guid interfaceId, AddExperimentInterfaceCommand command, CancellationToken cancellationToken);
    Task<ExperimentView> SetGazeTrackingPolicyAsync(Guid experimentId, SetGazeTrackingPolicyCommand command, CancellationToken cancellationToken);
    Task<ExperimentView> SetPostTaskAssessmentPolicyAsync(Guid experimentId, SetPostTaskAssessmentPolicyCommand command, CancellationToken cancellationToken);
    Task<ExperimentView> AddTaskAsync(Guid experimentId, Guid interfaceId, AddExperimentTaskCommand command, CancellationToken cancellationToken);
    Task<ExperimentView> AddTaskStepAsync(Guid experimentId, Guid taskId, UpsertExperimentTaskStepCommand command, CancellationToken cancellationToken);
    Task<ExperimentView> UpdateTaskStepAsync(Guid experimentId, Guid taskId, Guid stepId, UpsertExperimentTaskStepCommand command, CancellationToken cancellationToken);
    Task<ExperimentView> DeleteTaskStepAsync(Guid experimentId, Guid taskId, Guid stepId, CancellationToken cancellationToken);
    Task<ExperimentView> ReviseTaskPresentationAsync(Guid experimentId, Guid taskId, ReviseExperimentTaskPresentationCommand command, CancellationToken cancellationToken);
    Task<ExperimentView> PublishAsync(Guid experimentId, CancellationToken cancellationToken);
    Task<CreatedAccessLinkView> CreateAccessLinkAsync(Guid experimentId, CreateAccessLinkCommand command, CancellationToken cancellationToken);
    Task<ExperimentView> CloseAsync(Guid experimentId, CancellationToken cancellationToken);
}
