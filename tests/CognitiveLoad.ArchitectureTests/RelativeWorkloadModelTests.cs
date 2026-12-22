using CognitiveLoad.Application.Analytics;
using CognitiveLoad.Application.Models;

namespace CognitiveLoad.ArchitectureTests;

public class RelativeWorkloadModelTests
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Features_use_relative_time_and_do_not_use_absolute_duration_or_tlx».
	/// </summary>
	[Fact]
	public void Features_use_relative_time_and_do_not_use_absolute_duration_or_tlx()
	{
		Assert.True(RelativeWorkloadModel.Features(Row(1000), 7, out var first));
		Assert.True(RelativeWorkloadModel.Features(Row(1000000), 7, out var second));
		Assert.Equal(first, second);
		Assert.Equal(Math.Log(2), first[0]);
		Assert.False(RelativeWorkloadModel.Features(Row(1000), 8, out _));
	}

	/// <summary>
	/// Перевіряє сценарій «Gaze_features_require_a_real_positive_observed_dwell».
	/// </summary>
	[Theory]
	[InlineData(true, 100, 30, true)]
	[InlineData(true, 0, 30, false)]
	[InlineData(true, -1, 30, false)]
	[InlineData(true, double.NaN, 30, false)]
	[InlineData(true, double.PositiveInfinity, 30, false)]
	[InlineData(true, 100, 0, false)]
	[InlineData(false, 100, 30, false)]
	public void Gaze_features_require_a_real_positive_observed_dwell(bool eligible, double dwell, int samples,
		bool expected)
	{
		var row = Row(1000, eligible, dwell, samples);
		Assert.Equal(expected, RelativeWorkloadModel.HasUsableGaze(row));
		Assert.Equal(expected, RelativeWorkloadModel.Features(row, 8, out var features));
		Assert.True(RelativeWorkloadModel.Features(row, 7, out _));
		if (expected)
		{
			Assert.Equal(Math.Log(1 + dwell), features[7]);
		}
	}

	/// <summary>
	/// Перевіряє сценарій «Revisit_features_use_partial_observations_but_never_placeholder_zero».
	/// </summary>
	[Theory]
	[InlineData(1, 0, false, .1, true)]
	[InlineData(8, .375, false, .2, true)]
	[InlineData(8, .375, true, .95, true)]
	[InlineData(0, 0, true, .95, false)]
	[InlineData(0, .2, false, .2, false)]
	[InlineData(8, double.NaN, true, .95, false)]
	public void Revisit_features_use_partial_observations_but_never_placeholder_zero(int visits, double rate,
		bool highQuality, double coverage, bool expected)
	{
		var row = new ExperimentDatasetRow
		{
			RelativeTaskCompletionTime = 2,
			WeightedErrorRate = .1,
			InteractionOverhead = .2,
			InactivityRatio = .2,
			RelativeMousePathLength = .3,
			RevisitRate = rate,
			TotalStateVisits = visits,
			TaskSuccess = true,
			RevisitEligibleForAnalysis = highQuality,
			ScreenObservationCoverage = coverage,
			GazeEligibleForAnalysis = true,
			QuadrantGazeDwellDuration = 500,
			ValidGazeSampleCount = 100
		};
		Assert.Equal(expected, RelativeWorkloadModel.HasUsableRevisit(row));
		Assert.Equal(expected, RelativeWorkloadModel.Features(row, 7, out var seven));
		Assert.Equal(expected, RelativeWorkloadModel.Features(row, 8, out _));
		if (expected)
		{
			Assert.Equal(rate, seven[5]);
		}
	}

	/// <summary>
	/// Перевіряє сценарій «Passage_validation_learns_a_signal_and_constant_features_stay_zero».
	/// </summary>
	[Fact]
	public void Passage_validation_learns_a_signal_and_constant_features_stay_zero()
	{
		var rows = Enumerable.Range(0, 10).SelectMany(SelectValue).ToArray();
		var result = RelativeWorkloadModel.Bootstrap(rows);
		Assert.True(RelativeWorkloadModel.Improves(result.Error, result.Baseline));
		Assert.All(result.Model.Coefficients.Skip(1),
			AllPassage_validation_learns_a_signal_and_constant_features_stay_zero);
		Assert.Equal(0, result.Model.Means[0], 10);
	}

	/// <summary>
	/// Перевіряє сценарій «Five_passages_from_one_person_are_enough_for_passage_validation».
	/// </summary>
	[Fact]
	public void Five_passages_from_one_person_are_enough_for_passage_validation()
	{
		var person = Guid.NewGuid();
		var rowsSource = Enumerable.Range(0, 5);
		System.ArgumentNullException.ThrowIfNull(rowsSource, "source");
		var rowsItems = new List<TrainingPoint>();
		foreach (var item in rowsSource)
		{
			var result1 = Guid.NewGuid();
			var selectedItem = new TrainingPoint(result1, person, [item, 0, 0, 0, 0, 0, 0], 20 + 10 * item);
			rowsItems.Add(selectedItem);
		}

		var rows = rowsItems.ToArray();
		var result = RelativeWorkloadModel.Bootstrap(rows);
		Assert.Equal(5, result.Error.Count);
		Assert.True(double.IsFinite(result.Error.Mae));
		Assert.True(RelativeWorkloadModel.Improves(result.Error, result.Baseline));
		Assert.Throws<ArgumentException>(() => RelativeWorkloadModel.Bootstrap(rows.Take(4).ToArray()));
	}

	/// <summary>
	/// Перевіряє сценарій «New_coefficients_require_strict_mae_improvement_without_worse_rmse».
	/// </summary>
	[Fact]
	public void New_coefficients_require_strict_mae_improvement_without_worse_rmse()
	{
		Assert.False(RelativeWorkloadModel.Improves(new(10, 12, 14), new(10, 12, 14)));
		Assert.False(RelativeWorkloadModel.Improves(new(10, 11, 15), new(10, 12, 14)));
		Assert.True(RelativeWorkloadModel.Improves(new(10, 11, 13), new(10, 12, 14)));
	}

	#endregion


	#region Приватні методи

	private static ExperimentDatasetRow Row(double milliseconds, bool eligible = false, double? dwell = null,
		int samples = 0)
	{
		return new()
		{
			TaskCompletionTime = milliseconds,
			ReferenceActiveTimeMs = milliseconds / 2,
			RelativeTaskCompletionTime = 2,
			WeightedErrorRate = .1,
			InteractionOverhead = .2,
			InactivityRatio = .2,
			RelativeMousePathLength = .3,
			RevisitRate = .1,
			TotalStateVisits = 3,
			TaskSuccess = true,
			GazeEligibleForAnalysis = eligible,
			QuadrantGazeDwellDuration = dwell,
			ValidGazeSampleCount = samples
		};
	}

	private IEnumerable<TrainingPoint> SelectValue(int i)
	{
		return Enumerable.Range(0, 2).Select(j => new TrainingPoint(Guid.NewGuid(), new Guid(i + 1, 0, 0, new byte[8]),
			[(i - 4.5) / 5, 0, 0, 0, 0, 0, 0], 50 + 20 * (i - 4.5) / 5));
	}

	private void AllPassage_validation_learns_a_signal_and_constant_features_stay_zero(double x)
	{
		Assert.Equal(0, x, 10);
	}

	#endregion
}
