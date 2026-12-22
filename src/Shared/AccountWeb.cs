using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace CognitiveLoad.AccountWeb;

public class AccountApiHandler(IHttpContextAccessor accessor, IConfiguration configuration) : DelegatingHandler
{
	record CsrfResponse(string Token);

	#region Захищені методи

	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
	{
		var context = accessor.HttpContext;
		var gatewayKey = configuration["Api:GatewayKey"];
		if (!string.IsNullOrWhiteSpace(gatewayKey))
		{
			request.Headers.TryAddWithoutValidation("X-Web-Gateway-Key", gatewayKey);
		}

		if (context is not null)
		{
			if (context.Connection.RemoteIpAddress is not null)
			{
				request.Headers.TryAddWithoutValidation("X-Forwarded-For",
					context.Connection.RemoteIpAddress.ToString());
			}

			var cookies = context.Request.Headers.Cookie.ToString();
			if (cookies.Length > 0)
			{
				request.Headers.TryAddWithoutValidation("Cookie", cookies);
			}

			if (request.Method != HttpMethod.Get && request.Method != HttpMethod.Head
				&& request.RequestUri!.AbsolutePath is var targetPath && (targetPath.StartsWith("/api/account")
				|| targetPath.StartsWith("/api/admin") || targetPath.StartsWith("/api/invitations")))
			{
				using var csrf = new HttpRequestMessage(HttpMethod.Get, new Uri(request.RequestUri!,
					"/api/account/csrf"));
				csrf.Headers.TryAddWithoutValidation("Cookie", cookies);
				if (!string.IsNullOrWhiteSpace(gatewayKey))
				{
					csrf.Headers.TryAddWithoutValidation("X-Web-Gateway-Key", gatewayKey);
				}

				if (context.Connection.RemoteIpAddress is not null)
				{
					csrf.Headers.TryAddWithoutValidation("X-Forwarded-For",
						context.Connection.RemoteIpAddress.ToString());
				}

				using var response = await base.SendAsync(csrf, ct);
				response.EnsureSuccessStatusCode();
				var token = await response.Content.ReadFromJsonAsync<CsrfResponse>(ct);
				request.Headers.TryAddWithoutValidation("X-CSRF-TOKEN", token!.Token);
				if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
				{
					var extra = string.Join("; ", setCookies.Select(SelectSend));
					request.Headers.Remove("Cookie");
					request.Headers.TryAddWithoutValidation("Cookie", cookies + "; " + extra);
					foreach (var cookie in setCookies)
					{
						context.Response.Headers.Append("Set-Cookie", cookie);
					}
				}
			}
		}

		var result = await base.SendAsync(request, ct);
		if (context is not null && result.Headers.TryGetValues("Set-Cookie", out var values))
		{
			foreach (var cookie in values)
			{
				context.Response.Headers.Append("Set-Cookie", cookie);
			}
		}

		return result;
	}

	#endregion


	#region Приватні методи

	private string SelectSend(string x)
	{
		return x.Split(';')[0];
	}

	#endregion
}

public static class AccountWebSetup
{

	#region Публічні методи

	/// <summary>
	/// Реєструє служби та налаштування відповідного шару застосунку.
	/// </summary>
	public static void AddAccountWeb(this WebApplicationBuilder b, bool admin)
	{
		b.Services.AddAuthentication(AccountCookies.Scheme).AddCookie(AccountCookies.Scheme);
		b.Services.AddAuthorization();
		b.Services.AddHttpContextAccessor();
		b.Services.AddTransient<AccountApiHandler>();
		b.Services.Configure<CookieAuthenticationOptions>(AccountCookies.Scheme, ConfigureAddAccountWeb);
		AccountCookies.ConfigureKeys(b.Services, b.Configuration, b.Environment);
		b.Services.AddAntiforgery(AddAntiforgeryAddAccountWeb);
		b.Services.AddRazorPages(o =>
		{
			if (admin)
			{
				o.Conventions.AuthorizeFolder("/", "Administrator");
				o.Conventions.AllowAnonymousToPage("/Account");
				o.Conventions.AllowAnonymousToPage("/Error");
			}
			else
			{
				o.Conventions.AuthorizePage("/Index", "Participant");
				o.Conventions.AuthorizePage("/Reference", "Administrator");
			}
		});
		b.Services.AddAuthorization(AddAuthorizationAddAccountWeb);
	}

	/// <summary>
	/// Реєструє маршрути HTTP-запитів для відповідних операцій застосунку.
	/// </summary>
	public static void MapAccountWeb(this WebApplication app)
	{
		app.Use(async (c, next) =>
		{
			if (c.Request.Path.StartsWithSegments("/Account") || c.Request.Path.StartsWithSegments("/account-api"))
			{
				c.Response.Headers.CacheControl = "no-store";
				c.Response.Headers["Referrer-Policy"] = "no-referrer";
			}

			if (c.Items["ParticipantProfileRequired"] is true && !c.Request.Path.StartsWithSegments("/api")
				&& !c.Request.Path.StartsWithSegments("/account-api") && !c.Request.Path.StartsWithSegments("/css")
				&& !c.Request.Path.StartsWithSegments("/js") && !c.Request.Path.StartsWithSegments("/lib"))
			{
				var isParticipant = app.Environment.ApplicationName.Contains("ParticipantWeb");
				var screen = c.Request.Query["screen"].ToString();
				var permitted = isParticipant && c.Request.Path.StartsWithSegments("/Account")
					&& screen is "profile" or "logout";
				if (!permitted)
				{
					c.Response.Redirect((isParticipant ? "" : app.Configuration["Accounts:ParticipantUrl"] ?? app.Configuration["ParticipantWeb:BaseUrl"] ?? "https://localhost:7016") + "/Account?screen=profile");
					return;
				}
			}

			await next();
		});
		app.MapGet("/account-api/csrf",
			(HttpContext c, IAntiforgery a) => Results.Json(new { token = a.GetAndStoreTokens(c).RequestToken }));
		app.MapMethods("/account-api/{**path}", ["GET", "POST"], async (HttpContext c, string path,
			IHttpClientFactory factory, IAntiforgery antiforgery) =>
		{
			if (c.Request.Method == "POST")
			{
				try
				{
					await antiforgery.ValidateRequestAsync(c);
				}
				catch (AntiforgeryValidationException)
				{
					return Results.BadRequest(new { message = "Оновіть сторінку." });
				}
			}

			var allowed = path.StartsWith("account/", StringComparison.Ordinal) || path.StartsWith("invitations/",
				StringComparison.Ordinal) || path.StartsWith("admin/participants",
				StringComparison.Ordinal) || path == "admin/experiments";
			allowed |= path.StartsWith("admin/participant-groups", StringComparison.Ordinal);
			allowed |= System.Text.RegularExpressions.Regex.IsMatch(path,
				@"^admin/experiments/[0-9a-fA-F-]{36}/(audience|participants|groups)/?$");
			if (!allowed || path.Contains(".."))
			{
				return Results.NotFound();
			}

			using var request = new HttpRequestMessage(new HttpMethod(c.Request.Method),
				"api/" + path + c.Request.QueryString);
			if (c.Request.Method == "POST")
			{
				request.Content = new StreamContent(c.Request.Body);
				request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
			}

			using var response = await factory.CreateClient("CognitiveLoadApi").SendAsync(request, c.RequestAborted);
			var body = await response.Content.ReadAsStringAsync(c.RequestAborted);
			return Results.Content(body, response.Content.Headers.ContentType?.ToString() ?? "application/json",
				statusCode: (int)response.StatusCode);
		});
	}

	#endregion


	#region Приватні методи

	private static void ConfigureAddAccountWeb(CookieAuthenticationOptions o)
	{
		o.Events.OnValidatePrincipal = async c =>
		{
			if (c.Request.Path.StartsWithSegments("/css") || c.Request.Path.StartsWithSegments("/js")
				|| c.Request.Path.StartsWithSegments("/lib"))
			{
				return;
			}

			using var response = await c.HttpContext.RequestServices.GetRequiredService<IHttpClientFactory>()
				.CreateClient("CognitiveLoadApi").GetAsync("api/account/me",
				c.HttpContext.RequestAborted);
			if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
			{
				c.RejectPrincipal();
			}
			else if (response.IsSuccessStatusCode)
			{
				var account = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(c.HttpContext.RequestAborted);
				c.HttpContext.Items["ParticipantProfileRequired"] = account.TryGetProperty("requiresProfileCompletion",
					out var required) && required.GetBoolean();
			}
		};
	}

	private static void AddAntiforgeryAddAccountWeb(AntiforgeryOptions o)
	{
		o.HeaderName = "X-CSRF-TOKEN";
		o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
		o.Cookie.SameSite = SameSiteMode.Strict;
	}

	private static void AddAuthorizationAddAccountWeb(Microsoft.AspNetCore.Authorization.AuthorizationOptions o)
	{
		o.AddPolicy("Administrator", p => p.RequireRole("Administrator"));
		o.AddPolicy("Participant", p => p.RequireRole("Participant"));
	}

	#endregion
}
