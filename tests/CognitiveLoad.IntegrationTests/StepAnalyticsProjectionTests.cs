using CognitiveLoad.Application.Analytics;
using CognitiveLoad.Application.Models;
using System.Text.Json;

namespace CognitiveLoad.IntegrationTests;

public sealed class StepAnalyticsProjectionTests
{
	[Fact]
	public void ReadsRecordedStepsInOrderWithoutInventingMissingDurations()
	{
		var steps = new[]
		{
			new ExperimentStepMetric(Guid.NewGuid(), 2, "Зберегти", null, null, null, null, null, "incomplete"),
			new ExperimentStepMetric(Guid.NewGuid(), 1, "Відкрити", 12000, 3, .5, .2, 8000, "matched")
		};
		var result = StepAnalyticsProjection.Read(JsonSerializer.Serialize(new { StepReferences = steps }));
		Assert.Equal(2, result.Count);
		Assert.Equal(12000, result[0].DurationMs);
		Assert.Null(result[1].DurationMs);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("{}")]
	[InlineData("not JSON")]
	[InlineData("{\"StepReferences\":null}")]
	public void LegacyOrInvalidInputsHaveNoStepMeasurements(string? json) =>
		Assert.Empty(StepAnalyticsProjection.Read(json));

	[Fact]
	public void InvalidDurationsAndActionCountsDoNotBecomePlottableZeros()
	{
		var step = new ExperimentStepMetric(Guid.NewGuid(), 1, "Відкрити", -1, -1, null, null, -2, "matched");
		var result = Assert.Single(StepAnalyticsProjection.Read(JsonSerializer.Serialize(new { StepReferences = new[] { step } })));
		Assert.Null(result.DurationMs);
		Assert.Null(result.ActualActions);
		Assert.Null(result.ReferenceActiveTimeMs);
	}
}
