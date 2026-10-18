using CognitiveLoad.Application.Sessions;
using CognitiveLoad.Contracts;
using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.ArchitectureTests.Experiments;

public class ComparisonTests
{
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    public void Each_variant_occupies_each_position_once_per_cycle(int count)
    {
        var experiment = Experiment.Create("Comparison", null, DateTimeOffset.UtcNow);
        var variants = Enumerable.Range(1, count).Select(i => experiment.AddInterface($"Variant {i}", null,
            InterfaceDeliveryMode.External, $"https://example.org/{i}", null, "v1", i, $"V{i}")).ToArray();
        var orders = Enumerable.Range(1, count).Select(i => ConditionOrderPlanner.Assign(variants, i)).ToArray();
        foreach (var order in orders) Assert.Equal(count, order.Distinct().Count());
        for (var position = 0; position < count; position++)
            Assert.Equal(count, orders.Select(o => o[position]).Distinct().Count());
        Assert.Equal(orders[0], ConditionOrderPlanner.Assign(variants, count + 1));
    }

    [Fact]
    public void Comparison_excludes_references_failures_and_incomplete_sets_but_keeps_zero_and_unsuccessful_results()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid(); var complete = Guid.NewGuid(); var incomplete = Guid.NewGuid();
        var rows = new[] {
            Row(complete, a, 0), Row(complete, b, 10), Row(incomplete, a, 100),
            new ExperimentDatasetRow { SessionId = incomplete, ExperimentInterfaceId = b, IsVerification = true, FinishedAt = DateTimeOffset.UtcNow, TaskSuccess = true },
            new ExperimentDatasetRow { SessionId = incomplete, ExperimentInterfaceId = b, TechnicalFailure = true, FinishedAt = DateTimeOffset.UtcNow, TaskSuccess = true }
        };
        var paired = ExperimentComparison.CompleteSets(rows, new[] { a, b });
        Assert.Equal(2, paired.Count);
        Assert.Equal((5d, 2), ExperimentComparison.Mean(paired, r => r.TaskCompletionTime));
        Assert.Null(ExperimentComparison.Mean(paired, r => r.InactivityRatio).Mean);
        Assert.Equal(0, ExperimentComparison.Mean(paired, r => r.InactivityRatio).Count);
    }

    private static ExperimentDatasetRow Row(Guid session, Guid variant, double time) => new()
    { SessionId = session, ExperimentInterfaceId = variant, FinishedAt = DateTimeOffset.UtcNow, TaskSuccess = false, TaskCompletionTime = time };
}
