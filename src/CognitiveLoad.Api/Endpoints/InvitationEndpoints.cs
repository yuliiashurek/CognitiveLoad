using CognitiveLoad.Contracts;
using static CognitiveLoad.Api.Mapping.AccountMapping;
using CognitiveLoad.Application.Accounts;
using System.Security.Claims;
using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.Api.Endpoints;

public static class InvitationEndpoints
{

	#region Публічні методи

	/// <summary>
	/// Реєструє маршрути HTTP-запитів для відповідних операцій застосунку.
	/// </summary>
	public static void MapInvitationEndpoints(this WebApplication app)
	{
		var admin = app.MapGroup("/api/admin/participants").RequireAuthorization("Administrator")
			.RequireRateLimiting("accounts");
		admin.MapGet("/", ListAsync);
		admin.MapGet("/all", AllAsync);
		admin.MapGet("/{id:guid}/profile", ByIdProfileAsync);
		admin.MapPost("/{id:guid}/remove", ByIdRemoveAsync);
		admin.MapPost("/add", AddAsync);
		admin.MapPost("/invite", InviteAsync);
		admin.MapPost("/{id:guid}/resend", ByIdResendAsync);
		admin.MapPost("/{id:guid}/cancel", ByIdCancelAsync);
		var g = app.MapGroup("/api/invitations").RequireRateLimiting("accounts");
		g.MapGet("/{id:guid}", ByIdAsync);
		g.MapPost("/{id:guid}/accept", ByIdAcceptAsync);
	}

	#endregion


	#region Приватні методи

	private static async Task<IResult> ListAsync(ClaimsPrincipal p, string? search, IInvitationService service)
	{
		var result = await service.ListAsync(p, search);
		return result.ToHttpResult();
	}

	private static async Task<IResult> AllAsync(ClaimsPrincipal p, IInvitationService service)
	{
		var result1 = await service.AllAsync(p);
		return result1.ToHttpResult();
	}

	private static async Task<IResult> ByIdProfileAsync(Guid id, ClaimsPrincipal p, IInvitationService service)
	{
		var result2 = await service.ByIdProfileAsync(id, p);
		return result2.ToHttpResult();
	}

	private static async Task<IResult> ByIdRemoveAsync(Guid id, ClaimsPrincipal p, IInvitationService service)
	{
		var result3 = await service.ByIdRemoveAsync(id, p);
		return result3.ToHttpResult();
	}

	private static async Task<IResult> AddAsync(AccountRequest i, ClaimsPrincipal p, IInvitationService service)
	{
		var result4 = await service.AddAsync(ToApplication(i), p);
		return result4.ToHttpResult();
	}

	private static async Task<IResult> InviteAsync(AccountRequest i, ClaimsPrincipal p, IInvitationService service)
	{
		var result5 = await service.InviteAsync(ToApplication(i), p);
		return result5.ToHttpResult();
	}

	private static async Task<IResult> ByIdResendAsync(Guid id, ClaimsPrincipal p, IInvitationService service)
	{
		var result6 = await service.ByIdResendAsync(id, p);
		return result6.ToHttpResult();
	}

	private static async Task<IResult> ByIdCancelAsync(Guid id, ClaimsPrincipal p, IInvitationService service)
	{
		var result7 = await service.ByIdCancelAsync(id, p);
		return result7.ToHttpResult();
	}

	private static async Task<IResult> ByIdAsync(Guid id, string token, IInvitationService service)
	{
		var result8 = await service.ByIdAsync(id, token);
		return result8.ToHttpResult();
	}

	private static async Task<IResult> ByIdAcceptAsync(Guid id, AccountRequest input, ClaimsPrincipal p,
		IInvitationService service)
	{
		var result9 = await service.ByIdAcceptAsync(id, ToApplication(input), p);
		return result9.ToHttpResult();
	}

	#endregion
}
