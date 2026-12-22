using CognitiveLoad.Application.Sessions;
using CognitiveLoad.Domain.Common;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;

namespace CognitiveLoad.ArchitectureTests.Domain;

public sealed class SessionInvariantTests
{
	private static readonly DateTimeOffset Now = new(2026, 8, 25, 12, 0, 0, TimeSpan.Zero);

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Factory_materializes_actual_interface_order_and_one_participant».
	/// </summary>
	[Fact]
	public void Factory_materializes_actual_interface_order_and_one_participant()
	{
		var(experiment, accessLink) = CreatePublishedExperimentWithTwoInterfaces();
		var reverseOrderSource = experiment.Interfaces.OrderByDescending(GetDefaultPresentationOrder);
		System.ArgumentNullException.ThrowIfNull(reverseOrderSource, "source");
		var reverseOrderItems = new List<Guid>();
		foreach (var item2 in reverseOrderSource)
		{
			var selectedItem = item2.Id;
			reverseOrderItems.Add(selectedItem);
		}

		var reverseOrder = reverseOrderItems.ToArray();
		var session = new SessionFactory().Create(experiment, accessLink, "p-ab12cd34", reverseOrder,
			Now.AddMinutes(3));
		Assert.Equal("P-AB12CD34", session.Participant.AnonymousCode);
		Assert.Equal(session.Participant.Id, session.ParticipantId);
		Assert.Equal(2, session.InterfaceExecutions.Count);
		Assert.Equal(reverseOrder,
			session.InterfaceExecutions.OrderBy(GetPresentationOrder).Select(GetExperimentInterfaceId));
	}

	/// <summary>
	/// Перевіряє сценарій «Anonymous_code_is_not_a_second_uuid».
	/// </summary>
	[Fact]
	public void Anonymous_code_is_not_a_second_uuid()
	{
		Assert.Throws<DomainRuleViolationException>(ThrowsAnonymous_code_is_not_a_second_uuid);
	}

	/// <summary>
	/// Перевіряє сценарій «Abandonment_does_not_mark_current_interface_as_failed».
	/// </summary>
	[Fact]
	public void Abandonment_does_not_mark_current_interface_as_failed()
	{
		var(experiment, accessLink) = CreatePublishedExperimentWithTwoInterfaces();
		var orderSource = experiment.Interfaces.OrderBy(GetDefaultPresentationOrder);
		System.ArgumentNullException.ThrowIfNull(orderSource, "source");
		var orderItems = new List<Guid>();
		foreach (var item3 in orderSource)
		{
			var selectedItem2 = item3.Id;
			orderItems.Add(selectedItem2);
		}

		var order = orderItems.ToArray();
		var session = new SessionFactory().Create(experiment, accessLink, "P-AB12CD34", order, Now.AddMinutes(3));
		var current = session.InterfaceExecutions.OrderBy(GetPresentationOrder).First();
		session.StartInterface(current.Id, Now.AddMinutes(4));
		session.Abandon(Now.AddMinutes(5));
		Assert.Equal(SessionStatus.Abandoned, session.Status);
		Assert.Equal(InterfaceExecutionStatus.InProgress, current.Status);
	}

	/// <summary>
	/// Перевіряє сценарій «Factory_rejects_incomplete_or_foreign_interface_order».
	/// </summary>
	[Fact]
	public void Factory_rejects_incomplete_or_foreign_interface_order()
	{
		var(experiment, accessLink) = CreatePublishedExperimentWithTwoInterfaces();
		Assert.Throws<DomainRuleViolationException>(() => new SessionFactory().Create(experiment, accessLink,
			"P-AB12CD34", [experiment.Interfaces.First().Id], Now.AddMinutes(3)));
	}

	/// <summary>
	/// Перевіряє сценарій «Verification_can_select_one_variant_but_rejects_empty_duplicate_and_foreign_selections».
	/// </summary>
	[Fact]
	public void Verification_can_select_one_variant_but_rejects_empty_duplicate_and_foreign_selections()
	{
		var(experiment, _) = CreatePublishedExperimentWithTwoInterfaces();
		var link = experiment.IssueAccessLink(Enumerable.Repeat((byte)1, 32).ToArray(), Now.AddMinutes(2),
			isVerification: true);
		var selected = experiment.Interfaces.Last().Id;
		var factory = new SessionFactory();
		var session = factory.Create(experiment, link, "P-AB12CD34", [selected], Now.AddMinutes(3));
		Assert.True(session.IsVerification);
		Assert.Equal(selected, Assert.Single(session.InterfaceExecutions).ExperimentInterfaceId);
		Assert.Throws<DomainRuleViolationException>(() => factory.Create(experiment, link, "P-AB12CD34", [],
			Now.AddMinutes(3)));
		Assert.Throws<DomainRuleViolationException>(() => factory.Create(experiment, link, "P-AB12CD34",
			[selected, selected], Now.AddMinutes(3)));
		Assert.Throws<DomainRuleViolationException>(() => factory.Create(experiment, link, "P-AB12CD34",
			[Guid.NewGuid()], Now.AddMinutes(3)));
	}

	#endregion


	#region Приватні методи

	private static (Experiment Experiment, ExperimentAccessLink AccessLink) CreatePublishedExperimentWithTwoInterfaces()
	{
		var experiment = Experiment.Create("Research", null, Now);
		for (var order = 1; order <= 2; order++)
		{
			var experimentInterface = experiment.AddInterface($"UI {order}", null, $"https://example.test/ui-{order}",
				"v1", order);
			experiment.AddTask(experimentInterface.Id, $"Task {order}", "Complete the task.", 1,
				TaskCompletionMode.ManualConfirmation);
		}

		experiment.Publish(Now.AddMinutes(1));
		var accessLink = experiment.IssueAccessLink(new byte[32], Now.AddMinutes(2));
		return (experiment, accessLink);
	}

	private int GetDefaultPresentationOrder(ExperimentInterface item)
	{
		return item.DefaultPresentationOrder;
	}

	private int GetPresentationOrder(SessionInterfaceExecution item)
	{
		return item.PresentationOrder;
	}

	private Guid GetExperimentInterfaceId(SessionInterfaceExecution item)
	{
		return item.ExperimentInterfaceId;
	}

	private object? ThrowsAnonymous_code_is_not_a_second_uuid()
	{
		return Session.Start(Guid.NewGuid(), Guid.NewGuid().ToString(), Now);
	}

	#endregion
}
