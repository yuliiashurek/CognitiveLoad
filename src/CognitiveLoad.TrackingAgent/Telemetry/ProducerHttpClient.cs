// archived native agent, браузерний модуль працює окремо
// using System.Diagnostics;
// using System.Net.Http.Headers;
// using System.Net.Http.Json;
// using System.Text;
// using System.Text.Json;
// using CognitiveLoad.Contracts;
//
// namespace CognitiveLoad.TrackingAgent.Telemetry;
//
// public sealed record AgentConnection(string ApiBaseUrl, Guid SessionId, Guid SessionInterfaceExecutionId,
//     Guid ProducerStreamId, string ProducerType, string RawToken, DateTimeOffset ExpiresAt,
//     Guid? SessionTaskExecutionId = null);
//
// public sealed class ProducerHttpClient  IDisposable
// {
//     private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
//     private readonly HttpClient _http;
//     public ProducerHttpClient(AgentConnection connection, string allowedOrigin)
//     {
//         if (!Uri.TryCreate(connection.ApiBaseUrl, UriKind.Absolute, out var uri) || uri.Scheme != "https"
//             || uri.GetLeftPart(UriPartial.Authority) != allowedOrigin || connection.ApiBaseUrl.TrimEnd('/') != allowedOrigin
//             || connection.ProducerType != "EyeTracking" || connection.SessionId == Guid.Empty
//             || connection.SessionInterfaceExecutionId == Guid.Empty || connection.ProducerStreamId == Guid.Empty
//             || !System.Text.RegularExpressions.Regex.IsMatch(connection.RawToken ?? "", "^[A-Za-z0-9_-]{43}$"))
//             throw new InvalidOperationException("Invalid scoped connection. Check the configured API origin.");
//         _http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
//         { BaseAddress = new Uri(allowedOrigin + "/api/telemetry/streams/" + connection.ProducerStreamId + "/"), Timeout = TimeSpan.FromSeconds(10) };
//         _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", connection.RawToken);
//     }
//     public async Task<T> PostAsync<T>(string path, object body, CancellationToken ct)
//     {
//         for (var attempt = 0; ; attempt++)
//         {
//             try
//             {
//                 using var response = await _http.PostAsJsonAsync(path, body, JsonOptions, ct);
//                 if ((int)response.StatusCode == 429 || (int)response.StatusCode >= 500) throw new HttpRequestException("Transient telemetry failure.");
//                 if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"Telemetry HTTP {(int)response.StatusCode}. Reconnect on 401; do not discard the numeric outbox.");
//                 return (await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct))!;
//             }
//             catch (Exception error) when ((error is HttpRequestException || error is TaskCanceledException) && !ct.IsCancellationRequested)
//             {
//                 await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(30000, 1000 * Math.Pow(2, Math.Min(attempt, 5))) * (0.75 + Random.Shared.NextDouble() / 2)), ct);
//             }
//         }
//     }
//     public static long MonotonicUs() => (long)(Stopwatch.GetTimestamp() * (1000000d / Stopwatch.Frequency));
//     public static AgentConnection ReadHiddenConnection()
//     {
//         Console.WriteLine("Paste the scoped connection bundle, then Enter (input is hidden). Esc cancels. Do NOT pass it as a command argument.");
//         var text = new StringBuilder();
//         while (true)
//         {
//             var key = Console.ReadKey(intercept true);
//             if (key.Key == ConsoleKey.Escape) throw new OperationCanceledException();
//             if (key.Key == ConsoleKey.Enter) break;
//             if (key.Key == ConsoleKey.Backspace) { if (text.Length > 0) text.Length--; }
//             else if (!char.IsControl(key.KeyChar)) text.Append(key.KeyChar);
//             if (text.Length > 4096) throw new InvalidOperationException("Connection bundle too large.");
//         }
//         Console.WriteLine("Connection received (not logged or saved).");
//         try { return JsonSerializer.Deserialize<AgentConnection>(text.ToString(), JsonOptions) ?? throw new InvalidOperationException("Empty connection."); }
//         catch (JsonException) { throw new InvalidOperationException("Invalid connection JSON."); }
//         finally { text.Clear(); }
//     }
//     public void Dispose() => _http.Dispose();
// }
