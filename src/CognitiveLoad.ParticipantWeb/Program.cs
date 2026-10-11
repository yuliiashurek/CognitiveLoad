using CognitiveLoad.AccountWeb;
using CognitiveLoad.Application;
using CognitiveLoad.ParticipantWeb.Hosted;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(options => options.TimestampFormat = "yyyy-MM-dd HH:mm:ss ");
builder.Logging.AddDebug();
builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);

builder.AddAccountWeb(false);
builder.Services.AddDataProtection();
builder.Services.AddHostedInterfaces();
builder.Services.AddSingleton<HostedSessionTicketService>();
builder.Services.AddScoped<IHostedSessionApiClient, HostedSessionApiClient>();
builder.Services.AddScoped<HostedRunnerAuthorizationService>();
builder.Services.AddHealthChecks();
builder.Services.AddHttpClient("CognitiveLoadApi", client =>
{
    client.BaseAddress = new Uri((
        builder.Configuration["Api:BaseUrl"]
        ?? throw new InvalidOperationException("Api:BaseUrl is not configured."))
        .TrimEnd('/') + "/");
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false }).AddHttpMessageHandler<AccountApiHandler>();

var app = builder.Build();

var apiBaseUrl = builder.Configuration["Api:BaseUrl"]
    ?? throw new InvalidOperationException("Api:BaseUrl is not configured.");
var apiOrigin = new Uri(apiBaseUrl).GetLeftPart(UriPartial.Authority);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.Use(async (context, next) =>
{
    context.Response.Headers.ContentSecurityPolicy =
        $"default-src 'self'; connect-src 'self' {apiOrigin}; img-src 'self' data:; "
        + "style-src 'self'; script-src 'self' 'wasm-unsafe-eval'; worker-src 'self' blob:; object-src 'none'; base-uri 'self'; frame-ancestors 'none'";
    context.Response.Headers["Permissions-Policy"] = "camera=(self)";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers.CacheControl = "no-store";
    await next();
});
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapAccountWeb();
app.MapStaticAssets();
app.MapRazorPages().WithStaticAssets();
app.MapHostedAccessEndpoints();
if (app.Environment.IsDevelopment())
{
    var modelRoot = Path.GetFullPath(Path.Combine(
        app.Environment.ContentRootPath,
        "..",
        "CognitiveLoad.TrackingAgent",
        "models"));
    var allowedModels = new HashSet<string>(StringComparer.Ordinal)
    {
        "face_detection_yunet_2023mar.onnx",
        "mobileone_s0_gaze.onnx"
    };
    app.MapGet("/browser-gaze-models/{fileName}", (string fileName) =>
        allowedModels.Contains(fileName) && File.Exists(Path.Combine(modelRoot, fileName))
            ? Results.File(Path.Combine(modelRoot, fileName), "application/octet-stream", enableRangeProcessing: true)
            : Results.NotFound());
}
app.MapHealthChecks("/health");

app.Run();
