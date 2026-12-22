using CognitiveLoad.Contracts;
using static CognitiveLoad.Api.Mapping.AccountMapping;
using CognitiveLoad.Application.Accounts;
using System.Security.Claims;
using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;

namespace CognitiveLoad.Api.Endpoints;

public static class ParticipantAccountEndpoints
{

	#region Публічні методи

	/// <summary>
	/// Реєструє маршрути HTTP-запитів для відповідних операцій застосунку.
	/// </summary>
	public static void MapParticipantAccountEndpoints(this WebApplication app)
	{
		var group = app.MapGroup("/api/account").RequireAuthorization().RequireRateLimiting("accounts");
		group.MapGet("/invitations", InvitationsAsync);
		group.MapPost("/invitations/{id:guid}/accept", InvitationsByIdAcceptAsync).RequireAuthorization("Participant");
		group.MapPost("/invitations/{id:guid}/decline", InvitationsByIdDeclineAsync);
		group.MapGet("/experiments", ExperimentsAsync).RequireAuthorization("Participant");
		group.MapPost("/experiments/{id:guid}/enter", ExperimentsByIdEnterAsync).RequireAuthorization("Participant");
	}

	#endregion


	#region Приватні методи

	private static async Task<IResult> InvitationsAsync(ClaimsPrincipal user, IParticipantAccountService service)
	{
		var result = await service.InvitationsAsync(user);
		return result.ToHttpResult();
	}

	private static async Task<IResult> InvitationsByIdAcceptAsync(Guid id, ClaimsPrincipal user,
		IParticipantAccountService service)
	{
		var result1 = await service.InvitationsByIdAcceptAsync(id, user);
		return result1.ToHttpResult();
	}

	private static async Task<IResult> InvitationsByIdDeclineAsync(Guid id, ClaimsPrincipal user,
		IParticipantAccountService service)
	{
		var result2 = await service.InvitationsByIdDeclineAsync(id, user);
		return result2.ToHttpResult();
	}

	private static async Task<IResult> ExperimentsAsync(ClaimsPrincipal user, IParticipantAccountService service)
	{
		var result3 = await service.ExperimentsAsync(user);
		return result3.ToHttpResult();
	}

	private static async Task<IResult> ExperimentsByIdEnterAsync(Guid id, ClaimsPrincipal user,
		IParticipantAccountService service)
	{
		var result4 = await service.ExperimentsByIdEnterAsync(id, user);
		return result4.ToHttpResult();
	}

	#endregion
}
