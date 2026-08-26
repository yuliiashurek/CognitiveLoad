using CognitiveLoad.Domain.Sessions;

namespace CognitiveLoad.Application.Sessions;

public interface ISessionRepository
{
    void Add(Session session);

    Task<Session?> GetAsync(Guid id, CancellationToken cancellationToken = default);
}
