// archived native agent, браузерний модуль працює окремо
// using CognitiveLoad.TrackingAgent.Runtime;
//
// namespace CognitiveLoad.TrackingAgent;
//
// public sealed class Worker(
//     ILogger<Worker> logger,
//     TrackingSpikeRunner runner,
//     CognitiveLoad.TrackingAgent.Telemetry.TelemetryAgentRunner telemetry,
//     Microsoft.Extensions.Options.IOptions<CognitiveLoad.TrackingAgent.Configuration.TrackingAgentOptions> options,
//     IHostApplicationLifetime lifetime)  BackgroundService
// {
//     protected override async Task ExecuteAsync(CancellationToken stoppingToken)
//     {
//         try
//         {
//             if (options.Value.TelemetryEnabled) await telemetry.RunAsync(stoppingToken);
//             else await runner.RunAsync(stoppingToken);
//         }
//         catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
//         {
//             logger.LogInformation("Tracking Agent stopped.");
//         }
//         catch (Exception exception)
//         {
//             logger.LogCritical(exception, "Tracking Agent spike failed.");
//             Environment.ExitCode = 1;
//         }
//         finally
//         {
//             lifetime.StopApplication();
//         }
//     }
// }
