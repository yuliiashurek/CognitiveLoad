using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Accounts;
// Only an operator-configured, verified researcher can receive previously unowned data.
public sealed class LegacyExperimentOwnership(IServiceScopeFactory scopes, IConfiguration config, ILogger<LegacyExperimentOwnership> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        var email = config["Accounts:LegacyOwnerEmail"]; if (string.IsNullOrWhiteSpace(email)) return;
        using var scope = scopes.CreateScope(); var users = scope.ServiceProvider.GetRequiredService<UserManager<Account>>(); var user = await users.FindByEmailAsync(email);
        if (user is not { EmailConfirmed: true } || !await users.IsInRoleAsync(user, "Administrator")) { logger.LogWarning("Legacy experiment owner must be a verified administrator. Complete registration and restart API."); return; }
        var db = scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
        var count = await db.Experiments.Where(x => EF.Property<Guid?>(x, "OwnerAccountId") == null).ExecuteUpdateAsync(s => s.SetProperty(x => EF.Property<Guid?>(x, "OwnerAccountId"), user.Id), ct);
        logger.LogInformation("Assigned {Count} legacy experiments to the configured researcher.", count);
    }
    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
