using CognitiveLoad.Contracts;
using static CognitiveLoad.Api.Mapping.AccountMapping;
using CognitiveLoad.Application.Accounts;
using System.Security.Claims;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;

namespace CognitiveLoad.Api.Endpoints;

public static class ExperimentAudienceEndpoints
{

	#region Публічні методи

	/// <summary>
	/// Реєструє маршрути HTTP-запитів для відповідних операцій застосунку.
	/// </summary>
	public static void MapExperimentAudienceEndpoints(this WebApplication app)
	{
		var g = app.MapGroup("/api/admin/experiments/{experimentId:guid}").RequireAuthorization("Administrator");
		g.MapGet("/audience", AudienceAsync);
		g.MapPost("/audience", Audience2Async);
		g.MapGet("/participants", ParticipantsAsync);
	}

	#endregion


	#region Приватні методи

	private static async Task<IResult> AudienceAsync(Guid experimentId, IExperimentAudienceService service)
	{
		var result = await service.AudienceAsync(experimentId);
		return result.ToHttpResult();
	}

	private static async Task<IResult> Audience2Async(Guid experimentId, AudienceRequest input,
		IExperimentAudienceService service)
	{
		var result1 = await service.AudienceAsync(experimentId, ToApplication(input));
		return result1.ToHttpResult();
	}

	private static async Task<IResult> ParticipantsAsync(Guid experimentId, IExperimentAudienceService service)
	{
		var result2 = await service.ParticipantsAsync(experimentId);
		return result2.ToHttpResult();
	}

	#endregion
}
