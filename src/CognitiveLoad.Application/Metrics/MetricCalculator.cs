using CognitiveLoad.Domain.Metrics;
using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.Application.Metrics;

public sealed record MetricProtocol(
    int? ReferenceMeaningfulActionCount,
    double? ReferenceMousePathLength,
    int InactivityThresholdMs,
    bool IncludeOutOfAppInInactivity,
    int MinorErrorWeight = 1,
    int MajorErrorWeight = 2,
    int CriticalErrorWeight = 3,
    double GazeBoundaryHysteresis = 0.03,
    int GazeMinimumStableDurationMs = 150,
    string AlgorithmVersion = "1.0",
    MouseCoordinateSystem ReferenceMouseCoordinateSystem = MouseCoordinateSystem.NormalizedViewport);

public sealed record MetricTimelineEvent(
    DateTimeOffset Timestamp,
    string EventType,
    string? LogicalStateId = null,
    ErrorSeverity? ErrorSeverity = null,
    long SequenceNumber = 0);

public sealed record MouseMetricSample(DateTimeOffset Timestamp, double X, double Y, long SequenceNumber = 0,
    double? NormalizedX = null, double? NormalizedY = null, double? ViewportWidth = null,
    double? ViewportHeight = null, double? DevicePixelRatio = null, string? DocumentId = null);

public sealed record GazeMetricSample(
    DateTimeOffset Timestamp,
    bool IsValid,
    bool IsInsideMeasuredArea,
    double? X,
    double? Y,
    long SequenceNumber = 0);

public sealed record CalculatedInterval(
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    double DurationMs,
    InactivityIntervalType? InactivityType = null,
    bool IncludedInMetric = true,
    string? Quadrant = null);

public sealed record MetricCalculationInput(
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    bool TaskSuccess,
    bool TechnicalFailure,
    MetricProtocol Protocol,
    IReadOnlyList<MetricTimelineEvent> Timeline,
    IReadOnlyList<MouseMetricSample> MouseSamples,
    IReadOnlyList<GazeMetricSample> GazeSamples,
    bool CompareWithReference = true, bool ExpectGaze = true, bool IncorrectResult = false);

public sealed record MetricCalculation(
    double? TaskCompletionTimeMs,
    double? WeightedErrorRate,
    bool TaskSuccess,
    double? RevisitRate,
    double? InteractionOverhead,
    double? InactivityRatio,
    double ActualMousePathLength,
    double? ActualMousePathLengthNormalized,
    double? RelativeMousePathLength,
    double? QuadrantGazeDwellMeanMs,
    int MeaningfulActionCount,
    int WeightedErrorSum,
    int DerivedCriticalErrorCount,
    IReadOnlyList<string> StateSequence,
    IReadOnlyList<CalculatedInterval> InactivityIntervals,
    IReadOnlyList<CalculatedInterval> FocusIntervals,
    IReadOnlyList<CalculatedInterval> GazeDwellIntervals,
    int InvalidGazeSamples,
    int OutsideMeasuredAreaGazeSamples,
    MetricQualityFlag QualityFlags);

public interface IMetricCalculator
{
    MetricCalculation Calculate(MetricCalculationInput input);
    double? TaskCompletionRate(IReadOnlyList<bool> successfulExecutions);
}

public sealed class MetricCalculator : IMetricCalculator
{
    public MetricCalculation Calculate(MetricCalculationInput input)
    {
        bool WithinTask(DateTimeOffset at) => at >= input.StartedAt && (!input.FinishedAt.HasValue || at <= input.FinishedAt.Value);
        input = input with { Timeline = input.Timeline.Where(x => WithinTask(x.Timestamp)).ToArray(),
            MouseSamples = input.MouseSamples.Where(x => WithinTask(x.Timestamp)).ToArray(),
            GazeSamples = input.GazeSamples.Where(x => WithinTask(x.Timestamp)).ToArray() };
        var flags = input.TechnicalFailure ? MetricQualityFlag.TechnicalFailure : MetricQualityFlag.None;
        var duration = Duration(input.StartedAt, input.FinishedAt, ref flags);
        var timeline = input.Timeline.OrderBy(x => x.Timestamp).ThenBy(x => x.SequenceNumber).ToArray();
        var meaningful = timeline.Where(x => x.EventType == "meaningful-interaction").ToArray();
        var weightedErrors = timeline.Where(x => x.EventType == "error" && x.ErrorSeverity.HasValue)
            .Sum(x => Weight(x.ErrorSeverity!.Value, input.Protocol));
        var derivedCriticalErrorCount = input.IncorrectResult && !input.TechnicalFailure
            && !timeline.Any(x => x.EventType == "error" && x.ErrorSeverity == ErrorSeverity.Critical) ? 1 : 0;
        weightedErrors += derivedCriticalErrorCount * input.Protocol.CriticalErrorWeight;
        double? errorRate;
        if (meaningful.Length == 0) { errorRate = null; flags |= MetricQualityFlag.ZeroMeaningfulActions; }
        else errorRate = (double)weightedErrors / meaningful.Length;

        var states = timeline.Where(x => x.EventType == "state-changed" && !string.IsNullOrWhiteSpace(x.LogicalStateId))
            .Select(x => x.LogicalStateId!).ToArray();
        double? revisit;
        if (states.Length == 0) { revisit = null; flags |= MetricQualityFlag.NoLogicalStateVisits; }
        else revisit = (double)(states.Length - states.Distinct(StringComparer.Ordinal).Count()) / states.Length;

        double? overhead;
        if (input.Protocol.ReferenceMeaningfulActionCount is not > 0)
        { overhead = null; flags |= MetricQualityFlag.MissingOrInvalidReferenceActionCount; }
        else
        {
            overhead = (double)(meaningful.Length - input.Protocol.ReferenceMeaningfulActionCount.Value)
                / input.Protocol.ReferenceMeaningfulActionCount.Value;
            if (meaningful.Length < input.Protocol.ReferenceMeaningfulActionCount.Value)
                flags |= MetricQualityFlag.ActualActionsBelowReference;
        }

        var focus = BuildFocusIntervals(input.StartedAt, input.FinishedAt, timeline);
        if (focus.Count > 0) flags |= MetricQualityFlag.FocusLostDuringTask;
        var technicalDelays = BuildNamedIntervals(input.StartedAt, input.FinishedAt, timeline,
            "technical-delay-start", "technical-delay-end");
        var activity = timeline.Where(x => x.EventType is "meaningful-interaction" or "input-activity" or "pointer" or "click" or "scroll").ToArray();
        var inactivity = BuildInactivityIntervals(input, activity, focus, technicalDelays);
        var idle = inactivity.Where(x => x.IncludedInMetric).Sum(x => x.DurationMs);
        double? inactivityRatio = duration is > 0 ? idle / duration.Value : null;

        var mouseBreaks = timeline.Where(x => x.EventType is "focus-lost" or "pointer-leave" or "document-stop" or "viewport-change").ToArray();
        var mousePath = RawMousePath(input.MouseSamples, mouseBreaks, ref flags);
        var normalizedMousePath = NormalizedMousePath(input.MouseSamples, mouseBreaks, ref flags);
        double? relativeMouse;
        if (input.Protocol.ReferenceMouseCoordinateSystem != MouseCoordinateSystem.NormalizedViewport
            || input.Protocol.ReferenceMousePathLength is not > 0)
        { relativeMouse = null; flags |= MetricQualityFlag.MissingOrInvalidReferenceMousePathLength; }
        else if (input.MouseSamples.Count < 2 || normalizedMousePath is null)
        { relativeMouse = null; flags |= MetricQualityFlag.InsufficientMouseData; }
        else relativeMouse = (normalizedMousePath.Value - input.Protocol.ReferenceMousePathLength.Value)
            / input.Protocol.ReferenceMousePathLength.Value;

        var invalidGaze = input.GazeSamples.Count(x => !x.IsValid);
        var outsideGaze = input.GazeSamples.Count(x => x.IsValid && !x.IsInsideMeasuredArea);
        if (invalidGaze > 0) flags |= MetricQualityFlag.InvalidGazeData;
        var orderedGaze = input.GazeSamples.OrderBy(x => x.Timestamp).ToArray();
        if (orderedGaze.Zip(orderedGaze.Skip(1)).Any(pair => pair.Second.Timestamp - pair.First.Timestamp > TimeSpan.FromMilliseconds(250)))
            flags |= MetricQualityFlag.DiscontinuousGazeData;
        var sampling = GazeSampling(orderedGaze);
        if (sampling.MaximumGapMs > 250) flags |= MetricQualityFlag.LowFrequencyGazeEstimate;
        var dwell = sampling.MaximumGapMs > 250
            ? BuildCoarseGazeDwells(orderedGaze, focus, sampling.MaximumGapMs)
            : BuildGazeDwells(input.GazeSamples, input.Protocol, focus);
        double? dwellMean;
        if (dwell.Count == 0) { dwellMean = null; flags |= MetricQualityFlag.InsufficientGazeData; }
        else dwellMean = dwell.Average(x => x.DurationMs);

        if (!input.CompareWithReference) {
            flags &= ~(MetricQualityFlag.MissingOrInvalidReferenceActionCount | MetricQualityFlag.MissingOrInvalidReferenceMousePathLength | MetricQualityFlag.ActualActionsBelowReference);
            overhead = null; relativeMouse = null;
        }
        if (!input.ExpectGaze) flags &= ~(MetricQualityFlag.InsufficientGazeData | MetricQualityFlag.InvalidGazeData | MetricQualityFlag.DiscontinuousGazeData | MetricQualityFlag.LowFrequencyGazeEstimate);
        return new MetricCalculation(duration, errorRate, input.TaskSuccess, revisit, overhead,
            inactivityRatio, mousePath, normalizedMousePath, relativeMouse, dwellMean, meaningful.Length, weightedErrors,
            derivedCriticalErrorCount,
            states, inactivity, focus, dwell, invalidGaze, outsideGaze, flags);
    }

    public double? TaskCompletionRate(IReadOnlyList<bool> successfulExecutions) =>
        successfulExecutions.Count == 0 ? null : (double)successfulExecutions.Count(x => x) / successfulExecutions.Count;

    private static double? Duration(DateTimeOffset start, DateTimeOffset? finish, ref MetricQualityFlag flags)
    {
        if (!finish.HasValue || finish.Value < start)
        { flags |= MetricQualityFlag.InvalidDuration; return null; }
        return (finish.Value - start).TotalMilliseconds;
    }

    private static int Weight(ErrorSeverity severity, MetricProtocol protocol) => severity switch
    {
        ErrorSeverity.Minor => protocol.MinorErrorWeight,
        ErrorSeverity.Major => protocol.MajorErrorWeight,
        ErrorSeverity.Critical => protocol.CriticalErrorWeight,
        _ => throw new ArgumentOutOfRangeException(nameof(severity))
    };

    private static List<CalculatedInterval> BuildFocusIntervals(
        DateTimeOffset start, DateTimeOffset? finish, IReadOnlyList<MetricTimelineEvent> timeline)
    {
        var result = new List<CalculatedInterval>();
        DateTimeOffset? lost = null;
        foreach (var item in timeline.Where(x => x.EventType is "focus-lost" or "focus-restored"))
        {
            if (item.Timestamp < start || (finish.HasValue && item.Timestamp > finish.Value)) continue;
            if (item.EventType == "focus-lost") lost ??= item.Timestamp;
            else if (lost.HasValue)
            {
                result.Add(new(lost.Value, item.Timestamp, (item.Timestamp - lost.Value).TotalMilliseconds));
                lost = null;
            }
        }
        if (lost.HasValue && finish is { } end)
            result.Add(new(lost.Value, end, (end - lost.Value).TotalMilliseconds));
        return result;
    }

    private static List<CalculatedInterval> BuildInactivityIntervals(
        MetricCalculationInput input,
        IReadOnlyList<MetricTimelineEvent> meaningful,
        IReadOnlyList<CalculatedInterval> focus,
        IReadOnlyList<CalculatedInterval> technicalDelays)
    {
        if (input.FinishedAt is not { } finish || finish < input.StartedAt) return [];
        var points = new[] { input.StartedAt }.Concat(meaningful.Select(x => x.Timestamp))
            .Append(finish).Where(x => x >= input.StartedAt && x <= finish).Distinct().Order().ToArray();
        var result = new List<CalculatedInterval>();
        for (var index = 0; index < points.Length - 1; index++)
        {
            var from = points[index]; var to = points[index + 1];
            if ((to - from).TotalMilliseconds <= input.Protocol.InactivityThresholdMs) continue;
            var inactivityStart = from.AddMilliseconds(input.Protocol.InactivityThresholdMs);
            var boundaries = new[] { inactivityStart, to }
                .Concat(focus.SelectMany(x => new[] { x.StartedAt, x.FinishedAt }))
                .Concat(technicalDelays.SelectMany(x => new[] { x.StartedAt, x.FinishedAt }))
                .Where(x => x >= inactivityStart && x <= to).Distinct().Order().ToArray();
            for (var part = 0; part < boundaries.Length - 1; part++)
            {
                var partFrom = boundaries[part]; var partTo = boundaries[part + 1];
                if (partTo <= partFrom) continue;
                var midpoint = partFrom + TimeSpan.FromTicks((partTo - partFrom).Ticks / 2);
                var isTechnical = technicalDelays.Any(x => x.StartedAt <= midpoint && x.FinishedAt >= midpoint);
                var isOut = !isTechnical && focus.Any(x => x.StartedAt <= midpoint && x.FinishedAt >= midpoint);
                var type = isTechnical ? InactivityIntervalType.TechnicalDelay
                    : isOut ? InactivityIntervalType.OutOfApp : InactivityIntervalType.InAppInactivity;
                var included = type == InactivityIntervalType.InAppInactivity
                    || (type == InactivityIntervalType.OutOfApp && input.Protocol.IncludeOutOfAppInInactivity);
                result.Add(new(partFrom, partTo, (partTo - partFrom).TotalMilliseconds, type, included));
            }
        }
        return result;
    }

    private static List<CalculatedInterval> BuildNamedIntervals(DateTimeOffset start, DateTimeOffset? finish,
        IReadOnlyList<MetricTimelineEvent> timeline, string startEvent, string endEvent)
    {
        var result = new List<CalculatedInterval>();
        DateTimeOffset? opened = null;
        foreach (var item in timeline.Where(x => x.EventType == startEvent || x.EventType == endEvent))
        {
            if (item.Timestamp < start || (finish.HasValue && item.Timestamp > finish.Value)) continue;
            if (item.EventType == startEvent) opened ??= item.Timestamp;
            else if (opened.HasValue)
            {
                result.Add(new(opened.Value, item.Timestamp, (item.Timestamp - opened.Value).TotalMilliseconds));
                opened = null;
            }
        }
        if (opened.HasValue && finish is { } end)
            result.Add(new(opened.Value, end, (end - opened.Value).TotalMilliseconds));
        return result;
    }

    private static bool MouseSegmentBreak(MouseMetricSample left, MouseMetricSample right, IReadOnlyList<MetricTimelineEvent> timeline) =>
        right.Timestamp - left.Timestamp > TimeSpan.FromSeconds(2)
        || left.DocumentId != right.DocumentId || left.ViewportWidth != right.ViewportWidth
        || left.ViewportHeight != right.ViewportHeight || left.DevicePixelRatio != right.DevicePixelRatio
        || timeline.Any(x => x.Timestamp > left.Timestamp && x.Timestamp <= right.Timestamp
            && x.EventType is "focus-lost" or "pointer-leave" or "document-stop" or "viewport-change");

    private static double RawMousePath(IReadOnlyList<MouseMetricSample> samples, IReadOnlyList<MetricTimelineEvent> timeline, ref MetricQualityFlag flags)
    {
        var ordered = samples.OrderBy(x => x.Timestamp).ThenBy(x => x.SequenceNumber).ToArray();
        double length = 0;
        for (var index = 1; index < ordered.Length; index++)
        {
            var left = ordered[index - 1]; var right = ordered[index];
            if (MouseSegmentBreak(left, right, timeline)) { flags |= MetricQualityFlag.DiscontinuousMouseData; continue; }
            if (!new[] { left.X, left.Y, right.X, right.Y }.All(double.IsFinite))
            { flags |= MetricQualityFlag.InvalidMouseCoordinates; continue; }
            length += Math.Sqrt(Math.Pow(right.X - left.X, 2) + Math.Pow(right.Y - left.Y, 2));
        }
        return length;
    }

    private static double? NormalizedMousePath(IReadOnlyList<MouseMetricSample> samples, IReadOnlyList<MetricTimelineEvent> timeline, ref MetricQualityFlag flags)
    {
        if (samples.Count < 2) return null;
        var ordered = samples.OrderBy(x => x.Timestamp).ThenBy(x => x.SequenceNumber).ToArray();
        double length = 0;
        var segments = 0;
        for (var index = 1; index < ordered.Length; index++)
        {
            var left = ordered[index - 1]; var right = ordered[index];
            if (MouseSegmentBreak(left, right, timeline)) { flags |= MetricQualityFlag.DiscontinuousMouseData; continue; }
            if (left.NormalizedX is not { } lx || left.NormalizedY is not { } ly
                || right.NormalizedX is not { } rx || right.NormalizedY is not { } ry
                || left.ViewportWidth is not > 0 || left.ViewportHeight is not > 0
                || right.ViewportWidth is not > 0 || right.ViewportHeight is not > 0
                || !new[] { lx, ly, rx, ry }.All(double.IsFinite)
                || lx is < 0 or > 1 || ly is < 0 or > 1 || rx is < 0 or > 1 || ry is < 0 or > 1)
            {
                flags |= MetricQualityFlag.MissingMouseViewportMetadata;
                return null;
            }
            segments++;
            length += Math.Sqrt(Math.Pow(rx - lx, 2) + Math.Pow(ry - ly, 2));
        }
        return segments > 0 ? length : null;
    }

    // A coarse residence estimate is a different measurement from high-rate dwell.
    // Require at least ten timestamps; never extend a sample beyond its next observed neighbour.
    public static (double? MedianIntervalMs, double MaximumGapMs) GazeSampling(IReadOnlyList<GazeMetricSample> samples)
    {
        var ordered = samples.OrderBy(x => x.Timestamp).ToArray();
        var gaps = ordered.Zip(ordered.Skip(1)).Select(pair => (pair.Second.Timestamp - pair.First.Timestamp).TotalMilliseconds)
            .Where(x => x > 0).Order().ToArray();
        if (gaps.Length == 0) return (null, 250);
        var median = (gaps[(gaps.Length - 1) / 2] + gaps[gaps.Length / 2]) / 2;
        return (median, gaps.Length >= 9 && median > 250 && median <= 1000
            ? Math.Min(1500, median * 1.5) : 250);
    }

    private static List<CalculatedInterval> BuildCoarseGazeDwells(IReadOnlyList<GazeMetricSample> samples,
        IReadOnlyList<CalculatedInterval> focus, double maximumGapMs)
    {
        var result = new List<CalculatedInterval>();
        static bool Usable(GazeMetricSample x) => x.IsValid && x.IsInsideMeasuredArea
            && x.X is >= 0 and <= 1 && x.Y is >= 0 and <= 1;
        foreach (var (left, right) in samples.Zip(samples.Skip(1)))
        {
            var duration = (right.Timestamp - left.Timestamp).TotalMilliseconds;
            if (duration <= 0 || duration > maximumGapMs || !Usable(left) || !Usable(right)
                || focus.Any(x => x.StartedAt <= right.Timestamp && x.FinishedAt >= left.Timestamp)) continue;
            var quadrant = Quadrant(left.X!.Value, left.Y!.Value, null, 0);
            if (quadrant != Quadrant(right.X!.Value, right.Y!.Value, null, 0)) continue;
            if (result.LastOrDefault() is { } previous && previous.FinishedAt == left.Timestamp && previous.Quadrant == quadrant)
                result[^1] = previous with { FinishedAt = right.Timestamp, DurationMs = previous.DurationMs + duration };
            else result.Add(new(left.Timestamp, right.Timestamp, duration, Quadrant: quadrant));
        }
        return result;
    }

    private static List<CalculatedInterval> BuildGazeDwells(
        IReadOnlyList<GazeMetricSample> samples, MetricProtocol protocol,
        IReadOnlyList<CalculatedInterval> focusIntervals)
    {
        var result = new List<CalculatedInterval>();
        string? current = null, candidate = null;
        DateTimeOffset currentStart = default, candidateStart = default, lastValid = default;
        foreach (var sample in samples.OrderBy(x => x.Timestamp).ThenBy(x => x.SequenceNumber))
        {
            if (current is not null && sample.Timestamp - lastValid > TimeSpan.FromMilliseconds(250)) {
                if (lastValid > currentStart) result.Add(new(currentStart, lastValid, (lastValid - currentStart).TotalMilliseconds, Quadrant: current));
                current = candidate = null;
            }
            var outOfApp = focusIntervals.Any(x => x.StartedAt <= sample.Timestamp && x.FinishedAt >= sample.Timestamp);
            if (outOfApp || !sample.IsValid || !sample.IsInsideMeasuredArea || sample.X is null || sample.Y is null
                || !double.IsFinite(sample.X.Value) || !double.IsFinite(sample.Y.Value)
                || sample.X is < 0 or > 1 || sample.Y is < 0 or > 1)
            {
                if (current is not null && lastValid > currentStart)
                    result.Add(new(currentStart, lastValid, (lastValid - currentStart).TotalMilliseconds, Quadrant: current));
                current = candidate = null; continue;
            }
            var next = Quadrant(sample.X.Value, sample.Y.Value, current, protocol.GazeBoundaryHysteresis);
            lastValid = sample.Timestamp;
            if (current is null) { current = next; currentStart = sample.Timestamp; continue; }
            if (next == current) { candidate = null; continue; }
            if (candidate != next) { candidate = next; candidateStart = sample.Timestamp; continue; }
            if ((sample.Timestamp - candidateStart).TotalMilliseconds < protocol.GazeMinimumStableDurationMs) continue;
            if (candidateStart > currentStart)
                result.Add(new(currentStart, candidateStart, (candidateStart - currentStart).TotalMilliseconds, Quadrant: current));
            current = candidate; currentStart = candidateStart; candidate = null;
        }
        if (current is not null && lastValid > currentStart)
            result.Add(new(currentStart, lastValid, (lastValid - currentStart).TotalMilliseconds, Quadrant: current));
        return result;
    }

    private static string Quadrant(double x, double y, string? current, double hysteresis)
    {
        var right = current is "Q2" or "Q4" ? x >= 0.5 - hysteresis : x > 0.5 + hysteresis;
        var bottom = current is "Q3" or "Q4" ? y >= 0.5 - hysteresis : y > 0.5 + hysteresis;
        return (right, bottom) switch { (false, false) => "Q1", (true, false) => "Q2", (false, true) => "Q3", _ => "Q4" };
    }
}
