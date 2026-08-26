using CognitiveLoad.TrackingAgent.Configuration;
using Microsoft.Extensions.Options;

namespace CognitiveLoad.TrackingAgent;

public sealed class Worker(
    ILogger<Worker> logger,
    IOptions<TrackingAgentOptions> options) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation(
            "Tracking Agent {AgentId} started. Webcam and eye-tracking sources are not implemented yet.",
            options.Value.AgentId);

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}
