using CognitiveLoad.Application.Analytics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CognitiveLoad.Infrastructure.Metrics;

public class WorkloadTrainingWorker(IServiceScopeFactory scopes, ILogger<WorkloadTrainingWorker> logger,
	WorkloadTrainingSignal signal) : BackgroundService
{

	#region Захищені методи

	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		await foreach (var _ in signal.ReadAllAsync(stoppingToken))
		{
			try
			{
				await using var scope = scopes.CreateAsyncScope();
				await scope.ServiceProvider.GetRequiredService<IWorkloadTrainingService>().RunAsync(stoppingToken);
			}
			catch (OperationCanceledException)when (stoppingToken.IsCancellationRequested)
			{
				return;
			}
			catch (Exception error)
			{
				logger.LogError(error, "Workload training iteration failed; active models remain unchanged.");
			}
		}
	}

	#endregion
}
