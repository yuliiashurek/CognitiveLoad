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
            table.HasCheckConstraint(
                "ck_interfaces_delivery",
                "(delivery_mode = 1 AND start_url IS NOT NULL AND length(trim(start_url)) > 0 AND hosted_template_key IS NULL AND allowed_origin IS NOT NULL) OR " +
                "(delivery_mode = 2 AND start_url IS NULL AND hosted_template_key IS NOT NULL AND allowed_origin IS NULL AND hosted_template_key ~ '^[a-z0-9][a-z0-9-]*$')");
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
        builder.Property(entity => entity.DeliveryMode)
            .HasColumnName("delivery_mode")
            .HasConversion<short>()
            .IsRequired();
        builder.Property(entity => entity.StartUrl)
            .HasColumnName("start_url")
            .HasMaxLength(ExperimentInterface.StartUrlMaxLength);
        builder.Property(entity => entity.HostedTemplateKey)
            .HasColumnName("hosted_template_key")
            .HasMaxLength(ExperimentInterface.HostedTemplateKeyMaxLength);
        builder.Property(entity => entity.AllowedOrigin)
            .HasColumnName("allowed_origin")
            .HasMaxLength(ExperimentInterface.AllowedOriginMaxLength);
        builder.Property(entity => entity.TrackingEnabled)
            .HasColumnName("tracking_enabled")
            .HasDefaultValue(true)
            .IsRequired();
        builder.Property(entity => entity.VersionLabel)
            .HasColumnName("version_label")
            .HasMaxLength(ExperimentInterface.VersionLabelMaxLength)
            .IsRequired();
        builder.Property(entity => entity.ConditionCode).HasColumnName("condition_code").HasMaxLength(40);
        builder.Property(entity => entity.DefaultPresentationOrder)
            .HasColumnName("default_presentation_order")
            .IsRequired();

        builder.HasIndex(entity => new { entity.ExperimentId, entity.DefaultPresentationOrder })
            .IsUnique()
            .HasDatabaseName("ux_interfaces_experiment_order");
        builder.HasIndex(entity => new { entity.ExperimentId, entity.Name })
            .IsUnique()
            .HasDatabaseName("ux_interfaces_experiment_name");
        builder.HasIndex(entity => new { entity.ExperimentId, entity.ConditionCode })
            .IsUnique()
            .HasFilter("condition_code IS NOT NULL")
            .HasDatabaseName("ux_interfaces_experiment_condition");

        builder.HasMany(entity => entity.Tasks)
            .WithOne()
            .HasForeignKey(task => task.ExperimentInterfaceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_tasks_interfaces");
        builder.Navigation(entity => entity.Tasks)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
