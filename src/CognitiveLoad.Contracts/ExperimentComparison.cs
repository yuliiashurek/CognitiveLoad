namespace CognitiveLoad.Contracts;

public static class ExperimentComparison
{
    // Keep missing measurements missing, and compare complete sets within the same session.
    public static IReadOnlyList<ExperimentDatasetRow> Eligible(IEnumerable<ExperimentDatasetRow> rows) =>
        rows.Where(r => !r.IsVerification && !r.TechnicalFailure && r.FinishedAt.HasValue && r.TaskSuccess.HasValue).ToArray();

    public static IReadOnlyList<ExperimentDatasetRow> CompleteSets(IEnumerable<ExperimentDatasetRow> rows, IReadOnlyCollection<Guid> interfaces)
    {
        var eligible = Eligible(rows);
        var sessions = eligible.GroupBy(r => r.SessionId)
            .Where(g => interfaces.All(id => g.Any(r => r.ExperimentInterfaceId == id)))
            .Select(g => g.Key).ToHashSet();
        return eligible.Where(r => sessions.Contains(r.SessionId)).ToArray();
    }

    public static (double? Mean, int Count) Mean(IEnumerable<ExperimentDatasetRow> rows, Func<ExperimentDatasetRow, double?> select)
    {
        var values = rows.Select(select).Where(v => v.HasValue && double.IsFinite(v.Value)).Select(v => v!.Value).ToArray();
        return (values.Length == 0 ? null : values.Average(), values.Length);
    }
}
