using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Application.HostedInterfaces;
using CognitiveLoad.Application.Sessions;
using CognitiveLoad.Application.Metrics;
using Microsoft.Extensions.DependencyInjection;

namespace CognitiveLoad.Application;

public static class DependencyInjection
{

	#region Публічні методи

	/// <summary>
	/// Реєструє служби та налаштування відповідного шару застосунку.
	/// </summary>
	public static IServiceCollection AddApplication(this IServiceCollection services)
	{
		services.AddHostedInterfaces();
		services.AddSingleton<ISessionFactory, SessionFactory>();
		services.AddSingleton<IMetricCalculator, MetricCalculator>();
		services.AddScoped<IExperimentService, ExperimentService>();
		services.AddScoped<IParticipantSessionService, ParticipantSessionService>();
		services.AddSingleton(TimeProvider.System);
		return services;
	}

	/// <summary>
	/// Реєструє служби та налаштування відповідного шару застосунку.
	/// </summary>
	public static IServiceCollection AddHostedInterfaces(this IServiceCollection services)
	{
		services.AddSingleton<IHostedTemplateRegistry, HostedTemplateRegistry>();
		return services;
	}

	#endregion
}
