using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace CognitiveLoad.AccountWeb;

public static class AccountCookies
{
	public const string Scheme = "Identity.Application";

	#region Публічні методи

	/// <summary>
	/// Налаштовує збереження ключів захисту даних.
	/// </summary>
	public static void ConfigureKeys(IServiceCollection services, IConfiguration configuration,
		IHostEnvironment environment)
	{
		var path = configuration["Accounts:KeyDirectory"];
		if (string.IsNullOrWhiteSpace(path))
		{
			if (!environment.IsDevelopment() && !environment.IsEnvironment("Testing"))
			{
				throw new InvalidOperationException("Accounts:KeyDirectory must be configured for all three applications.");
			}

			path = Path.Combine(environment.ContentRootPath, "..", "..", ".local", "account-keys");
		}

		services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.GetFullPath(path)))
			.SetApplicationName("CognitiveLoad.Accounts");
		services.Configure<CookieAuthenticationOptions>(Scheme, o =>
		{
			o.Cookie.Name = ".CognitiveLoad.Account";
			o.Cookie.HttpOnly = true;
			o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
			o.Cookie.SameSite = SameSiteMode.Lax;
			o.Cookie.Domain = configuration["Accounts:CookieDomain"];
			o.Cookie.Path = "/";
			o.LoginPath = "/Account";
			o.AccessDeniedPath = "/Account?screen=mode";
			o.ExpireTimeSpan = TimeSpan.FromHours(8);
			o.SlidingExpiration = false;
		});
	}

	#endregion
}
