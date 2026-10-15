using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.Application.Sessions;

public static class ConditionOrderPlanner
{
    public static IReadOnlyList<Guid> Assign(IReadOnlyList<ExperimentInterface> interfaces, long ordinal)
    {
        if (ordinal <= 0) throw new ArgumentOutOfRangeException(nameof(ordinal));
        var ordered = interfaces.OrderBy(item => item.DefaultPresentationOrder)
            .Select(item => item.Id).ToArray();
        if (ordered.Length < 2 || interfaces.Any(item => item.ConditionCode is null)) return ordered;
        var offset = (int)((ordinal - 1) % ordered.Length);
        return ordered.Skip(offset).Concat(ordered.Take(offset)).ToArray();
    }
}
