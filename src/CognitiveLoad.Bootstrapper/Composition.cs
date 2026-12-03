using CognitiveLoad.Application;
using CognitiveLoad.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Identity;
namespace CognitiveLoad.Bootstrapper;

public static class Composition
{
	public static void AddCognitiveLoadServer(this WebApplicationBuilder builder)
	{
		builder.Services.AddIdentity<CognitiveLoad.Infrastructure.Security.Account, Microsoft.AspNetCore.Identity.IdentityRole<Guid>>(
			o =>
		{
			o.User.RequireUniqueEmail = true;
			o.SignIn.RequireConfirmedEmail = true;
			o.Password.RequiredLength = 10;
			o.Lockout.MaxFailedAccessAttempts = 5;
			o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
		}).AddEntityFrameworkStores<CognitiveLoad.Infrastructure.Persistence.CognitiveLoadDbContext>().AddDefaultTokenProviders().AddErrorDescriber<CognitiveLoad.Infrastructure.Security.UkrainianIdentityErrors>();
		builder.Services.Configure<Microsoft.AspNetCore.Identity.DataProtectionTokenProviderOptions>(
			o => o.TokenLifespan = TimeSpan.FromHours(2));
		CognitiveLoad.AccountWeb.AccountCookies.ConfigureKeys(builder.Services, builder.Configuration,
			builder.Environment);
		builder.Services.ConfigureApplicationCookie(o =>
		{
			o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
			o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
			o.Events.OnValidatePrincipal = async c =>
			{
				await Microsoft.AspNetCore.Identity.SecurityStampValidator.ValidatePrincipalAsync(c);
				if (c.Principal is not null)
				{
					var users = c.HttpContext.RequestServices.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<CognitiveLoad.Infrastructure.Security.Account>>();
					var u = await users.GetUserAsync(c.Principal);
					if (u is null || await users.GetSecurityStampAsync(u) != c.Principal.FindFirst(
						"AspNet.Identity.SecurityStamp")?.Value)
					{
						c.RejectPrincipal();
					}
				}
			};
		});
		builder.Services.AddAntiforgery(
			o => { o.HeaderName = "X-CSRF-TOKEN"; o.Cookie.SecurePolicy = CookieSecurePolicy.Always; o.Cookie.SameSite = SameSiteMode.Strict; });
		builder.Services.AddAuthorization(
			o => { o.AddPolicy("Participant", p => p.RequireRole("Participant")); o.AddPolicy("Administrator",
				p => p.RequireRole("Administrator")); });
		builder.Services.AddHostedService<CognitiveLoad.Infrastructure.Accounts.LegacyExperimentOwnership>();
		builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(o =>
		{
			o.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
			foreach (var address in builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [])
				o.KnownProxies.Add(System.Net.IPAddress.Parse(address));
		});
		builder.Services.AddScoped<CognitiveLoad.Infrastructure.Security.IAccountMail, CognitiveLoad.Infrastructure.Security.AccountMail>();

		builder.Services.AddApplication().AddInfrastructure(builder.Configuration);
		builder.Services.AddHealthChecks().AddCheck<CognitiveLoad.Infrastructure.Health.PostgreSqlHealthCheck>(
			"postgresql", tags: ["ready"]);

	}
	public static void UsePersistenceBoundary(this WebApplication app) => app.Use(async (context, next) =>
	{
		try
		{
			await next();
		}
		catch (Microsoft.EntityFrameworkCore.DbUpdateException error) { throw new CognitiveLoad.Application.Common.PersistenceConflictException(
			error); }
	});
}
