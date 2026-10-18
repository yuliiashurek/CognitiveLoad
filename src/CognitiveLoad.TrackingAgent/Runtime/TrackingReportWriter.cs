// archived native agent, браузерний модуль працює окремо
// using System.Text.Json;
// using CognitiveLoad.TrackingAgent.Configuration;
// using CognitiveLoad.TrackingAgent.Tracking;
// using Microsoft.Extensions.Options;
//
// namespace CognitiveLoad.TrackingAgent.Runtime;
//
// public sealed class TrackingReportWriter(
//     IOptions<TrackingAgentOptions> options,
//     ILogger<TrackingReportWriter> logger)
// {
//     private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
//     {
//         WriteIndented = true
//     };
//
//     private readonly TrackingAgentOptions _options = options.Value;
//
//     public async Task<string> WriteAsync(TrackingSpikeReport report, CancellationToken cancellationToken)
//     {
//         var directory = Path.GetFullPath(_options.ReportDirectory, FindRepositoryRoot());
//         Directory.CreateDirectory(directory);
//         var path = Path.Combine(directory, $"tracking-spike-{report.StartedAt:yyyyMMdd-HHmmss}.json");
//         await using var stream = File.Create(path);
//         await JsonSerializer.SerializeAsync(stream, report, JsonOptions, cancellationToken);
//         logger.LogInformation("Tracking spike report written to {ReportPath}. No webcam frames were persisted.", path);
//         return path;
//     }
//
//     private static string FindRepositoryRoot()
//     {
//         DirectoryInfo? directory = new(Directory.GetCurrentDirectory());
//         while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CognitiveLoad.sln")))
//         {
//             directory = directory.Parent;
//         }
//
//         return directory?.FullName ?? Directory.GetCurrentDirectory();
//     }
// }
