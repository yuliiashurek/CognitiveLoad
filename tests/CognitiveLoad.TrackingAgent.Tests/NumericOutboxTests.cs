// archived native agent, браузерний модуль працює окремо
// using CognitiveLoad.Contracts;
// using CognitiveLoad.TrackingAgent.Telemetry;
//
// namespace CognitiveLoad.TrackingAgent.Tests;
//
// public sealed class NumericOutboxTests
// {
//     private static GazeItem Item(long sequence) => new(Guid.NewGuid(), sequence, Guid.NewGuid(), DateTimeOffset.UtcNow,
//         sequence, sequence, 0.1, 0.2, 0.9, true, null, 10, null, null, null, null, null, null);
//     [Fact]
//     public void Restart_and_lost_ack_preserve_identity_and_sequence()
//     {
//         var folder = Path.Combine(Path.GetTempPath(), "cognitive-outbox-test-" + Guid.NewGuid().ToString("N"));
//         try {
//             var first = new NumericOutbox(folder);
//             first.Add(Item);
//             var original = first.Peek();
//             var restarted = new NumericOutbox(folder);
//             Assert.Equal(original, restarted.Peek());
//             Assert.True(restarted.IsIncomplete);
//             restarted.Acknowledge(original, 1);
//             restarted.Add(Item);
//             Assert.Equal(2, restarted.Peek()[0].SequenceNumber);
//             Assert.All(Directory.GetFiles(folder), file => Assert.DoesNotContain("rawToken", File.ReadAllText(file), StringComparison.OrdinalIgnoreCase));
//         } finally { Directory.Delete(folder, recursive: true); }
//     }
//     [Fact]
//     public void Acknowledgement_does_not_delete_newer_numeric_batch()
//     {
//         var folder = Path.Combine(Path.GetTempPath(), "cognitive-outbox-test-" + Guid.NewGuid().ToString("N"));
//         try {
//             var box = new NumericOutbox(folder);
//             box.Add(Item);
//             var first = box.Peek();
//             box.Add(Item);
//             box.PersistPending();
//             box.Acknowledge(first, 1);
//             Assert.Equal(2, box.Peek()[0].SequenceNumber);
//         } finally { Directory.Delete(folder, recursive: true); }
//     }
//
//     [Fact]
//     public void Peek_compacts_whole_small_files_and_acknowledgement_deletes_all_committed_files()
//     {
//         var folder = Path.Combine(Path.GetTempPath(), "cognitive-outbox-test-" + Guid.NewGuid().ToString("N"));
//         try {
//         {
//             var box = new NumericOutbox(folder);
//             for (var group = 0; group < 10; group++)
//             {
//                 for (var item = 0; item < 7; item++) box.Add(Item);
//                 box.PersistPending();
//             }
//             var compacted = box.Peek();
//             Assert.Equal(70, compacted.Length);
//             box.Acknowledge(compacted, 70);
//             Assert.Empty(Directory.GetFiles(folder, "*.batch.json"));
//         }
//         } finally { Directory.Delete(folder, recursive: true); }
//     }
// }
