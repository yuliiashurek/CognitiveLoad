using CognitiveLoad.Application.Sessions;
using CognitiveLoad.Domain.Sessions;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Persistence.Repositories;

internal sealed class SessionRepository(CognitiveLoadDbContext dbContext,
	Microsoft.AspNetCore.Http.IHttpContextAccessor context) : ISessionRepository
{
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
				dbContext.Entry(session).Property<string>("ParticipantProfileSnapshot").CurrentValue = System.Text.Json.JsonSerializer.Serialize(
					profile);
			}
		}
	}

	public Task<Session?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
		dbContext.Sessions
			.AsSplitQuery()
			.Include(item => item.Participant)
			.Include(item => item.InterfaceExecutions)
			.ThenInclude(item => item.TaskExecutions)
			.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
}
