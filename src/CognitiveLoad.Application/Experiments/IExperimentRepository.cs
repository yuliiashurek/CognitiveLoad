using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.Application.Experiments;

public sealed record AccessLinkGrant(Experiment Experiment, ExperimentAccessLink AccessLink);
public interface IExperimentRepository
{
	/// <summary>
	/// Додає запис експерименту.
	/// </summary>
	void Add(Experiment experiment);
	/// <summary>
	/// Видаляє експеримент разом із пов'язаними даними.
	/// </summary>
	Task DeleteGraphAsync(Guid experimentId, CancellationToken cancellationToken = default);
	/// <summary>
	/// Повертає дані експерименту.
	/// </summary>
	Task<Experiment?> GetAsync(Guid id, CancellationToken cancellationToken = default);
	/// <summary>
	/// Повертає дані експерименту.
	/// </summary>
	Task<IReadOnlyList<Experiment>> ListAsync(CancellationToken cancellationToken = default);
	/// <summary>
	/// Шукає посилання за хешем токена доступу.
	/// </summary>
	Task<AccessLinkGrant?> FindByTokenHashAsync(byte[] tokenHash, CancellationToken cancellationToken = default);
	/// <summary>
	/// Шукає запис за ідентифікатором посилання доступу.
	/// </summary>
	Task<Experiment?> GetByAccessLinkIdAsync(Guid accessLinkId, CancellationToken cancellationToken = default);
}
