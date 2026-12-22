using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Metrics;

namespace CognitiveLoad.Application.Metrics;

public record MetricProtocol(int? ReferenceMeaningfulActionCount, double? ReferenceMousePathLength,
	int InactivityThresholdMs, bool IncludeOutOfAppInInactivity, int MinorErrorWeight = 1, int MajorErrorWeight = 2,
	int CriticalErrorWeight = 3, double GazeBoundaryHysteresis = 0.03, int GazeMinimumStableDurationMs = 150,
	string AlgorithmVersion = "1.0",
	MouseCoordinateSystem ReferenceMouseCoordinateSystem = MouseCoordinateSystem.NormalizedViewport);
public record MetricTimelineEvent(DateTimeOffset Timestamp, string EventType, string? LogicalStateId = null,
	ErrorSeverity? ErrorSeverity = null, long SequenceNumber = 0);
public record MouseMetricSample(DateTimeOffset Timestamp, double X, double Y, long SequenceNumber = 0,
	double? NormalizedX = null, double? NormalizedY = null, double? ViewportWidth = null, double? ViewportHeight = null,
	double? DevicePixelRatio = null, string? DocumentId = null);
public record GazeMetricSample(DateTimeOffset Timestamp, bool IsValid, bool IsInsideMeasuredArea, double? X,
	double? Y, long SequenceNumber = 0);
public record CalculatedInterval(DateTimeOffset StartedAt, DateTimeOffset FinishedAt, double DurationMs,
	InactivityIntervalType? InactivityType = null, bool IncludedInMetric = true, string? Quadrant = null);
public record MetricCalculationInput(DateTimeOffset StartedAt, DateTimeOffset? FinishedAt, bool TaskSuccess,
	bool TechnicalFailure, MetricProtocol Protocol, IReadOnlyList<MetricTimelineEvent> Timeline,
	IReadOnlyList<MouseMetricSample> MouseSamples, IReadOnlyList<GazeMetricSample> GazeSamples,
	bool CompareWithReference = true, bool ExpectGaze = true, bool IncorrectResult = false);
public sealed record MetricCalculation(double? TaskCompletionTimeMs, double? WeightedErrorRate, bool TaskSuccess,
	double? RevisitRate, double? InteractionOverhead, double? InactivityRatio, double ActualMousePathLength,
	double? ActualMousePathLengthNormalized, double? RelativeMousePathLength, double? QuadrantGazeDwellMeanMs,
	int MeaningfulActionCount, int WeightedErrorSum, int DerivedCriticalErrorCount, IReadOnlyList<string> StateSequence,
	IReadOnlyList<CalculatedInterval> InactivityIntervals, IReadOnlyList<CalculatedInterval> FocusIntervals,
	IReadOnlyList<CalculatedInterval> GazeDwellIntervals, int InvalidGazeSamples, int OutsideMeasuredAreaGazeSamples,
	MetricQualityFlag QualityFlags);
public interface IMetricCalculator
{
	/// <summary>
	/// Обчислює показники окремого проходження завдання.
	/// </summary>
	MetricCalculation Calculate(MetricCalculationInput input);
	/// <summary>
	/// Обчислює частку успішних проходжень у вибірці.
	/// </summary>
	double? TaskCompletionRate(IReadOnlyList<bool> successfulExecutions);
}

public class MetricCalculator : IMetricCalculator
{
	public const string GazeEstimationPolicyVersion = "observed-unique-segments-v2";

	#region Публічні методи

	/// <summary>
	/// Обчислює поведінкові показники проходження та позначає обмеження якості даних.
	/// </summary>
	/// <param name = "input">Події, відліки та налаштування розрахунку.</param>
	/// <returns>Показники проходження й інтервали, використані для їх розрахунку.</returns>
	public MetricCalculation Calculate(MetricCalculationInput input)
	{
		input = FilterTaskSamples(input);
		var flags = MetricQualityFlag.None;
		if (input.TechnicalFailure)
		{
			flags = MetricQualityFlag.TechnicalFailure;
		}

		var duration = Duration(input.StartedAt, input.FinishedAt, ref flags);
		var eventsByTime = input.Timeline.OrderBy(GetTimestamp);
		var orderedEvents = eventsByTime.ThenBy(GetSequenceNumber);
		var timeline = orderedEvents.ToArray();
		var meaningfulActionCount = CountMeaningfulActions(timeline);
		var weightedErrors = SumErrorWeights(timeline, input.Protocol);
		var derivedCriticalErrorCount = CountDerivedCriticalErrors(input, timeline);
		weightedErrors += derivedCriticalErrorCount * input.Protocol.CriticalErrorWeight;
		var errorRate = CalculateErrorRate(weightedErrors, meaningfulActionCount, ref flags);
		var states = CollectStateSequence(timeline);
		var revisit = CalculateRevisitRate(states, ref flags);
		var overhead = CalculateInteractionOverhead(meaningfulActionCount, input.Protocol, ref flags);
		var focus = BuildFocusIntervals(input.StartedAt, input.FinishedAt, timeline);
		if (focus.Count > 0)
		{
			flags |= MetricQualityFlag.FocusLostDuringTask;
		}

		var technicalDelays = BuildNamedIntervals(input.StartedAt, input.FinishedAt, timeline, "technical-delay-start",
			"technical-delay-end");
		var activity = CollectActivityEvents(timeline);
		var inactivity = BuildInactivityIntervals(input, activity, focus, technicalDelays);
		var idle = SumIncludedDuration(inactivity);
		double? inactivityRatio = null;
		if (duration is> 0)
		{
			inactivityRatio = idle / duration.Value;
		}

		var mouseBreaks = CollectMouseBreakEvents(timeline);
		var mousePath = RawMousePath(input.MouseSamples, mouseBreaks, ref flags);
		var normalizedMousePath = NormalizedMousePath(input.MouseSamples, mouseBreaks, ref flags);
		var relativeMouse = CalculateRelativeMousePath(input, normalizedMousePath, ref flags);
		CountGazeSamples(input.GazeSamples, out var invalidGaze, out var outsideGaze);
		if (invalidGaze > 0)
		{
			flags |= MetricQualityFlag.InvalidGazeData;
		}

		var orderedGaze = OrderGazeSamples(input.GazeSamples);
		if (HasGazeGap(orderedGaze))
		{
			flags |= MetricQualityFlag.DiscontinuousGazeData;
		}

		var sampling = GazeSampling(orderedGaze);
		if (sampling.MaximumGapMs > 250)
		{
			flags |= MetricQualityFlag.LowFrequencyGazeEstimate;
		}

		var dwell = GazeDwells(orderedGaze, input.Protocol, focus);
		var dwellMean = CalculateDwellMean(dwell, ref flags);
		if (!input.CompareWithReference)
		{
			var referenceFlags = MetricQualityFlag.MissingOrInvalidReferenceActionCount | MetricQualityFlag.MissingOrInvalidReferenceMousePathLength | MetricQualityFlag.ActualActionsBelowReference;
			flags &= ~referenceFlags;
			overhead = null;
			relativeMouse = null;
		}

		if (!input.ExpectGaze)
		{
			var gazeFlags = MetricQualityFlag.InsufficientGazeData | MetricQualityFlag.InvalidGazeData | MetricQualityFlag.DiscontinuousGazeData | MetricQualityFlag.LowFrequencyGazeEstimate;
			flags &= ~gazeFlags;
		}

		return new MetricCalculation(duration, errorRate, input.TaskSuccess, revisit, overhead, inactivityRatio,
			mousePath, normalizedMousePath, relativeMouse, dwellMean, meaningfulActionCount, weightedErrors,
			derivedCriticalErrorCount, states, inactivity, focus, dwell, invalidGaze, outsideGaze, flags);
	}

	/// <summary>
	/// Повертає частку успішних проходжень або відсутнє значення для порожньої вибірки.
	/// </summary>
	public double? TaskCompletionRate(IReadOnlyList<bool> successfulExecutions)
	{
		if (successfulExecutions.Count == 0)
		{
			return null;
		}

		var successCount = 0;
		foreach (var success in successfulExecutions)
		{
			if (success)
			{
				successCount++;
			}
		}

		return (double)successCount / successfulExecutions.Count;
	}

	/// <summary>
	/// Перевіряє придатність відліку погляду та належність його координат вимірюваній області.
	/// </summary>
	public static bool UsableGazeSample(GazeMetricSample sample)
	{
		return sample.IsValid && sample.IsInsideMeasuredArea && sample.X is >= 0 and <= 1 && sample.Y is >= 0 and <= 1;
	}

	/// <summary>
	/// Упорядковує відліки погляду та залишає один відлік на кожну часову позначку.
	/// </summary>
	/// <param name = "samples">Початкові відліки погляду.</param>
	/// <returns>Упорядковані відліки з урахуванням непридатних дублікатів.</returns>
	public static GazeMetricSample[] OrderGazeSamples(IReadOnlyList<GazeMetricSample> samples)
	{
		var groups = new SortedDictionary<DateTimeOffset, List<GazeMetricSample>>();
		foreach (var sample in samples)
		{
			if (!groups.TryGetValue(sample.Timestamp, out var group))
			{
				group = new List<GazeMetricSample>();
				groups.Add(sample.Timestamp, group);
			}

			group.Add(sample);
		}

		var result = new List<GazeMetricSample>();
		foreach (var group in groups.Values)
		{
			var orderedGroup = group.OrderBy(GetSequenceNumber2);
			var values = orderedGroup.ToArray();
			var lastSample = values[^1];
			// Один момент зйомки враховується один раз. Непридатний дублікат розриває інтервал.
			foreach (var sample in values)
			{
				if (!UsableGazeSample(sample))
				{
					lastSample = lastSample with
					{
						IsValid = false
					};
					break;
				}
			}

			result.Add(lastSample);
		}

		return result.ToArray();
	}

	/// <summary>
	/// Будує інтервали перебування погляду в квадрантах з урахуванням частоти відліків.
	/// </summary>
	public static List<CalculatedInterval> GazeDwells(IReadOnlyList<GazeMetricSample> samples, MetricProtocol protocol,
		IReadOnlyList<CalculatedInterval> focusIntervals)
	{
		var ordered = OrderGazeSamples(samples);
		var sampling = GazeSampling(ordered);
		if (sampling.MaximumGapMs > 250)
		{
			return BuildCoarseGazeDwells(ordered, focusIntervals, sampling.MaximumGapMs);
		}

		return BuildGazeDwells(ordered, protocol, focusIntervals);
	}

	/// <summary>
	/// Визначає медіанний інтервал відліків і допустимий розрив між сусідніми спостереженнями.
	/// </summary>
	/// <returns>Медіанний інтервал і максимальний розрив у мілісекундах.</returns>
	public static (double? MedianIntervalMs, double MaximumGapMs) GazeSampling(IReadOnlyList<GazeMetricSample> samples)
	{
		var samplesByTime = samples.OrderBy(GetTimestamp2);
		var ordered = samplesByTime.ToArray();
		var gaps = new List<double>();
		for (var index = 1; index < ordered.Length; index++)
		{
			var gap = (ordered[index].Timestamp - ordered[index - 1].Timestamp).TotalMilliseconds;
			if (gap > 0)
			{
				gaps.Add(gap);
			}
		}

		if (gaps.Count == 0)
		{
			return (null, 250);
		}

		gaps.Sort();
		var lowerMiddle = gaps[(gaps.Count - 1) / 2];
		var upperMiddle = gaps[gaps.Count / 2];
		var median = (lowerMiddle + upperMiddle) / 2;
		// Дев'яностий перцентиль враховує сталу нижчу частоту, але не поодинокі пропуски.
		var percentileIndex = (int)Math.Ceiling(gaps.Count * .9) - 1;
		var p90 = gaps[percentileIndex];
		var cadence = median;
		if (p90 is> 250 and <= 1000)
		{
			cadence = p90;
		}

		// Для грубої оцінки потрібні щонайменше десять часових позначок.
		// Інтервал не може перевищувати 1,5 секунди чи наступне спостереження.
		double maximumGap = 250;
		if (CanUseCoarseGazeEstimate(gaps.Count, cadence))
		{
			maximumGap = Math.Min(1500, cadence * 1.5);
		}

		return (median, maximumGap);
	}

	#endregion


	#region Приватні методи

	private static double? Duration(DateTimeOffset start, DateTimeOffset? finish, ref MetricQualityFlag flags)
	{
		if (!finish.HasValue || finish.Value < start)
		{
			flags |= MetricQualityFlag.InvalidDuration;
			return null;
		}

		return (finish.Value - start).TotalMilliseconds;
	}

	private static int Weight(ErrorSeverity severity, MetricProtocol protocol)
	{
		return severity switch
		{
			ErrorSeverity.Minor => protocol.MinorErrorWeight,
			ErrorSeverity.Major => protocol.MajorErrorWeight,
			ErrorSeverity.Critical => protocol.CriticalErrorWeight,
			_ => throw new ArgumentOutOfRangeException(nameof(severity))};
	}

	private static List<CalculatedInterval> BuildFocusIntervals(DateTimeOffset start, DateTimeOffset? finish,
		IReadOnlyList<MetricTimelineEvent> timeline)
	{
		return BuildNamedIntervals(start, finish, timeline, "focus-lost", "focus-restored");
	}

	private static List<CalculatedInterval> BuildInactivityIntervals(MetricCalculationInput input,
		IReadOnlyList<MetricTimelineEvent> meaningful, IReadOnlyList<CalculatedInterval> focus,
		IReadOnlyList<CalculatedInterval> technicalDelays)
	{
		if (input.FinishedAt is not { } finish || finish < input.StartedAt)
		{
			return[];
		}

		var points = CollectActivityTimes(input.StartedAt, finish, meaningful);
		var result = new List<CalculatedInterval>();
		for (var index = 0; index < points.Count - 1; index++)
		{
			var from = points[index];
			var to = points[index + 1];
			if ((to - from).TotalMilliseconds <= input.Protocol.InactivityThresholdMs)
			{
				continue;
			}

			var inactivityStart = from.AddMilliseconds(input.Protocol.InactivityThresholdMs);
			// Межі фокуса та технічних затримок ділять паузу на однорідні частини.
			var boundaries = CollectIntervalBoundaries(inactivityStart, to, focus, technicalDelays);
			for (var part = 0; part < boundaries.Count - 1; part++)
			{
				var partFrom = boundaries[part];
				var partTo = boundaries[part + 1];
				if (partTo <= partFrom)
				{
					continue;
				}

				var halfDurationTicks = (partTo - partFrom).Ticks / 2;
				var halfDuration = TimeSpan.FromTicks(halfDurationTicks);
				var midpoint = partFrom + halfDuration;
				var type = DetermineInactivityType(midpoint, focus, technicalDelays);
				var included = IncludeInactivityInterval(type, input.Protocol);
				var duration = (partTo - partFrom).TotalMilliseconds;
				var interval = new CalculatedInterval(partFrom, partTo, duration, type, included);
				result.Add(interval);
			}
		}

		return result;
	}

	private static List<CalculatedInterval> BuildNamedIntervals(DateTimeOffset start, DateTimeOffset? finish,
		IReadOnlyList<MetricTimelineEvent> timeline, string startEvent, string endEvent)
	{
		var result = new List<CalculatedInterval>();
		DateTimeOffset? opened = null;
		foreach (var item in timeline)
		{
			if (item.EventType != startEvent && item.EventType != endEvent)
			{
				continue;
			}

			if (!WithinTask(item.Timestamp, start, finish))
			{
				continue;
			}

			if (item.EventType == startEvent)
			{
				opened ??= item.Timestamp;
			}
			else if (opened.HasValue)
			{
				AddInterval(result, opened.Value, item.Timestamp);
				opened = null;
			}
		}

		if (opened.HasValue && finish is { } end)
		{
			AddInterval(result, opened.Value, end);
		}

		return result;
	}

	private static bool MouseSegmentBreak(MouseMetricSample left, MouseMetricSample right,
		IReadOnlyList<MetricTimelineEvent> timeline)
	{
		var gap = right.Timestamp - left.Timestamp;
		if (gap > TimeSpan.FromSeconds(2) || MouseViewportChanged(left, right))
		{
			return true;
		}

		foreach (var item in timeline)
		{
			if (item.Timestamp > left.Timestamp && item.Timestamp <= right.Timestamp && IsMouseBreakEvent(item))
			{
				return true;
			}
		}

		return false;
	}

	private static double RawMousePath(IReadOnlyList<MouseMetricSample> samples,
		IReadOnlyList<MetricTimelineEvent> timeline, ref MetricQualityFlag flags)
	{
		var ordered = OrderMouseSamples(samples);
		double length = 0;
		for (var index = 1; index < ordered.Length; index++)
		{
			var left = ordered[index - 1];
			var right = ordered[index];
			if (MouseSegmentBreak(left, right, timeline))
			{
				flags |= MetricQualityFlag.DiscontinuousMouseData;
				continue;
			}

			if (!HasFiniteMouseCoordinates(left, right))
			{
				flags |= MetricQualityFlag.InvalidMouseCoordinates;
				continue;
			}

			var segmentLength = Distance(left.X, left.Y, right.X, right.Y);
			length += segmentLength;
		}

		return length;
	}

	private static double? NormalizedMousePath(IReadOnlyList<MouseMetricSample> samples,
		IReadOnlyList<MetricTimelineEvent> timeline, ref MetricQualityFlag flags)
	{
		if (samples.Count < 2)
		{
			return null;
		}

		var ordered = OrderMouseSamples(samples);
		double length = 0;
		var segments = 0;
		for (var index = 1; index < ordered.Length; index++)
		{
			var left = ordered[index - 1];
			var right = ordered[index];
			if (MouseSegmentBreak(left, right, timeline))
			{
				flags |= MetricQualityFlag.DiscontinuousMouseData;
				continue;
			}

			if (!HasNormalizedMouseCoordinates(left) || !HasNormalizedMouseCoordinates(right))
			{
				flags |= MetricQualityFlag.MissingMouseViewportMetadata;
				return null;
			}

			segments++;
			var segmentLength = Distance(left.NormalizedX!.Value, left.NormalizedY!.Value, right.NormalizedX!.Value,
				right.NormalizedY!.Value);
			length += segmentLength;
		}

		if (segments == 0)
		{
			return null;
		}

		return length;
	}

	private static List<CalculatedInterval> BuildCoarseGazeDwells(IReadOnlyList<GazeMetricSample> samples,
		IReadOnlyList<CalculatedInterval> focus, double maximumGapMs)
	{
		var result = new List<CalculatedInterval>();
		for (var index = 1; index < samples.Count; index++)
		{
			var left = samples[index - 1];
			var right = samples[index];
			var duration = (right.Timestamp - left.Timestamp).TotalMilliseconds;
			if (!CanJoinCoarseGazeSamples(left, right, duration, maximumGapMs, focus))
			{
				continue;
			}

			var quadrant = Quadrant(left.X!.Value, left.Y!.Value, null, 0);
			var nextQuadrant = Quadrant(right.X!.Value, right.Y!.Value, null, 0);
			if (quadrant != nextQuadrant)
			{
				continue;
			}

			CalculatedInterval? previous = null;
			if (result.Count > 0)
			{
				previous = result[^1];
			}

			if (previous is not null && CanExtendGazeInterval(previous, left.Timestamp, quadrant))
			{
				var totalDuration = previous.DurationMs + duration;
				var extendedInterval = previous with
				{
					FinishedAt = right.Timestamp,
					DurationMs = totalDuration
				};
				var lastIndex = result.Count - 1;
				result[lastIndex] = extendedInterval;
			}
			else
			{
				AddInterval(result, left.Timestamp, right.Timestamp, quadrant);
			}
		}

		return result;
	}

	private static List<CalculatedInterval> BuildGazeDwells(IReadOnlyList<GazeMetricSample> samples,
		MetricProtocol protocol, IReadOnlyList<CalculatedInterval> focusIntervals)
	{
		var result = new List<CalculatedInterval>();
		string? current = null;
		string? candidate = null;
		DateTimeOffset currentStart = default;
		DateTimeOffset candidateStart = default;
		DateTimeOffset lastValid = default;
		var samplesByTime = samples.OrderBy(GetTimestamp2);
		var orderedSamples = samplesByTime.ThenBy(GetSequenceNumber2);
		foreach (var sample in orderedSamples)
		{
			// Втрата й відновлення фокуса між відліками також розривають інтервал погляду.
			if (IsGazeInterrupted(current, lastValid, sample.Timestamp, focusIntervals))
			{
				if (lastValid > currentStart)
				{
					AddInterval(result, currentStart, lastValid, current);
				}

				current = null;
				candidate = null;
			}

			var outOfApp = ContainsTimestamp(focusIntervals, sample.Timestamp);
			if (outOfApp || !UsableGazeSample(sample))
			{
				if (current is not null && lastValid > currentStart)
				{
					AddInterval(result, currentStart, lastValid, current);
				}

				current = null;
				candidate = null;
				continue;
			}

			var gazeX = sample.X!.Value;
			var gazeY = sample.Y!.Value;
			var next = Quadrant(gazeX, gazeY, current, protocol.GazeBoundaryHysteresis);
			lastValid = sample.Timestamp;
			if (current is null)
			{
				current = next;
				currentStart = sample.Timestamp;
				continue;
			}

			if (next == current)
			{
				candidate = null;
				continue;
			}

			if (candidate != next)
			{
				candidate = next;
				candidateStart = sample.Timestamp;
				continue;
			}

			// Зміну квадранта приймаємо лише після достатньо тривалого перебування в ньому.
			var candidateDuration = (sample.Timestamp - candidateStart).TotalMilliseconds;
			if (candidateDuration < protocol.GazeMinimumStableDurationMs)
			{
				continue;
			}

			if (candidateStart > currentStart)
			{
				AddInterval(result, currentStart, candidateStart, current);
			}

			current = candidate;
			currentStart = candidateStart;
			candidate = null;
		}

		if (current is not null && lastValid > currentStart)
		{
			AddInterval(result, currentStart, lastValid, current);
		}

		return result;
	}

	private static string Quadrant(double x, double y, string? current, double hysteresis)
	{
		// Гістерезис запобігає частим переходам поблизу межі квадрантів.
		var right = IsBeyondQuadrantBoundary(x, current is "Q2" or "Q4", hysteresis);
		var bottom = IsBeyondQuadrantBoundary(y, current is "Q3" or "Q4", hysteresis);
		return (right, bottom) switch
		{
			(false, false) => "Q1",
			(true, false) => "Q2",
			(false, true) => "Q3",
			_ => "Q4"
		};
	}

	private static MetricCalculationInput FilterTaskSamples(MetricCalculationInput input)
	{
		var timeline = new List<MetricTimelineEvent>();
		foreach (var item in input.Timeline)
		{
			if (WithinTask(item.Timestamp, input.StartedAt, input.FinishedAt))
			{
				timeline.Add(item);
			}
		}

		var mouseSamples = new List<MouseMetricSample>();
		foreach (var sample in input.MouseSamples)
		{
			if (WithinTask(sample.Timestamp, input.StartedAt, input.FinishedAt))
			{
				mouseSamples.Add(sample);
			}
		}

		var gazeSamples = new List<GazeMetricSample>();
		foreach (var sample in input.GazeSamples)
		{
			if (WithinTask(sample.Timestamp, input.StartedAt, input.FinishedAt))
			{
				gazeSamples.Add(sample);
			}
		}

		return input with
		{
			Timeline = timeline.ToArray(),
			MouseSamples = mouseSamples.ToArray(),
			GazeSamples = gazeSamples.ToArray()
		};
	}

	private static bool WithinTask(DateTimeOffset timestamp, DateTimeOffset start, DateTimeOffset? finish)
	{
		return timestamp >= start && (!finish.HasValue || timestamp <= finish.Value);
	}

	private static int CountMeaningfulActions(IReadOnlyList<MetricTimelineEvent> timeline)
	{
		var count = 0;
		foreach (var item in timeline)
		{
			if (item.EventType == "meaningful-interaction")
			{
				count++;
			}
		}

		return count;
	}

	private static int SumErrorWeights(IReadOnlyList<MetricTimelineEvent> timeline, MetricProtocol protocol)
	{
		var sum = 0;
		foreach (var item in timeline)
		{
			if (item.EventType == "error" && item.ErrorSeverity.HasValue)
			{
				var weight = Weight(item.ErrorSeverity.Value, protocol);
				sum = checked(sum + weight);
			}
		}

		return sum;
	}

	private static int CountDerivedCriticalErrors(MetricCalculationInput input,
		IReadOnlyList<MetricTimelineEvent> timeline)
	{
		if (!input.IncorrectResult || input.TechnicalFailure)
		{
			return 0;
		}

		// Неправильний результат додає критичну помилку лише за відсутності вже записаної.
		foreach (var item in timeline)
		{
			if (item.EventType == "error" && item.ErrorSeverity == ErrorSeverity.Critical)
			{
				return 0;
			}
		}

		return 1;
	}

	private static double? CalculateErrorRate(int weightedErrors, int actionCount, ref MetricQualityFlag flags)
	{
		if (actionCount == 0)
		{
			flags |= MetricQualityFlag.ZeroMeaningfulActions;
			return null;
		}

		return (double)weightedErrors / actionCount;
	}

	private static string[] CollectStateSequence(IReadOnlyList<MetricTimelineEvent> timeline)
	{
		var states = new List<string>();
		foreach (var item in timeline)
		{
			if (item.EventType == "state-changed" && !string.IsNullOrWhiteSpace(item.LogicalStateId))
			{
				states.Add(item.LogicalStateId);
			}
		}

		return states.ToArray();
	}

	private static double? CalculateRevisitRate(IReadOnlyList<string> states, ref MetricQualityFlag flags)
	{
		if (states.Count == 0)
		{
			flags |= MetricQualityFlag.NoLogicalStateVisits;
			return null;
		}

		var uniqueStates = new HashSet<string>(states, StringComparer.Ordinal);
		var revisitCount = states.Count - uniqueStates.Count;
		return (double)revisitCount / states.Count;
	}

	private static double? CalculateInteractionOverhead(int actionCount, MetricProtocol protocol,
		ref MetricQualityFlag flags)
	{
		if (protocol.ReferenceMeaningfulActionCount is not > 0)
		{
			flags |= MetricQualityFlag.MissingOrInvalidReferenceActionCount;
			return null;
		}

		var referenceCount = protocol.ReferenceMeaningfulActionCount.Value;
		if (actionCount < referenceCount)
		{
			flags |= MetricQualityFlag.ActualActionsBelowReference;
		}

		var extraActions = actionCount - referenceCount;
		return (double)extraActions / referenceCount;
	}

	private static List<MetricTimelineEvent> CollectActivityEvents(IReadOnlyList<MetricTimelineEvent> timeline)
	{
		var activity = new List<MetricTimelineEvent>();
		foreach (var item in timeline)
		{
			if (item.EventType is "meaningful-interaction" or "input-activity" or "pointer" or "click" or "scroll")
			{
				activity.Add(item);
			}
		}

		return activity;
	}

	private static double SumIncludedDuration(IReadOnlyList<CalculatedInterval> intervals)
	{
		double sum = 0;
		foreach (var interval in intervals)
		{
			if (interval.IncludedInMetric)
			{
				sum += interval.DurationMs;
			}
		}

		return sum;
	}

	private static List<MetricTimelineEvent> CollectMouseBreakEvents(IReadOnlyList<MetricTimelineEvent> timeline)
	{
		var breaks = new List<MetricTimelineEvent>();
		foreach (var item in timeline)
		{
			if (IsMouseBreakEvent(item))
			{
				breaks.Add(item);
			}
		}

		return breaks;
	}

	private static bool IsMouseBreakEvent(MetricTimelineEvent item)
	{
		return item.EventType is "focus-lost" or "pointer-leave" or "document-stop" or "viewport-change";
	}

	private static double? CalculateRelativeMousePath(MetricCalculationInput input, double? normalizedPath,
		ref MetricQualityFlag flags)
	{
		if (!HasValidReferenceMousePath(input.Protocol))
		{
			flags |= MetricQualityFlag.MissingOrInvalidReferenceMousePathLength;
			return null;
		}

		if (input.MouseSamples.Count < 2 || normalizedPath is null)
		{
			flags |= MetricQualityFlag.InsufficientMouseData;
			return null;
		}

		var referencePath = input.Protocol.ReferenceMousePathLength!.Value;
		var difference = normalizedPath.Value - referencePath;
		return difference / referencePath;
	}

	private static bool HasValidReferenceMousePath(MetricProtocol protocol)
	{
		return protocol.ReferenceMouseCoordinateSystem == MouseCoordinateSystem.NormalizedViewport
			&& protocol.ReferenceMousePathLength is> 0;
	}

	private static void CountGazeSamples(IReadOnlyList<GazeMetricSample> samples, out int invalidCount,
		out int outsideCount)
	{
		invalidCount = 0;
		outsideCount = 0;
		foreach (var sample in samples)
		{
			if (!sample.IsValid)
			{
				invalidCount++;
			}
			else if (!sample.IsInsideMeasuredArea)
			{
				outsideCount++;
			}
		}
	}

	private static bool HasGazeGap(IReadOnlyList<GazeMetricSample> samples)
	{
		for (var index = 1; index < samples.Count; index++)
		{
			var gap = samples[index].Timestamp - samples[index - 1].Timestamp;
			if (gap > TimeSpan.FromMilliseconds(250))
			{
				return true;
			}
		}

		return false;
	}

	private static double? CalculateDwellMean(IReadOnlyList<CalculatedInterval> dwell, ref MetricQualityFlag flags)
	{
		if (dwell.Count == 0)
		{
			flags |= MetricQualityFlag.InsufficientGazeData;
			return null;
		}

		double sum = 0;
		foreach (var interval in dwell)
		{
			sum += interval.DurationMs;
		}

		return sum / dwell.Count;
	}

	private static List<DateTimeOffset> CollectActivityTimes(DateTimeOffset start, DateTimeOffset finish,
		IReadOnlyList<MetricTimelineEvent> activity)
	{
		var times = new SortedSet<DateTimeOffset>
		{
			start,
			finish
		};
		foreach (var item in activity)
		{
			if (WithinTask(item.Timestamp, start, finish))
			{
				times.Add(item.Timestamp);
			}
		}

		return new List<DateTimeOffset>(times);
	}

	private static List<DateTimeOffset> CollectIntervalBoundaries(DateTimeOffset start, DateTimeOffset finish,
		IReadOnlyList<CalculatedInterval> focus, IReadOnlyList<CalculatedInterval> technicalDelays)
	{
		var boundaries = new SortedSet<DateTimeOffset>();
		if (start <= finish)
		{
			boundaries.Add(start);
			boundaries.Add(finish);
		}

		AddIntervalBoundaries(boundaries, start, finish, focus);
		AddIntervalBoundaries(boundaries, start, finish, technicalDelays);
		return new List<DateTimeOffset>(boundaries);
	}

	private static void AddIntervalBoundaries(SortedSet<DateTimeOffset> boundaries, DateTimeOffset start,
		DateTimeOffset finish, IReadOnlyList<CalculatedInterval> intervals)
	{
		foreach (var interval in intervals)
		{
			if (WithinTask(interval.StartedAt, start, finish))
			{
				boundaries.Add(interval.StartedAt);
			}

			if (WithinTask(interval.FinishedAt, start, finish))
			{
				boundaries.Add(interval.FinishedAt);
			}
		}
	}

	private static InactivityIntervalType DetermineInactivityType(DateTimeOffset timestamp,
		IReadOnlyList<CalculatedInterval> focus, IReadOnlyList<CalculatedInterval> technicalDelays)
	{
		// Технічна затримка має пріоритет, якщо її інтервал збігається з втратою фокуса.
		if (ContainsTimestamp(technicalDelays, timestamp))
		{
			return InactivityIntervalType.TechnicalDelay;
		}

		if (ContainsTimestamp(focus, timestamp))
		{
			return InactivityIntervalType.OutOfApp;
		}

		return InactivityIntervalType.InAppInactivity;
	}

	private static bool IncludeInactivityInterval(InactivityIntervalType type, MetricProtocol protocol)
	{
		return type == InactivityIntervalType.InAppInactivity || (type == InactivityIntervalType.OutOfApp
			&& protocol.IncludeOutOfAppInInactivity);
	}

	private static bool ContainsTimestamp(IReadOnlyList<CalculatedInterval> intervals, DateTimeOffset timestamp)
	{
		foreach (var interval in intervals)
		{
			if (interval.StartedAt <= timestamp && interval.FinishedAt >= timestamp)
			{
				return true;
			}
		}

		return false;
	}

	private static void AddInterval(List<CalculatedInterval> intervals, DateTimeOffset start, DateTimeOffset finish,
		string? quadrant = null)
	{
		var duration = (finish - start).TotalMilliseconds;
		var interval = new CalculatedInterval(start, finish, duration, Quadrant: quadrant);
		intervals.Add(interval);
	}

	private static MouseMetricSample[] OrderMouseSamples(IReadOnlyList<MouseMetricSample> samples)
	{
		var samplesByTime = samples.OrderBy(GetTimestamp4);
		var orderedSamples = samplesByTime.ThenBy(GetSequenceNumber4);
		return orderedSamples.ToArray();
	}

	private static bool MouseViewportChanged(MouseMetricSample left, MouseMetricSample right)
	{
		return left.DocumentId != right.DocumentId || left.ViewportWidth != right.ViewportWidth
			|| left.ViewportHeight != right.ViewportHeight || left.DevicePixelRatio != right.DevicePixelRatio;
	}

	private static bool HasFiniteMouseCoordinates(MouseMetricSample left, MouseMetricSample right)
	{
		return double.IsFinite(left.X) && double.IsFinite(left.Y) && double.IsFinite(right.X)
			&& double.IsFinite(right.Y);
	}

	private static bool HasNormalizedMouseCoordinates(MouseMetricSample sample)
	{
		if (sample.NormalizedX is not { } x || sample.NormalizedY is not { } y)
		{
			return false;
		}

		var hasViewport = sample.ViewportWidth is> 0 && sample.ViewportHeight is> 0;
		var hasFiniteCoordinates = double.IsFinite(x) && double.IsFinite(y);
		var isInsideViewport = x is >= 0 and <= 1 && y is >= 0 and <= 1;
		return hasViewport && hasFiniteCoordinates && isInsideViewport;
	}

	private static double Distance(double startX, double startY, double finishX, double finishY)
	{
		var deltaX = finishX - startX;
		var deltaY = finishY - startY;
		var squaredDistance = Math.Pow(deltaX, 2) + Math.Pow(deltaY, 2);
		return Math.Sqrt(squaredDistance);
	}

	private static bool CanUseCoarseGazeEstimate(int gapCount, double cadence)
	{
		return gapCount >= 9 && cadence > 250 && cadence <= 1000;
	}

	private static bool CanJoinCoarseGazeSamples(GazeMetricSample left, GazeMetricSample right, double duration,
		double maximumGapMs, IReadOnlyList<CalculatedInterval> focus)
	{
		if (duration <= 0 || duration > maximumGapMs)
		{
			return false;
		}

		if (!UsableGazeSample(left) || !UsableGazeSample(right))
		{
			return false;
		}

		foreach (var interval in focus)
		{
			if (interval.StartedAt <= right.Timestamp && interval.FinishedAt >= left.Timestamp)
			{
				return false;
			}
		}

		return true;
	}

	private static bool CanExtendGazeInterval(CalculatedInterval? interval, DateTimeOffset timestamp, string quadrant)
	{
		return interval is not null && interval.FinishedAt == timestamp && interval.Quadrant == quadrant;
	}

	private static bool IsGazeInterrupted(string? current, DateTimeOffset lastValid, DateTimeOffset timestamp,
		IReadOnlyList<CalculatedInterval> focusIntervals)
	{
		if (current is null)
		{
			return false;
		}

		if (timestamp - lastValid > TimeSpan.FromMilliseconds(250))
		{
			return true;
		}

		foreach (var interval in focusIntervals)
		{
			if (interval.StartedAt < timestamp && interval.FinishedAt > lastValid)
			{
				return true;
			}
		}

		return false;
	}

	private static bool IsBeyondQuadrantBoundary(double coordinate, bool wasBeyondBoundary, double hysteresis)
	{
		if (wasBeyondBoundary)
		{
			return coordinate >= 0.5 - hysteresis;
		}

		return coordinate > 0.5 + hysteresis;
	}

	private DateTimeOffset GetTimestamp(MetricTimelineEvent x)
	{
		return x.Timestamp;
	}

	private long GetSequenceNumber(MetricTimelineEvent x)
	{
		return x.SequenceNumber;
	}

	private static long GetSequenceNumber2(GazeMetricSample x)
	{
		return x.SequenceNumber;
	}

	private static DateTimeOffset GetTimestamp2(GazeMetricSample x)
	{
		return x.Timestamp;
	}

	private static DateTimeOffset GetTimestamp4(MouseMetricSample x)
	{
		return x.Timestamp;
	}

	private static long GetSequenceNumber4(MouseMetricSample x)
	{
		return x.SequenceNumber;
	}

	#endregion
}
