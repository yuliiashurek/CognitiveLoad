// archived native agent, браузерний модуль працює окремо
// using System.Text.Json;
// using CognitiveLoad.Contracts;
//
// namespace CognitiveLoad.TrackingAgent.Telemetry;
//
// /// <summary>Numeric-only disk spool. No method accepts a credential. A single transport worker owns disk operations.</summary>
// public sealed class NumericOutbox
// {
//     private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
//     private readonly string _directory;
//     private readonly object _gate = new();
//     private readonly object _diskGate = new();
//     private readonly Queue<GazeItem> _pending = new();
//     private long _next;
//     private long _dropped;
//     private const long MaxDiskBytes = 50 * 1024 * 1024;
//     public bool IsIncomplete { get; private set; }
//     public long HighestCommitted { get; private set; }
//     public long Dropped => Interlocked.Read(ref _dropped);
//
//     public NumericOutbox(string directory)
//     {
//         _directory = Path.GetFullPath(directory);
//         Directory.CreateDirectory(_directory);
//         var checkpoint = Path.Combine(_directory, "watermark.json");
//         HighestCommitted = File.Exists(checkpoint) ? JsonSerializer.Deserialize<long>(File.ReadAllText(checkpoint))  0;
//         var rows = BatchFiles().SelectMany(ReadBatch).ToArray();
//         _next = Math.Max(HighestCommitted, rows.Select(x => x.SequenceNumber).DefaultIfEmpty().Max()) + 1;
//         // A crash can lose the last, not-yet-spooled acquisition interval. Never label restart data as complete.
//         IsIncomplete = File.Exists(Path.Combine(_directory, "opened.json"));
//         WriteArtifact("opened.json", new { openedAt = DateTimeOffset.UtcNow });
//     }
//
//     public bool Add(Func<long, GazeItem> create)
//     {
//         lock (_gate)
//         {
//             if (_pending.Count >= 2000) { Interlocked.Increment(ref _dropped); IsIncomplete = true; return false; }
//             _pending.Enqueue(create(_next++));
//             return true;
//         }
//     }
//
//     public GazeItem[] Peek()
//     {
//         lock (_diskGate) {
//         PersistPending();
//         var combined = new List<GazeItem>(100);
//         foreach (var file in BatchFiles())
//         {
//             var candidate = ReadBatch(file);
//             if (combined.Count > 0 && combined.Count + candidate.Length > 100) break;
//             combined.AddRange(candidate);
//             if (combined.Count >= 100) break;
//         }
//         return [.. combined];
//         }
//     }
//
//     public bool PersistPending()
//     {
//         lock (_diskGate) {
//         GazeItem[] pending;
//         lock (_gate) pending = _pending.Take(100).ToArray();
//         if (pending.Length > 0)
//         {
//             if (Directory.EnumerateFiles(_directory).Sum(x => new FileInfo(x).Length) >= MaxDiskBytes)
//                 throw new IOException("Numeric outbox reached its 50 MiB limit. Stop acquisition and reconnect.");
//             var name = pending[0].SequenceNumber.ToString("D20") + ".batch.json";
//             WriteArtifact(name, pending);
//             lock (_gate) for (var i = 0; i < pending.Length; i++) _pending.Dequeue();
//         }
//         return pending.Length > 0;
//         }
//     }
//
//     public void Acknowledge(GazeItem[] batch, long highest)
//     {
//         lock (_diskGate) {
//         if (batch.Length == 0 || highest < batch[^1].SequenceNumber) throw new InvalidOperationException("Invalid batch acknowledgement.");
//         WriteArtifact("watermark.json", highest);
//         HighestCommitted = highest;
//         WriteArtifact("last-committed.json", batch);
//         foreach (var file in BatchFiles().ToArray())
//         {
//             var rows = ReadBatch(file);
//             if (rows.Length > 0 && rows[^1].SequenceNumber <= highest) File.Delete(file);
//         }
//         }
//     }
//
//     public void WriteArtifact<T>(string name, T value)
//     {
//         if (Path.GetFileName(name) != name) throw new ArgumentException("Artifact name must not contain a path.");
//         var path = Path.Combine(_directory, name);
//         var temporary = path + ".tmp";
//         var bytes = JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions);
//         using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
//         { stream.Write(bytes); stream.Flush(true); }
//         for (var attempt = 0; ; attempt++)
//         {
//             try
//             {
//                 if (File.Exists(path)) File.Replace(temporary, path, null, ignoreMetadataErrors true);
//                 else File.Move(temporary, path);
//                 break;
//             }
//             catch (Exception error) when (error is IOException or UnauthorizedAccessException && attempt < 10)
//             {
//                 Thread.Sleep(50 * (attempt + 1));
//             }
//         }
//     }
//     public T? ReadArtifact<T>(string name) => File.Exists(Path.Combine(_directory, name))
//         ? JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(_directory, name)), JsonOptions)  default;
//     public void MarkSealed() => File.Delete(Path.Combine(_directory, "opened.json"));
//     private IEnumerable<string> BatchFiles() => Directory.EnumerateFiles(_directory, "*.batch.json").OrderBy(x => x, StringComparer.Ordinal);
//     private static GazeItem[] ReadBatch(string path) => JsonSerializer.Deserialize<GazeItem[]>(File.ReadAllText(path), JsonOptions)
//         ?? throw new InvalidDataException("Invalid numeric outbox batch.");
// }
