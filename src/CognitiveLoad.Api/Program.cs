using Microsoft.AspNetCore.Identity;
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
builder.Services.AddIdentity<CognitiveLoad.Infrastructure.Security.Account, Microsoft.AspNetCore.Identity.IdentityRole<Guid>>(o => {
    o.User.RequireUniqueEmail=true;o.SignIn.RequireConfirmedEmail=true;o.Password.RequiredLength=10;
    o.Lockout.MaxFailedAccessAttempts=5;o.Lockout.DefaultLockoutTimeSpan=TimeSpan.FromMinutes(15);
}).AddEntityFrameworkStores<CognitiveLoad.Infrastructure.Persistence.CognitiveLoadDbContext>().AddDefaultTokenProviders().AddErrorDescriber<CognitiveLoad.Infrastructure.Security.UkrainianIdentityErrors>();
builder.Services.Configure<Microsoft.AspNetCore.Identity.DataProtectionTokenProviderOptions>(o=>o.TokenLifespan=TimeSpan.FromHours(2));
CognitiveLoad.AccountWeb.AccountCookies.ConfigureKeys(builder.Services,builder.Configuration,builder.Environment);
builder.Services.ConfigureApplicationCookie(o=>{
    o.Events.OnRedirectToLogin=c=>{c.Response.StatusCode=401;return Task.CompletedTask;};
    o.Events.OnRedirectToAccessDenied=c=>{c.Response.StatusCode=403;return Task.CompletedTask;};
    o.Events.OnValidatePrincipal=async c=>{
        await Microsoft.AspNetCore.Identity.SecurityStampValidator.ValidatePrincipalAsync(c);
        if(c.Principal is not null) {
            var users=c.HttpContext.RequestServices.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<CognitiveLoad.Infrastructure.Security.Account>>();
            var u=await users.GetUserAsync(c.Principal);
            if(u is null || await users.GetSecurityStampAsync(u)!=c.Principal.FindFirst("AspNet.Identity.SecurityStamp")?.Value)c.RejectPrincipal();
        }
    };
});
builder.Services.AddAntiforgery(o=>{o.HeaderName="X-CSRF-TOKEN";o.Cookie.SecurePolicy=CookieSecurePolicy.Always;o.Cookie.SameSite=SameSiteMode.Strict;});
builder.Services.AddAuthorization(o => { o.AddPolicy("Participant", p => p.RequireRole("Participant")); o.AddPolicy("Administrator", p => p.RequireRole("Administrator")); });
builder.Services.AddHostedService<CognitiveLoad.Api.LegacyExperimentOwnership>();
builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(o=>o.ForwardedHeaders=Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor|Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto);
builder.Services.AddScoped<CognitiveLoad.Infrastructure.Security.IAccountMail,CognitiveLoad.Infrastructure.Security.AccountMail>();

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
    options.AddPolicy("accounts", context => RateLimitPartition.GetFixedWindowLimiter((context.Connection.RemoteIpAddress?.ToString()??"local")+":"+context.Request.Path+":"+context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value,_=>new FixedWindowRateLimiterOptions {PermitLimit=builder.Configuration.GetValue("Accounts:RequestLimit",context.Request.Method=="GET"?120:10),Window=TimeSpan.FromMinutes(1),QueueLimit=0}));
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
        policy.AllowCredentials().WithOrigins(origins)
            .WithMethods("GET", "POST")
            .WithHeaders("Content-Type", "X-Experiment-Access-Token", "Authorization");
    });
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseForwardedHeaders();
app.UseHttpsRedirection();
app.UseCors("ParticipantWeb");
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.UseMiddleware<CognitiveLoad.Api.AccountAccessMiddleware>();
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
app.MapAccountEndpoints();
app.MapInvitationEndpoints();
app.MapExperimentAudienceEndpoints();
app.MapParticipantAccountEndpoints();
app.MapParticipantSessionEndpoints();
app.MapTelemetryEndpoints();
app.MapMetricsEndpoints();
app.MapExperimentDatasetEndpoints();

app.Run();

public partial class Program;
