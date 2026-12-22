using CognitiveLoad.Application.Accounts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using System.Security.Claims;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Security;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Accounts;

public class ExperimentAudienceService(CognitiveLoadDbContext databaseDependency) : IExperimentAudienceService
{
	public record AudienceInput(bool IsPublic, ExperimentAudience? Filters);

	#region Публічні методи

	/// <summary>
	/// Повертає налаштування аудиторії експерименту.
	/// </summary>
	public async Task<OperationResult> AudienceAsync(Guid experimentId)
	{
		var db = databaseDependency;
		var experiment = await db.Experiments.FindAsync(experimentId);
		if (experiment is null)
		{
			return OperationResult.NotFound();
		}

		return OperationResult.Ok(new { experiment.Title, experiment.IsPublic,
			filters = await db.Set<ExperimentAudience>().FindAsync(experimentId) });
	}

	/// <summary>
	/// Повертає налаштування аудиторії експерименту.
	/// </summary>
	public async Task<OperationResult> AudienceAsync(Guid experimentId, AudienceCommand command)
	{
		var input = new AudienceInput(command.IsPublic,
			command.Filters is null ? null : new ExperimentAudience { ExperimentId = command.Filters.ExperimentId,
				MinimumAge = command.Filters.MinimumAge, MaximumAge = command.Filters.MaximumAge,
				Gender = command.Filters.Gender, Activity = command.Filters.Activity,
				ComputerExperience = command.Filters.ComputerExperience, WebFrequency = command.Filters.WebFrequency });
		var db = databaseDependency;
		var experiment = await db.Experiments.FindAsync(experimentId);
		if (experiment is null)
		{
			return OperationResult.NotFound();
		}

		var f = input.Filters ?? new ExperimentAudience();
		if (f.MinimumAge is < 18 or > 120 || f.MaximumAge is < 18 or > 120 || f.MinimumAge > f.MaximumAge)
		{
			return OperationResult.BadRequest(new { message = "Вкажіть коректний діапазон віку від 18 до 120 років." });
		}

		if (MatchesAudienceCondition(f))
		{
			return OperationResult.BadRequest(new { message = "Оберіть коректні характеристики учасника." });
		}

		experiment.SetAudienceVisibility(input.IsPublic);
		var audience = await db.Set<ExperimentAudience>().FindAsync(experimentId);
		if (audience is null)
		{
			audience = new ExperimentAudience
			{
				ExperimentId = experimentId
			};
			db.Add(audience);
		}

		audience.MinimumAge = f.MinimumAge;
		audience.MaximumAge = f.MaximumAge;
		audience.Gender = f.Gender;
		audience.Activity = f.Activity;
		audience.ComputerExperience = f.ComputerExperience;
		audience.WebFrequency = f.WebFrequency;
		await db.SaveChangesAsync();
		return OperationResult.Ok(new { message = "Налаштування доступу збережено." });
	}

	/// <summary>
	/// Повертає список учасників.
	/// </summary>
	public async Task<OperationResult> ParticipantsAsync(Guid experimentId)
	{
		var db = databaseDependency;
		var assignments = await (
			from a in db.Set<ExperimentAssignment>()join u in db.Users on a.ParticipantId equals u.Id
			where a.ExperimentId == experimentId && !u.IsDeleted
			select new
			{
				u.Id,
				u.Email,
				u.DisplayName,
				a.CreatedAt
			}

		).ToArrayAsync();
		var groupedIds = db.Set<ExperimentGroupAssignment>().Where(x => x.ExperimentId == experimentId)
			.Join(db.Set<ParticipantGroupMember>(), a => a.GroupId, m => m.GroupId, (a,
			m) => m.ParticipantId);
		var directlyAssignedSource = assignments;
		System.ArgumentNullException.ThrowIfNull(directlyAssignedSource, "source");
		var directlyAssignedItems = new List<Guid>();
		foreach (var item in directlyAssignedSource)
		{
			var selectedItem = item.Id;
			directlyAssignedItems.Add(selectedItem);
		}

		var directlyAssigned = directlyAssignedItems.ToArray();
		var groupParticipants = await db.Users.Where(u => groupedIds.Contains(u.Id)
			&& !directlyAssigned.Contains(u.Id) && !u.IsDeleted).Select(u => new { u.Id, u.Email, u.DisplayName,
			u.CreatedAt }).ToArrayAsync();
		assignments = assignments.Concat(groupParticipants).ToArray();
		var sessions = await (
			from s in db.Sessions
			join l in db.ExperimentAccessLinks on s.ExperimentAccessLinkId equals l.Id
			where l.ExperimentId == experimentId && !s.IsVerification
			select new
			{
				accountId = EF.Property<Guid?>(s, "AccountId"),
				s.Status,
				s.FinishedAt
			}

		).ToArrayAsync();
		var knownSource = assignments;
		System.ArgumentNullException.ThrowIfNull(knownSource, "source");
		var knownItems = new List<Guid>();
		foreach (var item2 in knownSource)
		{
			var selectedItem2 = item2.Id;
			knownItems.Add(selectedItem2);
		}

		var known = knownItems.ToArray();
		var observed = sessions.Where(x => x.accountId.HasValue).Select(x => x.accountId!.Value).Distinct().ToArray();
		var otherParticipants = await db.Users.Where(u => observed.Contains(u.Id) && !known.Contains(u.Id)
			&& !u.IsDeleted).Select(u => new { u.Id, u.Email, u.DisplayName, u.CreatedAt }).ToArrayAsync();
		assignments = assignments.Concat(otherParticipants).ToArray();
		var invitations = await db.Set<Invitation>().Where(x => x.ExperimentId == experimentId)
			.OrderByDescending(x => x.CreatedAt).ToArrayAsync();
		var pendingSource = invitations;
		System.ArgumentNullException.ThrowIfNull(pendingSource, "source");
		var pendingItems = new List<Invitation>();
		foreach (var item3 in pendingSource)
		{
			if (!(item3.Status == "Pending"))
			{
				continue;
			}

			pendingItems.Add(item3);
		}

		var pending = pendingItems.ToArray();
		var rows = assignments.Select(a => new { email = a.Email!, name = a.DisplayName,
			status = sessions.Any(s => s.accountId == a.Id
			&& s.Status == SessionStatus.Completed) ? "Пройдено" : sessions.Any(s => s.accountId == a.Id) ? "Розпочато" : "Призначено",
			sentAt = invitations.FirstOrDefault(i => i.Email.Equals(a.Email,
			StringComparison.OrdinalIgnoreCase))?.SentAt ?? (DateTimeOffset? )a.CreatedAt,
				completedAt = sessions.Where(s => s.accountId == a.Id && s.Status == SessionStatus.Completed)
				.Max(s => s.FinishedAt), delivery = invitations.FirstOrDefault(i => i.Email.Equals(a.Email,
			StringComparison.OrdinalIgnoreCase))?.DeliveryStatus ?? "NotApplicable" }).ToList();
		rows.AddRange(pending.Where(i => !assignments.Any(a => a.Email!.Equals(i.Email,
			StringComparison.OrdinalIgnoreCase))).GroupBy(GetEmail).Select(SelectParticipants)
				.Select(i => new { email = i.Email, name = "",
				status = i.ExpiresAt <= DateTimeOffset.UtcNow ? "Запрошення прострочено" : "Очікує реєстрації / прийняття",
				sentAt = i.SentAt, completedAt = (DateTimeOffset? )null, delivery = i.DeliveryStatus }));
		return OperationResult.Ok(rows.OrderByDescending(x => x.sentAt));
	}

	#endregion


	#region Приватні методи

	private bool MatchesAudienceCondition(ExperimentAudience f)
	{
		return f.Activity is not null && !AccountActivities.Values.ContainsKey(f.Activity)
			|| f.Gender is not (null or "female" or "male" or "other" or "undisclosed")
			|| f.ComputerExperience is not (null or "beginner" or "intermediate" or "advanced")
			|| f.WebFrequency is not (null or "rarely" or "weekly" or "daily");
	}

	private string GetEmail(Invitation x)
	{
		return x.Email;
	}

	private Invitation SelectParticipants(IGrouping<string, Invitation> g)
	{
		return g.First();
	}

	#endregion
}
