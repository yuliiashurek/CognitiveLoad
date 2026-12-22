using CognitiveLoad.Application.Sessions;
using CognitiveLoad.Domain.Sessions;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Persistence.Repositories;

internal class SessionRepository(CognitiveLoadDbContext dbContext,
	Microsoft.AspNetCore.Http.IHttpContextAccessor context) : ISessionRepository
{

	#region Публічні методи

	/// <summary>
	/// Додає запис проходження.
	/// </summary>
	public void Add(Session session)
	{
		dbContext.Sessions.Add(session);
		dbContext.Entry(session).Property<bool>("TrainingEligible").CurrentValue = !session.IsVerification
			&& context.HttpContext?.User.IsInRole("Participant") == true;
		if (Guid.TryParse(context.HttpContext?.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value,
			out var id))
		{
			var profile = dbContext.Set<CognitiveLoad.Infrastructure.Security.ParticipantProfile>().Find(id);
			dbContext.Entry(session).Property<Guid?>("AccountId").CurrentValue = id;
			if (profile is not null)
			{
				dbContext.Entry(session).Property<string>("ParticipantProfileSnapshot")
					.CurrentValue = System.Text.Json.JsonSerializer.Serialize(profile);
			}
		}
	}

	/// <summary>
	/// Повертає дані проходження.
	/// </summary>
	public Task<Session?> GetAsync(Guid id, CancellationToken cancellationToken = default)
	{
		return dbContext.Sessions.AsSplitQuery().Include(item => item.Participant)
			.Include(item => item.InterfaceExecutions).ThenInclude(item => item.TaskExecutions)
			.SingleOrDefaultAsync(item => item.Id == id,
			cancellationToken);
	}

	#endregion
}
