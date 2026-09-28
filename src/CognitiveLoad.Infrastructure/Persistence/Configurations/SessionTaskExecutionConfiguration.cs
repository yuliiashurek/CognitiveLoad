using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CognitiveLoad.Infrastructure.Persistence.Configurations;

internal sealed class SessionTaskExecutionConfiguration
    : EntityConfiguration<SessionTaskExecution>
{
    public override void Configure(EntityTypeBuilder<SessionTaskExecution> builder)
    {
        base.Configure(builder);

        builder.ToTable("session_task_executions", table =>
        {
            table.HasCheckConstraint("ck_task_exec_status", "status IN (1, 2, 3, 4, 5)");
            table.HasCheckConstraint("ck_task_exec_order", "presentation_order > 0");
            table.HasCheckConstraint(
                "ck_task_exec_lifecycle",
                "(status = 1 AND started_at IS NULL AND finished_at IS NULL) OR "
                + "(status = 2 AND started_at IS NOT NULL AND finished_at IS NULL) OR "
                + "(status IN (3, 4) AND started_at IS NOT NULL AND finished_at IS NOT NULL) OR "
                + "(status = 5 AND started_at IS NULL AND finished_at IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_task_exec_dates",
                "finished_at IS NULL OR started_at IS NULL OR finished_at >= started_at");
            table.HasCheckConstraint("ck_task_result_validity",
                "result_validity IS NULL OR (status = 3 AND result_validity IN (1, 2))");
        });

        builder.HasKey(entity => entity.Id).HasName("pk_session_task_executions");

        builder.Property(entity => entity.SessionInterfaceExecutionId)
            .HasColumnName("session_interface_execution_id")
            .IsRequired();
        builder.Property(entity => entity.ExperimentTaskId)
            .HasColumnName("experiment_task_id")
            .IsRequired();
        builder.Property(entity => entity.Status)
            .HasColumnName("status")
            .HasConversion<short>()
            .HasColumnType("smallint")
            .IsRequired();
        builder.Property(entity => entity.ResultValidity).HasColumnName("result_validity")
            .HasConversion<short?>().HasColumnType("smallint");
        builder.Property(entity => entity.FinalStateJson).HasColumnName("final_state_json")
            .HasColumnType("jsonb");
        builder.Property(entity => entity.PresentationOrder)
            .HasColumnName("presentation_order")
            .IsRequired();
        builder.Property(entity => entity.StartedAt)
            .HasColumnName("started_at")
            .HasColumnType("timestamp with time zone");
        builder.Property(entity => entity.FinishedAt)
            .HasColumnName("finished_at")
            .HasColumnType("timestamp with time zone");

        builder.HasOne<ExperimentTask>()
            .WithMany()
            .HasForeignKey(entity => entity.ExperimentTaskId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_task_exec_tasks");

        builder.HasIndex(entity => new
            {
                entity.SessionInterfaceExecutionId,
                entity.ExperimentTaskId
            })
            .IsUnique()
            .HasDatabaseName("ux_task_exec_interface_task");
        builder.HasIndex(entity => new
            {
                entity.SessionInterfaceExecutionId,
                entity.PresentationOrder
            })
            .IsUnique()
            .HasDatabaseName("ux_task_exec_interface_order");
        builder.HasIndex(entity => entity.ExperimentTaskId)
            .HasDatabaseName("ix_task_exec_task");
    }
}
