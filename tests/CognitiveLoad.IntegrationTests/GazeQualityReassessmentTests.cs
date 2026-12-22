using System.Security.Cryptography;
using System.Text.Json;
using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Metrics;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Infrastructure.Metrics;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.IntegrationTests;

public class GazeQualityReassessmentTests
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Gaze_refresh_updates_only_gaze_and_preserves_reference_other_intervals_and_cached_result».
	/// </summary>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Gaze_refresh_updates_only_gaze_and_preserves_reference_other_intervals_and_cached_result(bool partial)
	{
		await using var database = await TestDatabase.StartAsync();
		await using var db = new CognitiveLoadDbContext(new DbContextOptionsBuilder<CognitiveLoadDbContext>().UseNpgsql(database.Connection)
			.Options);
		await db.Database.MigrateAsync();
		var at = DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.AddHours(-1).ToUnixTimeMilliseconds());
		var experiment = Experiment.Create("Quality refresh", null, at);
		experiment.SetGazeTrackingPolicy(GazeTrackingPolicy.Required);
		var face = experiment.AddInterface("Site", null, "https://example.org", "1", 1);
		var task = experiment.AddTask(face.Id, "Task", "Complete", 1, TaskCompletionMode.ManualConfirmation);
		experiment.Publish(at.AddSeconds(1));
		var link = experiment.IssueAccessLink(RandomNumberGenerator.GetBytes(32), at.AddSeconds(2));
		var session = Session.Start(link.Id, "P-QUALITYTEST", at.AddSeconds(3));
		var execution = session.ScheduleInterface(face.Id, 1, [new TaskPresentation(task.Id, 1)]);
		var taskId = execution.TaskExecutions.Single().Id;
		session.StartInterface(execution.Id, at.AddSeconds(4));
		session.StartTask(execution.Id, taskId, at.AddSeconds(4));
		session.CompleteTask(execution.Id, taskId, at.AddSeconds(14));
		session.CompleteInterface(execution.Id, at.AddSeconds(15));
		var reference = Guid.NewGuid();
		var metric = new TaskMetricResult
		{
			SessionTaskExecutionId = taskId,
			CalculatedAt = at.AddSeconds(16),
			TaskCompletionTimeMs = 10000,
			QuadrantGazeDwellMeanMs = 777,
			InputsJson = JsonSerializer.Serialize(new { ContextPolicyVersion = 11,
				GazeQualityPolicy = "capture-quality-v1", GazeEligibleForAnalysis = true,
				ReferenceExecutionId = reference, ReferenceActiveTimeMs = 1234 }),
			QualityFlags = (long)MetricQualityFlag.IncompleteScreenObservation
		};
		var interval = new GazeDwellInterval
		{
			TaskMetricResultId = metric.Id,
			Quadrant = "Q1",
			StartedAt = at.AddSeconds(4),
			FinishedAt = at.AddSeconds(5),
			DurationMs = 1000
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
		var focus = new TaskFocusInterval
		{
			TaskMetricResultId = metric.Id,
			StartedAt = at.AddSeconds(6),
			FinishedAt = at.AddSeconds(6.2),
			DurationMs = 200
		};
		db.AddRange(experiment, session, metric, interval, inactivity, focus);
		await db.SaveChangesAsync();
		var metricCalculator = new MetricCalculator();
		var result1 = TimeProvider.System;
		var httpContextAccessor = new HttpContextAccessor();
		var service = new TaskMetricService(db, metricCalculator, result1, httpContextAccessor);
		if (partial)
		{
			var samplesSource = Enumerable.Range(0, 35);
			System.ArgumentNullException.ThrowIfNull(samplesSource, "source");
			var samplesItems = new List<GazeMetricSample>();
			foreach (var item in samplesSource)
			{
				var result = at.AddSeconds(4).AddMilliseconds(item * 100);
				var selectedItem = new GazeMetricSample(result, true, true, .2, .2, item + 1);
				samplesItems.Add(selectedItem);
			}

			var samples = samplesItems.ToArray();
			await GazeQualityRefresh.RecalculateAsync(db, metric, samples, at.AddSeconds(4), at.AddSeconds(14),
				new(null,
				null, 3000, false), true, DateTimeOffset.UtcNow, default);
			await db.SaveChangesAsync();
		}

		await service.CalculateAsync(taskId, default);
		var saved = await db.TaskMetricResults.AsNoTracking().SingleAsync();
		Assert.Equal(10000, saved.TaskCompletionTimeMs);
		Assert.Equal(inactivity.Id, (await db.TaskInactivityIntervals.AsNoTracking().SingleAsync()).Id);
		Assert.Equal(focus.Id, (await db.TaskFocusIntervals.AsNoTracking().SingleAsync()).Id);
		var dwells = await db.GazeDwellIntervals.AsNoTracking().ToArrayAsync();
		Assert.DoesNotContain(dwells, x => x.Id == interval.Id);
		if (partial)
		{
			Assert.True(saved.QuadrantGazeDwellMeanMs > 0);
			Assert.NotEmpty(dwells);
			Assert.All(dwells, x => Assert.False(x.StartedAt < focus.FinishedAt && x.FinishedAt > focus.StartedAt));
			Assert.True(dwells.Sum(GetDurationMs) <= 3200);
		}
		else
		{
			Assert.Null(saved.QuadrantGazeDwellMeanMs);
			Assert.Empty(dwells);
		}

		Assert.True(((MetricQualityFlag)saved.QualityFlags).HasFlag(MetricQualityFlag.IncompleteScreenObservation));
		Assert.Equal(!partial, ((MetricQualityFlag)saved.QualityFlags).HasFlag(MetricQualityFlag.LowGazeCoverage));
		Assert.Equal(partial, ((MetricQualityFlag)saved.QualityFlags).HasFlag(MetricQualityFlag.PartialGazeCoverage));
		using var json = JsonDocument.Parse(saved.InputsJson);
		Assert.Equal(CaptureQuality.PolicyVersion, json.RootElement.GetProperty("GazeQualityPolicy").GetString());
		Assert.Equal(partial, json.RootElement.GetProperty("GazeEligibleForAnalysis").GetBoolean());
		Assert.Equal(MetricCalculator.GazeEstimationPolicyVersion,
			json.RootElement.GetProperty("GazeEstimationPolicy").GetString());
		Assert.Equal(reference, json.RootElement.GetProperty("ReferenceExecutionId").GetGuid());
		Assert.Equal(1234, json.RootElement.GetProperty("ReferenceActiveTimeMs").GetInt32());
		await service.CalculateAsync(taskId, default);
		Assert.Equal(saved.CalculatedAt, (await db.TaskMetricResults.AsNoTracking().SingleAsync()).CalculatedAt);
	}

	#endregion


	#region Приватні методи

	private double GetDurationMs(GazeDwellInterval x)
	{
		return x.DurationMs;
	}

	#endregion
}
