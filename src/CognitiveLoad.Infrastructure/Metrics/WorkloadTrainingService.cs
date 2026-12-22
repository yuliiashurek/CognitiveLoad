using System.Text.Json;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using CognitiveLoad.Application.Analytics;
using CognitiveLoad.Application.Datasets;
using CognitiveLoad.Application.Models;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CognitiveLoad.Infrastructure.Metrics;

public class WorkloadTrainingService(CognitiveLoadDbContext db,
	IExperimentDatasetService datasets) : IWorkloadTrainingService
{
	public const int BatchSize = RelativeWorkloadModel.MinimumPassages;
	public const string TrainingPolicyVersion = "five-passages-v2";
	private static readonly ConcurrentDictionary<Guid, string> CompletedChecks = new();

	#region Публічні методи

	/// <summary>
	/// Повертає історію навчання та перевірки моделей.
	/// </summary>
	public async Task<IReadOnlyList<WorkloadVersionView>> HistoryAsync(Guid administratorId, CancellationToken ct)
	{
		var versions = await db.Set<WorkloadModelVersion>().AsNoTracking()
			.Where(x => x.AdministratorId == administratorId).OrderByDescending(x => x.CreatedAt)
			.ThenByDescending(x => x.Id).ToArrayAsync(ct);
		var resultSource = versions;
		System.ArgumentNullException.ThrowIfNull(resultSource, "source");
		var resultItems = new List<WorkloadVersionView>();
		foreach (var item2 in resultSource)
		{
			var result = item2.Id;
			var result1 = item2.MetricCount;
			var result2 = item2.FeatureVersion;
			var result3 = item2.Status;
			var result4 = item2.PreviousVersionId;
			var result5 = item2.CreatedAt;
			var result6 = item2.Reason;
			var result7 = item2.ValidationJson;
			var result8 = item2.ModelJson;
			var result9 = Ids(item2.SeenExecutionIdsJson).Length;
			var result10 = Ids(item2.TrainingExecutionIdsJson).Length;
			var selectedItem = new WorkloadVersionView(result, result1, result2, result3, result4, result5, result6,
				result7, result8, result9, result10);
			resultItems.Add(selectedItem);
		}

		return resultItems.ToArray();
	}

	/// <summary>
	/// Виконує заплановану обробку даних.
	/// </summary>
	public async Task RunAsync(CancellationToken ct)
	{
		await using var transaction = await db.Database.BeginTransactionAsync(ct);
		await using var command = db.Database.GetDbConnection().CreateCommand();
		command.Transaction = transaction.GetDbTransaction();
		command.CommandText = "SELECT pg_advisory_xact_lock(7810201)";
		await command.ExecuteScalarAsync(ct);
		var definitions = await db.Experiments.AsNoTracking().Select(x => new { x.Id, Owner = EF.Property<Guid?>(x,
			"OwnerAccountId") }).ToArrayAsync(ct);
		var completed = new List<(Guid Owner, string Stamp)>();
		foreach (var owner in definitions.Where(x => x.Owner.HasValue).GroupBy(x => x.Owner!.Value))
		{
			var experimentIdsSource = owner;
			System.ArgumentNullException.ThrowIfNull(experimentIdsSource, "source");
			var experimentIdsItems = new List<Guid>();
			foreach (var item3 in experimentIdsSource)
			{
				var selectedItem2 = item3.Id;
				experimentIdsItems.Add(selectedItem2);
			}

			var experimentIds = experimentIdsItems.ToArray();
			var taskIds = db.ExperimentTasks.Where(t => db.ExperimentInterfaces.Any(i => i.Id == t.ExperimentInterfaceId
				&& experimentIds.Contains(i.ExperimentId))).Select(t => t.Id);
			var metadata = await db.SessionTaskExecutions.AsNoTracking()
				.Where(t => taskIds.Contains(t.ExperimentTaskId)).OrderBy(t => t.Id).Select(t => new { t.Id,
				t.Status, t.FinishedAt,
				InterfaceFinished = db.SessionInterfaceExecutions.Where(i => i.Id == t.SessionInterfaceExecutionId)
				.Select(i => i.FinishedAt).FirstOrDefault(),
				Updated = db.TaskMetricResults.Where(m => m.SessionTaskExecutionId == t.Id)
				.Select(m => (DateTimeOffset? )m.CalculatedAt).Max(),
				Tlx = db.PostTaskWorkloadAssessments.Where(a => a.SessionTaskExecutionId == t.Id)
				.Select(a => (double? )a.RawScore).FirstOrDefault(),
				Source = db.Sessions.Where(s => db.SessionInterfaceExecutions.Any(i => i.Id == t.SessionInterfaceExecutionId
				&& i.SessionId == s.Id)).Select(s => EF.Property<bool>(s,
				"TrainingEligible")).FirstOrDefault() }).ToArrayAsync(ct);
			var stamp = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(metadata))));
			if (CompletedChecks.TryGetValue(owner.Key, out var previousStamp) && previousStamp == stamp)
			{
				continue;
			}

			var rows = new List<ExperimentDatasetRow>();
			foreach (var experiment in owner)
			{
				rows.AddRange((await datasets.GetAsync(experiment.Id, DatasetPopulation.Normal, ct)).Rows);
			}

			foreach (var count in new[]
			{
				7,
				8
			}

			)
			{
				var versions = await db.Set<WorkloadModelVersion>().Where(x => x.AdministratorId == owner.Key
					&& x.MetricCount == count).ToListAsync(ct);
				if (!versions.Any(AnyRun))
				{
					var legacy = new WorkloadModelVersion
					{
						AdministratorId = owner.Key,
						MetricCount = count,
						Status = "LegacyPreserved",
						FeatureVersion = "absolute-time-legacy",
						ModelJson = JsonSerializer.Serialize(IntegralWorkloadIndex.ArchivedParameters(count)),
						Reason = "Попередню модель абсолютного часу збережено. Її коефіцієнти не застосовуються до відносного часу."
					};
					db.Add(legacy);
					versions.Add(legacy);
				}

				while (await ProcessBatch(owner.Key, count, rows, versions, ct))
				{
				}
			}

			await db.SaveChangesAsync(ct);
			await FreezePredictions(owner.Key, rows, ct);
			completed.Add((owner.Key, stamp));
		}

		await db.SaveChangesAsync(ct);
		await transaction.CommitAsync(ct);
		foreach (var item in completed)
		{
			CompletedChecks[item.Owner] = item.Stamp;
		}
	}

	#endregion


	#region Приватні методи

	private static Guid[] Ids(string json)
	{
		return JsonSerializer.Deserialize<Guid[]>(json) ?? [];
	}

	private static bool ValidRow(ExperimentDatasetRow row)
	{
		return !row.IsVerification && !row.TechnicalFailure && row.FinishedAt.HasValue
			&& row.IntegralIndexStatus is "awaiting-model" or "versioned" or "insufficient-interface-passages" or "missing-gaze";
	}

	private async Task<bool> ProcessBatch(Guid owner, int count, List<ExperimentDatasetRow> rows,
		List<WorkloadModelVersion> versions, CancellationToken ct)
	{
		var eligible = new List<TrainingPoint>();
		foreach (var row in rows.Where(WhereProcessBatch).OrderBy(GetFinishedAt).ThenBy(GetSessionTaskExecutionId))
		{
			if (RelativeWorkloadModel.Features(row, count, out var features))
			{
				eligible.Add(new(row.SessionTaskExecutionId, row.ParticipantAccountId!.Value, features,
					row.RawNasaTlxScore!.Value));
			}
		}

		var latest = versions.Where(WhereProcessBatch2).OrderByDescending(GetCreatedAt).FirstOrDefault();
		var seen = (latest is null ? [] : Ids(latest.SeenExecutionIdsJson)).ToHashSet();
		var seenPeople = (latest is null ? [] : Ids(latest.SeenParticipantIdsJson)).ToHashSet();
		var batch = eligible.Where(x => !seen.Contains(x.ExecutionId)).Take(BatchSize).ToArray();
		if (batch.Length < BatchSize)
		{
			return false;
		}

		seen.UnionWith(batch.Select(GetExecutionId));
		seenPeople.UnionWith(batch.Select(GetParticipant));
		var poolSource = eligible;
		System.ArgumentNullException.ThrowIfNull(poolSource, "source");
		var poolItems = new List<TrainingPoint>();
		foreach (var item4 in poolSource)
		{
			if (!(seen.Contains(item4.ExecutionId)))
			{
				continue;
			}

			poolItems.Add(item4);
		}

		var pool = poolItems.ToArray();
		var active = versions.SingleOrDefault(SingleOrDefaultProcessBatch);
		var attempt = new WorkloadModelVersion
		{
			AdministratorId = owner,
			MetricCount = count,
			FeatureVersion = RelativeWorkloadModel.FeatureVersion,
			PreviousVersionId = active?.Id ?? versions.First(AnyRun).Id,
			SeenExecutionIdsJson = JsonSerializer.Serialize(seen.Order()),
			SeenParticipantIdsJson = JsonSerializer.Serialize(seenPeople.Order())
		};
		RidgeModel? candidate = null;
		PredictionError? error = null;
		PredictionError? incumbent = null;
		TrainingPoint[] train = [];
		string method = "not-evaluated";
		Guid[] heldIds = [];
		PredictionError? meanBaseline = null;
		if (active is null)
		{
			var bootstrap = RelativeWorkloadModel.Bootstrap(pool);
			candidate = bootstrap.Model;
			error = bootstrap.Error;
			meanBaseline = bootstrap.Baseline;
			train = pool;
			incumbent = bootstrap.Baseline;
			method = "nested-passage-cv-v2";
			heldIds = pool.Select(GetExecutionId).ToArray();
		}
		else
		{
			// Для перевірки відокремлюємо два останні нові проходження; учасник може повторюватися.
			var held = batch.TakeLast(2).ToArray();
			var heldSet = held.Select(GetExecutionId).ToHashSet();
			train = pool.Where(x => !heldSet.Contains(x.ExecutionId)).ToArray();
			candidate = RelativeWorkloadModel.Tune(train);
			var previous = JsonSerializer.Deserialize<RidgeModel>(active.ModelJson)!;
			error = RelativeWorkloadModel.Errors(held.Select(x => (x.Target, RelativeWorkloadModel.Predict(candidate,
				x.Features))).ToArray());
			incumbent = RelativeWorkloadModel.Errors(held.Select(x => (x.Target, RelativeWorkloadModel.Predict(previous,
				x.Features))).ToArray());
			method = "new-passages-holdout-v2";
			heldIds = held.Select(GetExecutionId).ToArray();
		}

		if (candidate is not null && error is not null && incumbent is not null)
		{
			attempt.ModelJson = JsonSerializer.Serialize(candidate);
			attempt.TrainingExecutionIdsJson = JsonSerializer.Serialize(train.Select(GetExecutionId).Order());
			attempt.ValidationJson = JsonSerializer.Serialize(new { PolicyVersion = TrainingPolicyVersion,
				Method = method, Candidate = error, Incumbent = incumbent, MeanBaseline = meanBaseline,
				HeldOutExecutionIds = heldIds, ParticipantCount = pool.Select(GetParticipant).Distinct().Count(),
				Criterion = active is null ? "First model: five eligible passages; out-of-fold validation; participant count unrestricted" : "MAE strictly lower and RMSE no higher on the same held-out new passages; participant count unrestricted" });
			if (active is null || RelativeWorkloadModel.Improves(error, incumbent))
			{
				if (active is not null)
				{
					active.Status = "Superseded";
					await db.SaveChangesAsync(ct);
				}

				attempt.Status = "Active";
				attempt.Reason = active is null ? "Першу модель навчено щонайменше на 5 придатних проходженнях із NASA-TLX. Кількість учасників не обмежена; перевірку виконано на проходженнях поза навчанням." : "Кандидат має нижчу MAE без погіршення RMSE на нових проходженнях поза навчанням. Попередню версію збережено.";
			}
			else
			{
				attempt.Reason = "Точність не покращилася за встановленим критерієм. Поточні коефіцієнти залишено.";
			}
		}

		db.Add(attempt);
		versions.Add(attempt);
		return eligible.Count(x => !seen.Contains(x.ExecutionId)) >= BatchSize;
	}

	private async Task FreezePredictions(Guid owner, List<ExperimentDatasetRow> rows, CancellationToken ct)
	{
		var active = await db.Set<WorkloadModelVersion>().Where(x => x.AdministratorId == owner
			&& x.Status == "Active").ToListAsync(ct);
		var idsSource = rows;
		System.ArgumentNullException.ThrowIfNull(idsSource, "source");
		var idsItems = new List<Guid>();
		foreach (var item5 in idsSource)
		{
			var selectedItem3 = item5.SessionTaskExecutionId;
			idsItems.Add(selectedItem3);
		}

		var ids = idsItems.ToArray();
		var saved = await db.Set<WorkloadPrediction>().Where(x => ids.Contains(x.SessionTaskExecutionId))
			.ToListAsync(ct);
		foreach (var row in rows.Where(ValidRow))
		{
			var version = active.SingleOrDefault(x => x.MetricCount == row.IntegralIndexMetricCount);
			if (version is null || !RelativeWorkloadModel.Features(row, row.IntegralIndexMetricCount, out var values))
			{
				continue;
			}

			var hash = RelativeIndexProjection.Hash(values);
			if (saved.Any(x => x.SessionTaskExecutionId == row.SessionTaskExecutionId
				&& x.MetricCount == row.IntegralIndexMetricCount && x.FeatureHash == hash))
			{
				continue;
			}

			db.Add(new WorkloadPrediction { SessionTaskExecutionId = row.SessionTaskExecutionId,
				ModelVersionId = version.Id, MetricCount = version.MetricCount, FeatureHash = hash,
				Score = RelativeWorkloadModel.Predict(JsonSerializer.Deserialize<RidgeModel>(version.ModelJson)!,
				values) });
		}
	}

	private bool AnyRun(WorkloadModelVersion x)
	{
		return x.Status == "LegacyPreserved";
	}

	private bool WhereProcessBatch(ExperimentDatasetRow r)
	{
		return ValidRow(r) && r.TrainingEligible && r.ParticipantAccountId.HasValue
			&& r.RawNasaTlxScore is >= 0 and <= 100;
	}

	private DateTimeOffset? GetFinishedAt(ExperimentDatasetRow r)
	{
		return r.FinishedAt;
	}

	private Guid GetSessionTaskExecutionId(ExperimentDatasetRow r)
	{
		return r.SessionTaskExecutionId;
	}

	private bool WhereProcessBatch2(WorkloadModelVersion x)
	{
		return x.FeatureVersion == RelativeWorkloadModel.FeatureVersion
			&& x.ValidationJson.Contains(TrainingPolicyVersion,
			StringComparison.Ordinal);
	}

	private DateTimeOffset GetCreatedAt(WorkloadModelVersion x)
	{
		return x.CreatedAt;
	}

	private Guid GetExecutionId(TrainingPoint x)
	{
		return x.ExecutionId;
	}

	private Guid GetParticipant(TrainingPoint x)
	{
		return x.Participant;
	}

	private bool SingleOrDefaultProcessBatch(WorkloadModelVersion x)
	{
		return x.Status == "Active";
	}

	#endregion
}
