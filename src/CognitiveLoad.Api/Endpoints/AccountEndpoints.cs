using CognitiveLoad.Contracts;
using static CognitiveLoad.Api.Mapping.AccountMapping;
using CognitiveLoad.Application.Accounts;
using System.Security.Claims;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Antiforgery;

namespace CognitiveLoad.Api.Endpoints;

public static class AccountEndpoints
{

    public static void MapAccountEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/account").RequireRateLimiting("accounts");
        g.MapGet("/csrf", (HttpContext c, IAntiforgery a) => Results.Ok(new { token = a.GetAndStoreTokens(c).RequestToken }));
        g.MapGet("/activities", (IAccountService service) => service.Activities);
        g.MapGet("/link", async (Guid id, string token, string screen, IAccountService service) => (await service.LinkAsync(id, token, screen)).ToHttpResult());
        g.MapGet("/destinations", async (IAccountService service) => (await service.DestinationsAsync()).ToHttpResult());
        g.MapPost("/register", async (AccountRequest input, IAccountService service) => (await service.RegisterAsync(ToApplication(input))).ToHttpResult());
        g.MapPost("/complete", async (AccountRequest i, IAccountService service) => (await service.CompleteAsync(ToApplication(i))).ToHttpResult());
        g.MapPost("/login", async (AccountRequest i, IAccountService service) => (await service.LoginAsync(ToApplication(i))).ToHttpResult());
        g.MapPost("/forgot", async (AccountRequest i, IAccountService service) => (await service.ForgotAsync(ToApplication(i))).ToHttpResult());
        g.MapPost("/reset", async (AccountRequest i, IAccountService service) => (await service.ResetAsync(ToApplication(i))).ToHttpResult());
        g.MapGet("/me", async (ClaimsPrincipal p, IAccountService service) => (await service.MeAsync(p)).ToHttpResult()).RequireAuthorization();
        g.MapPost("/profile", async (AccountRequest i, ClaimsPrincipal p, IAccountService service) => (await service.ProfileAsync(ToApplication(i), p)).ToHttpResult()).RequireAuthorization();
        g.MapPost("/role", async (AccountRequest i, ClaimsPrincipal p, IAccountService service) => (await service.RoleAsync(ToApplication(i), p)).ToHttpResult()).RequireAuthorization();
        g.MapPost("/mode", async (AccountRequest i, ClaimsPrincipal p, IAccountService service) => (await service.ModeAsync(ToApplication(i), p)).ToHttpResult()).RequireAuthorization();
        g.MapPost("/password", async (AccountRequest i, ClaimsPrincipal p, IAccountService service) => (await service.PasswordAsync(ToApplication(i), p)).ToHttpResult()).RequireAuthorization();
        g.MapPost("/delete", async (AccountRequest i, ClaimsPrincipal p, IAccountService service) => (await service.DeleteAsync(ToApplication(i), p)).ToHttpResult()).RequireAuthorization();
        g.MapPost("/logout", async (ClaimsPrincipal p, IAccountService service) => (await service.LogoutAsync(p)).ToHttpResult());
    }
}
