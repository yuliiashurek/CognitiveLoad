using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CognitiveLoad.Contracts;
using CognitiveLoad.Domain.Telemetry;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CognitiveLoad.IntegrationTests;

public sealed partial class ExperimentLifecycleApiTests
{

    [Fact]
    public async Task Concurrent_retries_serialize_without_duplicates_and_expired_credentials_fail()
    {
        var setup = await TelemetrySetupAsync();
        var browser = await RegisterAsync(setup.Session, setup.Execution, "Browser");
        var epoch = await EpochAsync(browser);
        await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{setup.Session}/interfaces/{setup.Execution}/start", null));
        var batch = new BrowserBatch([Browser(epoch)]);
        var responses = await Task.WhenAll(ProducerAsync(browser, "browser-batches", batch), ProducerAsync(browser, "browser-batches", batch));
        var acknowledgements = new List<JsonElement>();
        foreach (var response in responses) acknowledgements.Add(await ReadJsonAsync(response));
        Assert.Equal(1, acknowledgements.Sum(x => x.GetProperty("acceptedCount").GetInt32()));
        Assert.Equal(1, acknowledgements.Sum(x => x.GetProperty("duplicateCount").GetInt32()));
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
        var grant = await db.Set<TelemetryProducerCredential>().SingleAsync(x => x.TelemetryStreamId == browser.ProducerStreamId && x.RevokedAt == null);
        db.Entry(grant).Property(x => x.CreatedAt).CurrentValue = DateTimeOffset.UtcNow.AddHours(-2);
        db.Entry(grant).Property(x => x.ExpiresAt).CurrentValue = DateTimeOffset.UtcNow.AddHours(-1);
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await ProducerAsync(browser, "heartbeat", new { })).StatusCode);
        var sessionGrant = await db.Set<SessionAccessCredential>().SingleAsync(x => x.SessionId == setup.Session);
        Assert.Equal(32, sessionGrant.TokenHash.Length);
        db.Entry(sessionGrant).Property(x => x.CreatedAt).CurrentValue = DateTimeOffset.UtcNow.AddHours(-2);
        db.Entry(sessionGrant).Property(x => x.ExpiresAt).CurrentValue = DateTimeOffset.UtcNow.AddHours(-1);
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync($"/api/public/sessions/{setup.Session}")).StatusCode);
    }

    private async Task<(Guid Session, Guid Execution, Guid Task, string Bootstrap)> TelemetrySetupAsync(bool twoInterfaces = false)
    {
        var experiment = await CreatePublishedExperimentAsync(twoInterfaces);
        var bootstrap = await CreateAccessLinkAsync(experiment.ExperimentId);
        var session = (await ReadJsonAsync(await StartSessionAsync(bootstrap))).GetProperty("sessionId").GetGuid();
        var plan = await ReadJsonAsync(await _client.GetAsync($"/api/public/sessions/{session}"));
        var execution = plan.GetProperty("interfaces")[0];
        return (session, execution.GetProperty("executionId").GetGuid(), execution.GetProperty("tasks")[0].GetProperty("executionId").GetGuid(), bootstrap);
    }
    private async Task<ProducerConnection> RegisterAsync(Guid session, Guid execution, string type) =>
        (await (await _client.PostAsJsonAsync($"/api/public/sessions/{session}/interfaces/{execution}/telemetry-streams",
            new StreamRegistration(Guid.NewGuid(), type, "integration-v1"))).Content.ReadFromJsonAsync<ProducerConnection>())!;
    private async Task<HttpResponseMessage> ProducerAsync(ProducerConnection connection, string path, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/telemetry/streams/{connection.ProducerStreamId}/{path}") { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", connection.RawToken);
        return await _client.SendAsync(request);
    }
    private async Task<Guid> EpochAsync(ProducerConnection producer)
    {
        var id = Guid.NewGuid();
        await EnsureSuccessAsync(await ProducerAsync(producer, "epochs", new EpochRegistration(id,
            producer.ProducerType == "Browser" ? "document" : "agent-process", DateTimeOffset.UtcNow, 0, null)));
        return id;
    }
    private static BrowserItem Browser(Guid epoch, long sequence = 1) => new(Guid.NewGuid(), sequence, epoch, epoch,
        DateTimeOffset.UtcNow, sequence * 1000, "pointer", 1,
        JsonSerializer.SerializeToElement(new { origin = "https://example.test", pageKey = "p1_abcdefghijklmnopqrstuv", clientX = 10, clientY = 20 }));
    private static CalibrationArtifact Calibration() => new(Guid.NewGuid(), "affine-v1", "test-model", new string('a', 64),
        "test-preprocessing-v1", [0.5, 1, 0], [0.5, 0, 1], ["1", "yaw", "pitch"],
        1920, 1080, 0, 0, true, DateTimeOffset.UtcNow, JsonSerializer.SerializeToElement(new { testFixture = true }));
    private static GazeItem Gaze(Guid epoch, Guid calibration, long sequence = 1) => new(Guid.NewGuid(), sequence, epoch,
        DateTimeOffset.UtcNow, sequence * 1000, sequence, 0.1, 0.2, 0.9, true, null, 12,
        calibration, 0.6, 0.7, true, "1:1", "1:2");

    [Fact]
    public async Task Every_session_endpoint_requires_scoped_session_credential()
    {
        var setup = await TelemetrySetupAsync();
        using var anonymous = fixture.CreateClient();
        var root = $"/api/public/sessions/{setup.Session}";
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(root)).StatusCode);
        var paths = new[] { "/complete", "/abandon", $"/interfaces/{setup.Execution}/start", $"/interfaces/{setup.Execution}/complete",
            $"/interfaces/{setup.Execution}/telemetry-stop" }.Concat(new[] { "start", "complete", "fail", "skip" }
                .Select(x => $"/interfaces/{setup.Execution}/tasks/{setup.Task}/{x}"));
        foreach (var path in paths) Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync(root + path, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(root + "/telemetry-streams")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync(root + $"/interfaces/{setup.Execution}/telemetry-streams",
            new StreamRegistration(Guid.NewGuid(), "Browser", "v1"))).StatusCode);
        anonymous.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", setup.Bootstrap);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(root)).StatusCode);
        var other = await TelemetrySetupAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(root)).StatusCode);
        var producer = await RegisterAsync(other.Session, other.Execution, "Browser");
        anonymous.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", producer.RawToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync($"/api/public/sessions/{other.Session}/abandon", null)).StatusCode);
    }

    [Fact]
    public async Task Browser_and_gaze_batches_are_atomic_idempotent_and_sealing_prevents_new_rows()
    {
        var setup = await TelemetrySetupAsync();
        var root = $"/api/public/sessions/{setup.Session}/interfaces/{setup.Execution}";
        var browser = await RegisterAsync(setup.Session, setup.Execution, "Browser");
        var eye = await RegisterAsync(setup.Session, setup.Execution, "EyeTracking");
        var browserEpoch = await EpochAsync(browser);
        var eyeEpoch = await EpochAsync(eye);
        var calibration = Calibration();
        await EnsureSuccessAsync(await ProducerAsync(eye, "calibration-runs", calibration));
        var browserBatch = new BrowserBatch([Browser(browserEpoch), Browser(browserEpoch, 2)]);
        Assert.Equal(HttpStatusCode.Conflict, (await ProducerAsync(browser, "browser-batches", browserBatch)).StatusCode);
        await EnsureSuccessAsync(await _client.PostAsync(root + "/start", null));
        var accepted = await ReadJsonAsync(await ProducerAsync(browser, "browser-batches", browserBatch));
        Assert.Equal(2, accepted.GetProperty("acceptedCount").GetInt32());
        var replay = await ReadJsonAsync(await ProducerAsync(browser, "browser-batches", browserBatch));
        Assert.Equal(0, replay.GetProperty("acceptedCount").GetInt32());
        Assert.Equal(2, replay.GetProperty("duplicateCount").GetInt32());
        var gazeBatch = new GazeBatch([Gaze(eyeEpoch, calibration.Id)]);
        await EnsureSuccessAsync(await ProducerAsync(eye, "gaze-batches", gazeBatch));
        Assert.Equal(1, (await ReadJsonAsync(await ProducerAsync(eye, "gaze-batches", gazeBatch))).GetProperty("duplicateCount").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await ProducerAsync(browser, "gaze-batches", gazeBatch)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await ProducerAsync(browser, "browser-batches",
            new BrowserBatch([browserBatch.Items[0] with { Payload = JsonSerializer.SerializeToElement(new { origin = "https://example.test", pageKey = "p1_abcdefghijklmnopqrstuv", clientX = 99 }) }]))).StatusCode);
        // New item followed by a conflicting reused identity must roll the whole transaction back.
        Assert.Equal(HttpStatusCode.Conflict, (await ProducerAsync(browser, "browser-batches",
            new BrowserBatch([Browser(browserEpoch, 3), browserBatch.Items[0] with { SequenceNumber = 4 }]))).StatusCode);

        await EnsureSuccessAsync(await _client.PostAsync(root + $"/tasks/{setup.Task}/start", null));
        await EnsureSuccessAsync(await _client.PostAsync(root + $"/tasks/{setup.Task}/complete", null));
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsync(root + "/complete", null)).StatusCode);
        await EnsureSuccessAsync(await _client.PostAsync(root + "/telemetry-stop", null));
        Assert.Equal(HttpStatusCode.Conflict, (await ProducerAsync(browser, "seal", new SealRequest(3))).StatusCode);
        await EnsureSuccessAsync(await ProducerAsync(browser, "seal", new SealRequest(2)));
        await EnsureSuccessAsync(await ProducerAsync(browser, "seal", new SealRequest(2)));
        await EnsureSuccessAsync(await ProducerAsync(eye, "seal", new SealRequest(1)));
        Assert.Equal(HttpStatusCode.Gone, (await ProducerAsync(browser, "browser-batches", new BrowserBatch([Browser(browserEpoch, 3)]))).StatusCode);
        await EnsureSuccessAsync(await _client.PostAsync(root + "/complete", null));
        await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{setup.Session}/complete", null));
        Assert.Equal(HttpStatusCode.Gone, (await ProducerAsync(eye, "gaze-batches", new GazeBatch([Gaze(eyeEpoch, calibration.Id, 2)]))).StatusCode);

        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
        Assert.Equal(2, await db.Set<BrowserTelemetryEvent>().CountAsync(x => x.TelemetryStreamId == browser.ProducerStreamId));
        Assert.Equal(1, await db.Set<GazeSample>().CountAsync(x => x.TelemetryStreamId == eye.ProducerStreamId));
        Assert.False(await db.Set<BrowserTelemetryEvent>().AnyAsync(x => x.TelemetryStreamId == browser.ProducerStreamId && x.SequenceNumber == 3));
        Assert.Equal(2, await db.Set<TelemetryStream>().CountAsync(x => x.SessionId == setup.Session && x.Status == TelemetryStreamStatus.Sealed));
    }

    [Fact]
    public async Task Calibration_is_immutable_session_scoped_and_reused_across_interface_streams()
    {
        var setup = await TelemetrySetupAsync(true);
        var first = await RegisterAsync(setup.Session, setup.Execution, "EyeTracking");
        var artifact = Calibration();
        await EnsureSuccessAsync(await ProducerAsync(first, "calibration-runs", artifact));
        Assert.Equal(HttpStatusCode.Conflict, (await ProducerAsync(first, "calibration-runs", artifact with { ScreenWidth = 1000 })).StatusCode);
        var plan = await ReadJsonAsync(await _client.GetAsync($"/api/public/sessions/{setup.Session}"));
        var secondExecution = plan.GetProperty("interfaces")[1].GetProperty("executionId").GetGuid();
        var second = await RegisterAsync(setup.Session, secondExecution, "EyeTracking");
        await EnsureSuccessAsync(await ProducerAsync(second, "calibration-runs", artifact));
        var firstRoot = $"/api/public/sessions/{setup.Session}/interfaces/{setup.Execution}";
        await EnsureSuccessAsync(await _client.PostAsync(firstRoot + "/start", null));
        await EnsureSuccessAsync(await ProducerAsync(first, "gaze-batches", new GazeBatch([Gaze(await EpochAsync(first), artifact.Id)])));
        await EnsureSuccessAsync(await _client.PostAsync(firstRoot + $"/tasks/{setup.Task}/start", null));
        await EnsureSuccessAsync(await _client.PostAsync(firstRoot + $"/tasks/{setup.Task}/complete", null));
        await EnsureSuccessAsync(await _client.PostAsync(firstRoot + "/telemetry-stop", null));
        await EnsureSuccessAsync(await ProducerAsync(first, "seal", new SealRequest(1)));
        await EnsureSuccessAsync(await _client.PostAsync(firstRoot + "/complete", null));
        await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{setup.Session}/interfaces/{secondExecution}/start", null));
        var secondEpoch = await EpochAsync(second);
        await EnsureSuccessAsync(await ProducerAsync(second, "gaze-batches", new GazeBatch([Gaze(secondEpoch, artifact.Id)])));
        var recalibration = Calibration();
        await EnsureSuccessAsync(await ProducerAsync(second, "calibration-runs", recalibration));
        await EnsureSuccessAsync(await ProducerAsync(second, "gaze-batches", new GazeBatch([Gaze(secondEpoch, recalibration.Id, 2)])));
        var otherSession = await TelemetrySetupAsync();
        var foreign = await RegisterAsync(otherSession.Session, otherSession.Execution, "EyeTracking");
        Assert.Equal(HttpStatusCode.Conflict, (await ProducerAsync(foreign, "calibration-runs", artifact)).StatusCode);
        var epoch = await EpochAsync(foreign);
        await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{otherSession.Session}/interfaces/{otherSession.Execution}/start", null));
        Assert.Equal(HttpStatusCode.Forbidden, (await ProducerAsync(foreign, "gaze-batches", new GazeBatch([Gaze(epoch, artifact.Id)]))).StatusCode);
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
        Assert.Equal(1, await db.Set<CalibrationRun>().CountAsync(x => x.Id == artifact.Id));
        Assert.Equal(2, await db.Set<GazeSample>().CountAsync(x => x.CalibrationRunId == artifact.Id));
        Assert.Equal(1, await db.Set<GazeSample>().CountAsync(x => x.CalibrationRunId == recalibration.Id));
        db.Add(new GazeSample { Id = Guid.NewGuid(), SessionId = otherSession.Session, TelemetryStreamId = foreign.ProducerStreamId,
            ClockEpochId = epoch, CalibrationRunId = artifact.Id, SequenceNumber = 1, FrameSequenceNumber = 1,
            ClientWallClockAt = DateTimeOffset.UtcNow, ServerReceivedAt = DateTimeOffset.UtcNow, RawIsValid = true,
            GazeYawRadians = 0, GazePitchRadians = 0, ScreenXNormalized = 0.5, ScreenYNormalized = 0.5, CalibratedIsValid = true, ContentHash = new string('a',64) });
        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal("23503", ((Npgsql.PostgresException)failure.InnerException!).SqlState);
    }

    [Fact]
    public async Task Credential_rotation_clock_probes_privacy_and_abandon_are_enforced()
    {
        var setup = await TelemetrySetupAsync();
        var browser = await RegisterAsync(setup.Session, setup.Execution, "Browser");
        var old = browser;
        browser = (await (await _client.PostAsync($"/api/public/sessions/{setup.Session}/telemetry-streams/{browser.ProducerStreamId}/credentials", null))
            .Content.ReadFromJsonAsync<ProducerConnection>())!;
        Assert.Equal(HttpStatusCode.Unauthorized, (await ProducerAsync(old, "heartbeat", new { })).StatusCode);
        var epoch = await EpochAsync(browser);
        var probe = new ClockProbeRequest(Guid.NewGuid(), epoch, DateTimeOffset.UtcNow, 1);
        await EnsureSuccessAsync(await ProducerAsync(browser, "clock-probes", probe));
        var ack = new ClockProbeAck(DateTimeOffset.UtcNow, 100);
        await EnsureSuccessAsync(await ProducerAsync(browser, $"clock-probes/{probe.Id}/ack", ack));
        await EnsureSuccessAsync(await ProducerAsync(browser, $"clock-probes/{probe.Id}/ack", ack));
        Assert.Equal(HttpStatusCode.Conflict, (await ProducerAsync(browser, $"clock-probes/{probe.Id}/ack", ack with { ClientReceivedMonotonicUs = 101 })).StatusCode);
        await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{setup.Session}/interfaces/{setup.Execution}/start", null));
        var unsafeEvent = Browser(epoch) with { Payload = JsonSerializer.SerializeToElement(new { origin = "https://example.test", pageKey = "p1_abcdefghijklmnopqrstuv", elementId = "private-user" }) };
        Assert.Equal(HttpStatusCode.BadRequest, (await ProducerAsync(browser, "browser-batches", new BrowserBatch([unsafeEvent]))).StatusCode);
        var otherOrigin = Browser(epoch) with { Payload = JsonSerializer.SerializeToElement(new { origin = "https://other.test", pageKey = "p1_abcdefghijklmnopqrstuv" }) };
        Assert.Equal(HttpStatusCode.Forbidden, (await ProducerAsync(browser, "browser-batches", new BrowserBatch([otherOrigin]))).StatusCode);
        await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{setup.Session}/abandon", null));
        Assert.Equal(HttpStatusCode.Gone, (await ProducerAsync(browser, "browser-batches", new BrowserBatch([Browser(epoch)]))).StatusCode);
        var state = await ReadJsonAsync(await ProducerAsync(browser, "heartbeat", new { }));
        Assert.Equal("Revoked", state.GetProperty("status").GetString());
    }
}
