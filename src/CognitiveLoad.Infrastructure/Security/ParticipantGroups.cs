using CognitiveLoad.Infrastructure.Persistence;

namespace CognitiveLoad.Infrastructure.Security;

public class ParticipantGroup
{
	public Guid Id { get; set; } = Guid.NewGuid();
	public Guid AdministratorId { get; set; }
	public string Name { get; set; } = "";
	public string NormalizedName { get; set; } = "";
	public string? Description { get; set; }
	public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class ParticipantGroupMember
{
	public Guid GroupId { get; set; }
	public Guid ParticipantId { get; set; }
}

public class ExperimentGroupAssignment
{
	public Guid ExperimentId { get; set; }
	public Guid GroupId { get; set; }
	public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public static class ParticipantGroupAccess
{

	#region Публічні методи

	/// <summary>
	/// Повертає експерименти, доступні користувачу.
	/// </summary>
	public static IQueryable<Guid> ExperimentsFor(CognitiveLoadDbContext db, Guid participant)
	{
		return db.Set<ParticipantGroupMember>().Where(x => x.ParticipantId == participant)
			.Join(db.Set<ExperimentGroupAssignment>(), m => m.GroupId, a => a.GroupId, (m,
			a) => a.ExperimentId);
	}

	#endregion
}
