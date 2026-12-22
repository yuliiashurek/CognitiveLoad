using System.Security.Cryptography;
using System.Text.Json;
using CognitiveLoad.Application.Datasets;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Metrics;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Domain.Telemetry;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CognitiveLoad.IntegrationTests;

public class GazeModelUsageTests
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Required_gaze_uses_partial_observations_and_falls_back_only_when_no_usable_dwell_or_calibration».
	/// </summary>
	[Fact]
	public async Task Required_gaze_uses_partial_observations_and_falls_back_only_when_no_usable_dwell_or_calibration()
	{
		await using var database = await TestDatabase.StartAsync();
		await using var db = new CognitiveLoadDbContext(new DbContextOptionsBuilder<CognitiveLoadDbContext>().UseNpgsql(database.Connection)
			.Options);
		await db.Database.MigrateAsync();
		var at = DateTimeOffset.UtcNow.AddHours(-1);
		var experiment = Experiment.Create("Gaze model use", null, at);
		experiment.SetGazeTrackingPolicy(GazeTrackingPolicy.Required);
		var face = experiment.AddInterface("Site", null, "https://example.org", "1", 1);
		var task = experiment.AddTask(face.Id, "Task", "Complete", 1, TaskCompletionMode.ManualConfirmation);
		experiment.Publish(at.AddSeconds(1));
		var link = experiment.IssueAccessLink(RandomNumberGenerator.GetBytes(32), at.AddSeconds(2));
		db.Add(experiment);
		var expected = new Dictionary<Guid, int>();
		foreach (var kind in new[]
		{
			"partial",
			"insufficient",
			"zero-dwell",
			"no-calibration"
		}

		)
		{
			var session = Session.Start(link.Id, "P-GAZEMODEL" + expected.Count, at.AddSeconds(3));
			var execution = session.ScheduleInterface(face.Id, 1, [new TaskPresentation(task.Id, 1)]);
			var taskId = execution.TaskExecutions.Single().Id;
			session.StartInterface(execution.Id, at.AddSeconds(4));
			session.StartTask(execution.Id, taskId, at.AddSeconds(4));
			session.CompleteTask(execution.Id, taskId, at.AddSeconds(14));
			session.CompleteInterface(execution.Id, at.AddSeconds(15));
			db.Add(session);
			if (kind != "no-calibration")
			{
				db.Add(new CalibrationRun { Id = Guid.NewGuid(), SessionId = session.Id,
					GazeModelSha256 = new string ('a',
					64), ClientCreatedAt = at.AddSeconds(3), ServerReceivedAt = at.AddSeconds(3) });
			}

			db.Add(new TaskMetricResult { SessionTaskExecutionId = taskId, CalculatedAt = at.AddSeconds(16),
				TaskCompletionTimeMs = 10000, TaskSuccess = true, WeightedErrorRate = 0, InteractionOverhead = .1,
				InactivityRatio = .1, RelativeMousePathLength = .1, RevisitRate = .1, StateVisitCount = 10,
				UniqueStateCount = 9, QuadrantGazeDwellMeanMs = kind == "zero-dwell" ? 0 : 200,
				ValidGazeSampleCount = 40, InputsJson = JsonSerializer.Serialize(new { ReferenceActiveTimeMs = 5000,
				GazeEligibleForAnalysis = kind != "insufficient", GazeObservedCoverage = .1,
				RevisitEligibleForAnalysis = true }) });
			expected[taskId] = kind == "partial" ? 8 : 7;
		}

		await db.SaveChangesAsync();
		var services = new ServiceCollection();
		CognitiveLoad.Infrastructure.DependencyInjection.AddInfrastructure(services,
			new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,
				string?> { ["ConnectionStrings:CognitiveLoadDatabase"] = database.Connection }).Build());
		await using var provider = services.BuildServiceProvider();
		await using var scope = provider.CreateAsyncScope();
		var dataset = await scope.ServiceProvider.GetRequiredService<IExperimentDatasetService>()
			.GetAsync(experiment.Id,
			DatasetPopulation.All, default);
		Assert.Equal(expected.Count, dataset.Rows.Count);
		Assert.All(dataset.Rows, row =>
		{
			Assert.Equal(expected[row.SessionTaskExecutionId], row.IntegralIndexMetricCount);
			Assert.Equal("insufficient-interface-passages", row.IntegralIndexStatus);
		});
	}

	#endregion
}
