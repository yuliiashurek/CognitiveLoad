using CognitiveLoad.Application.Analytics;
using CognitiveLoad.Infrastructure.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CognitiveLoad.IntegrationTests;

public sealed class WorkloadTrainingWorkerTests
{
	private sealed class Training : IWorkloadTrainingService
	{
		public int Calls;
		public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public TaskCompletionSource Second { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);


		#region Публічні методи

		/// <summary>
		/// Виконує заплановану обробку даних.
		/// </summary>
		public async Task RunAsync(CancellationToken ct)
		{
			if (Interlocked.Increment(ref Calls) == 1)
			{
				Started.TrySetResult();
				await Release.Task.WaitAsync(ct);
			}
			else
			{
				Second.TrySetResult();
			}
		}

		/// <summary>
		/// Повертає історію навчання та перевірки моделей.
		/// </summary>
		public Task<IReadOnlyList<WorkloadVersionView>> HistoryAsync(Guid id, CancellationToken ct)
		{
			throw new NotSupportedException();
		}

		#endregion
	}


	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Worker_waits_for_data_and_coalesces_changes_during_training».
	/// </summary>
	[Fact]
	public async Task Worker_waits_for_data_and_coalesces_changes_during_training()
	{
		var training = new Training();
		var signal = new WorkloadTrainingSignal();
		await using var services = new ServiceCollection().AddSingleton<IWorkloadTrainingService>(training)
			.BuildServiceProvider();
		using var worker = new WorkloadTrainingWorker(services.GetRequiredService<IServiceScopeFactory>(),
			NullLogger<WorkloadTrainingWorker>.Instance, signal);
		await worker.StartAsync(default);
		Assert.Equal(0, training.Calls);
		signal.NotifyDataChanged();
		await training.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
		for (var i = 0; i < 20; i++)
		{
			signal.NotifyDataChanged();
		}

		training.Release.TrySetResult();
		await training.Second.Task.WaitAsync(TimeSpan.FromSeconds(5));
		await worker.StopAsync(default);
		Assert.Equal(2, training.Calls);
	}

	#endregion
}
