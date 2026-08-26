using CognitiveLoad.Application.Sessions;
using CognitiveLoad.Domain.Sessions;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Persistence.Repositories;

internal sealed class SessionRepository(CognitiveLoadDbContext dbContext) : ISessionRepository
{
    public void Add(Session session) => dbContext.Sessions.Add(session);

    public Task<Session?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        dbContext.Sessions
            .AsSplitQuery()
            .Include(item => item.Participant)
            .Include(item => item.InterfaceExecutions)
            .ThenInclude(item => item.TaskExecutions)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
}
