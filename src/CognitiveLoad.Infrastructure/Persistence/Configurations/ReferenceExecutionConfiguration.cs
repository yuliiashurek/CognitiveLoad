using CognitiveLoad.Domain.Experiments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CognitiveLoad.Infrastructure.Persistence.Configurations;

internal sealed class ReferenceExecutionConfiguration : EntityConfiguration<ReferenceExecution>
{
    public override void Configure(EntityTypeBuilder<ReferenceExecution> builder)
    {
        base.Configure(builder);
        builder.ToTable("reference_executions", table =>
        {
            table.HasCheckConstraint("ck_reference_actions", "action_count > 0 AND mouse_path_length > 0");
            table.HasCheckConstraint("ck_reference_mouse_coordinates", "mouse_coordinate_system IN (1,2) AND (mouse_coordinate_system = 1 OR (raw_mouse_path_length > 0 AND viewport_width > 0 AND viewport_height > 0 AND device_pixel_ratio > 0))");
            table.HasCheckConstraint("ck_reference_confirmed", "confirmed_at IS NULL OR confirmed_at >= recorded_at");
        });
        builder.HasKey(x => x.Id).HasName("pk_reference_executions");
        builder.Property(x => x.ExperimentTaskId).HasColumnName("experiment_task_id").IsRequired();
        builder.Property(x => x.HostedTemplateKey).HasColumnName("hosted_template_key").HasMaxLength(120).IsRequired();
        builder.Property(x => x.InterfaceVersion).HasColumnName("interface_version").HasMaxLength(80).IsRequired();
        builder.Property(x => x.ExpectedResultJson).HasColumnName("expected_result_json").HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.ActualResultJson).HasColumnName("actual_result_json").HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.ActionsJson).HasColumnName("actions_json").HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.NavigationJson).HasColumnName("navigation_json").HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.MouseTrajectoryJson).HasColumnName("mouse_trajectory_json").HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.ActionCount).HasColumnName("action_count").IsRequired();
        builder.Property(x => x.MousePathLength).HasColumnName("mouse_path_length").IsRequired();
        builder.Property(x => x.RawMousePathLength).HasColumnName("raw_mouse_path_length");
        builder.Property(x => x.MouseCoordinateSystem).HasColumnName("mouse_coordinate_system").HasConversion<short>().IsRequired();
        builder.Property(x => x.ViewportWidth).HasColumnName("viewport_width");
        builder.Property(x => x.ViewportHeight).HasColumnName("viewport_height");
        builder.Property(x => x.DevicePixelRatio).HasColumnName("device_pixel_ratio");
        builder.Property(x => x.RecordedAt).HasColumnName("recorded_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.ConfirmedAt).HasColumnName("confirmed_at").HasColumnType("timestamp with time zone");
        builder.HasOne<ExperimentTask>().WithMany().HasForeignKey(x => x.ExperimentTaskId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_reference_task");
        builder.HasIndex(x => new { x.ExperimentTaskId, x.RecordedAt }).HasDatabaseName("ix_reference_task_recorded");
    }
}
