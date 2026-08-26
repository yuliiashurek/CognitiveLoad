using CognitiveLoad.Api.Endpoints;
using CognitiveLoad.Api.Errors;
using CognitiveLoad.Api.Health;
using CognitiveLoad.Application;
using CognitiveLoad.Contracts;
using CognitiveLoad.Infrastructure;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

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

var app = builder.Build();

app.UseExceptionHandler();
app.UseHttpsRedirection();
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

app.Run();

public partial class Program;
