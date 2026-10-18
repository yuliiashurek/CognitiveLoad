using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.Application.Experiments;

public sealed record AccessLinkGrant(Experiment Experiment, ExperimentAccessLink AccessLink);

public interface IExperimentRepository
{
    void Add(Experiment experiment);

    Task DeleteGraphAsync(Guid experimentId, CancellationToken cancellationToken = default);

    Task<Experiment?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Experiment>> ListAsync(CancellationToken cancellationToken = default);

    Task<AccessLinkGrant?> FindByTokenHashAsync(
        byte[] tokenHash,
        CancellationToken cancellationToken = default);

    Task<Experiment?> GetByAccessLinkIdAsync(
        Guid accessLinkId,
        CancellationToken cancellationToken = default);
}
