using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Application.Telemetry;
using CognitiveLoad.Contracts;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Domain.Telemetry;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Telemetry;

internal sealed class TelemetryService(CognitiveLoadDbContext db, IAccessTokenService tokens, TimeProvider clock) : ITelemetryService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private DateTimeOffset Now => clock.GetUtcNow();
    private static DateTimeOffset MicrosecondPrecision(DateTimeOffset value) => new(value.UtcTicks / 10 * 10, TimeSpan.Zero);
    public async Task<IReadOnlyList<TelemetryStreamView>> ListAsync(Guid sessionId, CancellationToken ct) =>
        (await db.Set<TelemetryStream>().AsNoTracking().Where(x => x.SessionId == sessionId).ToListAsync(ct))
        .Select(x => new TelemetryStreamView(x.Id, x.SessionInterfaceExecutionId, x.ProducerType.ToString(), x.Status.ToString(), x.HighestAcceptedSequence, x.IsIncomplete)).ToArray();
    private static void Require(bool condition, string message, int status = 400)
    { if (!condition) throw new TelemetryRequestException(status, message); }

    public async Task<ProducerConnection> RegisterAsync(Guid sessionId, Guid executionId, StreamRegistration body, CancellationToken ct)
    {
        Require(body.ProducerStreamId != Guid.Empty && body.ProducerVersion?.Length is > 0 and <= 80, "Invalid stream registration.");
        Require(Enum.TryParse<ProducerType>(body.ProducerType, true, out var type) && Enum.IsDefined(type), "Unknown producer type.");
        var execution = await db.SessionInterfaceExecutions.SingleOrDefaultAsync(x => x.Id == executionId && x.SessionId == sessionId, ct);
        Require(execution is not null, "Execution not found.", 404);
        var session = await db.Sessions.SingleAsync(x => x.Id == sessionId, ct);
        Require(session.Status == SessionStatus.InProgress && execution!.Status is InterfaceExecutionStatus.Pending or InterfaceExecutionStatus.InProgress, "Execution unavailable.", 410);
        var stream = await db.Set<TelemetryStream>().SingleOrDefaultAsync(x => x.Id == body.ProducerStreamId, ct);
        if (stream is not null)
            Require(stream.SessionId == sessionId && stream.SessionInterfaceExecutionId == executionId && stream.ProducerType == type, "Stream identifier conflict.", 409);
        else
        {
            Require(!await db.Set<TelemetryStream>().AnyAsync(x => x.SessionInterfaceExecutionId == executionId && x.ProducerType == type
                && (x.Status == TelemetryStreamStatus.Prepared || x.Status == TelemetryStreamStatus.Active || x.Status == TelemetryStreamStatus.Stopping), ct), "An open stream already exists.", 409);
            stream = new TelemetryStream(body.ProducerStreamId, sessionId, executionId, type, body.ProducerVersion!, Now);
            db.Add(stream);
        }
        Require(stream.Status is TelemetryStreamStatus.Prepared or TelemetryStreamStatus.Active, "Stream is closing.", 410);
        return await IssueProducerAsync(stream, ct);
    }

    public async Task<ProducerConnection> RotateAsync(Guid sessionId, Guid streamId, CancellationToken ct)
    {
        var stream = await db.Set<TelemetryStream>().SingleOrDefaultAsync(x => x.Id == streamId && x.SessionId == sessionId, ct);
        Require(stream is not null && stream.Status is TelemetryStreamStatus.Prepared or TelemetryStreamStatus.Active or TelemetryStreamStatus.Stopping, "Stream unavailable.", 410);
        Require(await db.Sessions.AnyAsync(x => x.Id == sessionId && x.Status == SessionStatus.InProgress, ct), "Session closed.", 410);
        return await IssueProducerAsync(stream!, ct);
    }

    private async Task<ProducerConnection> IssueProducerAsync(TelemetryStream stream, CancellationToken ct)
    {
        foreach (var previous in await db.Set<TelemetryProducerCredential>().Where(x => x.TelemetryStreamId == stream.Id && x.RevokedAt == null).ToListAsync(ct))
            previous.Revoke(Now);
        var raw = tokens.Generate();
        var expires = Now.AddMinutes(30);
        db.Add(new TelemetryProducerCredential { TelemetryStreamId = stream.Id, TokenHash = tokens.Hash(raw), CreatedAt = Now, ExpiresAt = expires });
        await db.SaveChangesAsync(ct);
        return new ProducerConnection(stream.SessionId, stream.SessionInterfaceExecutionId, stream.Id, stream.ProducerType.ToString(), raw, expires);
    }

    public async Task RequestStopAsync(Guid sessionId, Guid executionId, CancellationToken ct)
    {
        Require(await db.SessionInterfaceExecutions.AnyAsync(x => x.Id == executionId && x.SessionId == sessionId && x.Status == InterfaceExecutionStatus.InProgress, ct), "Execution must be active.", 409);
        foreach (var stream in await db.Set<TelemetryStream>().Where(x => x.SessionInterfaceExecutionId == executionId).ToListAsync(ct))
            stream.RequestStop(Now);
        await db.SaveChangesAsync(ct);
    }

    // All admission/commit operations lock in the same order as lifecycle mutations.
    private async Task<T> WithProducerAsync<T>(Guid id, string raw, Func<TelemetryStream, Task<T>> operation, CancellationToken ct, bool allowClosed = false)
    {
        Require(!string.IsNullOrWhiteSpace(raw) && raw.Length <= 128, "Producer credential required.", 401);
        var hash = tokens.Hash(raw);
        var grant = await db.Set<TelemetryProducerCredential>().AsNoTracking().SingleOrDefaultAsync(x => x.TokenHash == hash, ct);
        Require(grant is not null && grant.RevokedAt == null && grant.ExpiresAt > Now && grant.Scope == "telemetry:write", "Invalid or expired producer credential.", 401);
        Require(grant!.TelemetryStreamId == id, "Wrong producer stream.", 403);
        var identity = await db.Set<TelemetryStream>().AsNoTracking().SingleAsync(x => x.Id == id, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var sessionId = identity.SessionId;
        var executionId = identity.SessionInterfaceExecutionId;
        var session = await db.Sessions.FromSqlInterpolated($"SELECT * FROM sessions WHERE id = {sessionId} FOR UPDATE").SingleAsync(ct);
        var execution = await db.SessionInterfaceExecutions.FromSqlInterpolated($"SELECT * FROM session_interface_executions WHERE id = {executionId} FOR UPDATE").SingleAsync(ct);
        var stream = await db.Set<TelemetryStream>().FromSqlInterpolated($"SELECT * FROM telemetry_streams WHERE id = {id} FOR UPDATE").SingleAsync(ct);
        // Recheck after waiting for locks: a concurrent token rotation may have revoked the initial grant.
        Require(await db.Set<TelemetryProducerCredential>().AnyAsync(x => x.Id == grant.Id && x.RevokedAt == null && x.ExpiresAt > Now, ct), "Credential revoked.", 401);
        if (!allowClosed)
            Require(session.Status == SessionStatus.InProgress && execution.Status is InterfaceExecutionStatus.Pending or InterfaceExecutionStatus.InProgress
                && stream.Status is not (TelemetryStreamStatus.Sealed or TelemetryStreamStatus.Revoked), "Telemetry is closed.", 410);
        if (session.Status == SessionStatus.InProgress && execution.Status == InterfaceExecutionStatus.InProgress)
            stream.Activate(Now);
        var result = await operation(stream);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    private static StreamAcknowledgement State(TelemetryStream stream) => new(stream.Status.ToString(),
        stream.Status == TelemetryStreamStatus.Active ? "continue" : stream.Status == TelemetryStreamStatus.Prepared ? "wait" : "stop", stream.HighestAcceptedSequence);

    public Task<StreamAcknowledgement> HeartbeatAsync(Guid id, string token, CancellationToken ct) =>
        WithProducerAsync(id, token, s => Task.FromResult(State(s)), ct, true);

    public Task<StreamAcknowledgement> SealAsync(Guid id, string token, SealRequest body, CancellationToken ct) =>
        WithProducerAsync(id, token, s => { s.Seal(body.FinalSequenceNumber, body.IsIncomplete, Now); return Task.FromResult(State(s)); }, ct, true);

    public async Task RegisterEpochAsync(Guid id, string token, EpochRegistration body, CancellationToken ct) =>
        await WithProducerAsync(id, token, async s => {
            body = body with { ClientWallClockAt = MicrosecondPrecision(body.ClientWallClockAt) };
            Require(body.Id != Guid.Empty && body.ClientMonotonicMicroseconds >= 0 && body.Kind is "document" or "agent-process" or "service-worker", "Invalid clock epoch.");
            Require(body.TimeOriginUnixMs is null || double.IsFinite(body.TimeOriginUnixMs.Value), "Invalid time origin.");
            var previous = await db.Set<TelemetryClockEpoch>().FindAsync([body.Id], ct);
            if (previous is not null)
                Require(previous.TelemetryStreamId == id && previous.Kind == body.Kind && previous.ClientWallClockAt == body.ClientWallClockAt
                    && previous.ClientMonotonicMicroseconds == body.ClientMonotonicMicroseconds && previous.TimeOriginUnixMs == body.TimeOriginUnixMs, "Clock epoch conflict.", 409);
            else db.Add(new TelemetryClockEpoch { Id = body.Id, TelemetryStreamId = id, Kind = body.Kind,
                ClientWallClockAt = body.ClientWallClockAt, ClientMonotonicMicroseconds = body.ClientMonotonicMicroseconds,
                TimeOriginUnixMs = body.TimeOriginUnixMs, ServerReceivedAt = Now });
            return true;
        }, ct);

    public Task<ClockProbeReply> ProbeAsync(Guid id, string token, ClockProbeRequest body, CancellationToken ct) =>
        WithProducerAsync(id, token, async s => {
            body = body with { ClientSentAt = MicrosecondPrecision(body.ClientSentAt) };
            Require(body.Id != Guid.Empty && body.ClientSentMonotonicUs >= 0, "Invalid clock probe.");
            await EnsureEpochAsync(id, body.ClockEpochId, ct);
            var row = await db.Set<ClockProbeObservation>().FindAsync([body.Id], ct);
            if (row is null) {
                row = new ClockProbeObservation { Id = body.Id, TelemetryStreamId = id, ClockEpochId = body.ClockEpochId,
                    ClientSentAt = body.ClientSentAt, ClientSentMonotonicUs = body.ClientSentMonotonicUs,
                    ServerReceivedAt = Now, ServerSentAt = Now };
                db.Add(row);
            } else Require(row.TelemetryStreamId == id && row.ClockEpochId == body.ClockEpochId && row.ClientSentAt == body.ClientSentAt
                && row.ClientSentMonotonicUs == body.ClientSentMonotonicUs, "Probe conflict.", 409);
            return new ClockProbeReply(row.Id, row.ServerReceivedAt, row.ServerSentAt);
        }, ct);

    public async Task AckProbeAsync(Guid id, Guid probeId, string token, ClockProbeAck body, CancellationToken ct) =>
        await WithProducerAsync(id, token, async s => {
            var row = await db.Set<ClockProbeObservation>().SingleOrDefaultAsync(x => x.Id == probeId && x.TelemetryStreamId == id, ct);
            Require(row is not null, "Probe not found.", 404);
            row!.Acknowledge(MicrosecondPrecision(body.ClientReceivedAt), body.ClientReceivedMonotonicUs); return true;
        }, ct);

    public async Task RegisterCalibrationAsync(Guid id, string token, CalibrationArtifact body, CancellationToken ct) =>
        await WithProducerAsync(id, token, async s => {
            Require(s.ProducerType == ProducerType.EyeTracking, "EyeTracking credential required.", 403);
            Require(body.Id != Guid.Empty && body.ModelType is "affine-v1" or "polynomial2-v1", "Unsupported calibration artifact.");
            var expected = body.ModelType == "affine-v1" ? new[] { "1", "yaw", "pitch" } : ["1", "yaw", "pitch", "yaw*yaw", "yaw*pitch", "pitch*pitch"];
            Require(body.FeatureOrder is not null && body.FeatureOrder.SequenceEqual(expected)
                && body.XCoefficients?.Length == expected.Length && body.YCoefficients?.Length == expected.Length, "Invalid calibration coefficients/features.");
            Require(body.XCoefficients!.All(double.IsFinite) && body.YCoefficients!.All(double.IsFinite)
                && body.ScreenWidth > 0 && body.ScreenHeight > 0 && body.GazeModelId?.Length is > 0 and <= 150
                && body.PreprocessingVersion?.Length is > 0 and <= 150, "Invalid calibration metadata.");
            Require(System.Text.RegularExpressions.Regex.IsMatch(body.GazeModelSha256 ?? "", "^[a-f0-9]{64}$"), "Model SHA-256 is required.");
            Require(body.QualityMetadata.ValueKind == JsonValueKind.Object, "Calibration QC metadata required.");
            var hash = Hash(body);
            var previous = await db.Set<CalibrationRun>().FindAsync([body.Id], ct);
            if (previous is not null) Require(previous.SessionId == s.SessionId && previous.ContentHash == hash, "Immutable calibration conflict.", 409);
            else db.Add(new CalibrationRun { Id = body.Id, SessionId = s.SessionId, ModelType = body.ModelType,
                GazeModelId = body.GazeModelId!, GazeModelSha256 = body.GazeModelSha256!, ArtifactJson = JsonSerializer.Serialize(body, JsonOptions),
                ContentHash = hash, ClientCreatedAt = body.ClientCreatedAt.ToUniversalTime(), ServerReceivedAt = Now });
            return true;
        }, ct);

    public Task<BatchAcknowledgement> BrowserAsync(Guid id, string token, BrowserBatch body, CancellationToken ct) =>
        WithProducerAsync(id, token, async s => {
            Require(s.ProducerType == ProducerType.Browser, "Browser credential required.", 403);
            Require(body.Items is not null && body.Items.All(x => x is not null), "Items must not contain null.");
            EnsureBatch(s, body.Items?.Select(x => x.SequenceNumber).ToArray());
            var duplicates = 0; var accepted = 0;
            var definitionId = await db.SessionInterfaceExecutions.Where(x => x.Id == s.SessionInterfaceExecutionId).Select(x => x.ExperimentInterfaceId).SingleAsync(ct);
            var startUrl = await db.ExperimentInterfaces.Where(x => x.Id == definitionId).Select(x => x.StartUrl).SingleAsync(ct);
            var allowedOrigin = new Uri(startUrl).GetLeftPart(UriPartial.Authority);
            foreach (var item in body.Items!) {
                EnsureEnvelope(item.Id, item.SequenceNumber, item.ClientMonotonicMicroseconds);
                Require(item.SchemaVersion == 1 && item.DocumentInstanceId == item.ClockEpochId, "Invalid document clock/schema.");
                ValidateBrowserPayload(item);
                Require(item.Payload.GetProperty("origin").GetString() == allowedOrigin, "Origin is outside this execution.", 403);
                await EnsureEpochAsync(id, item.ClockEpochId, ct);
                var hash = Hash(item);
                var matches = await db.Set<BrowserTelemetryEvent>().Where(x => x.Id == item.Id
                    || (x.TelemetryStreamId == id && x.SequenceNumber == item.SequenceNumber)).Take(2).ToListAsync(ct);
                Require(matches.Count <= 1, "Event identity conflict.", 409);
                var old = matches.SingleOrDefault();
                if (old is not null) {
                    Require(old.Id == item.Id && old.TelemetryStreamId == id && old.SequenceNumber == item.SequenceNumber && old.ContentHash == hash, "Event identity/content conflict.", 409);
                    duplicates++; continue;
                }
                Require(item.SequenceNumber > s.HighestAcceptedSequence, "Unseen sequence is older than stream watermark.", 409);
                db.Add(new BrowserTelemetryEvent { Id = item.Id, TelemetryStreamId = id, SequenceNumber = item.SequenceNumber,
                    ClockEpochId = item.ClockEpochId, DocumentInstanceId = item.DocumentInstanceId,
                    ClientWallClockAt = item.ClientWallClockAt.ToUniversalTime(), ClientMonotonicMicroseconds = item.ClientMonotonicMicroseconds,
                    ServerReceivedAt = Now, EventType = item.EventType, SchemaVersion = item.SchemaVersion,
                    Payload = item.Payload.GetRawText(), ContentHash = hash });
                s.Accept(item.SequenceNumber); accepted++;
            }
            return new BatchAcknowledgement(accepted, duplicates, s.HighestAcceptedSequence, State(s).Directive);
        }, ct);

    public Task<BatchAcknowledgement> GazeAsync(Guid id, string token, GazeBatch body, CancellationToken ct) =>
        WithProducerAsync(id, token, async s => {
            Require(s.ProducerType == ProducerType.EyeTracking, "EyeTracking credential required.", 403);
            Require(body.Items is not null && body.Items.All(x => x is not null), "Items must not contain null.");
            EnsureBatch(s, body.Items?.Select(x => x.SequenceNumber).ToArray());
            var duplicates = 0; var accepted = 0;
            foreach (var item in body.Items!) {
                EnsureEnvelope(item.Id, item.SequenceNumber, item.ClientMonotonicMicroseconds);
                Require(item.FrameSequenceNumber > 0 && double.IsFinite(item.InferenceLatencyMs) && item.InferenceLatencyMs >= 0, "Invalid frame metadata.");
                Require(new[] { item.GazeYawRadians, item.GazePitchRadians, item.FaceConfidence, item.ScreenXNormalized, item.ScreenYNormalized }.All(x => x is null || double.IsFinite(x.Value)), "Nonfinite gaze value.");
                Require(item.FaceConfidence is null or >= 0 and <= 1 && item.InvalidReason?.Length is null or <= 120, "Invalid confidence/reason.");
                Require(!item.RawIsValid || (item.GazeYawRadians.HasValue && item.GazePitchRadians.HasValue), "Valid gaze requires yaw/pitch.");
                if (item.CalibrationRunId is not null) {
                    Require(item.RawIsValid && item.ScreenXNormalized.HasValue && item.ScreenYNormalized.HasValue && item.CalibratedIsValid.HasValue, "Calibrated gaze requires valid raw values.");
                    Require(await db.Set<CalibrationRun>().AnyAsync(x => x.Id == item.CalibrationRunId && x.SessionId == s.SessionId, ct), "Calibration must belong to the same Session.", 403);
                    Require(item.Zone2x2 is null or "0:0" or "0:1" or "1:0" or "1:1", "Invalid 2x2 zone.");
                    Require(item.Zone3x3 is null || System.Text.RegularExpressions.Regex.IsMatch(item.Zone3x3, "^[0-2]:[0-2]$"), "Invalid 3x3 zone.");
                } else Require(item.ScreenXNormalized is null && item.ScreenYNormalized is null && item.CalibratedIsValid is null && item.Zone2x2 is null && item.Zone3x3 is null, "Coordinates require a calibration reference.");
                await EnsureEpochAsync(id, item.ClockEpochId, ct);
                var hash = Hash(item);
                var matches = await db.Set<GazeSample>().Where(x => x.Id == item.Id || (x.TelemetryStreamId == id && x.SequenceNumber == item.SequenceNumber)).Take(2).ToListAsync(ct);
                Require(matches.Count <= 1, "Gaze identity conflict.", 409);
                var old = matches.SingleOrDefault();
                if (old is not null) {
                    Require(old.Id == item.Id && old.TelemetryStreamId == id && old.SequenceNumber == item.SequenceNumber && old.ContentHash == hash, "Gaze identity/content conflict.", 409);
                    duplicates++; continue;
                }
                Require(item.SequenceNumber > s.HighestAcceptedSequence, "Unseen sequence is older than stream watermark.", 409);
                db.Add(new GazeSample { Id = item.Id, SessionId = s.SessionId, TelemetryStreamId = id, SequenceNumber = item.SequenceNumber,
                    ClockEpochId = item.ClockEpochId, ClientWallClockAt = item.ClientWallClockAt.ToUniversalTime(), ClientMonotonicMicroseconds = item.ClientMonotonicMicroseconds,
                    ServerReceivedAt = Now, FrameSequenceNumber = item.FrameSequenceNumber, GazeYawRadians = item.GazeYawRadians,
                    GazePitchRadians = item.GazePitchRadians, FaceConfidence = item.FaceConfidence, RawIsValid = item.RawIsValid,
                    InvalidReason = item.InvalidReason, InferenceLatencyMs = item.InferenceLatencyMs, CalibrationRunId = item.CalibrationRunId,
                    ScreenXNormalized = item.ScreenXNormalized, ScreenYNormalized = item.ScreenYNormalized, CalibratedIsValid = item.CalibratedIsValid,
                    Zone2x2 = item.Zone2x2, Zone3x3 = item.Zone3x3, ContentHash = hash });
                s.Accept(item.SequenceNumber); accepted++;
            }
            return new BatchAcknowledgement(accepted, duplicates, s.HighestAcceptedSequence, State(s).Directive);
        }, ct);

    private static void EnsureEnvelope(Guid id, long sequence, long monotonic)
    { Require(id != Guid.Empty && sequence > 0 && monotonic >= 0, "Invalid item envelope."); }
    private static void EnsureBatch(TelemetryStream stream, long[]? sequences)
    {
        Require(stream.Status is TelemetryStreamStatus.Active or TelemetryStreamStatus.Stopping, "Execution has not started or stream is closed.", 409);
        Require(sequences?.Length is > 0 and <= 500, "Batch must contain 1..500 items.");
        Require(sequences!.Zip(sequences!.Skip(1)).All(x => x.First < x.Second), "Batch sequence must strictly increase.");
    }
    private async Task EnsureEpochAsync(Guid streamId, Guid epochId, CancellationToken ct) =>
        Require(await db.Set<TelemetryClockEpoch>().AnyAsync(x => x.Id == epochId && x.TelemetryStreamId == streamId, ct), "Register the stream clock epoch first.", 409);

    private static void ValidateBrowserPayload(BrowserItem item)
    {
        Require(item.EventType is "document-start" or "document-ready" or "document-stop" or "page-navigation" or "viewport-change" or "click" or "scroll" or "pointer", "Unknown browser event.");
        Require(item.Payload.ValueKind == JsonValueKind.Object && Encoding.UTF8.GetByteCount(item.Payload.GetRawText()) <= 8192, "Invalid or oversized browser payload.");
        var allowed = new HashSet<string> { "origin", "pageKey", "viewportWidth", "viewportHeight", "readyState", "clientX", "clientY",
            "scrollX", "scrollY", "previousScrollX", "previousScrollY", "deltaX", "deltaY", "element", "devicePixelRatio" };
        Require(item.Payload.EnumerateObject().All(p => allowed.Contains(p.Name)), "Unapproved browser payload field.");
        foreach (var property in item.Payload.EnumerateObject().Where(p => p.Name is not ("origin" or "pageKey" or "readyState" or "element")))
            Require(property.Value.ValueKind == JsonValueKind.Number && property.Value.TryGetDouble(out var value) && double.IsFinite(value) && Math.Abs(value) <= 10000000, "Invalid numeric browser payload.");
        if (item.Payload.TryGetProperty("readyState", out var ready))
            Require(ready.ValueKind == JsonValueKind.String && ready.GetString() is "loading" or "interactive" or "complete", "Invalid document state.");
        Require(item.Payload.TryGetProperty("origin", out var origin) && origin.ValueKind == JsonValueKind.String &&
            Uri.TryCreate(origin.GetString(), UriKind.Absolute, out var uri) && uri.Scheme == "https" &&
            uri.GetLeftPart(UriPartial.Authority) == origin.GetString(), "Only target origin, not a full URL, is permitted.");
        Require(item.Payload.TryGetProperty("pageKey", out var page) && page.ValueKind == JsonValueKind.String &&
            System.Text.RegularExpressions.Regex.IsMatch(page.GetString()!, "^p1_[A-Za-z0-9_-]{22}$"), "Privacy-safe pageKey required.");
        if (item.Payload.TryGetProperty("element", out var element)) {
            Require(element.ValueKind == JsonValueKind.Object, "Invalid element descriptor.");
            var elementFields = new HashSet<string> { "elementInstanceId", "tag", "role", "type", "domDepth", "rect" };
            Require(element.EnumerateObject().All(p => elementFields.Contains(p.Name)), "Raw DOM attributes are not permitted.");
            Require(element.TryGetProperty("elementInstanceId", out var instance) && instance.ValueKind == JsonValueKind.String
                && System.Text.RegularExpressions.Regex.IsMatch(instance.GetString()!, "^element-[0-9]+$"), "Local element identifier required.");
            foreach (var name in new[] { "tag", "role", "type" })
                if (element.TryGetProperty(name, out var attribute))
                    Require(attribute.ValueKind == JsonValueKind.Null || (attribute.ValueKind == JsonValueKind.String && System.Text.RegularExpressions.Regex.IsMatch(attribute.GetString()!, "^[a-z-]{1,64}$")), "Invalid element category.");
            if (element.TryGetProperty("domDepth", out var depth)) Require(depth.ValueKind == JsonValueKind.Number && depth.TryGetInt32(out var value) && value is >= 0 and <= 512, "Invalid DOM depth.");
            if (element.TryGetProperty("rect", out var rect))
                Require(rect.ValueKind == JsonValueKind.Object && rect.EnumerateObject().All(p => p.Name is "x" or "y" or "width" or "height"
                    && p.Value.ValueKind == JsonValueKind.Number && double.IsFinite(p.Value.GetDouble())), "Invalid element rectangle.");
        }
    }

    private static string Hash<T>(T body)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer)) WriteCanonical(writer, JsonSerializer.SerializeToElement(body, JsonOptions));
        return Convert.ToHexStringLower(SHA256.HashData(buffer.ToArray()));
    }
    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object) {
            writer.WriteStartObject();
            foreach (var property in value.EnumerateObject().OrderBy(x => x.Name, StringComparer.Ordinal)) {
                writer.WritePropertyName(property.Name); WriteCanonical(writer, property.Value);
            }
            writer.WriteEndObject();
        } else if (value.ValueKind == JsonValueKind.Array) {
            writer.WriteStartArray(); foreach (var element in value.EnumerateArray()) WriteCanonical(writer, element); writer.WriteEndArray();
        } else if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number)) writer.WriteNumberValue(number);
        else value.WriteTo(writer);
    }
}
