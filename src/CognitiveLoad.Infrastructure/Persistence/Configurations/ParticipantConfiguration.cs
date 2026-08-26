using CognitiveLoad.Domain.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CognitiveLoad.Infrastructure.Persistence.Configurations;

internal sealed class ParticipantConfiguration : EntityConfiguration<Participant>
{
    public override void Configure(EntityTypeBuilder<Participant> builder)
    {
        base.Configure(builder);

        builder.ToTable("participants", table =>
        {
            table.HasCheckConstraint(
                "ck_participants_anonymous_code",
                "anonymous_code ~ '^P-[A-Z0-9]{8,20}$'");
        });

        builder.HasKey(entity => entity.Id).HasName("pk_participants");

        builder.Property(entity => entity.AnonymousCode)
            .HasColumnName("anonymous_code")
            .HasMaxLength(Participant.AnonymousCodeMaxLength)
            .IsRequired();
        builder.Property(entity => entity.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamp with time zone")
            .IsRequired();

        builder.HasIndex(entity => entity.AnonymousCode)
            .IsUnique()
            .HasDatabaseName("ux_participants_anonymous_code");
    }
}
