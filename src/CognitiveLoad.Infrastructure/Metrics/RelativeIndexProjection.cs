using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CognitiveLoad.Application.Analytics;
using CognitiveLoad.Application.Models;
using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.Infrastructure.Metrics;

internal static class RelativeIndexProjection
{
	public static string Hash(double[] features) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(features))));
	public static void Apply(ExperimentDatasetRow row, GazeTrackingPolicy policy, bool calibrated, bool completed,
		IReadOnlyList<WorkloadPrediction> predictions)
	{
		var count = policy != GazeTrackingPolicy.Disabled && calibrated && RelativeWorkloadModel.HasUsableGaze(row) ? 8 : 7;
		row.IntegralIndexMetricCount = count;
		row.IntegralIndexVersion = RelativeWorkloadModel.FeatureVersion;
		void Missing(string status, string note) { row.IntegralIndexStatus = status; row.IntegralIndexNote = note; }
		if (!completed) { Missing("incomplete", "Проходження інтерфейсу ще не завершено."); return; }
		if (row.TechnicalFailure) { Missing("technical-failure", "Технічний збій не оцінюється як навантаження."); return; }
		if (row.ReferenceActiveTimeMs is not > 0)
		{ Missing("missing-reference-time", "Потрібен еталон із записаним активним часом. Запишіть і підтвердьте його до нового проходження."); return; }
		if (!RelativeWorkloadModel.Features(row, count, out var features))
		{ Missing("missing-metrics", "Бракує коректних метрик для відносної моделі."); return; }
		var hash = Hash(features);
		var saved = predictions.FirstOrDefault(x => x.SessionTaskExecutionId == row.SessionTaskExecutionId && x.MetricCount == count && x.FeatureHash == hash);
		if (saved is null)
		{ Missing("awaiting-model", "Очікується перевірена модель відносного часу або розрахунок після завершення проходження. Спроба навчання запускається після кожних 5 нових придатних проходжень із NASA-TLX."); return; }
		row.IntegralIndex = saved.Score;
		row.IntegralIndexDifference = row.RawNasaTlxScore is double tlx ? saved.Score - tlx : null;
		row.IntegralIndexVersion = $"{RelativeWorkloadModel.FeatureVersion}:{saved.ModelVersionId:D}";
		row.IntegralIndexStatus = "versioned";
		row.IntegralIndexNote = "Результат збережено з конкретною версією моделі. Час використовується як відношення до активного часу схожих еталонних шляхів.";
	}
}
