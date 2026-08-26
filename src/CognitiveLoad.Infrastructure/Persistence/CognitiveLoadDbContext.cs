using CognitiveLoad.Application.Common;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Persistence;

public sealed class CognitiveLoadDbContext(DbContextOptions<CognitiveLoadDbContext> options)
    : DbContext(options), IUnitOfWork
{
    public DbSet<Experiment> Experiments => Set<Experiment>();

    public DbSet<ExperimentInterface> ExperimentInterfaces => Set<ExperimentInterface>();

    public DbSet<ExperimentTask> ExperimentTasks => Set<ExperimentTask>();

    public DbSet<ExperimentAccessLink> ExperimentAccessLinks => Set<ExperimentAccessLink>();

    public DbSet<Participant> Participants => Set<Participant>();

    public DbSet<Session> Sessions => Set<Session>();

    public DbSet<SessionInterfaceExecution> SessionInterfaceExecutions =>
        Set<SessionInterfaceExecution>();

    public DbSet<SessionTaskExecution> SessionTaskExecutions => Set<SessionTaskExecution>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CognitiveLoadDbContext).Assembly);
    }
}
