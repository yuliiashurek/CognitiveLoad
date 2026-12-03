using System.Threading.Channels;
using CognitiveLoad.Application.Analytics;

namespace CognitiveLoad.Infrastructure.Metrics;

public sealed class WorkloadTrainingSignal : IWorkloadTrainingSignal
{
	private readonly Channel<bool> pending = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
	{
		SingleReader = true,
		FullMode = BoundedChannelFullMode.DropWrite
	});

	public void NotifyDataChanged() => pending.Writer.TryWrite(true);
	public IAsyncEnumerable<bool> ReadAllAsync(CancellationToken ct) => pending.Reader.ReadAllAsync(ct);
}
