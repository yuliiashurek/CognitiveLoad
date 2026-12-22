using System.Security.Claims;
using CognitiveLoad.Application.Accounts;
using CognitiveLoad.Contracts;
using static CognitiveLoad.Api.Mapping.AccountMapping;

namespace CognitiveLoad.Api.Endpoints;

public static class ParticipantGroupEndpoints
{

	#region Публічні методи

	/// <summary>
	/// Реєструє маршрути HTTP-запитів для відповідних операцій застосунку.
	/// </summary>
	public static void MapParticipantGroupEndpoints(this WebApplication app)
	{
		var groups = app.MapGroup("/api/admin/participant-groups").RequireAuthorization("Administrator");
		groups.MapGet("/", ListAsync);
		groups.MapPost("/", SaveAsync);
		groups.MapPost("/{id:guid}", Save2Async);
		groups.MapPost("/{id:guid}/remove", RemoveAsync);
		var experiments = app.MapGroup("/api/admin/experiments/{experimentId:guid}/groups")
			.RequireAuthorization("Administrator");
		experiments.MapGet("/", ExperimentAsync);
		experiments.MapPost("/", AssignAsync);
	}

	#endregion


	#region Приватні методи

	private static async Task<IResult> ListAsync(ClaimsPrincipal user, IParticipantGroupService service)
	{
		var result = await service.ListAsync(user);
		return result.ToHttpResult();
	}

	private static async Task<IResult> SaveAsync(ParticipantGroupRequest input, ClaimsPrincipal user,
		IParticipantGroupService service)
	{
		var result1 = await service.SaveAsync(null, new(input.Name, input.Description, input.ParticipantIds), user);
		return result1.ToHttpResult();
	}

	private static async Task<IResult> Save2Async(Guid id, ParticipantGroupRequest input, ClaimsPrincipal user,
		IParticipantGroupService service)
	{
		var result2 = await service.SaveAsync(id, new(input.Name, input.Description, input.ParticipantIds), user);
		return result2.ToHttpResult();
	}

	private static async Task<IResult> RemoveAsync(Guid id, ClaimsPrincipal user, IParticipantGroupService service)
	{
		var result3 = await service.RemoveAsync(id, user);
		return result3.ToHttpResult();
	}

	private static async Task<IResult> ExperimentAsync(Guid experimentId, ClaimsPrincipal user,
		IParticipantGroupService service)
	{
		var result4 = await service.ExperimentAsync(experimentId, user);
		return result4.ToHttpResult();
	}

	private static async Task<IResult> AssignAsync(Guid experimentId, ExperimentGroupsRequest input,
		ClaimsPrincipal user, IParticipantGroupService service)
	{
		var result5 = await service.AssignAsync(experimentId, input.GroupIds, user);
		return result5.ToHttpResult();
	}

	#endregion
}
