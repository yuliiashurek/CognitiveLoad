using System.Text;
using CognitiveLoad.Application.Sessions;
using CognitiveLoad.Application.Models;
using CognitiveLoad.Domain.Common;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Infrastructure.Datasets;

namespace CognitiveLoad.ArchitectureTests.Experiments;

public class ExperimentalCollectionTests
{
	private static readonly DateTimeOffset Now = new(2026, 9, 16, 10, 0, 0, TimeSpan.Zero);

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Raw_nasa_tlx_is_arithmetic_mean_of_six_stored_scales».
	/// </summary>
	[Theory]
	[InlineData(0, 0, 0, 0, 0, 0, 0)]
	[InlineData(100, 100, 100, 100, 100, 100, 100)]
	[InlineData(20, 40, 60, 80, 40, 60, 50)]
	public void Raw_nasa_tlx_is_arithmetic_mean_of_six_stored_scales(int mental, int physical, int temporal,
		int performance, int effort, int frustration, double expected)
	{
		var result = PostTaskWorkloadAssessment.Create(Guid.NewGuid(), mental, physical, temporal, performance, effort,
			frustration, Now);
		Assert.Equal(expected, result.RawScore);
		Assert.Equal(mental, result.MentalDemand);
		Assert.Equal(physical, result.PhysicalDemand);
		Assert.Equal(temporal, result.TemporalDemand);
		Assert.Equal(performance, result.Performance);
		Assert.Equal(effort, result.Effort);
		Assert.Equal(frustration, result.Frustration);
		Assert.Equal(PostTaskWorkloadAssessment.RawNasaTlxVersion, result.AssessmentVersion);
	}

	/// <summary>
	/// Перевіряє сценарій «Raw_nasa_tlx_rejects_out_of_range_answers».
	/// </summary>
	[Theory]
	[InlineData(-1)]
	[InlineData(101)]
	public void Raw_nasa_tlx_rejects_out_of_range_answers(int value)
	{
		Assert.Throws<DomainRuleViolationException>(() => PostTaskWorkloadAssessment.Create(Guid.NewGuid(), value, 0, 0,
			0, 0, 0, Now));
	}

	/// <summary>
	/// Перевіряє сценарій «First_two_assignments_are_balanced_and_persist_in_session_plan».
	/// </summary>
	[Fact]
	public void First_two_assignments_are_balanced_and_persist_in_session_plan()
	{
		var experiment = Pilot();
		var definitions = experiment.Interfaces.OrderBy(GetDefaultPresentationOrder).ToArray();
		var link = experiment.IssueAccessLink(new byte[32], Now);
		var firstOrder = ConditionOrderPlanner.Assign(definitions, 1);
		var secondOrder = ConditionOrderPlanner.Assign(definitions, 2);
		Assert.Equal(new[] { definitions[0].Id, definitions[1].Id }, firstOrder);
		Assert.Equal(new[] { definitions[1].Id, definitions[0].Id }, secondOrder);
		var factory = new SessionFactory();
		var first = factory.Create(experiment, link, "P-00000001", firstOrder, Now.AddMinutes(1));
		var second = factory.Create(experiment, link, "P-00000002", secondOrder, Now.AddMinutes(2));
		Assert.Equal(firstOrder,
			first.InterfaceExecutions.OrderBy(GetPresentationOrder).Select(GetExperimentInterfaceId).ToArray());
		Assert.Equal(secondOrder,
			second.InterfaceExecutions.OrderBy(GetPresentationOrder).Select(GetExperimentInterfaceId).ToArray());
		var later = second.InterfaceExecutions.Single(SingleFirst_two_assignments_are_balanced_and_persist_in_session_plan);
		Assert.Throws<DomainRuleViolationException>(() => second.StartInterface(later.Id, Now.AddMinutes(3)));
	}

	/// <summary>
	/// Перевіряє сценарій «Shared_task_key_requires_same_instruction_and_business_result».
	/// </summary>
	[Fact]
	public void Shared_task_key_requires_same_instruction_and_business_result()
	{
		var experiment = Experiment.Create("Pilot", null, Now, isPilot: true, requiresPostTaskAssessment: true);
		var a = experiment.AddInterface("Interface 1", null, InterfaceDeliveryMode.Hosted, null,
			"metric-verification-v1", "1", 1, "A");
		var b = experiment.AddInterface("Interface 2", null, InterfaceDeliveryMode.Hosted, null,
			"request-processing-b-v1", "1", 2, "B");
		experiment.AddTask(a.Id, "A-104", "Same instruction", 1, TaskCompletionMode.ManualConfirmation,
			expectedResultJson: "{\"ok\":true}", taskKey: "request-a104");
		experiment.AddTask(b.Id, "A-104", "Different instruction", 1, TaskCompletionMode.ManualConfirmation,
			expectedResultJson: "{\"ok\":true}", taskKey: "request-a104");
		Assert.Throws<DomainRuleViolationException>(() => experiment.Publish(Now.AddMinutes(1)));
	}

	/// <summary>
	/// Перевіряє сценарій «Csv_uses_invariant_numbers_quotes_and_empty_nulls».
	/// </summary>
	[Fact]
	public void Csv_uses_invariant_numbers_quotes_and_empty_nulls()
	{
		var row = new ExperimentDatasetRow
		{
			InterfaceCondition = "A,\"pilot\"",
			TaskKey = "request-a104",
			TaskCompletionTime = 1234.5,
			InactivityRatio = 0.3,
			RawNasaTlxScore = 50
		};
		var bytes = ExperimentDatasetCsv.Write([row]);
		Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
		var csv = Encoding.UTF8.GetString(bytes);
		Assert.Contains("ParticipantId;AnonymousCode;SessionId", csv);
		Assert.Contains("\"A,\"\"pilot\"\"\"", csv);
		Assert.Contains("1234.5", csv);
		Assert.DoesNotContain("1234,5", csv);
		Assert.Contains("NasaPhysicalDemand", csv.Split('\n')[0]);
		var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries);
		var header = lines[0].TrimStart('\uFEFF').Split(';');
		var data = lines[1].Split(';');
		Assert.Equal("0.3", data[Array.IndexOf(header, nameof(ExperimentDatasetRow.InactivityRatio))]);
		Assert.Equal(2, lines.Length);
	}

	#endregion


	#region Приватні методи

	private static Experiment Pilot()
	{
		var experiment = Experiment.Create("Pilot", null, Now, true, true);
		var a = experiment.AddInterface("Interface 1", null, InterfaceDeliveryMode.Hosted, null,
			"metric-verification-v1", "1", 1, "A");
		var b = experiment.AddInterface("Interface 2", null, InterfaceDeliveryMode.Hosted, null,
			"request-processing-b-v1", "1", 2, "B");
		foreach (var item in new[]
		{
			a,
			b
		}

		)
		{
			experiment.AddTask(item.Id, "A-104", "Same instruction", 1, TaskCompletionMode.ManualConfirmation,
				expectedResultJson: "{\"ok\":true}", taskKey: "request-a104");
		}

		experiment.Publish(Now);
		return experiment;
	}

	private int GetDefaultPresentationOrder(ExperimentInterface x)
	{
		return x.DefaultPresentationOrder;
	}

	private int GetPresentationOrder(SessionInterfaceExecution x)
	{
		return x.PresentationOrder;
	}

	private Guid GetExperimentInterfaceId(SessionInterfaceExecution x)
	{
		return x.ExperimentInterfaceId;
	}

	private bool SingleFirst_two_assignments_are_balanced_and_persist_in_session_plan(SessionInterfaceExecution x)
	{
		return x.PresentationOrder == 2;
	}

	#endregion
}
