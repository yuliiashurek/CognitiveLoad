using System.Security.Cryptography;
using System.Text.Json;
using CognitiveLoad.Application.Analytics;
using CognitiveLoad.Application.Datasets;
using CognitiveLoad.Application.Models;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Infrastructure.Metrics;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.IntegrationTests;

public class WorkloadTrainingTests
{
	private class Dataset : IExperimentDatasetService
	{
		public List<ExperimentDatasetRow> Rows { get; } = [];
		public int Reads { get; private set; }


		#region Публічні методи

		/// <summary>
		/// Повертає дані набору даних.
		/// </summary>
		public Task<ExperimentDatasetPreview> GetAsync(Guid id, DatasetPopulation population, CancellationToken ct)
		{
			Reads++;
			return Task.FromResult(new ExperimentDatasetPreview(0, Rows.Count, Rows.Count, 0, 0, Rows.Count,
				Rows.Where(x => x.ExperimentId == id).ToArray()));
		}

		/// <summary>
		/// Експортує набір даних у форматі CSV.
		/// </summary>
		public Task<byte[]> ExportCsvAsync(Guid id, DatasetPopulation population, CancellationToken ct,
			Guid[]? executionIds = null)
		{
			throw new NotSupportedException();
		}

		#endregion
	}


	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Five_passages_by_one_person_train_and_each_five_new_passages_trigger_one_attempt».
	/// </summary>
	[Theory]
	[InlineData(7, false, false)]
	[InlineData(7, true, false)]
	[InlineData(8, false, false)]
	[InlineData(7, false, true)]
	[InlineData(8, false, true)]
	public async Task Five_passages_by_one_person_train_and_each_five_new_passages_trigger_one_attempt(int metricCount,
		bool historicalMissingGaze, bool partialScreenObservation)
	{
		await using var database = await TestDatabase.StartAsync();
		await using var db = new CognitiveLoadDbContext(new DbContextOptionsBuilder<CognitiveLoadDbContext>().UseNpgsql(database.Connection)
			.Options);
		await db.Database.MigrateAsync();
		var owner = Guid.NewGuid();
		db.Add(new Account { Id = owner, UserName = "owner" });
		var at = DateTimeOffset.UtcNow.AddHours(-2);
		var experiment = Experiment.Create("Training", null, at);
		var face = experiment.AddInterface("Site", null, "https://example.test/", "1", 1);
		var task = experiment.AddTask(face.Id, "Task", "Complete", 1, TaskCompletionMode.ClientSignal);
		experiment.Publish(at.AddSeconds(1));
		var link = experiment.IssueAccessLink(RandomNumberGenerator.GetBytes(32), at.AddSeconds(2));
		db.Add(experiment);
		db.Entry(experiment).Property<Guid?>("OwnerAccountId").CurrentValue = owner;
		var data = new Dataset();
		var person = Guid.NewGuid();
		var ordinal = 0;
		for (var i = 0; i < 3; i++)
		{
			AddEvent(link, ref ordinal, at, face, task, db, experiment, person, partialScreenObservation, metricCount,
				historicalMissingGaze, data);
		}

		AddEvent(link, ref ordinal, at, face, task, db, experiment, person, partialScreenObservation, metricCount,
			historicalMissingGaze, data, "incorrect-result");
		foreach (var kind in new[]
		{
			"no-survey",
			"technical-failure",
			"reference",
			"incomplete",
			"legacy",
			"no-observed-states"
		}

		)
		{
			AddEvent(link, ref ordinal, at, face, task, db, experiment, person, partialScreenObservation, metricCount,
				historicalMissingGaze, data, kind);
		}

		await db.SaveChangesAsync();
		var service = new WorkloadTrainingService(db, data);
		await service.RunAsync(default);
		Assert.DoesNotContain(await service.HistoryAsync(owner, default),
			DoesNotContainFive_passages_by_one_person_train_and_each_five_new_passages_trigger_one_attempt);
		AddEvent(link, ref ordinal, at, face, task, db, experiment, person, partialScreenObservation, metricCount,
			historicalMissingGaze, data);
		await db.SaveChangesAsync();
		await service.RunAsync(default);
		var active = await db.Set<WorkloadModelVersion>().SingleAsync(x => x.Status == "Active"
			&& x.MetricCount == metricCount);
		Assert.Equal(5, JsonSerializer.Deserialize<Guid[]>(active.SeenExecutionIdsJson)!.Length);
		using (var validation = JsonDocument.Parse(active.ValidationJson))
		{
			Assert.Equal(1, validation.RootElement.GetProperty("ParticipantCount").GetInt32());
			Assert.Equal(5, validation.RootElement.GetProperty("Candidate").GetProperty("Count").GetInt32());
		}

		var saved = await db.Set<WorkloadPrediction>().AsNoTracking().ToDictionaryAsync(x => x.Id,
			x => new { x.Score, x.ModelVersionId });
		// Придатні проходження без опитування та попередні проходження можуть отримувати прогноз,
		// навіть якщо вони не входять до навчальної вибірки.
		Assert.Equal(7, saved.Count);
		var previousCount = await db.Set<WorkloadModelVersion>().CountAsync(x => x.MetricCount == metricCount);
		for (var i = 0; i < 4; i++)
		{
			AddEvent(link, ref ordinal, at, face, task, db, experiment, person, partialScreenObservation, metricCount,
				historicalMissingGaze, data);
		}

		await db.SaveChangesAsync();
		await service.RunAsync(default);
		Assert.Equal(previousCount, await db.Set<WorkloadModelVersion>().CountAsync(x => x.MetricCount == metricCount));
		AddEvent(link, ref ordinal, at, face, task, db, experiment, person, partialScreenObservation, metricCount,
			historicalMissingGaze, data);
		await db.SaveChangesAsync();
		await service.RunAsync(default);
		Assert.Equal(previousCount + 1,
			await db.Set<WorkloadModelVersion>().CountAsync(x => x.MetricCount == metricCount));
		var attempt = await db.Set<WorkloadModelVersion>().SingleAsync(x => x.MetricCount == metricCount
			&& x.Status == "Rejected");
		using (var validation = JsonDocument.Parse(attempt.ValidationJson))
		{
			var heldSource = validation.RootElement.GetProperty("HeldOutExecutionIds").EnumerateArray();
			var heldItems = new List<Guid>();
			foreach (var item in heldSource)
			{
				var selectedItem = item.GetGuid();
				heldItems.Add(selectedItem);
			}

			var held = heldItems.ToArray();
			var training = JsonSerializer.Deserialize<Guid[]>(attempt.TrainingExecutionIdsJson)!;
			Assert.Equal(2, held.Length);
			Assert.Equal(8, training.Length);
			Assert.Empty(held.Intersect(training));
		}

		Assert.Equal(active.Id,
			(await db.Set<WorkloadModelVersion>().SingleAsync(x => x.Status == "Active"
				&& x.MetricCount == metricCount)).Id);
		for (var i = 0; i < 5; i++)
		{
			AddEvent(link, ref ordinal, at, face, task, db, experiment, person, partialScreenObservation, metricCount,
				historicalMissingGaze, data, "higher-workload");
		}

		await db.SaveChangesAsync();
		await service.RunAsync(default);
		var replacement = await db.Set<WorkloadModelVersion>().SingleAsync(x => x.Status == "Active"
			&& x.MetricCount == metricCount);
		Assert.NotEqual(active.Id, replacement.Id);
		Assert.Equal(active.Id, replacement.PreviousVersionId);
		Assert.Equal("Superseded", active.Status);
		foreach (var prediction in await db.Set<WorkloadPrediction>().AsNoTracking()
			.Where(x => saved.Keys.Contains(x.Id)).ToArrayAsync())
		{
			Assert.Equal(saved[prediction.Id].Score, prediction.Score);
			Assert.Equal(saved[prediction.Id].ModelVersionId, prediction.ModelVersionId);
		}

		var reads = data.Reads;
		await new WorkloadTrainingService(db, data).RunAsync(default);
		Assert.Equal(reads, data.Reads);
	}

	#endregion


	#region Приватні методи

	private ExperimentDatasetRow AddEvent(ExperimentAccessLink link, ref int ordinal, DateTimeOffset at,
		ExperimentInterface face, ExperimentTask task, CognitiveLoadDbContext db, Experiment experiment, Guid person,
		bool partialScreenObservation, int metricCount, bool historicalMissingGaze, Dataset data, string kind = "valid")
	{
		var session = Session.Start(link.Id, "P-TRAIN" + (++ordinal).ToString("D8"), at.AddSeconds(ordinal + 5));
		var execution = session.ScheduleInterface(face.Id, 1, [new TaskPresentation(task.Id, 1)]);
		db.Add(session);
		var row = new ExperimentDatasetRow
		{
			ExperimentId = experiment.Id,
			ExperimentInterfaceId = face.Id,
			ExperimentTaskId = task.Id,
			SessionId = session.Id,
			SessionTaskExecutionId = execution.TaskExecutions.Single().Id,
			ParticipantAccountId = person,
			FinishedAt = kind == "incomplete" ? null : at.AddSeconds(ordinal + 10),
			TaskCompletionTime = 5000,
			ReferenceActiveTimeMs = 2500,
			RelativeTaskCompletionTime = 2,
			WeightedErrorRate = .1,
			InteractionOverhead = .3,
			InactivityRatio = .2,
			RelativeMousePathLength = .4,
			RevisitRate = .2,
			TaskSuccess = kind != "incorrect-result",
			RawNasaTlxScore = kind == "no-survey" ? null : kind == "higher-workload" ? 100 : 50,
			TechnicalFailure = kind == "technical-failure",
			IsVerification = kind == "reference",
			TrainingEligible = kind != "legacy",
			RevisitEligibleForAnalysis = !partialScreenObservation,
			TotalStateVisits = kind == "no-observed-states" ? 0 : 5,
			ScreenObservationCoverage = partialScreenObservation ? .1 : 1,
			IntegralIndexMetricCount = metricCount,
			IntegralIndexStatus = kind == "incomplete" ? "incomplete" : historicalMissingGaze ? "missing-gaze" : "awaiting-model",
			GazeEligibleForAnalysis = metricCount == 8,
			ValidGazeSampleCount = metricCount == 8 ? 100 : 0,
			QuadrantGazeDwellDuration = metricCount == 8 ? 500 : null
		};
		data.Rows.Add(row);
		return row;
	}

	private bool DoesNotContainFive_passages_by_one_person_train_and_each_five_new_passages_trigger_one_attempt(WorkloadVersionView x)
	{
		return x.Status == "Active";
	}

	#endregion
}
