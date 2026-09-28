using CognitiveLoad.Domain.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CognitiveLoad.Infrastructure.Persistence.Configurations;

internal sealed class PostTaskWorkloadAssessmentConfiguration : EntityConfiguration<PostTaskWorkloadAssessment>
{
    public override void Configure(EntityTypeBuilder<PostTaskWorkloadAssessment> builder)
    {
        base.Configure(builder);
        builder.ToTable("post_task_workload_assessments", table =>
        {
            table.HasCheckConstraint("ck_assessment_identity", "length(trim(assessment_type)) > 0 AND length(trim(assessment_version)) > 0");
            table.HasCheckConstraint("ck_assessment_scales", "mental_demand BETWEEN 0 AND 100 AND physical_demand BETWEEN 0 AND 100 AND temporal_demand BETWEEN 0 AND 100 AND performance BETWEEN 0 AND 100 AND effort BETWEEN 0 AND 100 AND frustration BETWEEN 0 AND 100");
            table.HasCheckConstraint("ck_assessment_raw_score", "raw_score >= 0 AND raw_score <= 100 AND abs(raw_score - (mental_demand + physical_demand + temporal_demand + performance + effort + frustration) / 6.0) < 0.000001");
        });
        builder.HasKey(x => x.Id).HasName("pk_post_task_workload_assessments");
        builder.Property(x => x.SessionTaskExecutionId).HasColumnName("session_task_execution_id").IsRequired();
        builder.Property(x => x.AssessmentType).HasColumnName("assessment_type").HasMaxLength(40).IsRequired();
        builder.Property(x => x.MentalDemand).HasColumnName("mental_demand").IsRequired();
        builder.Property(x => x.PhysicalDemand).HasColumnName("physical_demand").IsRequired();
        builder.Property(x => x.TemporalDemand).HasColumnName("temporal_demand").IsRequired();
        builder.Property(x => x.Performance).HasColumnName("performance").IsRequired();
        builder.Property(x => x.Effort).HasColumnName("effort").IsRequired();
        builder.Property(x => x.Frustration).HasColumnName("frustration").IsRequired();
        builder.Property(x => x.RawScore).HasColumnName("raw_score").IsRequired();
        builder.Property(x => x.CompletedAt).HasColumnName("completed_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.AssessmentVersion).HasColumnName("assessment_version").HasMaxLength(40).IsRequired();
        builder.HasOne<SessionTaskExecution>().WithMany().HasForeignKey(x => x.SessionTaskExecutionId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_assessment_task_execution");
        builder.HasIndex(x => new { x.SessionTaskExecutionId, x.AssessmentType }).IsUnique()
            .HasDatabaseName("ux_assessment_task_type");
    }
}
