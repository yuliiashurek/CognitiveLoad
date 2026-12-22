using CognitiveLoad.Application.Models;
using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.Application.Analytics;

public record IntegralIndexResult(double? Score, double? Difference, int MetricCount, string Status, string Note)
{
	public string Version => "ridge-all-data-excel-2026-10-17-v2";
}

public static class IntegralWorkloadIndex
{
	// Зафіксовані параметри з аркуша «Масштаби та ваги» файлу integral-excel-tested.xlsx.
	// У навчальній вибірці успішність стала, тому її коефіцієнт дорівнює нулю.
	private static readonly double[] SevenMeans = [6.258802397040858, .05239737571050673, .3818029557588538,
		.41064690414094157, 1.5352161381181006, .37885975700272867, 0];
	private static readonly double[] SevenScales = [.6163267141110487, .07267154580887301, .2148680469976445,
		.11090064882953339, .7783711920165928, .16461800271492488, 0];
	private static readonly double[] Seven = [-2.6267958729459915, 2.6666275828208774, 6.212622446592074,
		2.89841915833873, 23.170077162595582, -4.497753840710902, 0];
	private static readonly double[] EightMeans = [618.7944771607143, .04916666974098401, .5195132488479262,
		.40020032690765606, 5.524392352685671, .39239046260996896, 0, 904.4103833095885];
	private static readonly double[] EightScales = [262.22838142377935, .06661994335944292, .28620996712740054,
		.09357705653745031, 5.302291355177597, .1508561948161084, 0, 671.8183798156623];
	private static readonly double[] Eight = [6.594254748327761, 5.945902578234126, 3.161373884280182,
		-3.1752120532788384, 9.350495903884887, -2.8955576265547305, 0, .9698511810196139];

	#region Публічні методи

	/// <summary>
	/// Повертає зафіксовані параметри попередньої версії моделі.
	/// </summary>
	public static object ArchivedParameters(int count)
	{
		return new
		{
			Version = "ridge-all-data-excel-2026-10-17-v2",
			FeatureVersion = "absolute-time-legacy",
			MetricCount = count,
			Means = count == 8 ? EightMeans : SevenMeans,
			Scales = count == 8 ? EightScales : SevenScales,
			Coefficients = count == 8 ? Eight : Seven,
			Intercept = count == 8 ? 42.401785714285715 : 41.20402298850575,
			Transforms = count == 8 ? "raw-seconds" : "log-seconds-signed-log-overhead-mouse"
		};
	}

	/// <summary>
	/// Обчислює результат оцінювання навантаження.
	/// </summary>
	public static IntegralIndexResult Calculate(ExperimentDatasetRow row, GazeTrackingPolicy policy, bool calibrated,
		bool completed)
	{
		var count = policy == GazeTrackingPolicy.Required || policy == GazeTrackingPolicy.Optional
			&& calibrated ? 8 : 7;
		if (!completed)
		{
			return CalculateMissing(count, "incomplete", "Проходження ще не завершено.");
		}

		if (row.TechnicalFailure)
		{
			return CalculateMissing(count, "technical-failure", "Технічний збій не оцінюється як навантаження.");
		}

		double? [] required = [row.TaskCompletionTime, row.WeightedErrorRate, row.InteractionOverhead,
			row.InactivityRatio, row.RelativeMousePathLength, row.RevisitRate];
		if (required.Any(AnyCalculate) || row.TaskSuccess is null)
		{
			return CalculateMissing(count, "missing-metrics",
				"Бракує поведінкових метрик або еталона для їх розрахунку.");
		}

		if (MatchesCalculateCondition(row))
		{
			return CalculateMissing(count, "invalid-metrics", "Показники поза допустимими межами.");
		}

		if (count == 8 && (!calibrated || row.QuadrantGazeDwellDuration is not double g || !double.IsFinite(g)
			|| g < 0 || row.ValidGazeSampleCount is not > 0))
		{
			return CalculateMissing(count, "missing-gaze", "Для 8 показників потрібні калібрування та запис погляду.");
		}

		double[] values = [row.TaskCompletionTime!.Value / 1000, row.WeightedErrorRate!.Value,
			row.InteractionOverhead!.Value, row.InactivityRatio!.Value, row.RelativeMousePathLength!.Value,
			row.RevisitRate!.Value, row.TaskSuccess == true ? 0 : 1,
			count == 8 ? row.QuadrantGazeDwellDuration!.Value : 0];
		if (count == 7)
		{
			values[0] = Math.Log(values[0]);
			values[2] = SignedLog(values[2]);
			values[4] = SignedLog(values[4]);
		}

		var coefficients = count == 8 ? Eight : Seven;
		var means = count == 8 ? EightMeans : SevenMeans;
		var scales = count == 8 ? EightScales : SevenScales;
		var raw = count == 8 ? 42.401785714285715 : 41.20402298850575;
		for (var i = 0; i < coefficients.Length; i++)
		{
			if (scales[i] > 0)
			{
				raw += coefficients[i] * (values[i] - means[i]) / scales[i];
			}
		}

		var score = Math.Clamp(raw, 0, 100);
		var note = "Попередня модель; точність для нових людей не підтверджена.";
		if (row.RevisitEligibleForAnalysis != true)
		{
			note += " Неповне спостереження повернень.";
		}

		if (count == 8)
		{
			note += row.GazeEligibleForAnalysis == true ? " Вага погляду навчена на записах обмеженої якості." : " Обмежена якість погляду та навчальних записів.";
		}

		if (row.TaskSuccess == false)
		{
			note += " Вплив неуспіху не оцінений у навчанні всі завдання успішні.";
		}

		if (raw != score)
		{
			note += " Результат обмежено шкалою 0-100.";
		}

		return new(score, row.RawNasaTlxScore is double tlx && double.IsFinite(tlx) ? score - tlx : null, count,
			"preliminary", note);
	}

	#endregion


	#region Приватні методи

	private static double SignedLog(double value)
	{
		return Math.Sign(value) * Math.Log(1 + Math.Abs(value));
	}

	private static IntegralIndexResult CalculateMissing(int count, string status, string note)
	{
		return new(null, null, count, status, note);
	}

	private static bool AnyCalculate(double? v)
	{
		return !v.HasValue || !double.IsFinite(v.Value);
	}

	private static bool MatchesCalculateCondition(ExperimentDatasetRow row)
	{
		return row.TaskCompletionTime <= 0 || row.WeightedErrorRate < 0 || row.RelativeMousePathLength < -1
			|| row.InactivityRatio is < 0 or > 1 || row.RevisitRate is < 0 or > 1;
	}

	#endregion
}
