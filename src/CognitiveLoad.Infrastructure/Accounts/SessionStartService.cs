using System.Security.Claims;
using CognitiveLoad.Application.Accounts;
using CognitiveLoad.Application.Sessions;
using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Accounts;

public class SessionStartService(CognitiveLoadDbContext db, IParticipantSessionService service,
	IAccessTokenService tokens) : ISessionStartService
{

	#region Публічні методи

	/// <summary>
	/// Розпочинає виконання проходження.
	/// </summary>
	public async Task<OperationResult> StartAsync(string raw, StartSessionCommand command, ClaimsPrincipal user,
		CancellationToken cancellationToken)
	{
		var hash = tokens.Hash(raw);
		var link = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleOrDefaultAsync(db.ExperimentAccessLinks.Where(x => x.TokenHash == hash),
			cancellationToken);
		var account = Guid.TryParse(user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value,
			out var accountId) ? (Guid? )accountId : null;
		var bound = link is null ? null : db.Entry(link).Property<Guid?>("AccountId").CurrentValue;
		if (link is { IsVerification: true })
		{
			var owner = await db.Experiments.Where(x => x.Id == link.ExperimentId).Select(x => EF.Property<Guid?>(x,
				"OwnerAccountId")).SingleAsync(cancellationToken);
			if (!user.IsInRole("Administrator") || owner != account)
			{
				return OperationResult.Json(new { message = "Еталон доступний тільки адміністратору цього експерименту." },
					statusCode: 403);
			}
		}

		if (link is { IsVerification: false }
			&& await db.Set<CognitiveLoad.Infrastructure.Security.ExperimentAudience>().FindAsync([link.ExperimentId],
			cancellationToken)is { } audience)
		{
			if (account is null || !user.IsInRole("Participant"))
			{
				return OperationResult.Unauthorized();
			}

			var profile = await db.Set<CognitiveLoad.Infrastructure.Security.ParticipantProfile>()
				.FindAsync([account.Value],
				cancellationToken);
			var experiment = await db.Experiments.FindAsync([link.ExperimentId], cancellationToken);
			if (profile is null || (!await db.Set<CognitiveLoad.Infrastructure.Security.ExperimentAssignment>()
				.AnyAsync(x => x.ExperimentId == link.ExperimentId && x.ParticipantId == account.Value,
				cancellationToken)
					&& !await CognitiveLoad.Infrastructure.Security.ParticipantGroupAccess.ExperimentsFor(db,
				account.Value).ContainsAsync(link.ExperimentId,
				cancellationToken) && !(experiment!.IsPublic && audience.Matches(profile))))
			{
				return OperationResult.Json(new { message = "Це тестування доступне лише запрошеним учасникам або профілям, що відповідають умовам." },
					statusCode: 403);
			}
		}

		if (bound is not null && (bound != account || !user.IsInRole("Participant")))
		{
			return OperationResult.Unauthorized();
		}

		await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
		if (account is Guid participant && user.IsInRole("Participant") && link is { IsVerification: false })
		{
			if (await db.Set<CognitiveLoad.Infrastructure.Security.ParticipantProfile>().FindAsync([participant],
				cancellationToken)is null)
			{
				return OperationResult.BadRequest(new { message = "Спочатку заповніть профіль учасника." });
			}

			var experiment = await db.Experiments.FindAsync([link.ExperimentId], cancellationToken);
			var key = BitConverter.ToInt64(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(participant + ":" + link.ExperimentId)),
				0);
			await Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.ExecuteSqlInterpolatedAsync(db.Database,
				$"SELECT pg_advisory_xact_lock({key})", cancellationToken);
			if (experiment is { AllowRepeatParticipation: false } && await ParticipantAccountService.Completed(db,
				participant, link.ExperimentId))
			{
				return OperationResult.BadRequest(new { message = "Повторне проходження цього експерименту вимкнене." });
			}
		}

		var result = await service.StartAsync(raw, command, cancellationToken);
		await tx.CommitAsync(cancellationToken);
		return new OperationResult(201, result);
	}

	#endregion
}
