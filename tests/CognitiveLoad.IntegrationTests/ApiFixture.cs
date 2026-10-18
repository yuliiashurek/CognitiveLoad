using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using CognitiveLoad.Infrastructure.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CognitiveLoad.IntegrationTests;

public sealed class ApiFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string? _localConnection = Environment.GetEnvironmentVariable("COGNITIVELOAD_TEST_CONNECTION");
    private readonly Guid _administratorId = Guid.NewGuid();
    private PostgreSqlContainer? _postgres;
    private readonly string _schema = "test_" + Guid.NewGuid().ToString("N");
    private string Connection => _localConnection is null ? _postgres!.GetConnectionString() : new Npgsql.NpgsqlConnectionStringBuilder(_localConnection) { SearchPath = _schema }.ConnectionString;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting(
            "ConnectionStrings:CognitiveLoadDatabase",
            Connection);
        builder.UseSetting("Accounts:RequestLimit", "10000");
        builder.UseSetting("Mail:PickupDirectory", Path.Combine(Path.GetTempPath(), "cognitive-load-test-mail-" + _administratorId));
        builder.ConfigureTestServices(s => { s.RemoveAll<IAccountMail>(); s.AddSingleton<IAccountMail, TestAccountMail>(); });
    }

    public async Task InitializeAsync()
    {
        if (_localConnection is null) { _postgres = new PostgreSqlBuilder("postgres:18-alpine").WithDatabase("cognitive_load_tests").WithUsername("cognitive_load_tests").WithPassword("integration_test_password").Build(); await _postgres.StartAsync(); }
        else { await using var connection = new Npgsql.NpgsqlConnection(_localConnection); await connection.OpenAsync(); await using var command = new Npgsql.NpgsqlCommand("CREATE SCHEMA " + _schema, connection); await command.ExecuteNonQueryAsync(); }
        using var scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
        await dbContext.Database.MigrateAsync();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        if (!await roles.RoleExistsAsync("Administrator")) Assert.True((await roles.CreateAsync(new IdentityRole<Guid> { Id = Guid.NewGuid(), Name = "Administrator" })).Succeeded);
        var user = new Account { Id = _administratorId, UserName = _administratorId + "@test.local", Email = _administratorId + "@test.local", EmailConfirmed = true, DisplayName = "Дослідник тестів" };
        Assert.True((await users.CreateAsync(user, "Test-password-123!")).Succeeded); Assert.True((await users.AddToRoleAsync(user, "Administrator")).Succeeded);
    }

    public new HttpClient CreateClient()
    {
        var client = CreateAnonymousClient();
        using var scope = Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
        var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<Account>>();
        var user = users.FindByIdAsync(_administratorId.ToString()).GetAwaiter().GetResult()!;
        var principal = signIn.CreateUserPrincipalAsync(user).GetAwaiter().GetResult();
        var options = scope.ServiceProvider.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
        var ticket = new AuthenticationTicket(principal, new AuthenticationProperties { ExpiresUtc = DateTimeOffset.UtcNow.AddHours(1) }, IdentityConstants.ApplicationScheme);
        client.DefaultRequestHeaders.Add("Cookie", options.Cookie.Name + "=" + options.TicketDataFormat.Protect(ticket));
        PrepareCsrfAsync(client).GetAwaiter().GetResult(); return client;
    }
    public HttpClient CreateAnonymousClient() => base.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
    public static async Task PrepareCsrfAsync(HttpClient client) { var token = await client.GetFromJsonAsync<Csrf>("/api/account/csrf"); client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", token!.Token); }
    private sealed record Csrf(string Token);

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        if (_postgres is not null) await _postgres.DisposeAsync();
        else if (_localConnection is not null) { await using var connection = new Npgsql.NpgsqlConnection(_localConnection); await connection.OpenAsync(); await using var command = new Npgsql.NpgsqlCommand("DROP SCHEMA " + _schema + " CASCADE", connection); await command.ExecuteNonQueryAsync(); }
    }
}

public sealed class TestAccountMail : IAccountMail
{
    public System.Collections.Concurrent.ConcurrentQueue<(string Email, string Subject, string Body)> Messages { get; } = new();
    public Task SendAsync(string email, string subject, string body) { Messages.Enqueue((email, subject, body)); return Task.CompletedTask; }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "PostgreSQL API integration";
}
