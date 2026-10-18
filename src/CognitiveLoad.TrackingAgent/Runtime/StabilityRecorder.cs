// archived native agent, браузерний модуль працює окремо
// using CognitiveLoad.TrackingAgent.Tracking;
//
// namespace CognitiveLoad.TrackingAgent.Runtime;
//
// public sealed class StabilityRecorder
// {
//     private readonly List<StabilityConditionResult> _results = [];
//     private readonly List<RawGazeSample> _samples = [];
//     private DateTimeOffset _startedAt;
//
//     public string? ActiveCondition { get; private set; }
//
//     public TimeSpan Duration { get; } = TimeSpan.FromSeconds(10);
//
//     public IReadOnlyList<StabilityConditionResult> Results => _results;
//
//     public void Start(string condition)
//     {
//         FinishActive();
//         ActiveCondition = condition;
//         _startedAt = DateTimeOffset.UtcNow;
//         _samples.Clear();
//     }
//
//     public void Observe(RawGazeSample sample)
//     {
//         if (ActiveCondition is null)
//         {
//             return;
//         }
//
//         _samples.Add(sample);
//         if (DateTimeOffset.UtcNow - _startedAt >= Duration)
//         {
//             FinishActive();
//         }
//     }
//
//     public void FinishActive()
//     {
//         if (ActiveCondition is null)
//         {
//             return;
//         }
//
//         var valid = _samples.Where(sample => sample.IsValid).ToArray();
//         _results.Add(new StabilityConditionResult(
//             ActiveCondition,
//             _samples.Count,
//             _samples.Count == 0 ? 100  (_samples.Count - valid.Length) * 100d / _samples.Count,
//             valid.Length == 0 ? 0  valid.Average(sample => sample.FaceConfidence ?? 0)));
//         ActiveCondition = null;
//         _samples.Clear();
//     }
// }
