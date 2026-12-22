using CognitiveLoad.Application.Analytics;
using CognitiveLoad.Application.Models;

namespace CognitiveLoad.ArchitectureTests;

public class IntegralCohortPolicyTests
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Five_passages_are_required_for_each_interface_not_for_the_whole_experiment».
	/// </summary>
	[Fact]
	public void Five_passages_are_required_for_each_interface_not_for_the_whole_experiment()
	{
		var a = Guid.NewGuid();
		var b = Guid.NewGuid();
		var rows = Enumerable.Range(0, 5).Select(_ => Row(a)).Concat(Enumerable.Range(0, 4).Select(_ => Row(b)))
			.ToArray();
		IntegralCohortPolicy.Apply(rows);
		Assert.All(rows.Where(r => r.ExperimentInterfaceId == a),
			AllFive_passages_are_required_for_each_interface_not_for_the_whole_experiment);
		Assert.All(rows.Where(r => r.ExperimentInterfaceId == b),
			AllFive_passages_are_required_for_each_interface_not_for_the_whole_experiment2);
	}

	/// <summary>
	/// Перевіряє сценарій «Only_very_extreme_measurements_are_excluded_and_the_source_metrics_are_preserved».
	/// </summary>
	[Fact]
	public void Only_very_extreme_measurements_are_excluded_and_the_source_metrics_are_preserved()
	{
		var face = Guid.NewGuid();
		var rows = new[]
		{
			Row(face, 90000),
			Row(face, 100000),
			Row(face, 110000),
			Row(face, 120000),
			Row(face, 130000),
			Row(face, 10000000)
		};
		IntegralCohortPolicy.Apply(rows);
		Assert.All(rows.Take(5), AllOnly_very_extreme_measurements_are_excluded_and_the_source_metrics_are_preserved);
		Assert.Null(rows[^1].IntegralIndex);
		Assert.Equal("extreme-outlier", rows[^1].IntegralIndexStatus);
		Assert.Equal(10000000, rows[^1].TaskCompletionTime);
		Assert.Equal(50, rows[^1].RawNasaTlxScore);
	}

	/// <summary>
	/// Перевіряє сценарій «Removing_an_extreme_passage_can_leave_fewer_than_five_eligible_passages».
	/// </summary>
	[Fact]
	public void Removing_an_extreme_passage_can_leave_fewer_than_five_eligible_passages()
	{
		var face = Guid.NewGuid();
		var rows = new[]
		{
			Row(face),
			Row(face),
			Row(face),
			Row(face),
			Row(face, 10000000)
		};
		IntegralCohortPolicy.Apply(rows);
		Assert.All(rows, AllRemoving_an_extreme_passage_can_leave_fewer_than_five_eligible_passages);
		Assert.Equal("extreme-outlier", rows[^1].IntegralIndexStatus);
	}

	/// <summary>
	/// Перевіряє сценарій «Moderate_differences_and_unusual_tlx_are_not_removed».
	/// </summary>
	[Fact]
	public void Moderate_differences_and_unusual_tlx_are_not_removed()
	{
		var face = Guid.NewGuid();
		var rows = new[]
		{
			Row(face, 80000),
			Row(face, 90000),
			Row(face, 100000),
			Row(face, 150000),
			Row(face, 300000, tlx: 100)
		};
		IntegralCohortPolicy.Apply(rows);
		Assert.All(rows, AllOnly_very_extreme_measurements_are_excluded_and_the_source_metrics_are_preserved);
	}

	/// <summary>
	/// Перевіряє сценарій «References_and_multiple_tasks_of_one_session_cannot_inflate_the_passage_count».
	/// </summary>
	[Fact]
	public void References_and_multiple_tasks_of_one_session_cannot_inflate_the_passage_count()
	{
		var face = Guid.NewGuid();
		var session = Guid.NewGuid();
		var rows = Enumerable.Range(0, 8).Select(_ => Row(face, session: session)).Concat(Enumerable.Range(0, 5)
			.Select(_ => Row(face,
			reference: true))).ToArray();
		IntegralCohortPolicy.Apply(rows);
		Assert.All(rows.Where(IsIncluded), AllRemoving_an_extreme_passage_can_leave_fewer_than_five_eligible_passages);
	}

	#endregion


	#region Приватні методи

	private static ExperimentDatasetRow Row(Guid face, double time = 100000, bool reference = false,
		Guid? session = null, double tlx = 50)
	{
		return new()
		{
			ExperimentInterfaceId = face,
			ExperimentTaskId = face,
			SessionId = session ?? Guid.NewGuid(),
			SessionTaskExecutionId = Guid.NewGuid(),
			FinishedAt = DateTimeOffset.UtcNow,
			TaskCompletionTime = time,
			InteractionOverhead = .2,
			RelativeMousePathLength = .5,
			IntegralIndex = 50,
			IntegralIndexDifference = 5,
			IntegralIndexVersion = "model",
			IsVerification = reference,
			RawNasaTlxScore = tlx
		};
	}

	private void AllFive_passages_are_required_for_each_interface_not_for_the_whole_experiment(ExperimentDatasetRow r)
	{
		Assert.Equal(50, r.IntegralIndex);
	}

	private void AllFive_passages_are_required_for_each_interface_not_for_the_whole_experiment2(ExperimentDatasetRow r)
	{
		Assert.Null(r.IntegralIndex);
		Assert.Null(r.IntegralIndexDifference);
		Assert.Contains("4", r.IntegralIndexNote);
	}

	private void AllOnly_very_extreme_measurements_are_excluded_and_the_source_metrics_are_preserved(ExperimentDatasetRow r)
	{
		Assert.NotNull(r.IntegralIndex);
	}

	private void AllRemoving_an_extreme_passage_can_leave_fewer_than_five_eligible_passages(ExperimentDatasetRow r)
	{
		Assert.Null(r.IntegralIndex);
	}

	private bool IsIncluded(ExperimentDatasetRow r)
	{
		return !r.IsVerification;
	}

	#endregion
}
