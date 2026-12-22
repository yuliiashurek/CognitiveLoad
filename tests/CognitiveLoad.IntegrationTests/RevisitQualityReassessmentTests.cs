using System.Security.Cryptography;
using System.Text.Json;
using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Metrics;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Domain.Telemetry;
using CognitiveLoad.Infrastructure.Metrics;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.IntegrationTests;

public sealed class RevisitQualityReassessmentTests
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Cached_revisit_refresh_uses_observed_partial_navigation_preserves_other_metrics_and_waits_for_seal».
	/// </summary>
	[Theory]
	[InlineData(true, false, false)]
	[InlineData(false, false, false)]
	[InlineData(true, true, false)]
	[InlineData(true, false, true)]
	public async Task Cached_revisit_refresh_uses_observed_partial_navigation_preserves_other_metrics_and_waits_for_seal(bool observedNavigation,
		bool activeStream, bool pageOnly)
	{
		await using var database = await TestDatabase.StartAsync();
		await using var db = new CognitiveLoadDbContext(new DbContextOptionsBuilder<CognitiveLoadDbContext>().UseNpgsql(database.Connection)
			.Options);
		await db.Database.MigrateAsync();
		var at = DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.AddHours(-1).ToUnixTimeMilliseconds());
		var experiment = Experiment.Create("Revisit quality refresh", null, at);
		var face = experiment.AddInterface("External site", null, "https://example.org", "1", 1);
		var task = experiment.AddTask(face.Id, "Task", "Complete", 1, TaskCompletionMode.ManualConfirmation);
		experiment.Publish(at.AddSeconds(1));
		var link = experiment.IssueAccessLink(RandomNumberGenerator.GetBytes(32), at.AddSeconds(2));
		var session = Session.Start(link.Id, "P-REVISITTEST", at.AddSeconds(3));
		var execution = session.ScheduleInterface(face.Id, 1, [new TaskPresentation(task.Id, 1)]);
		var taskId = execution.TaskExecutions.Single().Id;
		session.StartInterface(execution.Id, at.AddSeconds(4));
		session.StartTask(execution.Id, taskId, at.AddSeconds(4));
		session.CompleteTask(execution.Id, taskId, at.AddSeconds(14));
		session.CompleteInterface(execution.Id, at.AddSeconds(15));
		var referenceId = Guid.NewGuid();
		var metric = new TaskMetricResult
		{
			SessionTaskExecutionId = taskId,
			CalculatedAt = at.AddSeconds(16),
			TaskSuccess = true,
			TaskCompletionTimeMs = 10000,
			WeightedErrorRate = .1,
			InteractionOverhead = .25,
			InactivityRatio = .2,
			ActualMousePathLength = 100,
			ActualMousePathLengthNormalized = 1.5,
			RelativeMousePathLength = .5,
			QuadrantGazeDwellMeanMs = 777,
			RevisitRate = .9,
			ValidGazeSampleCount = 80,
			MouseSampleCount = 12,
			QualityFlags = (long)(MetricQualityFlag.IncompleteScreenObservation | MetricQualityFlag.PartialGazeCoverage),
			InputsJson = JsonSerializer.Serialize(new { ContextPolicyVersion = 11,
				GazeQualityPolicy = CaptureQuality.PolicyVersion,
				GazeEstimationPolicy = MetricCalculator.GazeEstimationPolicyVersion, GazeEligibleForAnalysis = true,
				ReferenceExecutionId = referenceId, ReferenceActiveTimeMs = 1234, RevisitPolicy = "old-policy",
				RevisitEligibleForAnalysis = false, StateSequence = new[] { "step:old-checkpoint" } })
		};
		var owner = new Account
		{
			Id = Guid.NewGuid(),
			UserName = "revisit-refresh-owner"
		};
		var model = new WorkloadModelVersion
		{
			AdministratorId = owner.Id,
			MetricCount = 8,
			FeatureVersion = "relative-time-active-v1",
			Status = "Active",
			CreatedAt = at
		};
		var prediction = new WorkloadPrediction
		{
			SessionTaskExecutionId = taskId,
			ModelVersionId = model.Id,
			MetricCount = 8,
			FeatureHash = new string ('a', 64),
			Score = 55,
			CreatedAt = at.AddSeconds(16)
		};
		var dwell = new GazeDwellInterval
		{
			TaskMetricResultId = metric.Id,
			Quadrant = "Q1",
			StartedAt = at.AddSeconds(7),
			FinishedAt = at.AddSeconds(8),
			DurationMs = 1000
		};
		var focus = new TaskFocusInterval
		{
			TaskMetricResultId = metric.Id,
			StartedAt = at.AddSeconds(9),
			FinishedAt = at.AddSeconds(9.2),
			DurationMs = 200
		};
		var inactivity = new TaskInactivityInterval
		{
			TaskMetricResultId = metric.Id,
			StartedAt = at.AddSeconds(10),
			FinishedAt = at.AddSeconds(11),
			DurationMs = 1000,
			Type = InactivityIntervalType.InAppInactivity,
			IncludedInMetric = true
		};
		var result = Guid.NewGuid();
		var result1 = session.Id;
		var result2 = execution.Id;
		var result3 = ProducerType.Browser;
		var result4 = at.AddSeconds(3);
		var stream = new TelemetryStream(result, result1, result2, result3, "revisit-test", result4);
		stream.Activate(at.AddSeconds(4));
		var epoch = new TelemetryClockEpoch
		{
			Id = Guid.NewGuid(),
			TelemetryStreamId = stream.Id,
			Kind = "test",
			ClientWallClockAt = at.AddSeconds(4),
			ClientMonotonicMicroseconds = 0,
			ServerReceivedAt = at.AddSeconds(4)
		};
		var events = new List<BrowserTelemetryEvent>();
		if (pageOnly)
		{
			AddEvent(events, stream, epoch, taskId, at, 4,
				new { kind = "screen-observer-health", documentVisible = true, navigationAnchorsAvailable = true });
			AddEvent(events, stream, epoch, taskId, at, 4.1, new { origin = "https://example.org", pageKey = "A" },
				"document-start");
			AddEvent(events, stream, epoch, taskId, at, 4.2, new { origin = "https://example.org", pageKey = "A" },
				"page-navigation");
			AddEvent(events, stream, epoch, taskId, at, 4.3, new { origin = "https://example.org", pageKey = "B" },
				"page-navigation");
			AddEvent(events, stream, epoch, taskId, at, 4.4, new { origin = "https://example.org", pageKey = "A" },
				"page-navigation");
		}
		else if (observedNavigation)
		{
			AddEvent(events, stream, epoch, taskId, at, 4.1,
				new { logicalStateId = "screen-v3:A", kind = "screen-visit" });
			AddEvent(events, stream, epoch, taskId, at, 4.2,
				new { logicalStateId = "screen-v3:A", kind = "screen-visit" });
			AddEvent(events, stream, epoch, taskId, at, 4.3,
				new { logicalStateId = "screen-v3:B", kind = "screen-visit" });
			AddEvent(events, stream, epoch, taskId, at, 4.4,
				new { logicalStateId = "screen-v3:A", kind = "screen-visit" });
		}
		else
		{
			AddEvent(events, stream, epoch, taskId, at, 4.1,
				new { kind = "participant-step-completed", stepId = Guid.NewGuid() });
		}

		if (pageOnly)
		{
			for (var second = 5; second <= 14; second++)
			{
				AddEvent(events, stream, epoch, taskId, at, second,
					new { kind = "screen-observer-health", documentVisible = true, navigationAnchorsAvailable = true });
			}
		}
		else
		{
			AddEvent(events, stream, epoch, taskId, at, 5,
				new { kind = "screen-observer-health", documentVisible = true, navigationAnchorsAvailable = true });
			AddEvent(events, stream, epoch, taskId, at, 6,
				new { kind = "screen-observer-health", documentVisible = true, navigationAnchorsAvailable = true });
		}

		if (!activeStream)
		{
			stream.RequestStop(at.AddSeconds(15));
			stream.Seal(events.Count, false, at.AddSeconds(16), 0);
		}

		db.AddRange(experiment, session, metric, dwell, focus, inactivity, stream, epoch, owner, model, prediction);
		db.AddRange(events);
		await db.SaveChangesAsync();
		var metricCalculator = new MetricCalculator();
		var result5 = TimeProvider.System;
		var httpContextAccessor = new HttpContextAccessor();
		var service = new TaskMetricService(db, metricCalculator, result5, httpContextAccessor);
		await service.CalculateAsync(taskId, default);
		var saved = await db.TaskMetricResults.AsNoTracking().SingleAsync();
		Assert.True(saved.TaskSuccess);
		Assert.Equal(10000, saved.TaskCompletionTimeMs);
		Assert.Equal(.1, saved.WeightedErrorRate);
		Assert.Equal(.25, saved.InteractionOverhead);
		Assert.Equal(.2, saved.InactivityRatio);
		Assert.Equal(100, saved.ActualMousePathLength);
		Assert.Equal(1.5, saved.ActualMousePathLengthNormalized);
		Assert.Equal(.5, saved.RelativeMousePathLength);
		Assert.Equal(777, saved.QuadrantGazeDwellMeanMs);
		Assert.Equal(80, saved.ValidGazeSampleCount);
		Assert.Equal(dwell.Id, (await db.GazeDwellIntervals.AsNoTracking().SingleAsync()).Id);
		Assert.Equal(focus.Id, (await db.TaskFocusIntervals.AsNoTracking().SingleAsync()).Id);
		Assert.Equal(inactivity.Id, (await db.TaskInactivityIntervals.AsNoTracking().SingleAsync()).Id);
		Assert.Equal(events.Count, await db.Set<BrowserTelemetryEvent>().CountAsync());
		var frozen = await db.Set<WorkloadPrediction>().AsNoTracking().SingleAsync();
		Assert.Equal(prediction.Id, frozen.Id);
		Assert.Equal(prediction.Score, frozen.Score);
		Assert.Equal(prediction.ModelVersionId, frozen.ModelVersionId);
		Assert.Equal(prediction.FeatureHash, frozen.FeatureHash);
		using var json = JsonDocument.Parse(saved.InputsJson);
		Assert.Equal(referenceId, json.RootElement.GetProperty("ReferenceExecutionId").GetGuid());
		Assert.Equal(1234, json.RootElement.GetProperty("ReferenceActiveTimeMs").GetInt32());
		Assert.True(json.RootElement.GetProperty("GazeEligibleForAnalysis").GetBoolean());
		if (activeStream)
		{
			Assert.Equal(.9, saved.RevisitRate);
			Assert.Equal(at.AddSeconds(16), saved.CalculatedAt);
			Assert.Equal("old-policy", json.RootElement.GetProperty("RevisitPolicy").GetString());
		}
		else
		{
			Assert.Equal(RevisitObservation.PolicyVersion, json.RootElement.GetProperty("RevisitPolicy").GetString());
			Assert.Equal(observedNavigation, json.RootElement.GetProperty("RevisitEligibleForAnalysis").GetBoolean());
			if (pageOnly)
			{
				Assert.InRange(json.RootElement.GetProperty("ScreenObservationCoverage").GetDouble(), .8, 1);
			}
			else
			{
				Assert.Equal(.1, json.RootElement.GetProperty("ScreenObservationCoverage").GetDouble(), 10);
			}

			Assert.Equal(!observedNavigation,
				((MetricQualityFlag)saved.QualityFlags).HasFlag(MetricQualityFlag.IncompleteScreenObservation));
			Assert.Equal(observedNavigation,
				((MetricQualityFlag)saved.QualityFlags).HasFlag(MetricQualityFlag.PartialScreenObservation));
			Assert.True(((MetricQualityFlag)saved.QualityFlags).HasFlag(MetricQualityFlag.PartialGazeCoverage));
			if (observedNavigation)
			{
				Assert.Equal(1d / 3, saved.RevisitRate!.Value, 12);
				Assert.Equal(3, saved.StateVisitCount);
				Assert.Equal(2, saved.UniqueStateCount);
				Assert.Equal("limited", json.RootElement.GetProperty("RevisitCoverageLevel").GetString());
				var statesSource = json.RootElement.GetProperty("StateSequence").EnumerateArray();
				var statesItems = new List<string?>();
				foreach (var item in statesSource)
				{
					var selectedItem = item.GetString();
					statesItems.Add(selectedItem);
				}

				var states = statesItems.ToArray();
				if (pageOnly)
				{
					Assert.Equal("observed-pages", json.RootElement.GetProperty("RevisitObservationScope").GetString());
					Assert.Equal(3, states.Length);
					Assert.Equal(states[0], states[2]);
					Assert.NotEqual(states[0], states[1]);
				}
				else
				{
					Assert.Equal(new[] { "screen-v3:A", "screen-v3:B", "screen-v3:A" }, states);
				}
			}
			else
			{
				Assert.Null(saved.RevisitRate);
				Assert.Equal(0, saved.StateVisitCount);
				Assert.True(((MetricQualityFlag)saved.QualityFlags).HasFlag(MetricQualityFlag.NoLogicalStateVisits));
			}
		}

		await service.CalculateAsync(taskId, default);
		var repeated = await db.TaskMetricResults.AsNoTracking().SingleAsync();
		Assert.Equal(saved.CalculatedAt, repeated.CalculatedAt);
		Assert.Equal(saved.InputsJson, repeated.InputsJson);
	}

	#endregion


	#region Приватні методи

	private void AddEvent(List<BrowserTelemetryEvent> events, TelemetryStream stream, TelemetryClockEpoch epoch,
		Guid taskId, DateTimeOffset at, double seconds, object payload, string eventType = "state-changed")
	{
		var sequence = events.Count + 1;
		events.Add(new BrowserTelemetryEvent { Id = Guid.NewGuid(), TelemetryStreamId = stream.Id,
			ClockEpochId = epoch.Id, SessionTaskExecutionId = taskId, DocumentInstanceId = epoch.Id,
			SequenceNumber = sequence, ClientWallClockAt = at.AddSeconds(seconds),
			ClientMonotonicMicroseconds = sequence * 1000, ServerReceivedAt = at.AddSeconds(16),
			EventType = eventType, SchemaVersion = 1, Payload = JsonSerializer.Serialize(payload),
			ContentHash = new string ('a',
			64) });
		stream.Accept(sequence);
	}

	#endregion
}
