using CognitiveLoad.Application.Common;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Domain.Metrics;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Persistence;

public sealed class CognitiveLoadDbContext(DbContextOptions<CognitiveLoadDbContext> options)
    : DbContext(options), IUnitOfWork
{
    public DbSet<Experiment> Experiments => Set<Experiment>();

    public DbSet<ExperimentInterface> ExperimentInterfaces => Set<ExperimentInterface>();

    public DbSet<ExperimentTask> ExperimentTasks => Set<ExperimentTask>();
    public DbSet<ReferenceExecution> ReferenceExecutions => Set<ReferenceExecution>();
    public DbSet<ExperimentTaskStep> ExperimentTaskSteps => Set<ExperimentTaskStep>();
    public DbSet<ReferenceStepPath> ReferenceStepPaths => Set<ReferenceStepPath>();
    public DbSet<ReferenceCheckpoint> ReferenceCheckpoints => Set<ReferenceCheckpoint>();
    public DbSet<TaskStepCompletionSignature> TaskStepCompletionSignatures => Set<TaskStepCompletionSignature>();
    public DbSet<SessionTaskStepResult> SessionTaskStepResults => Set<SessionTaskStepResult>();

    public DbSet<ExperimentAccessLink> ExperimentAccessLinks => Set<ExperimentAccessLink>();

    public DbSet<Participant> Participants => Set<Participant>();

    public DbSet<Session> Sessions => Set<Session>();

    public DbSet<SessionInterfaceExecution> SessionInterfaceExecutions =>
        Set<SessionInterfaceExecution>();

    public DbSet<SessionTaskExecution> SessionTaskExecutions => Set<SessionTaskExecution>();
    public DbSet<PostTaskWorkloadAssessment> PostTaskWorkloadAssessments => Set<PostTaskWorkloadAssessment>();
    internal DbSet<ExperimentAssignmentCounter> ExperimentAssignmentCounters => Set<ExperimentAssignmentCounter>();
    public DbSet<TaskMetricResult> TaskMetricResults => Set<TaskMetricResult>();
    public DbSet<TaskInactivityInterval> TaskInactivityIntervals => Set<TaskInactivityInterval>();
    public DbSet<TaskFocusInterval> TaskFocusIntervals => Set<TaskFocusInterval>();
    public DbSet<GazeDwellInterval> GazeDwellIntervals => Set<GazeDwellInterval>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CognitiveLoadDbContext).Assembly);
        Configurations.TelemetryModel.Configure(modelBuilder);
        Configurations.MetricsModel.Configure(modelBuilder);
        modelBuilder.Entity<ExperimentAssignmentCounter>(entity =>
        {
            entity.ToTable("experiment_assignment_counters", table =>
                table.HasCheckConstraint("ck_assignment_ordinal", "next_ordinal > 0"));
            entity.HasKey(x => x.ExperimentId).HasName("pk_experiment_assignment_counters");
            entity.Property(x => x.ExperimentId).HasColumnName("experiment_id");
            entity.Property(x => x.NextOrdinal).HasColumnName("next_ordinal");
            entity.HasOne<Experiment>().WithMany().HasForeignKey(x => x.ExperimentId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_assignment_experiment");
        });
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
            && (entry.Entity is CognitiveLoad.Domain.Telemetry.CalibrationRun
                or CognitiveLoad.Domain.Telemetry.GazeSample
                or CognitiveLoad.Domain.Telemetry.BrowserTelemetryEvent
                or CognitiveLoad.Domain.Telemetry.TelemetryClockEpoch
                or CognitiveLoad.Domain.Telemetry.DomFeatureSnapshot
                or CognitiveLoad.Domain.Sessions.PostTaskWorkloadAssessment)))
            throw new InvalidOperationException("Raw telemetry, calibration artifacts, and submitted assessments are immutable.");
    }
}
