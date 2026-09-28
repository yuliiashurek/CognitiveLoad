using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CognitiveLoad.Infrastructure.Persistence.Configurations;

internal sealed class SessionConfiguration : EntityConfiguration<Session>
{
    public override void Configure(EntityTypeBuilder<Session> builder)
    {
        base.Configure(builder);

        builder.ToTable("sessions", table =>
        {
            table.HasCheckConstraint("ck_sessions_status", "status IN (1, 2, 3, 4)");
            table.HasCheckConstraint(
                "ck_sessions_lifecycle",
                "(status = 1 AND finished_at IS NULL AND abandoned_at IS NULL) OR "
                + "(status = 2 AND finished_at IS NOT NULL AND abandoned_at IS NULL) OR "
                + "(status = 3 AND finished_at IS NULL AND abandoned_at IS NOT NULL) OR "
                + "(status = 4 AND finished_at IS NOT NULL AND abandoned_at IS NULL)");
            table.HasCheckConstraint(
                "ck_sessions_finished_date",
                "finished_at IS NULL OR finished_at >= started_at");
            table.HasCheckConstraint(
                "ck_sessions_abandoned_date",
                "abandoned_at IS NULL OR abandoned_at >= started_at");
        });

        builder.HasKey(entity => entity.Id).HasName("pk_sessions");

        builder.Property(entity => entity.ExperimentAccessLinkId)
            .HasColumnName("experiment_access_link_id")
            .IsRequired();
        builder.Property(entity => entity.ParticipantId)
            .HasColumnName("participant_id")
            .IsRequired();
        builder.Property(entity => entity.IsVerification).HasColumnName("is_verification")
            .HasDefaultValue(false).IsRequired();
        builder.Property(entity => entity.Status)
            .HasColumnName("status")
            .HasConversion<short>()
            .HasColumnType("smallint")
            .IsRequired();
        builder.Property(entity => entity.StartedAt)
            .HasColumnName("started_at")
            .HasColumnType("timestamp with time zone")
            .IsRequired();
        builder.Property(entity => entity.FinishedAt)
            .HasColumnName("finished_at")
            .HasColumnType("timestamp with time zone");
        builder.Property(entity => entity.AbandonedAt)
            .HasColumnName("abandoned_at")
            .HasColumnType("timestamp with time zone");

        builder.HasOne(entity => entity.Participant)
            .WithOne()
            .HasForeignKey<Session>(entity => entity.ParticipantId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_sessions_participants");

        builder.HasOne<ExperimentAccessLink>()
            .WithMany()
            .HasForeignKey(entity => entity.ExperimentAccessLinkId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_sessions_access_links");

        builder.HasIndex(entity => entity.ParticipantId)
            .IsUnique()
            .HasDatabaseName("ux_sessions_participant");
        builder.HasIndex(entity => new { entity.ExperimentAccessLinkId, entity.StartedAt })
            .HasDatabaseName("ix_sessions_access_link_started");
        builder.HasIndex(entity => entity.Status)
            .HasDatabaseName("ix_sessions_status");

        builder.HasMany(entity => entity.InterfaceExecutions)
            .WithOne()
            .HasForeignKey(execution => execution.SessionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_interface_exec_sessions");
        builder.Navigation(entity => entity.InterfaceExecutions)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
