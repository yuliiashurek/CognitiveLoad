using CognitiveLoad.Application.Sessions;
using Microsoft.Extensions.DependencyInjection;

namespace CognitiveLoad.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton<ISessionFactory, SessionFactory>();
        return services;
    }
}
