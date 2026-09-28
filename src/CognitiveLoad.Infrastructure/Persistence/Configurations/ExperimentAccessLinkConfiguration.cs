using CognitiveLoad.Domain.Experiments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CognitiveLoad.Infrastructure.Persistence.Configurations;

internal sealed class ExperimentAccessLinkConfiguration
    : EntityConfiguration<ExperimentAccessLink>
{
    public override void Configure(EntityTypeBuilder<ExperimentAccessLink> builder)
    {
        base.Configure(builder);

        builder.ToTable("experiment_access_links", table =>
        {
            table.HasCheckConstraint("ck_access_links_status", "status IN (1, 2)");
            table.HasCheckConstraint(
                "ck_access_links_token_hash",
                $"octet_length(token_hash) = {ExperimentAccessLink.TokenHashLength}");
            table.HasCheckConstraint(
                "ck_access_links_expiration",
                "expires_at IS NULL OR expires_at > created_at");
            table.HasCheckConstraint(
                "ck_access_links_revocation",
                "(status = 1 AND revoked_at IS NULL) OR "
                + "(status = 2 AND revoked_at IS NOT NULL AND revoked_at >= created_at)");
        });

        builder.HasKey(entity => entity.Id).HasName("pk_experiment_access_links");

        builder.Property(entity => entity.ExperimentId)
            .HasColumnName("experiment_id")
            .IsRequired();
        builder.Property(entity => entity.IsVerification).HasColumnName("is_verification")
            .HasDefaultValue(false).IsRequired();
        builder.Property(entity => entity.TokenHash)
            .HasColumnName("token_hash")
            .HasColumnType("bytea")
            .IsRequired();
        builder.Property(entity => entity.Status)
            .HasColumnName("status")
            .HasConversion<short>()
            .HasColumnType("smallint")
            .IsRequired();
        builder.Property(entity => entity.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamp with time zone")
            .IsRequired();
        builder.Property(entity => entity.ExpiresAt)
            .HasColumnName("expires_at")
            .HasColumnType("timestamp with time zone");
        builder.Property(entity => entity.RevokedAt)
            .HasColumnName("revoked_at")
            .HasColumnType("timestamp with time zone");

        builder.HasIndex(entity => entity.TokenHash)
            .IsUnique()
            .HasDatabaseName("ux_access_links_token_hash");
        builder.HasIndex(entity => new { entity.ExperimentId, entity.Status })
            .HasDatabaseName("ix_access_links_experiment_status");
    }
}
