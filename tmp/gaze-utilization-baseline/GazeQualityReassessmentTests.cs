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

public sealed class GazeQualityReassessmentTests
{
	[Fact]
	public async Task Cached_metric_reassesses_gaze_once_without_recomputing_other_metrics_or_intervals()
	{
		await using var database = await TestDatabase.StartAsync();
		await using var db = new CognitiveLoadDbContext(new DbContextOptionsBuilder<CognitiveLoadDbContext>().UseNpgsql(database.Connection).Options);
		await db.Database.MigrateAsync();
		var at = DateTimeOffset.UtcNow.AddHours(-1);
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
		var metric = new TaskMetricResult { SessionTaskExecutionId = taskId, CalculatedAt = at.AddSeconds(16),
			TaskCompletionTimeMs = 10000, QuadrantGazeDwellMeanMs = 777,
			InputsJson = JsonSerializer.Serialize(new { ContextPolicyVersion = 11, GazeQualityPolicy = "capture-quality-v1",
				GazeEligibleForAnalysis = true, ReferenceExecutionId = reference, ReferenceActiveTimeMs = 1234 }),
			QualityFlags = (long)MetricQualityFlag.IncompleteScreenObservation };
		var interval = new GazeDwellInterval { TaskMetricResultId = metric.Id, Quadrant = "Q1",
			StartedAt = at.AddSeconds(4), FinishedAt = at.AddSeconds(5), DurationMs = 1000 };
		db.AddRange(experiment, session, metric, interval);
		await db.SaveChangesAsync();
		var service = new TaskMetricService(db, new MetricCalculator(), TimeProvider.System, new HttpContextAccessor());
		await service.CalculateAsync(taskId, default);
		var saved = await db.TaskMetricResults.AsNoTracking().SingleAsync();
		Assert.Equal(10000, saved.TaskCompletionTimeMs);
		Assert.Equal(777, saved.QuadrantGazeDwellMeanMs);
		Assert.Equal(interval.Id, (await db.GazeDwellIntervals.AsNoTracking().SingleAsync()).Id);
		Assert.True(((MetricQualityFlag)saved.QualityFlags).HasFlag(MetricQualityFlag.IncompleteScreenObservation));
		Assert.True(((MetricQualityFlag)saved.QualityFlags).HasFlag(MetricQualityFlag.LowGazeCoverage));
		using var json = JsonDocument.Parse(saved.InputsJson);
		Assert.Equal(CaptureQuality.PolicyVersion, json.RootElement.GetProperty("GazeQualityPolicy").GetString());
		Assert.False(json.RootElement.GetProperty("GazeEligibleForAnalysis").GetBoolean());
		Assert.Equal(reference, json.RootElement.GetProperty("ReferenceExecutionId").GetGuid());
		Assert.Equal(1234, json.RootElement.GetProperty("ReferenceActiveTimeMs").GetInt32());
		await service.CalculateAsync(taskId, default);
		Assert.Equal(saved.CalculatedAt, (await db.TaskMetricResults.AsNoTracking().SingleAsync()).CalculatedAt);
	}
}
