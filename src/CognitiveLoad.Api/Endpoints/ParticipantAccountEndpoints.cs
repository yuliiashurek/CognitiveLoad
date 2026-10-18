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
    public static void MapParticipantAccountEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/account").RequireAuthorization().RequireRateLimiting("accounts");
        group.MapGet("/invitations", async (ClaimsPrincipal user, IParticipantAccountService service) => (await service.InvitationsAsync(user)).ToHttpResult());
        group.MapPost("/invitations/{id:guid}/accept", async (Guid id, ClaimsPrincipal user, IParticipantAccountService service) => (await service.InvitationsByIdAcceptAsync(id, user)).ToHttpResult()).RequireAuthorization("Participant");
        group.MapPost("/invitations/{id:guid}/decline", async (Guid id, ClaimsPrincipal user, IParticipantAccountService service) => (await service.InvitationsByIdDeclineAsync(id, user)).ToHttpResult());
        group.MapGet("/experiments", async (ClaimsPrincipal user, IParticipantAccountService service) => (await service.ExperimentsAsync(user)).ToHttpResult()).RequireAuthorization("Participant");
        group.MapPost("/experiments/{id:guid}/enter", async (Guid id, ClaimsPrincipal user, IParticipantAccountService service) => (await service.ExperimentsByIdEnterAsync(id, user)).ToHttpResult()).RequireAuthorization("Participant");
    }
}
