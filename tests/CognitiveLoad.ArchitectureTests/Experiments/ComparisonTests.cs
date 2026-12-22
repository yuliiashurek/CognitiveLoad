using CognitiveLoad.Application.Sessions;
using CognitiveLoad.Contracts;
using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.ArchitectureTests.Experiments;

public class ComparisonTests
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Each_variant_occupies_each_position_once_per_cycle».
	/// </summary>
	[Theory]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(5)]
	public void Each_variant_occupies_each_position_once_per_cycle(int count)
	{
		var experiment = Experiment.Create("Comparison", null, DateTimeOffset.UtcNow);
		var variantsSource = Enumerable.Range(1, count);
		System.ArgumentNullException.ThrowIfNull(variantsSource, "source");
		var variantsItems = new List<ExperimentInterface>();
		foreach (var item in variantsSource)
		{
			var selectedItem = experiment.AddInterface($"Variant {item}", null, InterfaceDeliveryMode.External,
				$"https://example.org/{item}", null, "v1", item, $"V{item}");
			variantsItems.Add(selectedItem);
		}

		var variants = variantsItems.ToArray();
		var ordersSource = Enumerable.Range(1, count);
		System.ArgumentNullException.ThrowIfNull(ordersSource, "source");
		var ordersItems = new List<IReadOnlyList<Guid>>();
		foreach (var item2 in ordersSource)
		{
			var selectedItem2 = ConditionOrderPlanner.Assign(variants, item2);
			ordersItems.Add(selectedItem2);
		}

		var orders = ordersItems.ToArray();
		foreach (var order in orders)
		{
			Assert.Equal(count, order.Distinct().Count());
		}

		for (var position = 0; position < count; position++)
		{
			Assert.Equal(count, orders.Select(o => o[position]).Distinct().Count());
		}

		Assert.Equal(orders[0], ConditionOrderPlanner.Assign(variants, count + 1));
	}

	/// <summary>
	/// Перевіряє сценарій «Comparison_excludes_references_failures_and_incomplete_sets_but_keeps_zero_and_unsuccessful_results».
	/// </summary>
	[Fact]
	public void Comparison_excludes_references_failures_and_incomplete_sets_but_keeps_zero_and_unsuccessful_results()
	{
		var a = Guid.NewGuid();
		var b = Guid.NewGuid();
		var complete = Guid.NewGuid();
		var incomplete = Guid.NewGuid();
		var rows = new[]
		{
			Row(complete, a, 0),
			Row(complete, b, 10),
			Row(incomplete, a, 100),
			new ExperimentDatasetRow
			{
				SessionId = incomplete,
				ExperimentInterfaceId = b,
				IsVerification = true,
				FinishedAt = DateTimeOffset.UtcNow,
				TaskSuccess = true
			},
			new ExperimentDatasetRow
			{
				SessionId = incomplete,
				ExperimentInterfaceId = b,
				TechnicalFailure = true,
				FinishedAt = DateTimeOffset.UtcNow,
				TaskSuccess = true
			}
		};
		var paired = ExperimentComparison.CompleteSets(rows, new[] { a, b });
		Assert.Equal(2, paired.Count);
		Assert.Equal((5d, 2), ExperimentComparison.Mean(paired, GetTaskCompletionTime));
		Assert.Null(ExperimentComparison.Mean(paired, GetInactivityRatio).Mean);
		Assert.Equal(0, ExperimentComparison.Mean(paired, GetInactivityRatio).Count);
	}

	#endregion


	#region Приватні методи

	private static ExperimentDatasetRow Row(Guid session, Guid variant, double time)
	{
		return new()
		{
			SessionId = session,
			ExperimentInterfaceId = variant,
			FinishedAt = DateTimeOffset.UtcNow,
			TaskSuccess = false,
			TaskCompletionTime = time
		};
	}

	private double? GetTaskCompletionTime(ExperimentDatasetRow r)
	{
		return r.TaskCompletionTime;
	}

	private double? GetInactivityRatio(ExperimentDatasetRow r)
	{
		return r.InactivityRatio;
	}

	#endregion
}
