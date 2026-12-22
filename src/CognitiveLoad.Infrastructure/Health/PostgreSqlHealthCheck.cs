using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CognitiveLoad.Infrastructure.Health;

public sealed class PostgreSqlHealthCheck(CognitiveLoadDbContext dbContext) : IHealthCheck
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє доступність залежностей застосунку.
	/// </summary>
	public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context,
		CancellationToken cancellationToken = default)
	{
		try
		{
			return await dbContext.Database.CanConnectAsync(cancellationToken) ? HealthCheckResult.Healthy("PostgreSQL is reachable.") : HealthCheckResult.Unhealthy("PostgreSQL is not reachable.");
		}
		catch (Exception exception)
		{
			return HealthCheckResult.Unhealthy("PostgreSQL health check failed.", exception);
		}
	}

	#endregion
}
