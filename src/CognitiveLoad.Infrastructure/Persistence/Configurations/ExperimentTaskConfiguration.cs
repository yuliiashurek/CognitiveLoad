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

        builder.HasIndex(entity => new
            {
                entity.ExperimentInterfaceId,
                entity.DefaultPresentationOrder
            })
            .IsUnique()
            .HasDatabaseName("ux_tasks_interface_order");
    }
}
