using System.Security.Claims;
using CognitiveLoad.Application.Accounts;
using CognitiveLoad.Contracts;
using static CognitiveLoad.Api.Mapping.AccountMapping;

namespace CognitiveLoad.Api.Endpoints;

public static class ParticipantGroupEndpoints
{
	public static void MapParticipantGroupEndpoints(this WebApplication app)
	{
		var groups = app.MapGroup("/api/admin/participant-groups").RequireAuthorization("Administrator");
		groups.MapGet("/", async (ClaimsPrincipal user, IParticipantGroupService service) =>
			(await service.ListAsync(user)).ToHttpResult());
		groups.MapPost("/", async (ParticipantGroupRequest input, ClaimsPrincipal user, IParticipantGroupService service) =>
			(await service.SaveAsync(null, new(input.Name, input.Description, input.ParticipantIds), user)).ToHttpResult());
		groups.MapPost("/{id:guid}", async (Guid id, ParticipantGroupRequest input, ClaimsPrincipal user, IParticipantGroupService service) =>
			(await service.SaveAsync(id, new(input.Name, input.Description, input.ParticipantIds), user)).ToHttpResult());
		groups.MapPost("/{id:guid}/remove", async (Guid id, ClaimsPrincipal user, IParticipantGroupService service) =>
			(await service.RemoveAsync(id, user)).ToHttpResult());
		var experiments = app.MapGroup("/api/admin/experiments/{experimentId:guid}/groups").RequireAuthorization("Administrator");
		experiments.MapGet("/", async (Guid experimentId, ClaimsPrincipal user, IParticipantGroupService service) =>
			(await service.ExperimentAsync(experimentId, user)).ToHttpResult());
		experiments.MapPost("/", async (Guid experimentId, ExperimentGroupsRequest input, ClaimsPrincipal user, IParticipantGroupService service) =>
			(await service.AssignAsync(experimentId, input.GroupIds, user)).ToHttpResult());
	}
}
