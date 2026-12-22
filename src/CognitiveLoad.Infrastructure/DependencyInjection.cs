using CognitiveLoad.Application.Accounts;
using CognitiveLoad.Infrastructure.Accounts;
using CognitiveLoad.Application.Common;
using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Application.Sessions;
using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Application.Datasets;
using CognitiveLoad.Infrastructure.Datasets;
using CognitiveLoad.Infrastructure.Experiments;
using CognitiveLoad.Infrastructure.Metrics;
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

	#region Публічні методи

	/// <summary>
	/// Реєструє служби та налаштування відповідного шару застосунку.
	/// </summary>
	public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
	{
		var connectionString = configuration.GetConnectionString(ConnectionStringName) ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is not configured.");
		services.AddDbContext<CognitiveLoadDbContext>(options => options.UseNpgsql(connectionString,
			npgsql => npgsql.MigrationsAssembly(typeof(CognitiveLoadDbContext).Assembly.FullName)));
		services.AddScoped<IUnitOfWork>(AddScopedAddInfrastructure);
		services.AddHttpContextAccessor();
		services.AddScoped<IExperimentRepository, ExperimentRepository>();
		services.AddScoped<IReferenceSetupService, ReferenceSetupService>();
		services.AddScoped<IExperimentDefinitionService, ExperimentDefinitionService>();
		services.AddScoped<ISessionRepository, SessionRepository>();
		services.AddScoped<IPostTaskAssessmentService, PostTaskAssessmentService>();
		services.AddScoped<IConditionOrderAssignment, ConditionOrderAssignment>();
		services.AddSingleton<IAccessTokenService, AccessTokenService>();
		services.AddSingleton<IAnonymousCodeGenerator, AnonymousCodeGenerator>();
		services.AddScoped<CognitiveLoad.Application.Telemetry.ISessionAccess, SessionAccess>();
		services.AddScoped<CognitiveLoad.Application.Telemetry.ITelemetryService, Telemetry.TelemetryService>();
		services.AddScoped<ITaskMetricService, TaskMetricService>();
		services.AddScoped<CognitiveLoad.Application.Analytics.IWorkloadTrainingService, WorkloadTrainingService>();
		services.AddSingleton<WorkloadTrainingSignal>();
		services.AddSingleton<CognitiveLoad.Application.Analytics.IWorkloadTrainingSignal>(AddSingletonAddInfrastructure);
		services.AddHostedService<WorkloadTrainingWorker>();
		services.AddScoped<IExperimentDatasetService, ExperimentDatasetService>();
		services.AddScoped<IAccountService, AccountService>();
		services.AddScoped<IInvitationService, InvitationService>();
		services.AddScoped<IParticipantGroupService, ParticipantGroupService>();
		services.AddScoped<IExperimentAudienceService, ExperimentAudienceService>();
		services.AddScoped<IParticipantAccountService, ParticipantAccountService>();
		services.AddScoped<IAccountAccessService, AccountAccessService>();
		services.AddScoped<ISessionStartService, SessionStartService>();
		return services;
	}

	#endregion


	#region Приватні методи

	private static IUnitOfWork AddScopedAddInfrastructure(IServiceProvider provider)
	{
		return provider.GetRequiredService<CognitiveLoadDbContext>();
	}

	private static Application.Analytics.IWorkloadTrainingSignal AddSingletonAddInfrastructure(IServiceProvider provider)
	{
		return provider.GetRequiredService<WorkloadTrainingSignal>();
	}

	#endregion
}
