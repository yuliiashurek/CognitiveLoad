using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Application.Sessions;
using Microsoft.Extensions.DependencyInjection;

namespace CognitiveLoad.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton<ISessionFactory, SessionFactory>();
        services.AddScoped<IExperimentService, ExperimentService>();
        services.AddScoped<IParticipantSessionService, ParticipantSessionService>();
        services.AddSingleton(TimeProvider.System);
        return services;
    }
}
