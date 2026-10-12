using CognitiveLoad.Contracts;
using static CognitiveLoad.Api.Mapping.AccountMapping;
using CognitiveLoad.Application.Accounts;
using System.Security.Claims;
using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.Api.Endpoints;

public static class InvitationEndpoints
{
    public static void MapInvitationEndpoints(this WebApplication app)
    {
        var admin = app.MapGroup("/api/admin/participants").RequireAuthorization("Administrator").RequireRateLimiting("accounts");
        admin.MapGet("/", async (ClaimsPrincipal p, string? search, IInvitationService service) => (await service.ListAsync(p, search)).ToHttpResult());
        admin.MapGet("/all", async (ClaimsPrincipal p, IInvitationService service) => (await service.AllAsync(p)).ToHttpResult());
        admin.MapGet("/{id:guid}/profile", async (Guid id, ClaimsPrincipal p, IInvitationService service) => (await service.ByIdProfileAsync(id, p)).ToHttpResult());
        admin.MapPost("/{id:guid}/remove", async (Guid id, ClaimsPrincipal p, IInvitationService service) => (await service.ByIdRemoveAsync(id, p)).ToHttpResult());
        admin.MapPost("/add", async (AccountRequest i, ClaimsPrincipal p, IInvitationService service) => (await service.AddAsync(ToApplication(i), p)).ToHttpResult());
        admin.MapPost("/invite", async (AccountRequest i, ClaimsPrincipal p, IInvitationService service) => (await service.InviteAsync(ToApplication(i), p)).ToHttpResult());
        admin.MapPost("/{id:guid}/resend", async (Guid id, ClaimsPrincipal p, IInvitationService service) => (await service.ByIdResendAsync(id, p)).ToHttpResult());
        admin.MapPost("/{id:guid}/cancel", async (Guid id, ClaimsPrincipal p, IInvitationService service) => (await service.ByIdCancelAsync(id, p)).ToHttpResult());
        var g = app.MapGroup("/api/invitations").RequireRateLimiting("accounts");
        g.MapGet("/{id:guid}", async (Guid id, string token, IInvitationService service) => (await service.ByIdAsync(id, token)).ToHttpResult());
        g.MapPost("/{id:guid}/accept", async (Guid id, AccountRequest input, ClaimsPrincipal p, IInvitationService service) => (await service.ByIdAcceptAsync(id, ToApplication(input), p)).ToHttpResult());
    }
}
