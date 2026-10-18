// archived native agent, браузерний модуль працює окремо
// using System.Diagnostics;
// using CognitiveLoad.TrackingAgent.Calibration;
// using CognitiveLoad.TrackingAgent.Tracking;
//
// namespace CognitiveLoad.TrackingAgent.Runtime;
//
// public sealed class RuntimeBenchmark
// {
//     private readonly Process _process = Process.GetCurrentProcess();
//     private readonly DateTimeOffset _startedAt = DateTimeOffset.UtcNow;
//     private readonly TimeSpan _startedCpu;
//     private readonly List<double> _latencies = [];
//     private int _attempts;
//     private int _valid;
//
//     public RuntimeBenchmark() => _startedCpu = _process.TotalProcessorTime;
//
//     public DateTimeOffset StartedAt => _startedAt;
//
//     public void Observe(RawGazeSample sample)
//     {
//         _attempts++;
//         _latencies.Add(sample.InferenceLatencyMilliseconds);
//         if (sample.IsValid)
//         {
//             _valid++;
//         }
//     }
//
//     public RuntimeMetrics Complete(IFrameSource source)
//     {
//         _process.Refresh();
//         var duration = Math.Max((DateTimeOffset.UtcNow - _startedAt).TotalSeconds, 0.001);
//         var cpu = (_process.TotalProcessorTime - _startedCpu).TotalSeconds /
//             (duration * Environment.ProcessorCount) * 100;
//         var ordered = _latencies.Order().ToArray();
//         return new RuntimeMetrics(
//             (int)source.CapturedFrameCount,
//             _attempts,
//             _valid,
//             source.DroppedFrameCount,
//             duration,
//             source.CapturedFrameCount / duration,
//             _attempts / duration,
//             ordered.Length == 0 ? 0  ordered.Average(),
//             ordered.Length == 0 ? 0  CalibrationMetrics.Percentile(ordered, 0.95),
//             cpu,
//             _process.WorkingSet64,
//             _attempts == 0 ? 100  (_attempts - _valid) * 100d / _attempts);
//     }
// }
