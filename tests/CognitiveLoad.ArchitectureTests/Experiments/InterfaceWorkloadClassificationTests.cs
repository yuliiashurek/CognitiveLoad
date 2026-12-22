using CognitiveLoad.Contracts;

namespace CognitiveLoad.ArchitectureTests.Experiments;

public sealed class InterfaceWorkloadClassificationTests
{
	private static readonly Guid A = Guid.NewGuid();
	private static readonly Guid B = Guid.NewGuid();

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Fixed_scale_classifies_any_valid_score».
	/// </summary>
	[Theory]
	[InlineData(0, "lower")]
	[InlineData(39.999, "lower")]
	[InlineData(40, "typical")]
	[InlineData(50, "typical")]
	[InlineData(60, "typical")]
	[InlineData(60.001, "higher")]
	[InlineData(100, "higher")]
	public void Fixed_scale_classifies_any_valid_score(double score, string category)
	{
		Assert.Equal(category, InterfaceWorkloadClassification.Category(score));
	}

	/// <summary>
	/// Перевіряє сценарій «Invalid_or_missing_scores_have_no_category».
	/// </summary>
	[Fact]
	public void Invalid_or_missing_scores_have_no_category()
	{
		foreach (var score in new double? []
		{
			null,
			double.NaN,
			double.PositiveInfinity,
			-1,
			101
		}

		)
		{
			Assert.Equal("missing", InterfaceWorkloadClassification.Category(score));
		}
	}

	/// <summary>
	/// Перевіряє сценарій «One_score_is_enough_and_other_interfaces_do_not_change_its_classification».
	/// </summary>
	[Fact]
	public void One_score_is_enough_and_other_interfaces_do_not_change_its_classification()
	{
		var before = InterfaceWorkloadClassification.Calculate([Row(A, 65)], [A, B]);
		var after = InterfaceWorkloadClassification.Calculate([Row(A, 65), Row(B, 90), Row(B, 100)], [A, B]);
		Assert.Equal("higher", before.Interfaces[0].Category);
		Assert.Equal(before.Interfaces[0], after.Interfaces[0]);
	}

	/// <summary>
	/// Перевіряє сценарій «Interface_category_uses_its_mean_including_unsuccessful_executions».
	/// </summary>
	[Fact]
	public void Interface_category_uses_its_mean_including_unsuccessful_executions()
	{
		var result = InterfaceWorkloadClassification.Calculate([Row(A, 20), new() { ExperimentInterfaceId = A,
			IntegralIndex = 80, TaskResult = "Failure", TaskSuccess = false }],
			[A, B]);
		Assert.Equal(50d, result.Interfaces[0].Mean);
		Assert.Equal(2, result.Interfaces[0].Count);
		Assert.Equal("typical", result.Interfaces[0].Category);
		Assert.Equal("missing", result.Interfaces[1].Category);
	}

	/// <summary>
	/// Перевіряє сценарій «Empty_experiment_has_no_fabricated_mean_but_scale_remains_available».
	/// </summary>
	[Fact]
	public void Empty_experiment_has_no_fabricated_mean_but_scale_remains_available()
	{
		var result = InterfaceWorkloadClassification.Calculate([], [A]);
		Assert.Null(result.Interfaces[0].Mean);
		Assert.Equal(0, result.SampleCount);
		Assert.Equal("missing", result.Interfaces[0].Category);
		Assert.Equal(40d, InterfaceWorkloadClassification.ModerateMinimum);
		Assert.Equal(60d, InterfaceWorkloadClassification.ModerateMaximum);
	}

	/// <summary>
	/// Перевіряє сценарій «References_invalid_values_and_unrelated_interfaces_are_excluded».
	/// </summary>
	[Fact]
	public void References_invalid_values_and_unrelated_interfaces_are_excluded()
	{
		var result = InterfaceWorkloadClassification.Calculate([Row(A, 0), Row(A, 100), Row(A, null), Row(A,
			double.NaN), Row(A,
			101), Row(B,
			90), new() { ExperimentInterfaceId = A, IntegralIndex = 100, IsVerification = true }], [A]);
		Assert.Equal(2, result.SampleCount);
		Assert.Equal(50d, result.Interfaces[0].Mean);
	}

	#endregion


	#region Приватні методи

	private static ExperimentDatasetRow Row(Guid id, double? score)
	{
		return new()
		{
			ExperimentInterfaceId = id,
			IntegralIndex = score,
			TaskResult = "Success",
			TaskSuccess = true,
			FinishedAt = DateTimeOffset.UtcNow
		};
	}

	#endregion
}
