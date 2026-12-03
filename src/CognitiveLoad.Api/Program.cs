using Microsoft.AspNetCore.Identity;
using CognitiveLoad.Api.Endpoints;
using CognitiveLoad.Api.Errors;

using CognitiveLoad.Application;
using CognitiveLoad.Contracts;
using CognitiveLoad.Bootstrapper;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
builder.AddCognitiveLoadServer();

builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(options => options.TimestampFormat = "yyyy-MM-dd HH:mm:ss ");
builder.Logging.AddDebug();

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddRateLimiter(options =>
{
	options.RejectionStatusCode = 429;
	options.AddPolicy("accounts", context => RateLimitPartition.GetFixedWindowLimiter(
		(context.Connection.RemoteIpAddress?.ToString() ?? "local") + ":" + context.Request.Path + ":" + context.User.FindFirst(
			System.Security.Claims.ClaimTypes.NameIdentifier)?.Value,
		_ => new FixedWindowRateLimiterOptions { PermitLimit = builder.Configuration.GetValue("Accounts:RequestLimit",
			context.Request.Method == "GET" ? 120 : 10), Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
	options.AddPolicy("telemetry", context => RateLimitPartition.GetFixedWindowLimiter(
		context.Connection.RemoteIpAddress?.ToString() ?? "local",
		_ => new FixedWindowRateLimiterOptions { PermitLimit = 600, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
var app = builder.Build();

var gatewayKey = app.Configuration["Gateway:Key"];
if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing") && string.IsNullOrWhiteSpace(
	gatewayKey))
{
	throw new InvalidOperationException("Gateway:Key must be configured in Production.");
}
app.Use(async (context, next) =>
{
	if (context.Request.Path.StartsWithSegments("/api") && !string.IsNullOrWhiteSpace(gatewayKey))
	{
		var supplied = context.Request.Headers["X-Web-Gateway-Key"].ToString();
		if (!System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(supplied), System.Text.Encoding.UTF8.GetBytes(gatewayKey)))
		{
			context.Response.StatusCode = 403;
			return;
		}
	}
	await next();
});
app.UseExceptionHandler();
app.UsePersistenceBoundary();
app.UseForwardedHeaders();
app.UseHttpsRedirection();

app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.UseMiddleware<CognitiveLoad.Api.AccountAccessMiddleware>();
app.Use(async (context, next) =>
{
	if (context.Request.Path.StartsWithSegments("/api/public") || context.Request.Path.StartsWithSegments(
		"/api/telemetry"))
	{
		context.Response.Headers.CacheControl = "no-store";
	}
	if (context.Request.Path.StartsWithSegments("/api/telemetry"))
	{
		var limit = context.Request.Path.Value!.EndsWith("/calibration-runs") ? 1024 * 1024 : 512 * 1024;
		var feature = context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
		if (feature is { IsReadOnly: false })
		{
			feature.MaxRequestBodySize = limit;
		}
		if (context.Request.ContentLength > limit)
		{
			context.Response.StatusCode = 413;
			return;
		}
	}
	await next();
});
app.MapGet("/", () => new ServiceInfoResponse("CognitiveLoad.Api",
	typeof(Program).Assembly.GetName().Version?.ToString() ?? "unknown", "running"));

app.MapHealthChecks("/health");
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
	Predicate = _ => false
});
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
	Predicate = check => check.Tags.Contains("ready")
});

app.MapAdminExperimentEndpoints();
app.MapAccountEndpoints();
app.MapInvitationEndpoints();
app.MapParticipantGroupEndpoints();
app.MapExperimentAudienceEndpoints();
app.MapParticipantAccountEndpoints();
app.MapParticipantSessionEndpoints();
app.MapTelemetryEndpoints();
app.MapMetricsEndpoints();
app.MapExperimentDatasetEndpoints();

app.Run();

public partial class Program;
