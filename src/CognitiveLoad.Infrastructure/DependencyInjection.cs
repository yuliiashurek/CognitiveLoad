using CognitiveLoad.Application.Common;
using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Application.Sessions;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Persistence.Repositories;
using CognitiveLoad.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CognitiveLoad.Infrastructure;

public static class DependencyInjection
{
    private const string ConnectionStringName = "CognitiveLoadDatabase";

    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException(
                $"Connection string '{ConnectionStringName}' is not configured.");

        services.AddDbContext<CognitiveLoadDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsAssembly(typeof(CognitiveLoadDbContext).Assembly.FullName)));

        services.AddScoped<IUnitOfWork>(provider =>
            provider.GetRequiredService<CognitiveLoadDbContext>());
        services.AddScoped<IExperimentRepository, ExperimentRepository>();
        services.AddScoped<ISessionRepository, SessionRepository>();
        services.AddSingleton<IAccessTokenService, AccessTokenService>();
        services.AddSingleton<IAnonymousCodeGenerator, AnonymousCodeGenerator>();
        services.AddScoped<CognitiveLoad.Application.Telemetry.ISessionAccess, SessionAccess>();
        services.AddScoped<CognitiveLoad.Application.Telemetry.ITelemetryService, Telemetry.TelemetryService>();

        return services;
    }
}
