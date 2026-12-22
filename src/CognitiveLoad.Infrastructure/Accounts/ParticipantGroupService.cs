using System.Security.Claims;
using CognitiveLoad.Application.Accounts;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Accounts;

public class ParticipantGroupService(CognitiveLoadDbContext db) : IParticipantGroupService
{

	#region Публічні методи

	/// <summary>
	/// Повертає дані групи учасників.
	/// </summary>
	public async Task<OperationResult> ListAsync(ClaimsPrincipal user)
	{
		var owner = Owner(user);
		var groups = await db.Set<ParticipantGroup>().AsNoTracking().Where(x => x.AdministratorId == owner)
			.OrderBy(x => x.Name).ToArrayAsync();
		var idsSource = groups;
		System.ArgumentNullException.ThrowIfNull(idsSource, "source");
		var idsItems = new List<Guid>();
		foreach (var item in idsSource)
		{
			var selectedItem = item.Id;
			idsItems.Add(selectedItem);
		}

		var ids = idsItems.ToArray();
		var members = await db.Set<ParticipantGroupMember>().AsNoTracking().Where(x => ids.Contains(x.GroupId))
			.ToArrayAsync();
		return OperationResult.Ok(groups.Select(x => new { x.Id, x.Name, x.Description,
			participantIds = members.Where(m => m.GroupId == x.Id).Select(m => m.ParticipantId).ToArray() }));
	}

	/// <summary>
	/// Зберігає зміни групи учасників.
	/// </summary>
	public async Task<OperationResult> SaveAsync(Guid? id, ParticipantGroupCommand command, ClaimsPrincipal user)
	{
		var owner = Owner(user);
		var name = (command.Name ?? "").Trim();
		var description = command.Description?.Trim();
		if (name.Length is < 1 or > 120 || description?.Length > 1000 || command.ParticipantIds is null)
		{
			return OperationResult.BadRequest(new { message = "Вкажіть назву групи до 120 символів та опис до 1000 символів." });
		}

		var participants = command.ParticipantIds.Distinct().ToArray();
		if (participants.Length > 1000 || await db.Set<AdministratorParticipant>()
			.CountAsync(x => x.AdministratorId == owner && participants.Contains(x.ParticipantId)
			&& db.Users.Any(u => u.Id == x.ParticipantId && !u.IsDeleted)) != participants.Length)
		{
			return OperationResult.BadRequest(new { message = "До групи можна додавати лише учасників із вашого списку." });
		}

		var group = id is null ? new ParticipantGroup
		{
			AdministratorId = owner
		}

		: await db.Set<ParticipantGroup>().SingleOrDefaultAsync(x => x.Id == id && x.AdministratorId == owner);
		if (group is null)
		{
			return OperationResult.NotFound();
		}

		var normalized = name.ToUpperInvariant();
		if (await db.Set<ParticipantGroup>().AnyAsync(x => x.AdministratorId == owner
			&& x.NormalizedName == normalized && x.Id != group.Id))
		{
			return OperationResult.BadRequest(new { message = "Група з такою назвою вже існує." });
		}

		group.Name = name;
		group.NormalizedName = normalized;
		group.Description = description;
		if (id is null)
		{
			db.Add(group);
		}

		var existing = await db.Set<ParticipantGroupMember>().Where(x => x.GroupId == group.Id).ToArrayAsync();
		db.RemoveRange(existing.Where(x => !participants.Contains(x.ParticipantId)));
		db.AddRange(participants.Where(x => !existing.Any(m => m.ParticipantId == x))
			.Select(x => new ParticipantGroupMember { GroupId = group.Id, ParticipantId = x }));
		await db.SaveChangesAsync();
		return OperationResult.Ok(new { group.Id, message = "Групу збережено." });
	}

	/// <summary>
	/// Видаляє запис групи учасників.
	/// </summary>
	public async Task<OperationResult> RemoveAsync(Guid id, ClaimsPrincipal user)
	{
		var owner = Owner(user);
		var group = await db.Set<ParticipantGroup>().SingleOrDefaultAsync(x => x.Id == id
			&& x.AdministratorId == owner);
		if (group is null)
		{
			return OperationResult.NotFound();
		}

		db.RemoveRange(await db.Set<ParticipantGroupMember>().Where(x => x.GroupId == id).ToArrayAsync());
		db.RemoveRange(await db.Set<ExperimentGroupAssignment>().Where(x => x.GroupId == id).ToArrayAsync());
		db.Remove(group);
		await db.SaveChangesAsync();
		return OperationResult.Ok(new { message = "Групу видалено. Акаунти учасників і результати збережені." });
	}

	/// <summary>
	/// Обробляє операцію «ExperimentAsync» для групи учасників.
	/// </summary>
	public async Task<OperationResult> ExperimentAsync(Guid experimentId, ClaimsPrincipal user)
	{
		if (!await Owns(experimentId, Owner(user)))
		{
			return OperationResult.NotFound();
		}

		return OperationResult.Ok(new { groupIds = await db.Set<ExperimentGroupAssignment>()
			.Where(x => x.ExperimentId == experimentId).Select(x => x.GroupId).ToArrayAsync() });
	}

	/// <summary>
	/// Визначає призначення та порядок групи учасників.
	/// </summary>
	public async Task<OperationResult> AssignAsync(Guid experimentId, IReadOnlyList<Guid> groupIds,
		ClaimsPrincipal user)
	{
		var owner = Owner(user);
		if (!await Owns(experimentId, owner))
		{
			return OperationResult.NotFound();
		}

		if (groupIds is null || groupIds.Count > 1000)
		{
			return OperationResult.BadRequest();
		}

		var ids = groupIds.Distinct().ToArray();
		if (await db.Set<ParticipantGroup>().CountAsync(x => ids.Contains(x.Id)
			&& x.AdministratorId == owner) != ids.Length)
		{
			return OperationResult.BadRequest(new { message = "Оберіть групи зі свого списку." });
		}

		var existing = await db.Set<ExperimentGroupAssignment>().Where(x => x.ExperimentId == experimentId)
			.ToArrayAsync();
		db.RemoveRange(existing.Where(x => !ids.Contains(x.GroupId)));
		db.AddRange(ids.Where(x => !existing.Any(a => a.GroupId == x))
			.Select(x => new ExperimentGroupAssignment { ExperimentId = experimentId, GroupId = x }));
		if (ids.Length > 0 && await db.Set<ExperimentAudience>().FindAsync(experimentId)is null)
		{
			db.Add(new ExperimentAudience { ExperimentId = experimentId });
		}

		await db.SaveChangesAsync();
		return OperationResult.Ok(new { message = "Групи призначено. Учасники бачать експеримент у своєму кабінеті." });
	}

	#endregion


	#region Приватні методи

	private static Guid Owner(ClaimsPrincipal user)
	{
		return Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
	}

	private Task<bool> Owns(Guid experiment, Guid owner)
	{
		return db.Experiments.AnyAsync(x => x.Id == experiment && EF.Property<Guid?>(x, "OwnerAccountId") == owner);
	}

	#endregion
}
