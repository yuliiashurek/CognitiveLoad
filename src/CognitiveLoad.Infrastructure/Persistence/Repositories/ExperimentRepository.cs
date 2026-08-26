using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Domain.Experiments;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Persistence.Repositories;

internal sealed class ExperimentRepository(CognitiveLoadDbContext dbContext)
    : IExperimentRepository
{
    public void Add(Experiment experiment) => dbContext.Experiments.Add(experiment);

    public Task<Experiment?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        ExperimentGraph().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Experiment>> ListAsync(
        CancellationToken cancellationToken = default) =>
        await dbContext.Experiments
            .AsNoTracking()
            .Include(item => item.Interfaces)
            .OrderByDescending(item => item.CreatedAt)
            .ToArrayAsync(cancellationToken);

    public async Task<AccessLinkGrant?> FindByTokenHashAsync(
        byte[] tokenHash,
        CancellationToken cancellationToken = default)
    {
        var link = await dbContext.ExperimentAccessLinks
            .SingleOrDefaultAsync(item => item.TokenHash == tokenHash, cancellationToken);
        if (link is null)
        {
            return null;
        }

        var experiment = await GetAsync(link.ExperimentId, cancellationToken);
        if (experiment is null)
        {
            return null;
        }

        return new AccessLinkGrant(
            experiment,
            experiment.AccessLinks.Single(item => item.Id == link.Id));
    }

    public Task<Experiment?> GetByAccessLinkIdAsync(
        Guid accessLinkId,
        CancellationToken cancellationToken = default) =>
        ExperimentGraph().SingleOrDefaultAsync(
            item => item.AccessLinks.Any(link => link.Id == accessLinkId),
            cancellationToken);

    private IQueryable<Experiment> ExperimentGraph() => dbContext.Experiments
        .AsSplitQuery()
        .Include(item => item.Interfaces)
        .ThenInclude(item => item.Tasks)
        .Include(item => item.AccessLinks);
}
