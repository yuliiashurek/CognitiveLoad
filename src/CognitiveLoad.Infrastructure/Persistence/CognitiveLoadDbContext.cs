using CognitiveLoad.Application.Common;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Domain.Metrics;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Persistence;

public sealed class CognitiveLoadDbContext(DbContextOptions<CognitiveLoadDbContext> options) : Microsoft.AspNetCore.Identity.EntityFrameworkCore.IdentityDbContext<Security.Account,
	Microsoft.AspNetCore.Identity.IdentityRole<Guid>, Guid>(options), IUnitOfWork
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
	public DbSet<SessionInterfaceExecution> SessionInterfaceExecutions => Set<SessionInterfaceExecution>();
	public DbSet<SessionTaskExecution> SessionTaskExecutions => Set<SessionTaskExecution>();
	public DbSet<PostTaskWorkloadAssessment> PostTaskWorkloadAssessments => Set<PostTaskWorkloadAssessment>();
	internal DbSet<ExperimentAssignmentCounter> ExperimentAssignmentCounters => Set<ExperimentAssignmentCounter>();
	public DbSet<TaskMetricResult> TaskMetricResults => Set<TaskMetricResult>();
	public DbSet<TaskInactivityInterval> TaskInactivityIntervals => Set<TaskInactivityInterval>();
	public DbSet<TaskFocusInterval> TaskFocusIntervals => Set<TaskFocusInterval>();
	public DbSet<GazeDwellInterval> GazeDwellIntervals => Set<GazeDwellInterval>();


	#region Публічні методи

	/// <summary>
	/// Зберігає накопичені зміни в базі даних.
	/// </summary>
	public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
	{
		return SaveChangesAsync(true, cancellationToken);
	}

	/// <summary>
	/// Зберігає накопичені зміни в базі даних.
	/// </summary>
	public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess,
		CancellationToken cancellationToken = default)
	{
		EnforceImmutableTelemetry();
		return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
	}

	/// <summary>
	/// Зберігає накопичені зміни в базі даних.
	/// </summary>
	public override int SaveChanges(bool acceptAllChangesOnSuccess)
	{
		EnforceImmutableTelemetry();
		return base.SaveChanges(acceptAllChangesOnSuccess);
	}

	#endregion


	#region Захищені методи

	protected override void OnModelCreating(ModelBuilder modelBuilder)
	{
		base.OnModelCreating(modelBuilder);
		Security.AccountModel.Configure(modelBuilder);
		modelBuilder.ApplyConfigurationsFromAssembly(typeof(CognitiveLoadDbContext).Assembly);
		Configurations.TelemetryModel.Configure(modelBuilder);
		Configurations.MetricsModel.Configure(modelBuilder);
		Metrics.WorkloadModelMapping.Configure(modelBuilder);
		modelBuilder.Entity<ExperimentAssignmentCounter>(entity =>
		{
			entity.ToTable("experiment_assignment_counters", table => table.HasCheckConstraint("ck_assignment_ordinal",
				"next_ordinal > 0"));
			entity.HasKey(x => x.ExperimentId).HasName("pk_experiment_assignment_counters");
			entity.Property(x => x.ExperimentId).HasColumnName("experiment_id");
			entity.Property(x => x.NextOrdinal).HasColumnName("next_ordinal");
			entity.HasOne<Experiment>().WithMany().HasForeignKey(x => x.ExperimentId)
				.OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_assignment_experiment");
		});
	}

	#endregion


	#region Приватні методи

	private void EnforceImmutableTelemetry()
	{
		foreach (var entry in ChangeTracker.Entries<Security.Account>().Where(WhereEnforceImmutableTelemetry))
		{
			entry.Entity.UpdatedAt = DateTimeOffset.UtcNow;
		}

		if (ChangeTracker.Entries<Session>().Any(AnyEnforceImmutableTelemetry))
		{
			throw new InvalidOperationException("Session account and participant profile snapshot are immutable.");
		}

		if (ChangeTracker.Entries().Any(AnyEnforceImmutableTelemetry2))
		{
			throw new InvalidOperationException("Raw telemetry, calibration artifacts, and submitted assessments are immutable.");
		}
	}

	private bool WhereEnforceImmutableTelemetry(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<Security.Account> x)
	{
		return x.State == EntityState.Modified;
	}

	private bool AnyEnforceImmutableTelemetry(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<Session> x)
	{
		return x.State == EntityState.Modified && (x.Property("ParticipantProfileSnapshot").IsModified
			|| x.Property("AccountId").IsModified);
	}

	private bool AnyEnforceImmutableTelemetry2(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry)
	{
		return entry.State is EntityState.Modified or EntityState.Deleted
			&& (entry.Entity is CognitiveLoad.Domain.Telemetry.CalibrationRun or CognitiveLoad.Domain.Telemetry.GazeSample or CognitiveLoad.Domain.Telemetry.BrowserTelemetryEvent or CognitiveLoad.Domain.Telemetry.TelemetryClockEpoch or CognitiveLoad.Domain.Telemetry.DomFeatureSnapshot or CognitiveLoad.Domain.Sessions.PostTaskWorkloadAssessment);
	}

	#endregion
}
