using System.Threading.Channels;
using CognitiveLoad.Application.Analytics;

namespace CognitiveLoad.Infrastructure.Metrics;

public sealed class WorkloadTrainingSignal : IWorkloadTrainingSignal
{
	private readonly Channel<bool> pending = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { SingleReader = true,
		FullMode = BoundedChannelFullMode.DropWrite });

	#region Публічні методи

	/// <summary>
	/// Повідомляє про появу даних для перевірки необхідності перенавчання.
	/// </summary>
	public void NotifyDataChanged()
	{
		pending.Writer.TryWrite(true);
	}

	/// <summary>
	/// Зчитує всі доступні записи.
	/// </summary>
	public IAsyncEnumerable<bool> ReadAllAsync(CancellationToken ct)
	{
		return pending.Reader.ReadAllAsync(ct);
	}

	#endregion
}
