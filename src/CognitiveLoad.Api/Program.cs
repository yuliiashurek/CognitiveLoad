using CognitiveLoad.Api.Endpoints;
using CognitiveLoad.Api.Errors;
using CognitiveLoad.Api.Health;
using CognitiveLoad.Application;
using CognitiveLoad.Contracts;
using CognitiveLoad.Infrastructure;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(options => options.TimestampFormat = "yyyy-MM-dd HH:mm:ss ");
builder.Logging.AddDebug();

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration);

builder.Services.AddHealthChecks()
    .AddCheck<PostgreSqlHealthCheck>("postgresql", tags: ["ready"]);
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    options.AddPolicy("telemetry", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 600, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.Services.AddCors(options =>
{
    options.AddPolicy("ParticipantWeb", policy =>
    {
        var origins = builder.Configuration
            .GetSection("Cors:ParticipantWebOrigins")
            .Get<string[]>() ?? [];
        policy.WithOrigins(origins)
            .WithMethods("GET", "POST")
            .WithHeaders("Content-Type", "X-Experiment-Access-Token", "Authorization");
    });
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseHttpsRedirection();
app.UseCors("ParticipantWeb");
app.UseRateLimiter();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api/public") || context.Request.Path.StartsWithSegments("/api/telemetry"))
        context.Response.Headers.CacheControl = "no-store";
    if (context.Request.Path.StartsWithSegments("/api/telemetry"))
    {
        var limit = context.Request.Path.Value!.EndsWith("/calibration-runs") ? 1024 * 1024 : 512 * 1024;
        var feature = context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
        if (feature is { IsReadOnly: false }) feature.MaxRequestBodySize = limit;
        if (context.Request.ContentLength > limit) { context.Response.StatusCode = 413; return; }
    }
    await next();
});
app.MapGet("/", () => new ServiceInfoResponse(
    "CognitiveLoad.Api",
    typeof(Program).Assembly.GetName().Version?.ToString() ?? "unknown",
    "running"));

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
app.MapParticipantSessionEndpoints();
app.MapTelemetryEndpoints();
app.MapMetricsEndpoints();
app.MapExperimentDatasetEndpoints();

app.Run();

public partial class Program;
