using Microsoft.EntityFrameworkCore;
using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.Infrastructure.Security;

public static class AccountModel
{

	#region Публічні методи

	/// <summary>
	/// Налаштовує структуру та зв'язки даних.
	/// </summary>
	public static void Configure(ModelBuilder b)
	{
		foreach (var entity in b.Model.GetEntityTypes().Where(WhereConfigure))
		{
			foreach (var fk in entity.GetForeignKeys())
			{
				fk.DeleteBehavior = DeleteBehavior.Restrict;
			}
		}

		b.Entity<Account>().HasIndex(x => x.NormalizedEmail).IsUnique();
		b.Entity<Account>().Property(x => x.DisplayName).HasMaxLength(120);
		b.Entity<Account>().Property(x => x.FirstName).HasMaxLength(60);
		b.Entity<Account>().Property(x => x.LastName).HasMaxLength(60);
		b.Entity<Microsoft.AspNetCore.Identity.IdentityRole<Guid>>()
			.HasData(new Microsoft.AspNetCore.Identity.IdentityRole<Guid> { Id = Guid.Parse("bc471e4a-677d-432a-8a64-920dca025001"),
			Name = "Administrator", NormalizedName = "ADMINISTRATOR",
			ConcurrencyStamp = "account-role-administrator-v1" },
			new Microsoft.AspNetCore.Identity.IdentityRole<Guid> { Id = Guid.Parse("bc471e4a-677d-432a-8a64-920dca025002"),
				Name = "Participant", NormalizedName = "PARTICIPANT",
				ConcurrencyStamp = "account-role-participant-v1" });
		b.Entity<ExperimentAudience>(e =>
		{
			e.HasKey(x => x.ExperimentId);
			e.HasOne<Experiment>().WithOne().HasForeignKey<ExperimentAudience>(x => x.ExperimentId)
				.OnDelete(DeleteBehavior.Restrict);
			e.ToTable("ExperimentAudiences", t => t.HasCheckConstraint("CK_Audience_Ages",
				"(\"MinimumAge\" IS NULL OR \"MinimumAge\" BETWEEN 18 AND 120) AND (\"MaximumAge\" IS NULL OR \"MaximumAge\" BETWEEN 18 AND 120) AND (\"MinimumAge\" IS NULL OR \"MaximumAge\" IS NULL OR \"MinimumAge\" <= \"MaximumAge\")"));
		});
		b.Entity<ActivityArea>(e =>
		{
			e.HasKey(x => x.Code);
			e.Property(x => x.Code).HasMaxLength(32);
			e.Property(x => x.Name).HasMaxLength(120);
			e.HasData(AccountActivities.Values.Select(x => new ActivityArea { Code = x.Key, Name = x.Value }));
		});
		b.Entity<ParticipantProfile>(e =>
		{
			e.HasKey(x => x.AccountId);
			e.HasOne<Account>().WithOne().HasForeignKey<ParticipantProfile>(x => x.AccountId)
				.OnDelete(DeleteBehavior.Restrict);
			e.HasOne<ActivityArea>().WithMany().HasForeignKey(x => x.Activity).OnDelete(DeleteBehavior.Restrict);
			e.ToTable("ParticipantProfiles", t => t.HasCheckConstraint("CK_Profile_Age", "\"Age\" BETWEEN 18 AND 120"));
			e.Property(x => x.ActivityOther).HasMaxLength(120);
			e.HasIndex(x => x.IsPublic);
			e.ToTable("ParticipantProfiles", t => t.HasCheckConstraint("CK_Profile_PublicInvitations",
				"NOT \"AllowExperimentInvitations\" OR \"IsPublic\""));
		});
		b.Entity<Invitation>(e =>
		{
			e.HasKey(x => x.Id);
			e.Property(x => x.Email).HasMaxLength(256);
			e.ToTable("Invitation", t => t.HasCheckConstraint("CK_Invitation_Status",
				"\"Status\" IN ('Pending','Accepted','Cancelled','Expired')"));
			e.HasIndex(x => new { x.AdministratorId, x.Email, x.ExperimentId });
			e.HasOne<Account>().WithMany().HasForeignKey(x => x.AdministratorId).OnDelete(DeleteBehavior.Restrict);
			e.HasOne<Account>().WithMany().HasForeignKey(x => x.RecipientId).OnDelete(DeleteBehavior.Restrict);
			e.HasOne<Experiment>().WithMany().HasForeignKey(x => x.ExperimentId).OnDelete(DeleteBehavior.Restrict);
		});
		b.Entity<AdministratorParticipant>(e =>
		{
			e.HasKey(x => new { x.AdministratorId, x.ParticipantId });
			e.HasOne<Account>().WithMany().HasForeignKey(x => x.AdministratorId).OnDelete(DeleteBehavior.Restrict);
			e.HasOne<Account>().WithMany().HasForeignKey(x => x.ParticipantId).OnDelete(DeleteBehavior.Restrict);
		});
		b.Entity<ExperimentAssignment>(e =>
		{
			e.HasKey(x => new { x.ExperimentId, x.ParticipantId });
			e.HasOne<Experiment>().WithMany().HasForeignKey(x => x.ExperimentId).OnDelete(DeleteBehavior.Restrict);
			e.HasOne<Account>().WithMany().HasForeignKey(x => x.ParticipantId).OnDelete(DeleteBehavior.Restrict);
		});
		b.Entity<ParticipantGroup>(e =>
		{
			e.HasKey(x => x.Id);
			e.Property(x => x.Name).HasMaxLength(120).IsRequired();
			e.Property(x => x.NormalizedName).HasMaxLength(120).IsRequired();
			e.Property(x => x.Description).HasMaxLength(1000);
			e.HasIndex(x => new { x.AdministratorId, x.NormalizedName }).IsUnique();
			e.HasOne<Account>().WithMany().HasForeignKey(x => x.AdministratorId).OnDelete(DeleteBehavior.Restrict);
		});
		b.Entity<ParticipantGroupMember>(e =>
		{
			e.HasKey(x => new { x.GroupId, x.ParticipantId });
			e.HasOne<ParticipantGroup>().WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Restrict);
			e.HasOne<Account>().WithMany().HasForeignKey(x => x.ParticipantId).OnDelete(DeleteBehavior.Restrict);
		});
		b.Entity<ExperimentGroupAssignment>(e =>
		{
			e.HasKey(x => new { x.ExperimentId, x.GroupId });
			e.HasOne<ParticipantGroup>().WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Restrict);
			e.HasOne<Experiment>().WithMany().HasForeignKey(x => x.ExperimentId).OnDelete(DeleteBehavior.Restrict);
		});
		b.Entity<ExperimentAccessLink>().HasOne<Account>().WithMany().HasForeignKey("AccountId")
			.OnDelete(DeleteBehavior.Restrict);
		b.Entity<Experiment>().HasOne<Account>().WithMany().HasForeignKey("OwnerAccountId")
			.OnDelete(DeleteBehavior.Restrict);
		b.Entity<CognitiveLoad.Domain.Sessions.Session>().Property<Guid?>("AccountId");
		b.Entity<CognitiveLoad.Domain.Sessions.Session>().Property<string>("ParticipantProfileSnapshot");
		b.Entity<CognitiveLoad.Domain.Sessions.Session>().HasOne<Account>().WithMany().HasForeignKey("AccountId")
			.OnDelete(DeleteBehavior.Restrict);
	}

	#endregion


	#region Приватні методи

	private static bool WhereConfigure(Microsoft.EntityFrameworkCore.Metadata.IMutableEntityType x)
	{
		return x.ClrType.Namespace == "Microsoft.AspNetCore.Identity";
	}

	#endregion
}
