using CognitiveLoad.Domain.Experiments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CognitiveLoad.Infrastructure.Persistence.Configurations;

internal sealed class ExperimentInterfaceConfiguration : EntityConfiguration<ExperimentInterface>
{
    public override void Configure(EntityTypeBuilder<ExperimentInterface> builder)
    {
        base.Configure(builder);

        builder.ToTable("experiment_interfaces", table =>
        {
            table.HasCheckConstraint(
                "ck_interfaces_order",
                "default_presentation_order > 0");
            table.HasCheckConstraint("ck_interfaces_url", "length(trim(start_url)) > 0");
            table.HasCheckConstraint("ck_interfaces_version", "length(trim(version_label)) > 0");
        });

        builder.HasKey(entity => entity.Id).HasName("pk_experiment_interfaces");

        builder.Property(entity => entity.ExperimentId)
            .HasColumnName("experiment_id")
            .IsRequired();
        builder.Property(entity => entity.Name)
            .HasColumnName("name")
            .HasMaxLength(ExperimentInterface.NameMaxLength)
            .IsRequired();
        builder.Property(entity => entity.Description)
            .HasColumnName("description")
            .HasMaxLength(ExperimentInterface.DescriptionMaxLength);
        builder.Property(entity => entity.StartUrl)
            .HasColumnName("start_url")
            .HasMaxLength(ExperimentInterface.StartUrlMaxLength)
            .IsRequired();
        builder.Property(entity => entity.VersionLabel)
            .HasColumnName("version_label")
            .HasMaxLength(ExperimentInterface.VersionLabelMaxLength)
            .IsRequired();
        builder.Property(entity => entity.DefaultPresentationOrder)
            .HasColumnName("default_presentation_order")
            .IsRequired();

        builder.HasIndex(entity => new { entity.ExperimentId, entity.DefaultPresentationOrder })
            .IsUnique()
            .HasDatabaseName("ux_interfaces_experiment_order");
        builder.HasIndex(entity => new { entity.ExperimentId, entity.Name })
            .IsUnique()
            .HasDatabaseName("ux_interfaces_experiment_name");

        builder.HasMany(entity => entity.Tasks)
            .WithOne()
            .HasForeignKey(task => task.ExperimentInterfaceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_tasks_interfaces");
        builder.Navigation(entity => entity.Tasks)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
