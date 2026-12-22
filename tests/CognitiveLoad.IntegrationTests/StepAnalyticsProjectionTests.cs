using CognitiveLoad.Application.Analytics;
using CognitiveLoad.Application.Models;
using System.Text.Json;

namespace CognitiveLoad.IntegrationTests;

public sealed class StepAnalyticsProjectionTests
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «ReadsRecordedStepsInOrderWithoutInventingMissingDurations».
	/// </summary>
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

	/// <summary>
	/// Перевіряє сценарій «LegacyOrInvalidInputsHaveNoStepMeasurements».
	/// </summary>
	[Theory]
	[InlineData(null)]
	[InlineData("{}")]
	[InlineData("not JSON")]
	[InlineData("{\"StepReferences\":null}")]
	public void LegacyOrInvalidInputsHaveNoStepMeasurements(string? json)
	{
		Assert.Empty(StepAnalyticsProjection.Read(json));
	}

	/// <summary>
	/// Перевіряє сценарій «InvalidDurationsAndActionCountsDoNotBecomePlottableZeros».
	/// </summary>
	[Fact]
	public void InvalidDurationsAndActionCountsDoNotBecomePlottableZeros()
	{
		var result1 = Guid.NewGuid();
		var step = new ExperimentStepMetric(result1, 1, "Відкрити", -1, -1, null, null, -2, "matched");
		var result = Assert.Single(StepAnalyticsProjection.Read(JsonSerializer.Serialize(new { StepReferences = new[] { step } })));
		Assert.Null(result.DurationMs);
		Assert.Null(result.ActualActions);
		Assert.Null(result.ReferenceActiveTimeMs);
	}

	#endregion
}
