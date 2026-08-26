using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CognitiveLoad.Infrastructure.Persistence.Configurations;

internal sealed class SessionInterfaceExecutionConfiguration
    : EntityConfiguration<SessionInterfaceExecution>
{
    public override void Configure(EntityTypeBuilder<SessionInterfaceExecution> builder)
    {
        base.Configure(builder);

        builder.ToTable("session_interface_executions", table =>
        {
            table.HasCheckConstraint(
                "ck_interface_exec_status",
                "status IN (1, 2, 3, 4, 5)");
            table.HasCheckConstraint(
                "ck_interface_exec_order",
                "presentation_order > 0");
            table.HasCheckConstraint(
                "ck_interface_exec_lifecycle",
                "(status = 1 AND started_at IS NULL AND finished_at IS NULL) OR "
                + "(status = 2 AND started_at IS NOT NULL AND finished_at IS NULL) OR "
                + "(status IN (3, 4) AND started_at IS NOT NULL AND finished_at IS NOT NULL) OR "
                + "(status = 5 AND started_at IS NULL AND finished_at IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_interface_exec_dates",
                "finished_at IS NULL OR started_at IS NULL OR finished_at >= started_at");
        });

        builder.HasKey(entity => entity.Id).HasName("pk_session_interface_executions");

        builder.Property(entity => entity.SessionId)
            .HasColumnName("session_id")
            .IsRequired();
        builder.Property(entity => entity.ExperimentInterfaceId)
            .HasColumnName("experiment_interface_id")
            .IsRequired();
        builder.Property(entity => entity.Status)
            .HasColumnName("status")
            .HasConversion<short>()
            .HasColumnType("smallint")
            .IsRequired();
        builder.Property(entity => entity.PresentationOrder)
            .HasColumnName("presentation_order")
            .IsRequired();
        builder.Property(entity => entity.StartedAt)
            .HasColumnName("started_at")
            .HasColumnType("timestamp with time zone");
        builder.Property(entity => entity.FinishedAt)
            .HasColumnName("finished_at")
            .HasColumnType("timestamp with time zone");

        builder.HasOne<ExperimentInterface>()
            .WithMany()
            .HasForeignKey(entity => entity.ExperimentInterfaceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_interface_exec_interfaces");

        builder.HasIndex(entity => new { entity.SessionId, entity.ExperimentInterfaceId })
            .IsUnique()
            .HasDatabaseName("ux_interface_exec_session_interface");
        builder.HasIndex(entity => new { entity.SessionId, entity.PresentationOrder })
            .IsUnique()
            .HasDatabaseName("ux_interface_exec_session_order");
        builder.HasIndex(entity => entity.ExperimentInterfaceId)
            .HasDatabaseName("ix_interface_exec_interface");

        builder.HasMany(entity => entity.TaskExecutions)
            .WithOne()
            .HasForeignKey(execution => execution.SessionInterfaceExecutionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_task_exec_interface_exec");
        builder.Navigation(entity => entity.TaskExecutions)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
