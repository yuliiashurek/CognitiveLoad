using CognitiveLoad.Application.Accounts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using System.Security.Claims;
using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Accounts;

public class ParticipantAccountService(CognitiveLoadDbContext databaseDependency, IAccessTokenService tokensDependency,
	IReferenceSetupService referencesDependency) : IParticipantAccountService
{

	#region Публічні методи

	/// <summary>
	/// Повертає запрошення поточного користувача.
	/// </summary>
	public async Task<OperationResult> InvitationsAsync(ClaimsPrincipal user)
	{
		var db = databaseDependency;
		var account = (await db.Users.FindAsync(Id(user)))!;
		var invitations = await (
			from invitation in db.Set<Invitation>()join sender in db.Users on invitation.AdministratorId equals sender.Id
			where invitation.Email == account.NormalizedEmail && invitation.Status == "Pending"
				&& invitation.ExpiresAt > DateTimeOffset.UtcNow && !sender.IsDeleted
			orderby invitation.CreatedAt descending
			select new
			{
				invitation.Id,
				invitation.Email,
				invitation.ExpiresAt,
				invitedBy = sender.DisplayName,
				experiment = db.Experiments.Where(x => x.Id == invitation.ExperimentId).Select(x => x.Title)
					.FirstOrDefault()
			}

		).ToArrayAsync();
		return OperationResult.Ok(invitations);
	}

	/// <summary>
	/// Приймає запрошення до участі.
	/// </summary>
	public async Task<OperationResult> InvitationsByIdAcceptAsync(Guid id, ClaimsPrincipal user)
	{
		var db = databaseDependency;
		for (var attempt = 0;; attempt++)
		{
			try
			{
				var account = (await db.Users.FindAsync(Id(user)))!;
				if (await db.Set<ParticipantProfile>().FindAsync(account.Id)is null)
				{
					return OperationResult.BadRequest(new { message = "Спочатку заповніть профіль учасника." });
				}

				await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
				var invitation = await db.Set<Invitation>().SingleOrDefaultAsync(x => x.Id == id
					&& x.Email == account.NormalizedEmail);
				if (invitation is null)
				{
					return OperationResult.NotFound();
				}

				if (invitation.Status == "Accepted" && invitation.RecipientId == account.Id)
				{
					return OperationResult.Ok(new { message = "Запрошення вже прийнято." });
				}

				if (invitation.Status != "Pending" || invitation.ExpiresAt <= DateTimeOffset.UtcNow)
				{
					return AccountService.InvalidLink();
				}

				if (invitation.ExperimentId is Guid experimentId
					&& !await db.Experiments.AnyAsync(x => x.Id == experimentId
					&& x.Status == ExperimentStatus.Published && EF.Property<Guid?>(x,
					"OwnerAccountId") == invitation.AdministratorId))
				{
					return OperationResult.BadRequest(new { message = "Експеримент більше не доступний." });
				}

				if (!await db.Set<AdministratorParticipant>()
					.AnyAsync(x => x.AdministratorId == invitation.AdministratorId && x.ParticipantId == account.Id))
				{
					db.Add(new AdministratorParticipant { AdministratorId = invitation.AdministratorId,
						ParticipantId = account.Id });
				}

				if (invitation.ExperimentId is Guid assigned && !await db.Set<ExperimentAssignment>()
					.AnyAsync(x => x.ExperimentId == assigned && x.ParticipantId == account.Id))
				{
					db.Add(new ExperimentAssignment { ExperimentId = assigned, ParticipantId = account.Id });
				}

				invitation.Status = "Accepted";
				invitation.AcceptedAt = DateTimeOffset.UtcNow;
				invitation.RecipientId = account.Id;
				await db.SaveChangesAsync();
				await tx.CommitAsync();
				return OperationResult.Ok(new { message = "Запрошення прийнято." });
			}
			catch (Exception e)when (attempt < 2
				&& e.GetBaseException()is Npgsql.PostgresException { SqlState: "40001" })
			{
				databaseDependency.ChangeTracker.Clear();
			}
		}
	}

	/// <summary>
	/// Відхиляє запрошення до участі.
	/// </summary>
	public async Task<OperationResult> InvitationsByIdDeclineAsync(Guid id, ClaimsPrincipal user)
	{
		var db = databaseDependency;
		var account = (await db.Users.FindAsync(Id(user)))!;
		var invitation = await db.Set<Invitation>().SingleOrDefaultAsync(x => x.Id == id
			&& x.Email == account.NormalizedEmail && x.Status == "Pending");
		if (invitation is null)
		{
			return OperationResult.NotFound();
		}

		invitation.Status = "Cancelled";
		invitation.TokenVersion = Guid.NewGuid();
		await db.SaveChangesAsync();
		return OperationResult.Ok(new { message = "Запрошення відхилено." });
	}

	/// <summary>
	/// Повертає доступні користувачу експерименти.
	/// </summary>
	public async Task<OperationResult> ExperimentsAsync(ClaimsPrincipal user)
	{
		var db = databaseDependency;
		var id = Id(user);
		var grouped = ParticipantGroupAccess.ExperimentsFor(db, id);
		var items = await (
			from experiment in db.Experiments
			where (experiment.IsPublic && experiment.Status == ExperimentStatus.Published)
				|| db.Set<ExperimentAssignment>().Any(x => x.ParticipantId == id
				&& x.ExperimentId == experiment.Id)
				|| grouped.Contains(experiment.Id)orderby experiment.CreatedAt descending
			select new
			{
				experiment.Id,
				experiment.Title,
				experiment.Status,
				experiment.IsPublic,
				experiment.AllowRepeatParticipation,
				mine = db.Set<ExperimentAssignment>().Any(x => x.ParticipantId == id
					&& x.ExperimentId == experiment.Id) || grouped.Contains(experiment.Id),
				selfEnrolled = db.Set<ExperimentAssignment>().Any(x => x.ParticipantId == id
					&& x.ExperimentId == experiment.Id && x.IsSelfEnrolled),
				invitedBy = db.Users.Where(x => x.Id == EF.Property<Guid?>(experiment, "OwnerAccountId"))
					.Select(x => x.DisplayName).FirstOrDefault(),
				completed = db.Sessions.Any(s => EF.Property<Guid?>(s, "AccountId") == id && !s.IsVerification
					&& s.Status == SessionStatus.Completed
					&& db.ExperimentAccessLinks.Any(link => link.Id == s.ExperimentAccessLinkId
					&& link.ExperimentId == experiment.Id))
			}

		).ToArrayAsync();
		var profile = await db.Set<ParticipantProfile>().FindAsync(id);
		var audiences = await db.Set<ExperimentAudience>().AsNoTracking().ToDictionaryAsync(x => x.ExperimentId);
		return OperationResult.Ok(items.Where(x => x.mine || (profile is not null && (!audiences.TryGetValue(x.Id,
			out var audience) || audience.Matches(profile)))));
	}

	/// <summary>
	/// Надає доступ до проходження експерименту.
	/// </summary>
	public async Task<OperationResult> ExperimentsByIdEnterAsync(Guid id, ClaimsPrincipal user)
	{
		var db = databaseDependency;
		var tokens = tokensDependency;
		var references = referencesDependency;
		var participant = Id(user);
		var grouped = ParticipantGroupAccess.ExperimentsFor(db, participant);
		var assignedByGroup = await grouped.ContainsAsync(id);
		if (await db.Set<ParticipantProfile>().FindAsync(participant)is null)
		{
			return OperationResult.BadRequest(new { message = "Спочатку заповніть свій профіль." });
		}

		var experiment = await db.Experiments.SingleOrDefaultAsync(x => x.Id == id
			&& x.Status == ExperimentStatus.Published && (x.IsPublic || db.Set<ExperimentAssignment>()
			.Any(a => a.ParticipantId == participant && a.ExperimentId == id) || grouped.Contains(id)));
		if (experiment is null)
		{
			return OperationResult.NotFound();
		}

		if (!assignedByGroup && !await db.Set<ExperimentAssignment>().AnyAsync(x => x.ExperimentId == id
			&& x.ParticipantId == participant))
		{
			var audience = await db.Set<ExperimentAudience>().FindAsync(id);
			if (audience is not null && !audience.Matches((await db.Set<ParticipantProfile>().FindAsync(participant))!))
			{
				return OperationResult.NotFound();
			}
		}

		if (!experiment.AllowRepeatParticipation && await Completed(db, participant, id))
		{
			return OperationResult.BadRequest(new { message = "Ви вже пройшли цей експеримент. Повторне проходження вимкнене." });
		}

		await references.EnsureExperimentReadyAsync(id, default);
		if (!assignedByGroup && !await db.Set<ExperimentAssignment>().AnyAsync(a => a.ParticipantId == participant
			&& a.ExperimentId == id))
		{
			db.Add(new ExperimentAssignment { ExperimentId = id, ParticipantId = participant, IsSelfEnrolled = true });
		}

		var raw = tokens.Generate();
		var link = experiment.IssueAccessLink(tokens.Hash(raw), DateTimeOffset.UtcNow,
			DateTimeOffset.UtcNow.AddHours(2));
		db.Add(link);
		db.Entry(link).Property<Guid?>("AccountId").CurrentValue = participant;
		await db.SaveChangesAsync();
		return OperationResult.Ok(new { accessToken = raw });
	}

	#endregion


	#region Внутрішні методи

	internal static Task<bool> Completed(CognitiveLoadDbContext db, Guid account, Guid experiment)
	{
		return db.Sessions.AnyAsync(s => EF.Property<Guid?>(s, "AccountId") == account && !s.IsVerification
			&& s.Status == SessionStatus.Completed
			&& db.ExperimentAccessLinks.Any(link => link.Id == s.ExperimentAccessLinkId
			&& link.ExperimentId == experiment));
	}

	#endregion


	#region Приватні методи

	static Guid Id(ClaimsPrincipal user)
	{
		return Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
	}

	#endregion
}
