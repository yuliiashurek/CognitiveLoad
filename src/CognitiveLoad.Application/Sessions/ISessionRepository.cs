using CognitiveLoad.Domain.Sessions;

namespace CognitiveLoad.Application.Sessions;

public interface ISessionRepository
{
	/// <summary>
	/// Додає запис проходження.
	/// </summary>
	void Add(Session session);
	/// <summary>
	/// Повертає дані проходження.
	/// </summary>
	Task<Session?> GetAsync(Guid id, CancellationToken cancellationToken = default);
}
