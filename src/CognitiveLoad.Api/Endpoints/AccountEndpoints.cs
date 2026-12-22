using CognitiveLoad.Contracts;
using static CognitiveLoad.Api.Mapping.AccountMapping;
using CognitiveLoad.Application.Accounts;
using System.Security.Claims;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Antiforgery;

namespace CognitiveLoad.Api.Endpoints;

public static class AccountEndpoints
{

	#region Публічні методи

	/// <summary>
	/// Реєструє маршрути HTTP-запитів для відповідних операцій застосунку.
	/// </summary>
	public static void MapAccountEndpoints(this WebApplication app)
	{
		var g = app.MapGroup("/api/account").RequireRateLimiting("accounts");
		g.MapGet("/csrf", GetCsrfToken);
		g.MapGet("/activities", GetActivities);
		g.MapGet("/link", LinkAsync);
		g.MapGet("/destinations", DestinationsAsync);
		g.MapPost("/register", RegisterAsync);
		g.MapPost("/complete", CompleteAsync);
		g.MapPost("/login", LoginAsync);
		g.MapPost("/forgot", ForgotAsync);
		g.MapPost("/reset", ResetAsync);
		g.MapGet("/me", MeAsync).RequireAuthorization();
		g.MapPost("/profile", ProfileAsync).RequireAuthorization();
		g.MapPost("/role", RoleAsync).RequireAuthorization();
		g.MapPost("/mode", ModeAsync).RequireAuthorization();
		g.MapPost("/password", PasswordAsync).RequireAuthorization();
		g.MapPost("/delete", DeleteAsync).RequireAuthorization();
		g.MapPost("/logout", LogoutAsync);
	}

	#endregion


	#region Приватні методи

	private static IResult GetCsrfToken(HttpContext c, IAntiforgery a)
	{
		return Results.Ok(new { token = a.GetAndStoreTokens(c).RequestToken });
	}

	private static IReadOnlyDictionary<string, string> GetActivities(IAccountService service)
	{
		return service.Activities;
	}

	private static async Task<IResult> LinkAsync(Guid id, string token, string screen, IAccountService service)
	{
		var result = await service.LinkAsync(id, token, screen);
		return result.ToHttpResult();
	}

	private static async Task<IResult> DestinationsAsync(IAccountService service)
	{
		var result1 = await service.DestinationsAsync();
		return result1.ToHttpResult();
	}

	private static async Task<IResult> RegisterAsync(AccountRequest input, IAccountService service)
	{
		var result2 = await service.RegisterAsync(ToApplication(input));
		return result2.ToHttpResult();
	}

	private static async Task<IResult> CompleteAsync(AccountRequest i, IAccountService service)
	{
		var result3 = await service.CompleteAsync(ToApplication(i));
		return result3.ToHttpResult();
	}

	private static async Task<IResult> LoginAsync(AccountRequest i, IAccountService service)
	{
		var result4 = await service.LoginAsync(ToApplication(i));
		return result4.ToHttpResult();
	}

	private static async Task<IResult> ForgotAsync(AccountRequest i, IAccountService service)
	{
		var result5 = await service.ForgotAsync(ToApplication(i));
		return result5.ToHttpResult();
	}

	private static async Task<IResult> ResetAsync(AccountRequest i, IAccountService service)
	{
		var result6 = await service.ResetAsync(ToApplication(i));
		return result6.ToHttpResult();
	}

	private static async Task<IResult> MeAsync(ClaimsPrincipal p, IAccountService service)
	{
		var result7 = await service.MeAsync(p);
		return result7.ToHttpResult();
	}

	private static async Task<IResult> ProfileAsync(AccountRequest i, ClaimsPrincipal p, IAccountService service)
	{
		var result8 = await service.ProfileAsync(ToApplication(i), p);
		return result8.ToHttpResult();
	}

	private static async Task<IResult> RoleAsync(AccountRequest i, ClaimsPrincipal p, IAccountService service)
	{
		var result9 = await service.RoleAsync(ToApplication(i), p);
		return result9.ToHttpResult();
	}

	private static async Task<IResult> ModeAsync(AccountRequest i, ClaimsPrincipal p, IAccountService service)
	{
		var result10 = await service.ModeAsync(ToApplication(i), p);
		return result10.ToHttpResult();
	}

	private static async Task<IResult> PasswordAsync(AccountRequest i, ClaimsPrincipal p, IAccountService service)
	{
		var result11 = await service.PasswordAsync(ToApplication(i), p);
		return result11.ToHttpResult();
	}

	private static async Task<IResult> DeleteAsync(AccountRequest i, ClaimsPrincipal p, IAccountService service)
	{
		var result12 = await service.DeleteAsync(ToApplication(i), p);
		return result12.ToHttpResult();
	}

	private static async Task<IResult> LogoutAsync(ClaimsPrincipal p, IAccountService service)
	{
		var result13 = await service.LogoutAsync(p);
		return result13.ToHttpResult();
	}

	#endregion
}
