using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CognitiveLoad.Infrastructure.Persistence.Configurations;

internal sealed class ExperimentTaskStepConfiguration : EntityConfiguration<ExperimentTaskStep>
{

	#region Публічні методи

	/// <summary>
	/// Налаштовує структуру та зв'язки даних.
	/// </summary>
	public override void Configure(EntityTypeBuilder<ExperimentTaskStep> b)
	{
		base.Configure(b);
		b.ToTable("experiment_task_steps", t => t.HasCheckConstraint("ck_task_steps_order", "step_order > 0"));
		b.HasKey(x => x.Id).HasName("pk_experiment_task_steps");
		b.Property(x => x.ExperimentTaskId).HasColumnName("experiment_task_id").IsRequired();
		b.Property(x => x.Order).HasColumnName("step_order").IsRequired();
		b.Property(x => x.Instruction).HasColumnName("instruction")
			.HasMaxLength(ExperimentTaskStep.InstructionMaxLength).IsRequired();
		b.Property(x => x.IsRequired).HasColumnName("is_required").IsRequired();
		b.HasOne<ExperimentTask>().WithMany(nameof(ExperimentTask.Steps)).HasForeignKey(x => x.ExperimentTaskId)
			.OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_task_steps_task");
		b.HasIndex(x => new { x.ExperimentTaskId, x.Order }).IsUnique().HasDatabaseName("ux_task_steps_task_order");
	}

	#endregion
}

internal class ReferenceStepPathConfiguration : EntityConfiguration<ReferenceStepPath>
{

	#region Публічні методи

	/// <summary>
	/// Налаштовує структуру та зв'язки даних.
	/// </summary>
	public override void Configure(EntityTypeBuilder<ReferenceStepPath> b)
	{
		base.Configure(b);
		b.ToTable("reference_step_paths", t =>
		{
			t.HasCheckConstraint("ck_reference_step_paths_index", "path_index > 0");
			t.HasCheckConstraint("ck_reference_step_paths_status", "status IN (1,2,3,4,5)");
			t.HasCheckConstraint("ck_reference_step_paths_stats", "meaningful_action_count >= 0 AND duration_ms >= 0");
		});
		b.HasKey(x => x.Id).HasName("pk_reference_step_paths");
		b.Property(x => x.ReferenceExecutionId).HasColumnName("reference_execution_id").IsRequired();
		b.Property(x => x.ExperimentTaskStepId).HasColumnName("experiment_task_step_id").IsRequired();
		b.Property(x => x.PathIndex).HasColumnName("path_index").IsRequired();
		b.Property(x => x.Status).HasColumnName("status").HasConversion<short>().IsRequired();
		b.Property(x => x.StartedAt).HasColumnName("started_at").HasColumnType("timestamp with time zone").IsRequired();
		b.Property(x => x.FinishedAt).HasColumnName("finished_at").HasColumnType("timestamp with time zone");
		b.Property(x => x.SemanticActionsJson).HasColumnName("semantic_actions_json").HasColumnType("jsonb")
			.IsRequired();
		b.Property(x => x.MeaningfulActionCount).HasColumnName("meaningful_action_count").IsRequired();
		b.Property(x => x.DurationMs).HasColumnName("duration_ms").IsRequired();
		b.Property(x => x.ActiveDurationMs).HasColumnName("active_duration_ms");
		b.HasOne<ReferenceExecution>().WithMany().HasForeignKey(x => x.ReferenceExecutionId)
			.OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_reference_path_execution");
		b.HasOne<ExperimentTaskStep>().WithMany().HasForeignKey(x => x.ExperimentTaskStepId)
			.OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_reference_path_step");
		b.HasIndex(x => new { x.ReferenceExecutionId, x.ExperimentTaskStepId, x.PathIndex }).IsUnique()
			.HasDatabaseName("ux_reference_path_step_index");
	}

	#endregion
}

internal sealed class ReferenceCheckpointConfiguration : EntityConfiguration<ReferenceCheckpoint>
{

	#region Публічні методи

	/// <summary>
	/// Налаштовує структуру та зв'язки даних.
	/// </summary>
	public override void Configure(EntityTypeBuilder<ReferenceCheckpoint> b)
	{
		base.Configure(b);
		b.ToTable("reference_checkpoints", t => t.HasCheckConstraint("ck_reference_checkpoint_type",
			"checkpoint_type IN (1,2)"));
		b.HasKey(x => x.Id).HasName("pk_reference_checkpoints");
		b.Property(x => x.ReferenceStepPathId).HasColumnName("reference_step_path_id").IsRequired();
		b.Property(x => x.Type).HasColumnName("checkpoint_type").HasConversion<short>().IsRequired();
		b.Property(x => x.Sequence).HasColumnName("checkpoint_sequence").IsRequired();
		b.Property(x => x.CapturedAt).HasColumnName("captured_at").HasColumnType("timestamp with time zone")
			.IsRequired();
		b.Property(x => x.Origin).HasColumnName("origin").HasMaxLength(2048).IsRequired();
		b.Property(x => x.PathName).HasColumnName("pathname").HasMaxLength(2048).IsRequired();
		b.Property(x => x.PageTitle).HasColumnName("page_title").HasMaxLength(500);
		b.Property(x => x.ViewportWidth).HasColumnName("viewport_width").IsRequired();
		b.Property(x => x.ViewportHeight).HasColumnName("viewport_height").IsRequired();
		b.Property(x => x.DevicePixelRatio).HasColumnName("device_pixel_ratio").IsRequired();
		b.Property(x => x.ScrollX).HasColumnName("scroll_x").IsRequired();
		b.Property(x => x.ScrollY).HasColumnName("scroll_y").IsRequired();
		b.Property(x => x.StructuralStateJson).HasColumnName("structural_state_json").HasColumnType("jsonb")
			.IsRequired();
		b.Property(x => x.SemanticStateJson).HasColumnName("semantic_state_json").HasColumnType("jsonb").IsRequired();
		b.Property(x => x.ArtifactVersion).HasColumnName("artifact_version").HasMaxLength(40).IsRequired();
		b.HasOne<ReferenceStepPath>().WithMany().HasForeignKey(x => x.ReferenceStepPathId)
			.OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_checkpoint_reference_path");
		b.HasIndex(x => new { x.ReferenceStepPathId, x.Sequence }).IsUnique()
			.HasDatabaseName("ux_checkpoint_path_sequence");
	}

	#endregion
}

internal class TaskStepCompletionSignatureConfiguration : EntityConfiguration<TaskStepCompletionSignature>
{

	#region Публічні методи

	/// <summary>
	/// Налаштовує структуру та зв'язки даних.
	/// </summary>
	public override void Configure(EntityTypeBuilder<TaskStepCompletionSignature> b)
	{
		base.Configure(b);
		b.ToTable("task_step_completion_signatures", t =>
		{
			t.HasCheckConstraint("ck_step_signature_version", "version > 0");
			t.HasCheckConstraint("ck_step_signature_confidence", "confidence >= 0 AND confidence <= 1");
		});
		b.HasKey(x => x.Id).HasName("pk_task_step_completion_signatures");
		b.Property(x => x.ExperimentTaskStepId).HasColumnName("experiment_task_step_id").IsRequired();
		b.Property(x => x.Version).HasColumnName("version").IsRequired();
		b.Property(x => x.RuleJson).HasColumnName("rule_json").HasColumnType("jsonb").IsRequired();
		b.Property(x => x.Confidence).HasColumnName("confidence").IsRequired();
		b.Property(x => x.Status).HasColumnName("status").HasConversion<short>().IsRequired();
		b.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
		b.Property(x => x.ConfirmedAt).HasColumnName("confirmed_at").HasColumnType("timestamp with time zone");
		b.HasOne<ExperimentTaskStep>().WithMany().HasForeignKey(x => x.ExperimentTaskStepId)
			.OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_step_signature_step");
		b.HasIndex(x => new { x.ExperimentTaskStepId, x.Version }).IsUnique()
			.HasDatabaseName("ux_step_signature_version");
	}

	#endregion
}

internal class SessionTaskStepResultConfiguration : EntityConfiguration<SessionTaskStepResult>
{

	#region Публічні методи

	/// <summary>
	/// Налаштовує структуру та зв'язки даних.
	/// </summary>
	public override void Configure(EntityTypeBuilder<SessionTaskStepResult> b)
	{
		base.Configure(b);
		b.ToTable("session_task_step_results", t =>
		{
			t.HasCheckConstraint("ck_step_result_status", "status IN (1,2,3,4)");
			t.HasCheckConstraint("ck_step_result_similarity",
				"path_similarity IS NULL OR (path_similarity >= 0 AND path_similarity <= 1)");
			t.HasCheckConstraint("ck_step_result_errors",
				"failed_completion_attempts >= 0 AND automatic_error_severity BETWEEN 0 AND 3");
		});
		b.HasKey(x => x.Id).HasName("pk_session_task_step_results");
		b.Property(x => x.SessionTaskExecutionId).HasColumnName("session_task_execution_id").IsRequired();
		b.Property(x => x.ExperimentTaskStepId).HasColumnName("experiment_task_step_id").IsRequired();
		b.Property(x => x.Status).HasColumnName("status").HasConversion<short>().IsRequired();
		b.Property(x => x.ClosestReferenceStepPathId).HasColumnName("closest_reference_step_path_id");
		b.Property(x => x.PathSimilarity).HasColumnName("path_similarity");
		b.Property(x => x.FailedCompletionAttempts).HasColumnName("failed_completion_attempts").IsRequired();
		b.Property(x => x.AutomaticErrorSeverity).HasColumnName("automatic_error_severity").IsRequired();
		b.Property(x => x.ActualSemanticPathJson).HasColumnName("actual_semantic_path_json").HasColumnType("jsonb")
			.IsRequired();
		b.Property(x => x.EvaluatedAt).HasColumnName("evaluated_at").HasColumnType("timestamp with time zone")
			.IsRequired();
		b.HasOne<SessionTaskExecution>().WithMany().HasForeignKey(x => x.SessionTaskExecutionId)
			.OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_step_result_task_execution");
		b.HasOne<ExperimentTaskStep>().WithMany().HasForeignKey(x => x.ExperimentTaskStepId)
			.OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_step_result_step");
		b.HasOne<ReferenceStepPath>().WithMany().HasForeignKey(x => x.ClosestReferenceStepPathId)
			.OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_step_result_closest_path");
		b.HasIndex(x => new { x.SessionTaskExecutionId, x.ExperimentTaskStepId }).IsUnique()
			.HasDatabaseName("ux_step_result_execution_step");
	}

	#endregion
}
