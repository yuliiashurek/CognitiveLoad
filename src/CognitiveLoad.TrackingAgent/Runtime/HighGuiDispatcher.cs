// archived native agent, браузерний модуль працює окремо
// using System.Collections.Concurrent;
// using OpenCvSharp;
//
// namespace CognitiveLoad.TrackingAgent.Runtime;
//
// /// <summary>Owns all HighGUI calls on one OS thread; capture and inference never run here.</summary>
// public sealed class HighGuiDispatcher  IAsyncDisposable
// {
//     private readonly BlockingCollection<Command> _commands = new();
//     private readonly ConcurrentQueue<int> _keys = new();
//     private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
//     private readonly Func<int> _pollKey;
//     private readonly Action _cleanup;
//     private readonly Dictionary<string, Mat> _images = [];
//     private readonly Thread _thread;
//     private Exception? _failure;
//
//     public HighGuiDispatcher()  this(() => Cv2.WaitKey(1), Cv2.DestroyAllWindows) { }
//
//     // Injectable event pump permits headless thread-affinity and slow-worker tests.
//     public HighGuiDispatcher(Func<int> pollKey, Action cleanup)
//     {
//         _pollKey = pollKey;
//         _cleanup = cleanup;
//         _thread = new Thread(Run) { Name = "Tracking HighGUI owner", IsBackground = true };
//         _thread.Start();
//     }
//
//     public Task InvokeAsync(Action action)
//     {
//         var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
//         if (_failure is not null)
//         {
//             return Task.FromException(_failure);
//         }
//         try { _commands.Add(new Command(action, completion)); }
//         catch (InvalidOperationException) { completion.TrySetException(new ObjectDisposedException(nameof(HighGuiDispatcher))); }
//         return completion.Task;
//     }
//
//     public Task ShowAsync(string name, Mat image) => InvokeAsync(() =>
//     {
//         var retained = image.Clone();
//         try { Cv2.ImShow(name, retained); }
//         catch { retained.Dispose(); throw; }
//         if (_images.Remove(name, out var previous)) { previous.Dispose(); }
//         _images[name] = retained;
//     });
//
//     public Task CloseAsync(string name) => InvokeAsync(() =>
//     {
//         Cv2.DestroyWindow(name);
//         if (_images.Remove(name, out var image)) { image.Dispose(); }
//     });
//
//     public int ReadKey() => _keys.TryDequeue(out var key) ? key  -1;
//
//     private void Run()
//     {
//         Command? current = null;
//         try
//         {
//             while (!_commands.IsCompleted)
//             {
//                 if (_commands.TryTake(out current, 8)) { current.Action(); }
//                 var key = _pollKey();
//                 if (key >= 0) { _keys.Enqueue(key); }
//                 // Completion acknowledges submission AND a native event-pump pass.
//                 current?.Completion.TrySetResult();
//                 current = null;
//             }
//         }
//         catch (Exception exception)
//         {
//             _failure = exception;
//             current?.Completion.TrySetException(exception);
//             _commands.CompleteAdding();
//             while (_commands.TryTake(out var pending)) { pending.Completion.TrySetException(exception); }
//         }
//         finally
//         {
//             try { _cleanup(); }
//             catch (Exception exception) { _failure ??= exception; }
//             foreach (var image in _images.Values) { image.Dispose(); }
//             _images.Clear();
//             _stopped.TrySetResult();
//         }
//     }
//
//     public async ValueTask DisposeAsync()
//     {
//         _commands.CompleteAdding();
//         await _stopped.Task;
//     }
//
//     private sealed record Command(Action Action, TaskCompletionSource Completion);
// }
