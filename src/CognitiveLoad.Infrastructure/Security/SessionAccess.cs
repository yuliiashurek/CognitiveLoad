using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Application.Telemetry;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Domain.Telemetry;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Security;

internal sealed class SessionAccess(CognitiveLoadDbContext db, IAccessTokenService tokens,
	TimeProvider clock) : ISessionAccess
{

	#region Публічні методи

	/// <summary>
	/// Обробляє операцію «Issue» для проходження.
	/// </summary>
	public (string RawToken, DateTimeOffset ExpiresAt) Issue(Guid sessionId)
	{
		var raw = tokens.Generate();
		var now = clock.GetUtcNow();
		db.Add(new SessionAccessCredential { SessionId = sessionId, TokenHash = tokens.Hash(raw), CreatedAt = now,
			ExpiresAt = now.AddHours(8) });
		return (raw, now.AddHours(8));
	}

	/// <summary>
	/// Виконує операцію після перевірки прав доступу.
	/// </summary>
	public async Task<object?> ExecuteAuthorizedAsync(Guid sessionId, string rawToken, Func<Task<object?>> action,
		CancellationToken ct)
	{
		if (string.IsNullOrWhiteSpace(rawToken) || rawToken.Length > 128)
		{
			throw new TelemetryRequestException(401, "Session credential required.");
		}

		var hash = tokens.Hash(rawToken);
		var grant = await db.Set<SessionAccessCredential>().SingleOrDefaultAsync(x => x.TokenHash == hash, ct);
		if (grant is null || grant.RevokedAt.HasValue || grant.ExpiresAt <= clock.GetUtcNow())
		{
			throw new TelemetryRequestException(401, "Session credential invalid or expired.");
		}

		if (grant.SessionId != sessionId)
		{
			throw new TelemetryRequestException(403, "Credential does not belong to this Session.");
		}

		await using var transaction = await db.Database.BeginTransactionAsync(ct);
		var session = await db.Sessions.FromSqlInterpolated($"SELECT * FROM sessions WHERE id = {sessionId} FOR UPDATE")
			.SingleAsync(ct);
		var result = await action();
		var terminalExecutionIds = await db.SessionInterfaceExecutions.Where(x => x.SessionId == sessionId
			&& x.Status == InterfaceExecutionStatus.Completed).Select(x => x.Id).ToListAsync(ct);
		if (await db.Set<TelemetryStream>()
			.AnyAsync(x => terminalExecutionIds.Contains(x.SessionInterfaceExecutionId)
			&& x.Status != TelemetryStreamStatus.Sealed && x.Status != TelemetryStreamStatus.Revoked,
			ct))
		{
			throw new TelemetryRequestException(409, "Stop, flush and seal producers before completing the interface.");
		}

		if (session.Status != SessionStatus.InProgress)
		{
			var streams = await db.Set<TelemetryStream>().Where(x => x.SessionId == sessionId).ToListAsync(ct);
			foreach (var stream in streams)
			{
				stream.Revoke(clock.GetUtcNow());
			}

			await db.SaveChangesAsync(ct);
		}

		await transaction.CommitAsync(ct);
		return result;
	}

	#endregion
}
