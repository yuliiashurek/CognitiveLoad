// archived native agent, браузерний модуль працює окремо
// using System.Collections.Concurrent;
// using CognitiveLoad.TrackingAgent.Runtime;
//
// namespace CognitiveLoad.TrackingAgent.Tests.Calibration;
//
// public sealed class HighGuiDispatcherTests
// {
//     [Fact]
//     public async Task Commands_pump_and_cleanup_share_one_thread_despite_async_callers()
//     {
//         var threads = new ConcurrentBag<int>();
//         var pumpCount = 0;
//         var dispatcher = new HighGuiDispatcher(
//             () => { threads.Add(Environment.CurrentManagedThreadId); Interlocked.Increment(ref pumpCount); return -1; },
//             () => threads.Add(Environment.CurrentManagedThreadId));
//
//         for (var index = 0; index < 9; index++)
//         {
//             var before = Volatile.Read(ref pumpCount);
//             await Task.Run(async () => await dispatcher.InvokeAsync(() => threads.Add(Environment.CurrentManagedThreadId)));
//             Assert.True(Volatile.Read(ref pumpCount) > before);
//         }
//         await dispatcher.DisposeAsync();
//         Assert.Single(threads.Distinct());
//     }
//
//     [Fact]
//     public async Task Slow_inference_does_not_block_event_pump_or_next_display_command()
//     {
//         var pumpCount = 0;
//         await using var dispatcher = new HighGuiDispatcher(
//             () => { Interlocked.Increment(ref pumpCount); return -1; }, () => { });
//         var releaseInference = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
//         var inference = Task.Run(async () => await releaseInference.Task);
//         try
//         {
//             await dispatcher.InvokeAsync(() => { }).WaitAsync(TimeSpan.FromSeconds(2));
//             var before = Volatile.Read(ref pumpCount);
//             await Task.Delay(150);
//             await dispatcher.InvokeAsync(() => { }).WaitAsync(TimeSpan.FromSeconds(2));
//             Assert.True(Volatile.Read(ref pumpCount) > before);
//             Assert.False(inference.IsCompleted);
//         }
//         finally { releaseInference.TrySetResult(); await inference; }
//     }
//
//     [Fact]
//     public async Task Failing_ui_command_faults_pending_and_future_commands_instead_of_hanging()
//     {
//         await using var dispatcher = new HighGuiDispatcher(() => -1, () => { });
//         await Assert.ThrowsAsync<InvalidOperationException>(() => dispatcher.InvokeAsync(() => throw new InvalidOperationException("test")));
//         await Assert.ThrowsAnyAsync<Exception>(() => dispatcher.InvokeAsync(() => { }));
//     }
// }
