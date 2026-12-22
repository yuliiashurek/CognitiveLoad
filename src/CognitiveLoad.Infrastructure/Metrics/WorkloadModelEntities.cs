using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Metrics;

public sealed class WorkloadModelVersion
{
	public Guid Id { get; set; } = Guid.NewGuid();
	public Guid AdministratorId { get; set; }
	public int MetricCount { get; set; }
	public string FeatureVersion { get; set; } = "";
	public string Status { get; set; } = "Rejected";
	public Guid? PreviousVersionId { get; set; }
	public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
	public string ModelJson { get; set; } = "{}";
	public string ValidationJson { get; set; } = "{}";
	public string SeenExecutionIdsJson { get; set; } = "[]";
	public string SeenParticipantIdsJson { get; set; } = "[]";
	public string TrainingExecutionIdsJson { get; set; } = "[]";
	public string Reason { get; set; } = "";
}

public sealed class WorkloadPrediction
{
	public Guid Id { get; set; } = Guid.NewGuid();
	public Guid SessionTaskExecutionId { get; set; }
	public Guid ModelVersionId { get; set; }
	public int MetricCount { get; set; }
	public string FeatureHash { get; set; } = "";
	public double Score { get; set; }
	public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

internal static class WorkloadModelMapping
{

	#region Публічні методи

	/// <summary>
	/// Налаштовує структуру та зв'язки даних.
	/// </summary>
	public static void Configure(ModelBuilder builder)
	{
		builder.Entity<WorkloadModelVersion>(e =>
		{
			e.ToTable("workload_model_versions");
			e.HasKey(x => x.Id);
			e.Property(x => x.Status).HasMaxLength(32);
			e.Property(x => x.FeatureVersion).HasMaxLength(100);
			e.HasOne<Account>().WithMany().HasForeignKey(x => x.AdministratorId).OnDelete(DeleteBehavior.Restrict);
			e.HasOne<WorkloadModelVersion>().WithMany().HasForeignKey(x => x.PreviousVersionId)
				.OnDelete(DeleteBehavior.Restrict);
			e.HasIndex(x => new { x.AdministratorId, x.MetricCount, x.CreatedAt });
			e.HasIndex(x => new { x.AdministratorId, x.MetricCount }).IsUnique().HasFilter("\"Status\" = 'Active'");
		});
		builder.Entity<WorkloadPrediction>(e =>
		{
			e.ToTable("workload_predictions");
			e.HasKey(x => x.Id);
			e.Property(x => x.FeatureHash).HasMaxLength(64);
			e.HasOne<SessionTaskExecution>().WithMany().HasForeignKey(x => x.SessionTaskExecutionId)
				.OnDelete(DeleteBehavior.Restrict);
			e.HasOne<WorkloadModelVersion>().WithMany().HasForeignKey(x => x.ModelVersionId)
				.OnDelete(DeleteBehavior.Restrict);
			e.HasIndex(x => new { x.SessionTaskExecutionId, x.MetricCount, x.FeatureHash }).IsUnique();
		});
		builder.Entity<Session>().Property<bool>("TrainingEligible").HasDefaultValue(false);
	}

	#endregion
}
