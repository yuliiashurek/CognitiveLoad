using CognitiveLoad.Application.Models;

namespace CognitiveLoad.Application.Analytics;

public record RidgeModel(string FeatureVersion, int MetricCount, double[] Means, double[] Scales, double[] Coefficients,
	double Intercept, double Lambda, bool TimeOnly);
public record TrainingPoint(Guid ExecutionId, Guid Participant, double[] Features, double Target);
public sealed record PredictionError(int Count, double Mae, double Rmse);
public sealed record EvaluatedModel(RidgeModel Model, PredictionError Error, PredictionError Baseline);
public static class RelativeWorkloadModel
{
	public const string FeatureVersion = "relative-time-active-v1";
	public const int MinimumPassages = 5;

	#region Публічні методи

	/// <summary>
	/// Перевіряє, чи можна використати частоту повторних відвідувань у моделі.
	/// </summary>
	public static bool HasUsableRevisit(ExperimentDatasetRow row)
	{
		// Часткове спостереження навігації також придатне, якщо зафіксовано хоча б один стан.
		// Нульова частота повторних відвідувань у такому разі є повноцінним значенням.
		if (row.TotalStateVisits is not > 0 || row.RevisitRate is not double rate)
		{
			return false;
		}

		return double.IsFinite(rate) && rate is >= 0 and <= 1;
	}

	/// <summary>
	/// Перевіряє придатність даних погляду для формування ознак моделі.
	/// </summary>
	public static bool HasUsableGaze(ExperimentDatasetRow row)
	{
		if (row.GazeEligibleForAnalysis != true || row.ValidGazeSampleCount is not > 0)
		{
			return false;
		}

		if (row.QuadrantGazeDwellDuration is not double dwell)
		{
			return false;
		}

		return double.IsFinite(dwell) && dwell > 0;
	}

	/// <summary>
	/// Формує вектор із семи поведінкових ознак або восьми ознак із показником погляду.
	/// </summary>
	/// <param name = "row">Дані проходження завдання.</param>
	/// <param name = "count">Кількість ознак, потрібних моделі.</param>
	/// <param name = "values">Сформований вектор ознак.</param>
	/// <returns>Чи вдалося сформувати придатний вектор ознак.</returns>
	public static bool Features(ExperimentDatasetRow row, int count, out double[] values)
	{
		values = [];
		if (!CanBuildFeatures(row, count))
		{
			return false;
		}

		if (count == 8 && !HasUsableGaze(row))
		{
			return false;
		}

		var relativeTime = Math.Log(row.RelativeTaskCompletionTime!.Value);
		var errorRate = row.WeightedErrorRate!.Value;
		var interactionOverhead = Log(row.InteractionOverhead!.Value);
		var inactivityRatio = row.InactivityRatio!.Value;
		var relativeMousePath = Log(row.RelativeMousePathLength!.Value);
		var revisitRate = row.RevisitRate!.Value;
		var taskFailure = row.TaskSuccess == true ? 0 : 1;
		// Логарифм зі збереженням знака враховує також від'ємні відхилення від еталона.
		values = new double[count];
		values[0] = relativeTime;
		values[1] = errorRate;
		values[2] = interactionOverhead;
		values[3] = inactivityRatio;
		values[4] = relativeMousePath;
		values[5] = revisitRate;
		values[6] = taskFailure;
		if (count == 8)
		{
			var dwellDuration = row.QuadrantGazeDwellDuration!.Value;
			values[7] = Math.Log(1 + dwellDuration);
		}

		return AreFinite(values);
	}

	/// <summary>
	/// Обчислює прогноз навантаження та обмежує його діапазоном від 0 до 100.
	/// </summary>
	/// <param name = "model">Навчена модель із параметрами стандартизації.</param>
	/// <param name = "vector">Вектор ознак проходження.</param>
	public static double Predict(RidgeModel model, double[] vector)
	{
		if (model.FeatureVersion != FeatureVersion || vector.Length != model.MetricCount)
		{
			throw new ArgumentException("Model and feature versions must match.");
		}

		var value = model.Intercept;
		for (var metricIndex = 0; metricIndex < vector.Length; metricIndex++)
		{
			var scale = model.Scales[metricIndex];
			if (scale > 1e-12)
			{
				var difference = vector[metricIndex] - model.Means[metricIndex];
				var weightedDifference = model.Coefficients[metricIndex] * difference;
				var contribution = weightedDifference / scale;
				value += contribution;
			}
		}

		return Math.Clamp(value, 0, 100);
	}

	/// <summary>
	/// Навчає лінійну модель із регуляризацією та стандартизацією ознак.
	/// </summary>
	/// <param name = "rows">Навчальна вибірка.</param>
	/// <param name = "lambda">Додатний коефіцієнт регуляризації.</param>
	/// <param name = "timeOnly">Чи використовувати для прогнозу лише першу ознаку, відносний час.</param>
	/// <returns>Коефіцієнти моделі та параметри підготовки ознак.</returns>
	public static RidgeModel Fit(IReadOnlyList<TrainingPoint> rows, double lambda, bool timeOnly)
	{
		if (rows.Count < 2 || lambda <= 0)
		{
			throw new ArgumentException("Training requires at least two rows and positive regularization.");
		}

		var metricCount = rows[0].Features.Length;
		var means = CalculateFeatureMeans(rows, metricCount);
		var scales = CalculateFeatureScales(rows, means);
		var targetMean = CalculateTargetMean(rows);
		var standardizedFeatures = StandardizeFeatures(rows, means, scales, timeOnly);
		// Цільові значення центруються відносно середнього, тому вільний член не регуляризується.
		var matrix = BuildTrainingMatrix(rows, standardizedFeatures, targetMean, metricCount, lambda);
		SolveTrainingMatrix(matrix, metricCount);
		var coefficients = new double[metricCount];
		for (var metricIndex = 0; metricIndex < metricCount; metricIndex++)
		{
			coefficients[metricIndex] = matrix[metricIndex, metricCount];
		}

		return new RidgeModel(FeatureVersion, metricCount, means, scales, coefficients, targetMean, lambda, timeOnly);
	}

	/// <summary>
	/// Розраховує середню абсолютну та середньоквадратичну похибки прогнозів.
	/// </summary>
	public static PredictionError Errors(IReadOnlyList<(double Actual, double Predicted)> pairs)
	{
		if (pairs.Count == 0)
		{
			throw new InvalidOperationException("Sequence contains no elements");
		}

		double absoluteErrorSum = 0;
		double squaredErrorSum = 0;
		foreach (var pair in pairs)
		{
			var difference = pair.Actual - pair.Predicted;
			absoluteErrorSum += Math.Abs(difference);
			squaredErrorSum += Math.Pow(difference, 2);
		}

		var mae = absoluteErrorSum / pairs.Count;
		var meanSquaredError = squaredErrorSum / pairs.Count;
		var rmse = Math.Sqrt(meanSquaredError);
		return new PredictionError(pairs.Count, mae, rmse);
	}

	/// <summary>
	/// Перевіряє зменшення абсолютної похибки без погіршення середньоквадратичної похибки.
	/// </summary>
	public static bool Improves(PredictionError candidate, PredictionError incumbent)
	{
		var sameSample = candidate.Count == incumbent.Count && candidate.Count > 0;
		var lowerMae = candidate.Mae < incumbent.Mae - 1e-6;
		var acceptableRmse = candidate.Rmse <= incumbent.Rmse + 1e-6;
		return sameSample && lowerMae && acceptableRmse;
	}

	/// <summary>
	/// Добирає коефіцієнт регуляризації та набір ознак за похибками перехресної перевірки.
	/// </summary>
	public static RidgeModel Tune(IReadOnlyList<TrainingPoint> rows)
	{
		var folds = Folds(rows);
		if (folds.Count < 2)
		{
			return Fit(rows, 1, true);
		}

		var options = new List<(double Mae, double Rmse, bool TimeOnly, double Lambda)>();
		bool[] featureOptions = [true, false ];
		double[] regularizationOptions = [.1, 1.0, 10.0];
		foreach (var timeOnly in featureOptions)
		{
			foreach (var lambda in regularizationOptions)
			{
				var predictions = EvaluateFolds(rows, folds, lambda, timeOnly);
				if (predictions.Count != rows.Count)
				{
					continue;
				}

				var error = Errors(predictions);
				options.Add((error.Mae, error.Rmse, timeOnly, lambda));
			}
		}

		if (options.Count == 0)
		{
			return Fit(rows, 1, true);
		}

		var best = options[0];
		for (var index = 1; index < options.Count; index++)
		{
			var candidate = options[index];
			if (IsBetterOption(candidate, best))
			{
				best = candidate;
			}
		}

		return Fit(rows, best.Lambda, best.TimeOnly);
	}

	/// <summary>
	/// Навчає модель і оцінює її на відкладених проходженнях, порівнюючи з прогнозом середнього значення.
	/// </summary>
	/// <param name = "rows">Щонайменше п'ять проходжень із цільовими оцінками.</param>
	/// <returns>Модель, похибки її прогнозів та похибки базового прогнозу.</returns>
	public static EvaluatedModel Bootstrap(IReadOnlyList<TrainingPoint> rows)
	{
		if (rows.Count < MinimumPassages)
		{
			throw new ArgumentException("At least five passages are required.");
		}

		var predictions = new List<(double Actual, double Predicted)>();
		var baselinePredictions = new List<(double Actual, double Predicted)>();
		var folds = Folds(rows);
		foreach (var held in folds)
		{
			var trainingRows = BuildTrainingSet(rows, held);
			// Параметри добираються лише на навчальній частині, без відкладених проходжень.
			var fitted = Tune(trainingRows);
			AddPredictions(predictions, held, fitted);
			var targetMean = CalculateTargetMean(trainingRows);
			foreach (var row in held)
			{
				baselinePredictions.Add((row.Target, targetMean));
			}
		}

		var model = Tune(rows);
		var error = Errors(predictions);
		var baselineError = Errors(baselinePredictions);
		return new EvaluatedModel(model, error, baselineError);
	}

	#endregion


	#region Приватні методи

	private static bool CanBuildFeatures(ExperimentDatasetRow row, int count)
	{
		if (count is not (7 or 8) || row.TechnicalFailure || row.TaskSuccess is null)
		{
			return false;
		}

		if (!HasUsableRevisit(row))
		{
			return false;
		}

		double? [] required = [row.RelativeTaskCompletionTime, row.WeightedErrorRate, row.InteractionOverhead,
			row.InactivityRatio, row.RelativeMousePathLength, row.RevisitRate];
		foreach (var value in required)
		{
			if (!value.HasValue || !double.IsFinite(value.Value))
			{
				return false;
			}
		}

		return HasValidFeatureRanges(row);
	}

	private static bool HasValidFeatureRanges(ExperimentDatasetRow row)
	{
		var validTime = row.RelativeTaskCompletionTime is> 0;
		var validErrors = row.WeightedErrorRate >= 0;
		var validOverhead = row.InteractionOverhead >= -1;
		var validMousePath = row.RelativeMousePathLength >= -1;
		var validInactivity = row.InactivityRatio is >= 0 and <= 1;
		var validRevisit = row.RevisitRate is >= 0 and <= 1;
		return validTime && validErrors && validOverhead && validMousePath && validInactivity && validRevisit;
	}

	private static double Log(double x)
	{
		var sign = Math.Sign(x);
		var magnitude = Math.Abs(x);
		var logarithm = Math.Log(1 + magnitude);
		return sign * logarithm;
	}

	private static bool AreFinite(double[] values)
	{
		foreach (var value in values)
		{
			if (!double.IsFinite(value))
			{
				return false;
			}
		}

		return true;
	}

	private static double[] CalculateFeatureMeans(IReadOnlyList<TrainingPoint> rows, int metricCount)
	{
		var means = new double[metricCount];
		for (var metricIndex = 0; metricIndex < metricCount; metricIndex++)
		{
			double sum = 0;
			foreach (var row in rows)
			{
				sum += row.Features[metricIndex];
			}

			means[metricIndex] = sum / rows.Count;
		}

		return means;
	}

	private static double[] CalculateFeatureScales(IReadOnlyList<TrainingPoint> rows, double[] means)
	{
		var scales = new double[means.Length];
		for (var metricIndex = 0; metricIndex < means.Length; metricIndex++)
		{
			double squaredDifferenceSum = 0;
			foreach (var row in rows)
			{
				var difference = row.Features[metricIndex] - means[metricIndex];
				squaredDifferenceSum += Math.Pow(difference, 2);
			}

			var variance = squaredDifferenceSum / rows.Count;
			scales[metricIndex] = Math.Sqrt(variance);
		}

		return scales;
	}

	private static double CalculateTargetMean(IReadOnlyList<TrainingPoint> rows)
	{
		double sum = 0;
		foreach (var row in rows)
		{
			sum += row.Target;
		}

		return sum / rows.Count;
	}

	private static double[][] StandardizeFeatures(IReadOnlyList<TrainingPoint> rows, double[] means, double[] scales,
		bool timeOnly)
	{
		var standardized = new double[rows.Count][];
		for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
		{
			var features = rows[rowIndex].Features;
			var values = new double[features.Length];
			for (var metricIndex = 0; metricIndex < features.Length; metricIndex++)
			{
				if (ShouldStandardize(scales[metricIndex], timeOnly, metricIndex))
				{
					var difference = features[metricIndex] - means[metricIndex];
					values[metricIndex] = difference / scales[metricIndex];
				}
			}

			// Сталі та вимкнені ознаки залишаються нульовими й не впливають на прогноз.
			standardized[rowIndex] = values;
		}

		return standardized;
	}

	private static bool ShouldStandardize(double scale, bool timeOnly, int metricIndex)
	{
		return scale > 1e-12 && (!timeOnly || metricIndex == 0);
	}

	private static double[, ] BuildTrainingMatrix(IReadOnlyList<TrainingPoint> rows, double[][] features,
		double targetMean, int metricCount, double lambda)
	{
		var matrix = new double[metricCount, metricCount + 1];
		for (var metricIndex = 0; metricIndex < metricCount; metricIndex++)
		{
			for (var otherMetricIndex = 0; otherMetricIndex < metricCount; otherMetricIndex++)
			{
				double productSum = 0;
				foreach (var row in features)
				{
					productSum += row[metricIndex] * row[otherMetricIndex];
				}

				var regularization = metricIndex == otherMetricIndex ? lambda : 0;
				matrix[metricIndex, otherMetricIndex] = productSum / rows.Count + regularization;
			}

			double targetProductSum = 0;
			for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
			{
				var centeredTarget = rows[rowIndex].Target - targetMean;
				targetProductSum += features[rowIndex][metricIndex] * centeredTarget;
			}

			matrix[metricIndex, metricCount] = targetProductSum / rows.Count;
		}

		return matrix;
	}

	private static void SolveTrainingMatrix(double[, ] matrix, int metricCount)
	{
		// Метод Гаусса — Жордана з вибором найбільшого за модулем опорного елемента.
		// Останній стовпець містить праву частину системи, а після розв'язання — коефіцієнти.
		for (var column = 0; column < metricCount; column++)
		{
			var pivotRow = FindPivotRow(matrix, column, metricCount);
			SwapMatrixRows(matrix, column, pivotRow, metricCount);
			var divisor = matrix[column, column];
			if (Math.Abs(divisor) < 1e-12)
			{
				throw new InvalidOperationException("Singular training matrix.");
			}

			for (var index = column; index <= metricCount; index++)
			{
				matrix[column, index] /= divisor;
			}

			EliminateColumn(matrix, column, metricCount);
		}
	}

	private static int FindPivotRow(double[, ] matrix, int column, int metricCount)
	{
		var pivotRow = column;
		var largestMagnitude = Math.Abs(matrix[column, column]);
		for (var rowIndex = column + 1; rowIndex < metricCount; rowIndex++)
		{
			var magnitude = Math.Abs(matrix[rowIndex, column]);
			if (magnitude.CompareTo(largestMagnitude) > 0)
			{
				pivotRow = rowIndex;
				largestMagnitude = magnitude;
			}
		}

		return pivotRow;
	}

	private static void SwapMatrixRows(double[, ] matrix, int column, int pivotRow, int metricCount)
	{
		for (var index = column; index <= metricCount; index++)
		{
			var value = matrix[column, index];
			matrix[column, index] = matrix[pivotRow, index];
			matrix[pivotRow, index] = value;
		}
	}

	private static void EliminateColumn(double[, ] matrix, int column, int metricCount)
	{
		for (var rowIndex = 0; rowIndex < metricCount; rowIndex++)
		{
			if (rowIndex == column)
			{
				continue;
			}

			var factor = matrix[rowIndex, column];
			for (var index = column; index <= metricCount; index++)
			{
				matrix[rowIndex, index] -= factor * matrix[column, index];
			}
		}
	}

	private static IReadOnlyList<TrainingPoint[]> Folds(IReadOnlyList<TrainingPoint> rows)
	{
		var rowsByExecution = rows.OrderBy(GetExecutionId);
		var ordered = rowsByExecution.ToArray();
		var foldCount = Math.Min(5, ordered.Length);
		var folds = new TrainingPoint[foldCount][];
		for (var foldIndex = 0; foldIndex < foldCount; foldIndex++)
		{
			var foldRows = new List<TrainingPoint>();
			for (var rowIndex = 0; rowIndex < ordered.Length; rowIndex++)
			{
				if (rowIndex % foldCount == foldIndex)
				{
					foldRows.Add(ordered[rowIndex]);
				}
			}

			folds[foldIndex] = foldRows.ToArray();
		}

		return folds;
	}

	private static TrainingPoint[] BuildTrainingSet(IReadOnlyList<TrainingPoint> rows,
		IReadOnlyList<TrainingPoint> held)
	{
		var heldIds = new HashSet<Guid>();
		foreach (var row in held)
		{
			heldIds.Add(row.ExecutionId);
		}

		// Усі записи відкладеного проходження виключаються з навчальної частини.
		var trainingRows = new List<TrainingPoint>();
		foreach (var row in rows)
		{
			if (!heldIds.Contains(row.ExecutionId))
			{
				trainingRows.Add(row);
			}
		}

		return trainingRows.ToArray();
	}

	private static List<(double Actual, double Predicted)> EvaluateFolds(IReadOnlyList<TrainingPoint> rows,
		IReadOnlyList<TrainingPoint[]> folds, double lambda, bool timeOnly)
	{
		var predictions = new List<(double Actual, double Predicted)>();
		foreach (var held in folds)
		{
			var trainingRows = BuildTrainingSet(rows, held);
			if (trainingRows.Length < 2)
			{
				continue;
			}

			var fitted = Fit(trainingRows, lambda, timeOnly);
			AddPredictions(predictions, held, fitted);
		}

		return predictions;
	}

	private static void AddPredictions(List<(double Actual, double Predicted)> predictions,
		IReadOnlyList<TrainingPoint> rows, RidgeModel model)
	{
		foreach (var row in rows)
		{
			var prediction = Predict(model, row.Features);
			predictions.Add((row.Target, prediction));
		}
	}

	private static bool IsBetterOption((double Mae, double Rmse, bool TimeOnly, double Lambda) candidate,
		(double Mae, double Rmse, bool TimeOnly, double Lambda) current)
	{
		var maeComparison = candidate.Mae.CompareTo(current.Mae);
		if (maeComparison != 0)
		{
			return maeComparison < 0;
		}

		var rmseComparison = candidate.Rmse.CompareTo(current.Rmse);
		if (rmseComparison != 0)
		{
			return rmseComparison < 0;
		}

		// За однакових похибок перевагу має простіша модель лише з відносним часом.
		return candidate.TimeOnly && !current.TimeOnly;
	}

	private static Guid GetExecutionId(TrainingPoint row)
	{
		return row.ExecutionId;
	}

	#endregion
}
