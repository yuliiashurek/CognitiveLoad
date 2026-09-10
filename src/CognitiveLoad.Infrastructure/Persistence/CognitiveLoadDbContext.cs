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
        Configurations.TelemetryModel.Configure(modelBuilder);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        => SaveChangesAsync(true, cancellationToken);

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        EnforceImmutableTelemetry();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnforceImmutableTelemetry();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    private void EnforceImmutableTelemetry()
    {
        if (ChangeTracker.Entries().Any(entry => entry.State is EntityState.Modified or EntityState.Deleted
            && entry.Entity is CognitiveLoad.Domain.Telemetry.CalibrationRun
                or CognitiveLoad.Domain.Telemetry.GazeSample
                or CognitiveLoad.Domain.Telemetry.BrowserTelemetryEvent
                or CognitiveLoad.Domain.Telemetry.TelemetryClockEpoch
                or CognitiveLoad.Domain.Telemetry.DomFeatureSnapshot))
            throw new InvalidOperationException("Raw telemetry and calibration artifacts are immutable.");
    }
}
