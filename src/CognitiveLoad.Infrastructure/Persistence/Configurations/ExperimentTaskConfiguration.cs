using CognitiveLoad.Domain.Experiments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CognitiveLoad.Infrastructure.Persistence.Configurations;

internal sealed class ExperimentTaskConfiguration : EntityConfiguration<ExperimentTask>
{
    public override void Configure(EntityTypeBuilder<ExperimentTask> builder)
    {
        base.Configure(builder);

        builder.ToTable("experiment_tasks", table =>
        {
            table.HasCheckConstraint("ck_tasks_order", "default_presentation_order > 0");
            table.HasCheckConstraint("ck_tasks_completion_mode", "completion_mode IN (1, 2)");
            table.HasCheckConstraint("ck_tasks_instruction_mode", "instruction_mode IN (1, 2)");
            table.HasCheckConstraint("ck_tasks_completion_rule", "completion_rule_type IN (1, 2, 3, 4) AND jsonb_typeof(completion_rule_json) = 'object'");
            table.HasCheckConstraint("ck_tasks_semantic_rules", "jsonb_typeof(significant_actions_json) = 'array' AND jsonb_typeof(error_definitions_json) = 'array'");
            table.HasCheckConstraint("ck_tasks_reference_actions", "reference_meaningful_action_count IS NULL OR reference_meaningful_action_count >= 0");
            table.HasCheckConstraint("ck_tasks_reference_mouse", "reference_mouse_path_length IS NULL OR reference_mouse_path_length >= 0");
            table.HasCheckConstraint("ck_tasks_metric_parameters", "inactivity_threshold_ms > 0 AND minor_error_weight > 0 AND major_error_weight > 0 AND critical_error_weight > 0 AND gaze_boundary_hysteresis >= 0 AND gaze_boundary_hysteresis < 0.5 AND gaze_minimum_stable_duration_ms >= 0");
        });

        builder.HasKey(entity => entity.Id).HasName("pk_experiment_tasks");

        builder.Property(entity => entity.ExperimentInterfaceId)
            .HasColumnName("experiment_interface_id")
            .IsRequired();
        builder.Property(entity => entity.Title)
            .HasColumnName("title")
            .HasMaxLength(ExperimentTask.TitleMaxLength)
            .IsRequired();
        builder.Property(entity => entity.Instructions)
            .HasColumnName("instructions")
            .HasMaxLength(ExperimentTask.InstructionsMaxLength)
            .IsRequired();
        builder.Property(entity => entity.DefaultPresentationOrder)
            .HasColumnName("default_presentation_order")
            .IsRequired();
        builder.Property(entity => entity.CompletionMode)
            .HasColumnName("completion_mode")
            .HasConversion<short>()
            .HasColumnType("smallint")
            .IsRequired();
        builder.Property(entity => entity.ReferenceMeaningfulActionCount).HasColumnName("reference_meaningful_action_count");
        builder.Property(entity => entity.ReferenceMousePathLength).HasColumnName("reference_mouse_path_length");
        builder.Property(entity => entity.InactivityThresholdMs).HasColumnName("inactivity_threshold_ms").HasDefaultValue(3000);
        builder.Property(entity => entity.IncludeOutOfAppInInactivity).HasColumnName("include_out_of_app_in_inactivity").HasDefaultValue(false);
        builder.Property(entity => entity.MinorErrorWeight).HasColumnName("minor_error_weight").HasDefaultValue(1);
        builder.Property(entity => entity.MajorErrorWeight).HasColumnName("major_error_weight").HasDefaultValue(2);
        builder.Property(entity => entity.CriticalErrorWeight).HasColumnName("critical_error_weight").HasDefaultValue(3);
        builder.Property(entity => entity.GazeBoundaryHysteresis).HasColumnName("gaze_boundary_hysteresis").HasDefaultValue(0.03);
        builder.Property(entity => entity.GazeMinimumStableDurationMs).HasColumnName("gaze_minimum_stable_duration_ms").HasDefaultValue(150);
        builder.Property(entity => entity.ReferenceStateRouteJson).HasColumnName("reference_state_route_json").HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb").IsRequired();
        builder.Property(entity => entity.ExpectedResultJson).HasColumnName("expected_result_json").HasColumnType("jsonb").HasDefaultValueSql("'{}'::jsonb").IsRequired();
        builder.Property(entity => entity.MetricAlgorithmVersion).HasColumnName("metric_algorithm_version").HasMaxLength(40).HasDefaultValue("1.0").IsRequired();
        builder.Property(entity => entity.TaskKey).HasColumnName("task_key").HasMaxLength(80);
        builder.Property(entity => entity.CompletionRuleType).HasColumnName("completion_rule_type")
            .HasConversion<short>().HasDefaultValue(TaskCompletionRuleType.Manual).IsRequired();
        builder.Property(entity => entity.CompletionRuleJson).HasColumnName("completion_rule_json")
            .HasColumnType("jsonb").HasDefaultValueSql("'{}'::jsonb").IsRequired();
        builder.Property(entity => entity.SignificantActionsJson).HasColumnName("significant_actions_json")
            .HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb").IsRequired();
        builder.Property(entity => entity.ErrorDefinitionsJson).HasColumnName("error_definitions_json")
            .HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb").IsRequired();
        builder.Property(entity => entity.InstructionMode).HasColumnName("instruction_mode")
            .HasConversion<short>().HasDefaultValue(TaskInstructionMode.FullTask).IsRequired();
        builder.HasIndex(entity => new { entity.ExperimentInterfaceId, entity.TaskKey })
            .IsUnique().HasFilter("task_key IS NOT NULL").HasDatabaseName("ux_tasks_interface_key");

        builder.HasIndex(entity => new
            {
                entity.ExperimentInterfaceId,
                entity.DefaultPresentationOrder
            })
            .IsUnique()
            .HasDatabaseName("ux_tasks_interface_order");
        builder.Navigation(entity => entity.Steps).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
