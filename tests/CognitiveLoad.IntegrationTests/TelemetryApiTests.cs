using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CognitiveLoad.Contracts;
using CognitiveLoad.Domain.Telemetry;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CognitiveLoad.IntegrationTests;

public partial class ExperimentLifecycleApiTests
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Continuous_screen_visits_and_health_are_accepted_with_hashed_identities».
	/// </summary>
	[Fact]
	public async Task Continuous_screen_visits_and_health_are_accepted_with_hashed_identities()
	{
		var setup = await TelemetrySetupAsync();
		var browser = await RegisterAsync(setup.Session, setup.Execution, "Browser");
		var epoch = await EpochAsync(browser);
		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{setup.Session}/interfaces/{setup.Execution}/start",
			null));
		await EnsureSuccessAsync(await ProducerAsync(browser, "browser-batches",
			new BrowserBatch([Browser(epoch)with { EventType = "state-changed",
			Payload = JsonSerializer.SerializeToElement(new { origin = "https://example.test",
			pageKey = "p1_abcdefghijklmnopqrstuv", kind = "screen-visit",
			logicalStateId = "screen-v2:" + new string ('a',
			64) }) }, Browser(epoch,
			2)with { EventType = "state-changed",
				Payload = JsonSerializer.SerializeToElement(new { origin = "https://example.test",
				pageKey = "p1_abcdefghijklmnopqrstuv", kind = "screen-observer-health",
				observerVersion = "screen-observer-v4", documentVisible = true, heartbeatIntervalMs = 1000,
				navigationAnchorsAvailable = false, navigationAnchorCount = 0, identityBasis = "route-only" }) }])));
		Assert.Equal(HttpStatusCode.BadRequest, (await ProducerAsync(browser, "browser-batches",
			new BrowserBatch([Browser(epoch,
			3)with { EventType = "state-changed",
				Payload = JsonSerializer.SerializeToElement(new { origin = "https://example.test",
				pageKey = "p1_abcdefghijklmnopqrstuv", kind = "screen-visit",
				logicalStateId = "private title" }) }]))).StatusCode);
	}

	/// <summary>
	/// Перевіряє сценарій «Automatic_screen_reference_and_inferred_completion_survive_telemetry_validation».
	/// </summary>
	[Fact]
	public async Task Automatic_screen_reference_and_inferred_completion_survive_telemetry_validation()
	{
		var setup = await TelemetrySetupAsync();
		var browser = await RegisterAsync(setup.Session, setup.Execution, "Browser");
		var epoch = await EpochAsync(browser);
		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{setup.Session}/interfaces/{setup.Execution}/start",
			null));
		var screen = new
		{
			text = new[]
			{
				new string ('a', 64)
			},
			structure = Array.Empty<string>(),
			state = Array.Empty<string>(),
			media = Array.Empty<string>(),
			opaque = false
		};
		var snapshot = new
		{
			schemaVersion = 1,
			origin = "https://example.test",
			pathname = "/files",
			title = "",
			viewport = new
			{
				width = 1280,
				height = 720,
				devicePixelRatio = 1
			},
			scroll = new
			{
				x = 0,
				y = 0
			},
			elements = Array.Empty<object>(),
			semantic = new
			{
				dialogs = 0,
				invalidControls = 0,
				selectedControls = 0
			},
			truncated = false,
			ready = true,
			pageIdentity = new string ('c', 64),
			observations = Array.Empty<object>(),
			screen
		};
		var stepId = Guid.NewGuid();
		var payload = JsonSerializer.SerializeToElement(new { origin = "https://example.test",
			pageKey = "p1_abcdefghijklmnopqrstuv", kind = "reference-step-checkpoint", stepId, pathIndex = 1,
			before = snapshot, after = snapshot, semanticActions = new[] { new { action = "control-click",
			targetKey = new string ('b',
			64) } }, durationMs = 1000, timingPolicy = "active-reference-v2",
				detectedSignature = new { rule = new { version = 3, origin = "https://example.test", before = screen,
				after = screen, actions = new[] { new string ('b',
			64) } }, summary = "automatic-screen-v3-optimistic" } });
		await EnsureSuccessAsync(await ProducerAsync(browser, "browser-batches",
			new BrowserBatch([Browser(epoch)with { EventType = "state-changed", Payload = payload }, Browser(epoch,
			2)with { EventType = "state-changed",
				Payload = JsonSerializer.SerializeToElement(new { origin = "https://example.test",
				pageKey = "p1_abcdefghijklmnopqrstuv", kind = "participant-step-completed", stepId,
				verificationMethod = "action-inferred", verificationScore = .85 }) }])));
		var invalid = JsonSerializer.Deserialize<JsonElement>(payload.GetRawText().Replace(new string ('a', 64),
			"private document"));
		Assert.Equal(HttpStatusCode.BadRequest, (await ProducerAsync(browser, "browser-batches",
			new BrowserBatch([Browser(epoch,
			3)with { EventType = "state-changed", Payload = invalid }]))).StatusCode);
	}

	/// <summary>
	/// Перевіряє сценарій «Reviewed_result_observations_and_unconfirmed_checks_are_accepted_without_raw_labels».
	/// </summary>
	[Fact]
	public async Task Reviewed_result_observations_and_unconfirmed_checks_are_accepted_without_raw_labels()
	{
		var setup = await TelemetrySetupAsync();
		var browser = await RegisterAsync(setup.Session, setup.Execution, "Browser");
		var epoch = await EpochAsync(browser);
		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{setup.Session}/interfaces/{setup.Execution}/start",
			null));
		var observation = new
		{
			key = new string ('a', 64),
			property = "value",
			value = new string ('d', 64)
		};
		var snapshot = new
		{
			schemaVersion = 1,
			origin = "https://example.test",
			pathname = "/files",
			title = "",
			viewport = new
			{
				width = 1280,
				height = 720,
				devicePixelRatio = 1
			},
			scroll = new
			{
				x = 0,
				y = 0
			},
			elements = Array.Empty<object>(),
			semantic = new
			{
				dialogs = 0,
				invalidControls = 0,
				selectedControls = 1
			},
			truncated = false,
			ready = true,
			pageIdentity = new string ('c', 64),
			observations = new[]
			{
				observation
			}
		};
		var payload = JsonSerializer.SerializeToElement(new { origin = "https://example.test",
			pageKey = "p1_abcdefghijklmnopqrstuv", kind = "reference-step-checkpoint", stepId = Guid.NewGuid(),
			pathIndex = 1, before = snapshot, after = snapshot, semanticActions = Array.Empty<object>(),
			durationMs = 1000, detectedSignature = new { rule = new { version = 2, origin = "https://example.test",
			pageIdentity = new string ('c',
			64), reviewed = true, assertions = new[] { observation } }, summary = "reviewed-result" } });
		await EnsureSuccessAsync(await ProducerAsync(browser, "browser-batches",
			new BrowserBatch([Browser(epoch)with { EventType = "state-changed", Payload = payload }, Browser(epoch,
			2)with { EventType = "state-changed",
				Payload = JsonSerializer.SerializeToElement(new { origin = "https://example.test",
				pageKey = "p1_abcdefghijklmnopqrstuv", kind = "verification-unconfirmed",
				stepId = Guid.NewGuid() }) }])));
		var unsafePayload = JsonSerializer.Deserialize<JsonElement>(payload.GetRawText()
			.Replace("\"value\":\"" + new string ('d',
			64) + "\"", "\"value\":\"private-field-value\""));
		Assert.Equal(HttpStatusCode.BadRequest, (await ProducerAsync(browser, "browser-batches",
			new BrowserBatch([Browser(epoch,
			3)with { EventType = "state-changed", Payload = unsafePayload }]))).StatusCode);
	}

	/// <summary>
	/// Перевіряє сценарій «Browser_batch_preserves_missing_normalized_coordinates_and_still_rejects_invalid_numbers».
	/// </summary>
	[Fact]
	public async Task Browser_batch_preserves_missing_normalized_coordinates_and_still_rejects_invalid_numbers()
	{
		var setup = await TelemetrySetupAsync();
		var browser = await RegisterAsync(setup.Session, setup.Execution, "Browser");
		var epoch = await EpochAsync(browser);
		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{setup.Session}/interfaces/{setup.Execution}/start",
			null));
		var missing = Browser(epoch)with
		{
			Payload = JsonSerializer.SerializeToElement(new { origin = "https://example.test",
				pageKey = "p1_abcdefghijklmnopqrstuv", normalizedX = (double? )null, normalizedY = (double? )null })
		};
		IReadOnlyList<BrowserItem> result = [missing, Browser(epoch, 2)];
		var batch = new BrowserBatch(result);
		await EnsureSuccessAsync(await ProducerAsync(browser, "browser-batches", batch));
		await EnsureSuccessAsync(await ProducerAsync(browser, "browser-batches", batch));
		foreach (var payload in new[]
		{
			"{\"normalizedX\":\"bad\"}",
			"{\"clientX\":null}",
			"{\"normalizedX\":10000001}"
		}

		)
		{
			var invalid = Browser(epoch, 3)with
			{
				Payload = JsonSerializer.Deserialize<JsonElement>(payload)
			};
			Assert.Equal(HttpStatusCode.BadRequest, (await ProducerAsync(browser, "browser-batches",
				new BrowserBatch([invalid]))).StatusCode);
		}

		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{setup.Session}/interfaces/{setup.Execution}/telemetry-stop",
			null));
		await EnsureSuccessAsync(await ProducerAsync(browser, "seal", new SealRequest(2,
			FinalDomSnapshotSequenceNumber: 0)));
	}

	/// <summary>
	/// Перевіряє сценарій «Deleting_experiment_removes_sessions_results_and_raw_telemetry».
	/// </summary>
	[Fact]
	public async Task Deleting_experiment_removes_sessions_results_and_raw_telemetry()
	{
		var setup = await TelemetrySetupAsync();
		var browser = await RegisterAsync(setup.Session, setup.Execution, "Browser");
		var epoch = await EpochAsync(browser);
		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{setup.Session}/interfaces/{setup.Execution}/start",
			null));
		await EnsureSuccessAsync(await ProducerAsync(browser, "browser-batches", new BrowserBatch([Browser(epoch)])));
		Guid experimentId;
		Guid participantId;
		var predictionId = Guid.NewGuid();
		await using (var scope = fixture.Services.CreateAsyncScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
			var session = await db.Sessions.SingleAsync(item => item.Id == setup.Session);
			participantId = session.ParticipantId;
			experimentId = await db.ExperimentAccessLinks.Where(item => item.Id == session.ExperimentAccessLinkId)
				.Select(item => item.ExperimentId).SingleAsync();
			var owner = await db.Experiments.Where(x => x.Id == experimentId).Select(x => EF.Property<Guid?>(x,
				"OwnerAccountId")).SingleAsync();
			var model = new CognitiveLoad.Infrastructure.Metrics.WorkloadModelVersion
			{
				AdministratorId = owner!.Value,
				MetricCount = 7
			};
			var task = await db.SessionTaskExecutions.Where(x => x.SessionInterfaceExecutionId == setup.Execution)
				.Select(x => x.Id).FirstAsync();
			db.AddRange(model,
				new CognitiveLoad.Infrastructure.Metrics.WorkloadPrediction { Id = predictionId,
					SessionTaskExecutionId = task, ModelVersionId = model.Id, MetricCount = 7,
					FeatureHash = "deletion-test", Score = 12 });
			await db.SaveChangesAsync();
		}

		var deleted = await _client.DeleteAsync($"/api/admin/experiments/{experimentId}");
		Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
		await using var verificationScope = fixture.Services.CreateAsyncScope();
		var verificationDb = verificationScope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
		Assert.False(await verificationDb.Set<CognitiveLoad.Infrastructure.Metrics.WorkloadPrediction>()
			.AnyAsync(x => x.Id == predictionId));
		Assert.False(await verificationDb.Experiments.AnyAsync(item => item.Id == experimentId));
		Assert.False(await verificationDb.Sessions.AnyAsync(item => item.Id == setup.Session));
		Assert.False(await verificationDb.Participants.AnyAsync(item => item.Id == participantId));
		Assert.False(await verificationDb.Set<TelemetryStream>().AnyAsync(item => item.Id == browser.ProducerStreamId));
		Assert.False(await verificationDb.Set<BrowserTelemetryEvent>()
			.AnyAsync(item => item.TelemetryStreamId == browser.ProducerStreamId));
	}

	/// <summary>
	/// Перевіряє сценарій «Concurrent_retries_serialize_without_duplicates_and_expired_credentials_fail».
	/// </summary>
	[Fact]
	public async Task Concurrent_retries_serialize_without_duplicates_and_expired_credentials_fail()
	{
		var setup = await TelemetrySetupAsync();
		var browser = await RegisterAsync(setup.Session, setup.Execution, "Browser");
		var epoch = await EpochAsync(browser);
		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{setup.Session}/interfaces/{setup.Execution}/start",
			null));
		IReadOnlyList<BrowserItem> result1 = [Browser(epoch)];
		var batch = new BrowserBatch(result1);
		var responses = await Task.WhenAll(ProducerAsync(browser, "browser-batches", batch), ProducerAsync(browser,
			"browser-batches", batch));
		var acknowledgements = new List<JsonElement>();
		foreach (var response in responses)
		{
			acknowledgements.Add(await ReadJsonAsync(response));
		}

		Assert.Equal(1,
			acknowledgements.Sum(SumConcurrent_retries_serialize_without_duplicates_and_expired_credentials_fail));
		Assert.Equal(1,
			acknowledgements.Sum(SumConcurrent_retries_serialize_without_duplicates_and_expired_credentials_fail2));
		await using var scope = fixture.Services.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
		var grant = await db.Set<TelemetryProducerCredential>()
			.SingleAsync(x => x.TelemetryStreamId == browser.ProducerStreamId && x.RevokedAt == null);
		db.Entry(grant).Property(x => x.CreatedAt).CurrentValue = DateTimeOffset.UtcNow.AddHours(-2);
		db.Entry(grant).Property(x => x.ExpiresAt).CurrentValue = DateTimeOffset.UtcNow.AddHours(-1);
		await db.SaveChangesAsync();
		Assert.Equal(HttpStatusCode.Unauthorized, (await ProducerAsync(browser, "heartbeat", new { })).StatusCode);
		var sessionGrant = await db.Set<SessionAccessCredential>().SingleAsync(x => x.SessionId == setup.Session);
		Assert.Equal(32, sessionGrant.TokenHash.Length);
		db.Entry(sessionGrant).Property(x => x.CreatedAt).CurrentValue = DateTimeOffset.UtcNow.AddHours(-2);
		db.Entry(sessionGrant).Property(x => x.ExpiresAt).CurrentValue = DateTimeOffset.UtcNow.AddHours(-1);
		await db.SaveChangesAsync();
		Assert.Equal(HttpStatusCode.Unauthorized,
			(await _client.GetAsync($"/api/public/sessions/{setup.Session}")).StatusCode);
	}

	/// <summary>
	/// Перевіряє сценарій «Every_session_endpoint_requires_scoped_session_credential».
	/// </summary>
	[Fact]
	public async Task Every_session_endpoint_requires_scoped_session_credential()
	{
		var setup = await TelemetrySetupAsync();
		using var anonymous = fixture.CreateClient();
		var root = $"/api/public/sessions/{setup.Session}";
		Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(root)).StatusCode);
		var paths = new[]
		{
			"/complete",
			"/abandon",
			$"/interfaces/{setup.Execution}/start",
			$"/interfaces/{setup.Execution}/complete",
			$"/interfaces/{setup.Execution}/telemetry-stop"}.Concat(new[] { "start", "complete", "fail",
				"skip" }.Select(x => $"/interfaces/{setup.Execution}/tasks/{setup.Task}/{x}"));
		foreach (var path in paths)
		{
			Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync(root + path, null)).StatusCode);
		}

		Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(root + "/telemetry-streams")).StatusCode);
		Assert.Equal(HttpStatusCode.Unauthorized,
			(await anonymous.PostAsJsonAsync(root + $"/interfaces/{setup.Execution}/telemetry-streams",
			new StreamRegistration(Guid.NewGuid(),
			"Browser", "v1"))).StatusCode);
		anonymous.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", setup.Bootstrap);
		Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(root)).StatusCode);
		var other = await TelemetrySetupAsync();
		Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(root)).StatusCode);
		var producer = await RegisterAsync(other.Session, other.Execution, "Browser");
		anonymous.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", producer.RawToken);
		Assert.Equal(HttpStatusCode.Unauthorized,
			(await anonymous.PostAsync($"/api/public/sessions/{other.Session}/abandon",
			null)).StatusCode);
	}

	/// <summary>
	/// Перевіряє сценарій «Browser_and_gaze_batches_are_atomic_idempotent_and_sealing_prevents_new_rows».
	/// </summary>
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
		IReadOnlyList<BrowserItem> result3 = [Browser(browserEpoch), Browser(browserEpoch, 2)];
		var browserBatch = new BrowserBatch(result3);
		Assert.Equal(HttpStatusCode.Conflict,
			(await ProducerAsync(browser, "browser-batches", browserBatch)).StatusCode);
		await EnsureSuccessAsync(await _client.PostAsync(root + "/start", null));
		var accepted = await ReadJsonAsync(await ProducerAsync(browser, "browser-batches", browserBatch));
		Assert.Equal(2, accepted.GetProperty("acceptedCount").GetInt32());
		var replay = await ReadJsonAsync(await ProducerAsync(browser, "browser-batches", browserBatch));
		Assert.Equal(0, replay.GetProperty("acceptedCount").GetInt32());
		Assert.Equal(2, replay.GetProperty("duplicateCount").GetInt32());
		IReadOnlyList<GazeItem> result4 = [Gaze(eyeEpoch, calibration.Id)];
		var gazeBatch = new GazeBatch(result4);
		await EnsureSuccessAsync(await ProducerAsync(eye, "gaze-batches", gazeBatch));
		Assert.Equal(1,
			(await ReadJsonAsync(await ProducerAsync(eye, "gaze-batches", gazeBatch))).GetProperty("duplicateCount")
				.GetInt32());
		Assert.Equal(HttpStatusCode.Forbidden, (await ProducerAsync(browser, "gaze-batches", gazeBatch)).StatusCode);
		Assert.Equal(HttpStatusCode.Conflict, (await ProducerAsync(browser, "browser-batches",
			new BrowserBatch([browserBatch.Items[0] with { Payload = JsonSerializer.SerializeToElement(new { origin = "https://example.test",
				pageKey = "p1_abcdefghijklmnopqrstuv", clientX = 99 }) }]))).StatusCode);
		// Новий запис із подальшим конфліктом повторного ідентифікатора має спричинити відкат усієї транзакції.
		Assert.Equal(HttpStatusCode.Conflict, (await ProducerAsync(browser, "browser-batches",
			new BrowserBatch([Browser(browserEpoch,
			3), browserBatch.Items[0] with { SequenceNumber = 4 }]))).StatusCode);
		await EnsureSuccessAsync(await _client.PostAsync(root + $"/tasks/{setup.Task}/start", null));
		await EnsureSuccessAsync(await _client.PostAsync(root + $"/tasks/{setup.Task}/complete", null));
		Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsync(root + "/complete", null)).StatusCode);
		await EnsureSuccessAsync(await _client.PostAsync(root + "/telemetry-stop", null));
		Assert.Equal(HttpStatusCode.Conflict, (await ProducerAsync(browser, "seal", new SealRequest(3))).StatusCode);
		Assert.Equal(HttpStatusCode.Conflict, (await ProducerAsync(browser, "seal", new SealRequest(2))).StatusCode);
		await EnsureSuccessAsync(await ProducerAsync(browser, "seal", new SealRequest(2,
			FinalDomSnapshotSequenceNumber: 0)));
		await EnsureSuccessAsync(await ProducerAsync(browser, "seal", new SealRequest(2,
			FinalDomSnapshotSequenceNumber: 0)));
		await EnsureSuccessAsync(await ProducerAsync(eye, "seal", new SealRequest(1)));
		Assert.Equal(HttpStatusCode.Gone, (await ProducerAsync(browser, "browser-batches",
			new BrowserBatch([Browser(browserEpoch,
			3)]))).StatusCode);
		Assert.Equal(HttpStatusCode.Gone, (await ProducerAsync(browser, "dom-feature-batches",
			new DomFeatureSnapshotBatch([DomSnapshot(browserEpoch)]))).StatusCode);
		await EnsureSuccessAsync(await _client.PostAsync(root + "/complete", null));
		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{setup.Session}/complete", null));
		Assert.Equal(HttpStatusCode.Gone, (await ProducerAsync(eye, "gaze-batches", new GazeBatch([Gaze(eyeEpoch,
			calibration.Id, 2)]))).StatusCode);
		await using var scope = fixture.Services.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
		Assert.Equal(2,
			await db.Set<BrowserTelemetryEvent>().CountAsync(x => x.TelemetryStreamId == browser.ProducerStreamId));
		Assert.Equal(1, await db.Set<GazeSample>().CountAsync(x => x.TelemetryStreamId == eye.ProducerStreamId));
		Assert.False(await db.Set<BrowserTelemetryEvent>()
			.AnyAsync(x => x.TelemetryStreamId == browser.ProducerStreamId && x.SequenceNumber == 3));
		Assert.Equal(2,
			await db.Set<TelemetryStream>().CountAsync(x => x.SessionId == setup.Session
				&& x.Status == TelemetryStreamStatus.Sealed));
	}

	/// <summary>
	/// Перевіряє сценарій «Calibration_is_immutable_session_scoped_and_reused_across_interface_streams».
	/// </summary>
	[Fact]
	public async Task Calibration_is_immutable_session_scoped_and_reused_across_interface_streams()
	{
		var setup = await TelemetrySetupAsync(true);
		var first = await RegisterAsync(setup.Session, setup.Execution, "EyeTracking");
		var artifact = Calibration();
		await EnsureSuccessAsync(await ProducerAsync(first, "calibration-runs", artifact));
		Assert.Equal(HttpStatusCode.Conflict, (await ProducerAsync(first, "calibration-runs",
			artifact with { ScreenWidth = 1000 })).StatusCode);
		var plan = await ReadJsonAsync(await _client.GetAsync($"/api/public/sessions/{setup.Session}"));
		var secondExecution = plan.GetProperty("interfaces")[1].GetProperty("executionId").GetGuid();
		var second = await RegisterAsync(setup.Session, secondExecution, "EyeTracking");
		await EnsureSuccessAsync(await ProducerAsync(second, "calibration-runs", artifact));
		var firstRoot = $"/api/public/sessions/{setup.Session}/interfaces/{setup.Execution}";
		await EnsureSuccessAsync(await _client.PostAsync(firstRoot + "/start", null));
		await EnsureSuccessAsync(await ProducerAsync(first, "gaze-batches", new GazeBatch([Gaze(await EpochAsync(first),
			artifact.Id)])));
		await EnsureSuccessAsync(await _client.PostAsync(firstRoot + $"/tasks/{setup.Task}/start", null));
		await EnsureSuccessAsync(await _client.PostAsync(firstRoot + $"/tasks/{setup.Task}/complete", null));
		await EnsureSuccessAsync(await _client.PostAsync(firstRoot + "/telemetry-stop", null));
		await EnsureSuccessAsync(await ProducerAsync(first, "seal", new SealRequest(1)));
		await EnsureSuccessAsync(await _client.PostAsync(firstRoot + "/complete", null));
		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{setup.Session}/interfaces/{secondExecution}/start",
			null));
		var secondEpoch = await EpochAsync(second);
		await EnsureSuccessAsync(await ProducerAsync(second, "gaze-batches", new GazeBatch([Gaze(secondEpoch,
			artifact.Id)])));
		var recalibration = Calibration();
		await EnsureSuccessAsync(await ProducerAsync(second, "calibration-runs", recalibration));
		await EnsureSuccessAsync(await ProducerAsync(second, "gaze-batches", new GazeBatch([Gaze(secondEpoch,
			recalibration.Id, 2)])));
		var otherSession = await TelemetrySetupAsync();
		var foreign = await RegisterAsync(otherSession.Session, otherSession.Execution, "EyeTracking");
		Assert.Equal(HttpStatusCode.Conflict, (await ProducerAsync(foreign, "calibration-runs", artifact)).StatusCode);
		var epoch = await EpochAsync(foreign);
		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{otherSession.Session}/interfaces/{otherSession.Execution}/start",
			null));
		Assert.Equal(HttpStatusCode.Forbidden, (await ProducerAsync(foreign, "gaze-batches", new GazeBatch([Gaze(epoch,
			artifact.Id)]))).StatusCode);
		await using var scope = fixture.Services.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
		Assert.Equal(1, await db.Set<CalibrationRun>().CountAsync(x => x.Id == artifact.Id));
		Assert.Equal(2, await db.Set<GazeSample>().CountAsync(x => x.CalibrationRunId == artifact.Id));
		Assert.Equal(1, await db.Set<GazeSample>().CountAsync(x => x.CalibrationRunId == recalibration.Id));
		db.Add(new GazeSample { Id = Guid.NewGuid(), SessionId = otherSession.Session,
			TelemetryStreamId = foreign.ProducerStreamId, ClockEpochId = epoch, CalibrationRunId = artifact.Id,
			SequenceNumber = 1, FrameSequenceNumber = 1, ClientWallClockAt = DateTimeOffset.UtcNow,
			ServerReceivedAt = DateTimeOffset.UtcNow, RawIsValid = true, GazeYawRadians = 0, GazePitchRadians = 0,
			ScreenXNormalized = 0.5, ScreenYNormalized = 0.5, CalibratedIsValid = true, ContentHash = new string ('a',
			64) });
		var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
		Assert.Equal("23503", ((Npgsql.PostgresException)failure.InnerException!).SqlState);
	}

	/// <summary>
	/// Перевіряє сценарій «Credential_rotation_clock_probes_privacy_and_abandon_are_enforced».
	/// </summary>
	[Fact]
	public async Task Credential_rotation_clock_probes_privacy_and_abandon_are_enforced()
	{
		var setup = await TelemetrySetupAsync();
		var browser = await RegisterAsync(setup.Session, setup.Execution, "Browser");
		var old = browser;
		browser = (await (await _client.PostAsync($"/api/public/sessions/{setup.Session}/telemetry-streams/{browser.ProducerStreamId}/credentials",
			null)).Content.ReadFromJsonAsync<ProducerConnection>())!;
		Assert.Equal(HttpStatusCode.Unauthorized, (await ProducerAsync(old, "heartbeat", new { })).StatusCode);
		var epoch = await EpochAsync(browser);
		var result5 = Guid.NewGuid();
		var probe = new ClockProbeRequest(result5, epoch, DateTimeOffset.UtcNow, 1);
		await EnsureSuccessAsync(await ProducerAsync(browser, "clock-probes", probe));
		var ack = new ClockProbeAck(DateTimeOffset.UtcNow, 100);
		await EnsureSuccessAsync(await ProducerAsync(browser, $"clock-probes/{probe.Id}/ack", ack));
		await EnsureSuccessAsync(await ProducerAsync(browser, $"clock-probes/{probe.Id}/ack", ack));
		Assert.Equal(HttpStatusCode.Conflict, (await ProducerAsync(browser, $"clock-probes/{probe.Id}/ack",
			ack with { ClientReceivedMonotonicUs = 101 })).StatusCode);
		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{setup.Session}/interfaces/{setup.Execution}/start",
			null));
		var unsafeEvent = Browser(epoch)with
		{
			Payload = JsonSerializer.SerializeToElement(new { origin = "https://example.test",
				pageKey = "p1_abcdefghijklmnopqrstuv", elementId = "private-user" })
		};
		Assert.Equal(HttpStatusCode.BadRequest, (await ProducerAsync(browser, "browser-batches",
			new BrowserBatch([unsafeEvent]))).StatusCode);
		var headingClick = Browser(epoch)with
		{
			EventType = "click",
			Payload = JsonSerializer.SerializeToElement(new { origin = "https://example.test",
				pageKey = "p1_abcdefghijklmnopqrstuv", clientX = 10, clientY = 20,
				element = new { elementInstanceId = "element-1", tag = "h2", role = (string? )null,
				type = (string? )null, domDepth = 3, rect = new { x = 0, y = 0, width = 100, height = 30 } } })
		};
		await EnsureSuccessAsync(await ProducerAsync(browser, "browser-batches", new BrowserBatch([headingClick])));
		var otherOrigin = Browser(epoch)with
		{
			Payload = JsonSerializer.SerializeToElement(new { origin = "https://other.test",
				pageKey = "p1_abcdefghijklmnopqrstuv" })
		};
		Assert.Equal(HttpStatusCode.Forbidden, (await ProducerAsync(browser, "browser-batches",
			new BrowserBatch([otherOrigin]))).StatusCode);
		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{setup.Session}/abandon", null));
		Assert.Equal(HttpStatusCode.Gone, (await ProducerAsync(browser, "browser-batches",
			new BrowserBatch([Browser(epoch)]))).StatusCode);
		var state = await ReadJsonAsync(await ProducerAsync(browser, "heartbeat", new { }));
		Assert.Equal("Revoked", state.GetProperty("status").GetString());
	}

	/// <summary>
	/// Перевіряє сценарій «Dom_feature_batches_are_typed_private_idempotent_and_independently_sequenced».
	/// </summary>
	[Fact]
	public async Task Dom_feature_batches_are_typed_private_idempotent_and_independently_sequenced()
	{
		var setup = await TelemetrySetupAsync();
		var browser = await RegisterAsync(setup.Session, setup.Execution, "Browser");
		var eye = await RegisterAsync(setup.Session, setup.Execution, "EyeTracking");
		var epoch = await EpochAsync(browser);
		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{setup.Session}/interfaces/{setup.Execution}/start",
			null));
		var snapshotsSource = Enumerable.Range(1, 5);
		System.ArgumentNullException.ThrowIfNull(snapshotsSource, "source");
		var snapshotsItems = new List<DomFeatureSnapshotItem>();
		foreach (var item2 in snapshotsSource)
		{
			var selectedItem = DomSnapshot(epoch, item2, trigger: item2 == 1 ? "execution-start" : "dom-mutation");
			snapshotsItems.Add(selectedItem);
		}

		var snapshots = snapshotsItems.ToArray();
		var accepted = await ReadJsonAsync(await ProducerAsync(browser, "dom-feature-batches",
			new DomFeatureSnapshotBatch(snapshots)));
		Assert.Equal(5, accepted.GetProperty("acceptedCount").GetInt32());
		Assert.Equal(5, accepted.GetProperty("highestAcceptedSnapshotSequence").GetInt64());
		var replay = await ReadJsonAsync(await ProducerAsync(browser, "dom-feature-batches",
			new DomFeatureSnapshotBatch(snapshots)));
		Assert.Equal(0, replay.GetProperty("acceptedCount").GetInt32());
		Assert.Equal(5, replay.GetProperty("duplicateCount").GetInt32());
		var partial = await ReadJsonAsync(await ProducerAsync(browser, "dom-feature-batches",
			new DomFeatureSnapshotBatch([snapshots[4], DomSnapshot(epoch,
			6)])));
		Assert.Equal(1, partial.GetProperty("acceptedCount").GetInt32());
		Assert.Equal(1, partial.GetProperty("duplicateCount").GetInt32());
		Assert.Equal(HttpStatusCode.Forbidden, (await ProducerAsync(eye, "dom-feature-batches",
			new DomFeatureSnapshotBatch([DomSnapshot(await EpochAsync(eye))]))).StatusCode);
		Assert.Equal(HttpStatusCode.Conflict, (await ProducerAsync(browser, "dom-feature-batches",
			new DomFeatureSnapshotBatch([snapshots[0] with { SequenceNumber = 7 }]))).StatusCode);
		Assert.Equal(HttpStatusCode.Conflict, (await ProducerAsync(browser, "dom-feature-batches",
			new DomFeatureSnapshotBatch([DomSnapshot(epoch,
			6)]))).StatusCode);
		Assert.Equal(HttpStatusCode.BadRequest, (await ProducerAsync(browser, "dom-feature-batches",
			new DomFeatureSnapshotBatch([DomSnapshot(epoch,
			0)]))).StatusCode);
		Assert.Equal(HttpStatusCode.Forbidden, (await ProducerAsync(browser, "dom-feature-batches",
			new DomFeatureSnapshotBatch([DomSnapshot(epoch,
			7, origin: "https://other.test")]))).StatusCode);
		var foreignSetup = await TelemetrySetupAsync();
		var foreignBrowser = await RegisterAsync(foreignSetup.Session, foreignSetup.Execution, "Browser");
		using (var wrongCredential = new HttpRequestMessage(HttpMethod.Post,
			$"/api/telemetry/streams/{browser.ProducerStreamId}/dom-feature-batches")
		{
			Content = JsonContent.Create(new DomFeatureSnapshotBatch([DomSnapshot(epoch, 7)]))
		}

		)
		{
			wrongCredential.Headers.Authorization = new AuthenticationHeaderValue("Bearer", foreignBrowser.RawToken);
			Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendAsync(wrongCredential)).StatusCode);
		}

		var privatePayload = JsonSerializer.Serialize(new { items = new[] { new { id = Guid.NewGuid(),
			sequenceNumber = 7, clockEpochId = epoch, documentInstanceId = epoch,
			clientWallClockAt = DateTimeOffset.UtcNow, clientMonotonicMicroseconds = 7000,
			origin = "https://example.test", pageKey = "p1_abcdefghijklmnopqrstuv", trigger = "viewport-change",
			schemaVersion = 1, extractorVersion = "rendered-dom-features/1.0.0-spike",
			fingerprint = DomSnapshot(epoch).Fingerprint, devicePixelRatio = 1, extractionDurationMs = 2.5,
			coverage = DomSnapshot(epoch).Coverage, features = DomSnapshot(epoch).Features,
			elementId = "secret-customer-id", cssClass = "secret-class", dataSecret = "PRIVATE",
			text = "Confidential customer name", value = "very-secret-value",
			href = "/account?token=SECRET#section" } } });
		using var privateRequest = new HttpRequestMessage(HttpMethod.Post,
			$"/api/telemetry/streams/{browser.ProducerStreamId}/dom-feature-batches")
		{
			Content = new StringContent(privatePayload, Encoding.UTF8, "application/json")
		};
		privateRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", browser.RawToken);
		await EnsureSuccessAsync(await _client.SendAsync(privateRequest));
		await using var scope = fixture.Services.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
		var rows = await db.Set<DomFeatureSnapshot>().Where(x => x.TelemetryStreamId == browser.ProducerStreamId)
			.OrderBy(x => x.SequenceNumber).ToListAsync();
		Assert.Equal(7, rows.Count);
		Assert.Equal(7, rows.Select(GetId).Distinct().Count());
		Assert.Equal(7, rows.Select(GetSequenceNumber).Distinct().Count());
		Assert.Equal("rendered-dom-features/1.0.0-spike", rows[0].ExtractorVersion);
		Assert.Equal("execution-start", rows[0].Trigger);
		var persisted = JsonSerializer.Serialize(rows.Select(x => new { x.Features, x.Coverage }));
		foreach (var prohibited in new[]
		{
			"secret-customer-id",
			"secret-class",
			"PRIVATE",
			"Confidential customer name",
			"very-secret-value",
			"token=SECRET",
			"#section"
		}

		)
		{
			Assert.DoesNotContain(prohibited, persisted, StringComparison.Ordinal);
		}

		Assert.Contains("totalDomNodes", persisted, StringComparison.Ordinal);
		Assert.Empty(db.ChangeTracker.Entries<BrowserTelemetryEvent>());
	}

	/// <summary>
	/// Перевіряє сценарій «Dom_snapshot_final_sequence_marks_gaps_without_changing_browser_event_sequence».
	/// </summary>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Dom_snapshot_final_sequence_marks_gaps_without_changing_browser_event_sequence(bool hasGap)
	{
		var setup = await TelemetrySetupAsync();
		var browser = await RegisterAsync(setup.Session, setup.Execution, "Browser");
		var epoch = await EpochAsync(browser);
		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{setup.Session}/interfaces/{setup.Execution}/start",
			null));
		await EnsureSuccessAsync(await ProducerAsync(browser, "browser-batches", new BrowserBatch([Browser(epoch)])));
		var snapshots = hasGap ? new[]
		{
			DomSnapshot(epoch, 1),
			DomSnapshot(epoch, 3, trigger: "dom-mutation")
		}

		: new[]
		{
			DomSnapshot(epoch, 1),
			DomSnapshot(epoch, 2),
			DomSnapshot(epoch, 3)
		};
		foreach (var snapshot in snapshots)
		{
			await EnsureSuccessAsync(await ProducerAsync(browser, "dom-feature-batches",
				new DomFeatureSnapshotBatch([snapshot])));
		}

		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{setup.Session}/interfaces/{setup.Execution}/telemetry-stop",
			null));
		await EnsureSuccessAsync(await ProducerAsync(browser, "seal", new SealRequest(1,
			FinalDomSnapshotSequenceNumber: 3)));
		await using var scope = fixture.Services.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
		var stream = await db.Set<TelemetryStream>().SingleAsync(x => x.Id == browser.ProducerStreamId);
		Assert.Equal(1, stream.HighestAcceptedSequence);
		Assert.Equal(3, stream.HighestAcceptedDomSnapshotSequence);
		Assert.Equal(hasGap, stream.DomSnapshotsIncomplete);
		Assert.Equal(hasGap, stream.IsIncomplete);
	}

	/// <summary>
	/// Перевіряє сценарій «Hosted_browser_telemetry_accepts_only_configured_Participant_Web_origin».
	/// </summary>
	[Fact]
	public async Task Hosted_browser_telemetry_accepts_only_configured_Participant_Web_origin()
	{
		var experiment = await CreateExperimentAsync();
		var interfaceResponse = await ReadJsonAsync(await _client.PostAsJsonAsync($"/api/admin/experiments/{experiment.Id}/interfaces",
			new { name = "Hosted", deliveryMode = "Hosted", startUrl = (string? )null,
				hostedTemplateKey = "cognitive-load-demo-v1", versionLabel = "v1", defaultPresentationOrder = 1 }));
		var interfaceId = interfaceResponse.GetProperty("interfaces")[0].GetProperty("id").GetGuid();
		await AddTaskAsync(experiment.Id, interfaceId, 1);
		await EnsureSuccessAsync(await _client.PostAsync($"/api/admin/experiments/{experiment.Id}/publish", null));
		var token = await CreateAccessLinkAsync(experiment.Id);
		var started = await ReadJsonAsync(await StartSessionAsync(token));
		var sessionId = started.GetProperty("sessionId").GetGuid();
		var plan = await ReadJsonAsync(await _client.GetAsync($"/api/public/sessions/{sessionId}"));
		var executionId = plan.GetProperty("interfaces")[0].GetProperty("executionId").GetGuid();
		var browser = await RegisterAsync(sessionId, executionId, "Browser");
		var epoch = await EpochAsync(browser);
		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{sessionId}/interfaces/{executionId}/start",
			null));
		var accepted = Browser(epoch)with
		{
			Payload = JsonSerializer.SerializeToElement(new { origin = "https://localhost:7016",
				pageKey = "p1_abcdefghijklmnopqrstuv", clientX = 10, clientY = 20 })
		};
		var rejected = Browser(epoch, 2)with
		{
			Payload = JsonSerializer.SerializeToElement(new { origin = "https://example.test",
				pageKey = "p1_abcdefghijklmnopqrstuv", clientX = 10, clientY = 20 })
		};
		await EnsureSuccessAsync(await ProducerAsync(browser, "browser-batches", new BrowserBatch([accepted])));
		Assert.Equal(HttpStatusCode.Forbidden, (await ProducerAsync(browser, "browser-batches",
			new BrowserBatch([rejected]))).StatusCode);
	}

	#endregion


	#region Приватні методи

	private async Task<(Guid Session, Guid Execution, Guid Task,
		string Bootstrap)> TelemetrySetupAsync(bool twoInterfaces = false)
	{
		var experiment = await CreatePublishedExperimentAsync(twoInterfaces);
		var bootstrap = await CreateAccessLinkAsync(experiment.ExperimentId);
		var session = (await ReadJsonAsync(await StartSessionAsync(bootstrap))).GetProperty("sessionId").GetGuid();
		var plan = await ReadJsonAsync(await _client.GetAsync($"/api/public/sessions/{session}"));
		var execution = plan.GetProperty("interfaces")[0];
		return (session, execution.GetProperty("executionId").GetGuid(),
			execution.GetProperty("tasks")[0].GetProperty("executionId").GetGuid(), bootstrap);
	}

	private async Task<ProducerConnection> RegisterAsync(Guid session, Guid execution, string type)
	{
		return (await (await _client.PostAsJsonAsync($"/api/public/sessions/{session}/interfaces/{execution}/telemetry-streams",
			new StreamRegistration(Guid.NewGuid(),
			type, "integration-v1"))).Content.ReadFromJsonAsync<ProducerConnection>())!;
	}

	private async Task<HttpResponseMessage> ProducerAsync(ProducerConnection connection, string path, object body)
	{
		using var request = new HttpRequestMessage(HttpMethod.Post,
			$"/api/telemetry/streams/{connection.ProducerStreamId}/{path}")
		{
			Content = JsonContent.Create(body)
		};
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

	private static BrowserItem Browser(Guid epoch, long sequence = 1)
	{
		return new(Guid.NewGuid(), sequence, epoch, epoch, DateTimeOffset.UtcNow, sequence * 1000, "pointer", 1,
			JsonSerializer.SerializeToElement(new { origin = "https://example.test",
				pageKey = "p1_abcdefghijklmnopqrstuv", clientX = 10, clientY = 20 }));
	}

	private static DomFeatureSnapshotItem DomSnapshot(Guid epoch, long sequence = 1, Guid? id = null,
		string origin = "https://example.test", string trigger = "execution-start")
	{
		var coverage = JsonSerializer.SerializeToElement(new { frameScope = "main-frame-only",
			domScope = "light-dom-only", iframeContentsTraversed = false, shadowDomTraversed = false,
			shadowHostDetection = "open-only" });
		var features = JsonSerializer.SerializeToElement(new { totalDomNodes = 5, visibleDomNodes = 4,
			maxDomDepth = 3, meanDomDepth = 1.4, buttonsCount = 1, linksCount = 1, inputsCount = 1, selectsCount = 0,
			textareasCount = 0, formsCount = 1, imagesCount = 0, interactiveElementsCount = 3, headingsCount = 1,
			listsCount = 0, tablesCount = 0, dialogsCount = 0, navigationLandmarksCount = 0,
			semanticLandmarksCount = 1, visibleTextBlocksCount = 2, viewportWidth = 1280, viewportHeight = 720,
			documentWidth = 1280, documentHeight = 1440, scrollablePageRatio = 2.0,
			interactiveElementsPerViewport = 1.5, interactiveDensity = 0.75, iframeElementsCount = 0,
			shadowHostCount = 0 });
		var pageKey = "p1_abcdefghijklmnopqrstuv";
		var fingerprint = CanonicalHash(new { pageKey, devicePixelRatio = 1.0, coverage, features });
		var result2 = id ?? Guid.NewGuid();
		return new DomFeatureSnapshotItem(result2, sequence, epoch, epoch, DateTimeOffset.UtcNow, sequence * 1000,
			origin, pageKey, trigger, 1, "rendered-dom-features/1.0.0-spike", fingerprint, 1, 2.5, coverage, features);
	}

	private static string CanonicalHash<T>(T value)
	{
		using var buffer = new MemoryStream();
		using (var writer = new Utf8JsonWriter(buffer))
		{
			WriteCanonical(writer, JsonSerializer.SerializeToElement(value,
				new JsonSerializerOptions(JsonSerializerDefaults.Web)));
		}

		return Convert.ToHexStringLower(SHA256.HashData(buffer.ToArray()));
	}

	private static void WriteCanonical(Utf8JsonWriter writer, JsonElement value)
	{
		if (value.ValueKind == JsonValueKind.Object)
		{
			writer.WriteStartObject();
			foreach (var property in value.EnumerateObject().OrderBy(GetTelemetryPropertyName, StringComparer.Ordinal))
			{
				writer.WritePropertyName(property.Name);
				WriteCanonical(writer, property.Value);
			}

			writer.WriteEndObject();
		}
		else if (value.ValueKind == JsonValueKind.Array)
		{
			writer.WriteStartArray();
			foreach (var element in value.EnumerateArray())
			{
				WriteCanonical(writer, element);
			}

			writer.WriteEndArray();
		}
		else if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number))
		{
			writer.WriteNumberValue(number);
		}
		else
		{
			value.WriteTo(writer);
		}
	}

	private static CalibrationArtifact Calibration()
	{
		return new(Guid.NewGuid(), "affine-v1", "test-model", new string ('a', 64), "test-preprocessing-v1",
			[0.5, 1, 0], [0.5, 0, 1], ["1", "yaw", "pitch"], 1920, 1080, 0, 0, true, DateTimeOffset.UtcNow,
			JsonSerializer.SerializeToElement(new { testFixture = true }));
	}

	private static GazeItem Gaze(Guid epoch, Guid calibration, long sequence = 1)
	{
		return new(Guid.NewGuid(), sequence, epoch, DateTimeOffset.UtcNow, sequence * 1000, sequence, 0.1, 0.2, 0.9,
			true, null, 12, calibration, 0.6, 0.7, true, "1:1", "1:2");
	}

	private int SumConcurrent_retries_serialize_without_duplicates_and_expired_credentials_fail(JsonElement x)
	{
		return x.GetProperty("acceptedCount").GetInt32();
	}

	private int SumConcurrent_retries_serialize_without_duplicates_and_expired_credentials_fail2(JsonElement x)
	{
		return x.GetProperty("duplicateCount").GetInt32();
	}

	private static string GetTelemetryPropertyName(JsonProperty x)
	{
		return x.Name;
	}

	private Guid GetId(DomFeatureSnapshot x)
	{
		return x.Id;
	}

	private long GetSequenceNumber(DomFeatureSnapshot x)
	{
		return x.SequenceNumber;
	}

	#endregion
}
