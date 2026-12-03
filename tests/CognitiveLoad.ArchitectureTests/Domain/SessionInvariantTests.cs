using CognitiveLoad.Application.Sessions;
using CognitiveLoad.Domain.Common;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;

namespace CognitiveLoad.ArchitectureTests.Domain;

public sealed class SessionInvariantTests
{
	private static readonly DateTimeOffset Now = new(2026, 8, 25, 12, 0, 0, TimeSpan.Zero);

	[Fact]
	public void Factory_materializes_actual_interface_order_and_one_participant()
	{
		var (experiment, accessLink) = CreatePublishedExperimentWithTwoInterfaces();
		var reverseOrder = experiment.Interfaces
			.OrderByDescending(item => item.DefaultPresentationOrder)
			.Select(item => item.Id)
			.ToArray();

		var session = new SessionFactory().Create(experiment, accessLink, "p-ab12cd34", reverseOrder, Now.AddMinutes(3));

		Assert.Equal("P-AB12CD34", session.Participant.AnonymousCode);
		Assert.Equal(session.Participant.Id, session.ParticipantId);
		Assert.Equal(2, session.InterfaceExecutions.Count);
		Assert.Equal(reverseOrder, session.InterfaceExecutions
				.OrderBy(item => item.PresentationOrder)
				.Select(item => item.ExperimentInterfaceId));
	}

	[Fact]
	public void Anonymous_code_is_not_a_second_uuid()
	{
		Assert.Throws<DomainRuleViolationException>(() =>
			Session.Start(Guid.NewGuid(), Guid.NewGuid().ToString(), Now));
	}

	[Fact]
	public void Abandonment_does_not_mark_current_interface_as_failed()
	{
		var (experiment, accessLink) = CreatePublishedExperimentWithTwoInterfaces();
		var order = experiment.Interfaces
			.OrderBy(item => item.DefaultPresentationOrder)
			.Select(item => item.Id)
			.ToArray();
		var session = new SessionFactory().Create(experiment, accessLink, "P-AB12CD34", order, Now.AddMinutes(3));
		var current = session.InterfaceExecutions.OrderBy(item => item.PresentationOrder).First();

		session.StartInterface(current.Id, Now.AddMinutes(4));
		session.Abandon(Now.AddMinutes(5));

		Assert.Equal(SessionStatus.Abandoned, session.Status);
		Assert.Equal(InterfaceExecutionStatus.InProgress, current.Status);
	}

	[Fact]
	public void Factory_rejects_incomplete_or_foreign_interface_order()
	{
		var (experiment, accessLink) = CreatePublishedExperimentWithTwoInterfaces();

		Assert.Throws<DomainRuleViolationException>(() =>
			new SessionFactory().Create(experiment, accessLink, "P-AB12CD34", [experiment.Interfaces.First().Id],
				Now.AddMinutes(3)));
	}

	[Fact]
	public void Verification_can_select_one_variant_but_rejects_empty_duplicate_and_foreign_selections()
	{
		var (experiment, _) = CreatePublishedExperimentWithTwoInterfaces();
		var link = experiment.IssueAccessLink(Enumerable.Repeat((byte)1, 32).ToArray(), Now.AddMinutes(2), isVerification: true);
		var selected = experiment.Interfaces.Last().Id;
		var factory = new SessionFactory();
		var session = factory.Create(experiment, link, "P-AB12CD34", [selected], Now.AddMinutes(3));
		Assert.True(session.IsVerification);
		Assert.Equal(selected, Assert.Single(session.InterfaceExecutions).ExperimentInterfaceId);
		Assert.Throws<DomainRuleViolationException>(() => factory.Create(experiment, link, "P-AB12CD34", [], Now.AddMinutes(3)));
		Assert.Throws<DomainRuleViolationException>(() => factory.Create(experiment, link, "P-AB12CD34", [selected, selected], Now.AddMinutes(3)));
		Assert.Throws<DomainRuleViolationException>(() => factory.Create(experiment, link, "P-AB12CD34", [Guid.NewGuid()], Now.AddMinutes(3)));
	}

	private static (Experiment Experiment, ExperimentAccessLink AccessLink)
		CreatePublishedExperimentWithTwoInterfaces()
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
}
