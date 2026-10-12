using CognitiveLoad.AccountWeb;
var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(options => options.TimestampFormat = "yyyy-MM-dd HH:mm:ss ");
builder.Logging.AddDebug();
builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);

builder.AddAccountWeb(true);
builder.Services.AddHealthChecks();
builder.Services.AddHttpClient("CognitiveLoadApi", client =>
{
    client.BaseAddress = new Uri((
        builder.Configuration["Api:InternalBaseUrl"]
        ?? throw new InvalidOperationException("Api:InternalBaseUrl is not configured."))
        .TrimEnd('/') + "/");
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false }).AddHttpMessageHandler<AccountApiHandler>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapAccountWeb();
app.MapApiGateway();
app.MapStaticAssets();
app.MapRazorPages().WithStaticAssets();
app.MapHealthChecks("/health");

app.Run();
