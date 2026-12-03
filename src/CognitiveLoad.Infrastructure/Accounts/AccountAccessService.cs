using CognitiveLoad.Application.Accounts;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
namespace CognitiveLoad.Infrastructure.Accounts;

public sealed class AccountAccessService(CognitiveLoadDbContext db) : IAccountAccessService
{
	public Task<bool> HasProfileAsync(Guid accountId, CancellationToken ct) => db.Set<ParticipantProfile>().AnyAsync(
		x => x.AccountId == accountId, ct);
	public async Task<bool> OwnsResourcesAsync(Guid owner, Guid? experimentId, Guid? taskId, Guid? taskExecutionId,
		CancellationToken ct)
	{
		var experiments = new List<Guid?>();
		if (experimentId.HasValue)
		{
			experiments.Add(experimentId);
		}
		if (taskId.HasValue)
		{
			experiments.Add(await db.ExperimentTasks.Where(x => x.Id == taskId).Join(db.ExperimentInterfaces,
				x => x.ExperimentInterfaceId, x => x.Id, (task, i) => (Guid?)i.ExperimentId).SingleOrDefaultAsync(ct));
		}
		if (taskExecutionId.HasValue)
		{
			experiments.Add(await db.SessionTaskExecutions.Where(x => x.Id == taskExecutionId).Join(db.ExperimentTasks,
				x => x.ExperimentTaskId, x => x.Id, (x, task) => task).Join(db.ExperimentInterfaces,
					x => x.ExperimentInterfaceId, x => x.Id, (task, i) => (Guid?)i.ExperimentId).SingleOrDefaultAsync(
						ct));
		}
		foreach (var id in experiments)
			if (id is null || !await db.Experiments.AnyAsync(
				x => x.Id == id && EF.Property<Guid?>(x, "OwnerAccountId") == owner, ct))
			{
				return false;
			}
		return true;
	}
}
