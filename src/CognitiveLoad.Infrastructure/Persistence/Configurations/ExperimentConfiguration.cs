using CognitiveLoad.Domain.Experiments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CognitiveLoad.Infrastructure.Persistence.Configurations;

internal sealed class ExperimentConfiguration : EntityConfiguration<Experiment>
{
    public override void Configure(EntityTypeBuilder<Experiment> builder)
    {
        base.Configure(builder);

        builder.ToTable("experiments", table =>
        {
            table.HasCheckConstraint("ck_experiments_status", "status IN (1, 2, 3, 4)");
            table.HasCheckConstraint("ck_experiments_gaze_policy", "gaze_tracking_policy IN (1, 2, 3)");
            table.HasCheckConstraint("ck_experiments_assessment_policy", "post_task_assessment_policy IN (1, 2)");
            table.HasCheckConstraint(
                "ck_experiments_lifecycle",
                "(status = 1 AND published_at IS NULL AND closed_at IS NULL) OR "
                + "(status = 2 AND published_at IS NOT NULL AND closed_at IS NULL) OR "
                + "(status IN (3, 4) AND published_at IS NOT NULL AND closed_at IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_experiments_dates",
                "published_at IS NULL OR published_at >= created_at");
            table.HasCheckConstraint(
                "ck_experiments_closed_date",
                "closed_at IS NULL OR closed_at >= published_at");
        });

        builder.HasKey(entity => entity.Id).HasName("pk_experiments");

        builder.Property(entity => entity.Title)
            .HasColumnName("title")
            .HasMaxLength(Experiment.TitleMaxLength)
            .IsRequired();
        builder.Property(entity => entity.Description)
            .HasColumnName("description")
            .HasMaxLength(Experiment.DescriptionMaxLength);
        builder.Property(entity => entity.Status)
            .HasColumnName("status")
            .HasConversion<short>()
            .HasColumnType("smallint")
            .IsRequired();
        builder.Property(entity => entity.GazeTrackingPolicy)
            .HasColumnName("gaze_tracking_policy")
            .HasConversion<short>()
            .HasColumnType("smallint")
            .HasDefaultValue(GazeTrackingPolicy.Disabled)
            .IsRequired();
        builder.Property(entity => entity.IsPilot).HasColumnName("is_pilot").HasDefaultValue(false).IsRequired();
        builder.Property(entity => entity.RequiresPostTaskAssessment).HasColumnName("requires_post_task_assessment").HasDefaultValue(false).IsRequired();
        builder.Property(entity => entity.PostTaskAssessmentPolicy).HasColumnName("post_task_assessment_policy")
            .HasConversion<short>().HasDefaultValue(PostTaskAssessmentPolicy.Disabled).IsRequired();
        builder.Property(entity => entity.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamp with time zone")
            .IsRequired();
        builder.Property(entity => entity.PublishedAt)
            .HasColumnName("published_at")
            .HasColumnType("timestamp with time zone");
        builder.Property(entity => entity.ClosedAt)
            .HasColumnName("closed_at")
            .HasColumnType("timestamp with time zone");

        builder.HasIndex(entity => entity.Status)
            .HasDatabaseName("ix_experiments_status");

        builder.HasMany(entity => entity.Interfaces)
            .WithOne()
            .HasForeignKey(item => item.ExperimentId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_interfaces_experiments");
        builder.Navigation(entity => entity.Interfaces)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(entity => entity.AccessLinks)
            .WithOne()
            .HasForeignKey(link => link.ExperimentId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_access_links_experiments");
        builder.Navigation(entity => entity.AccessLinks)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
