using CognitiveLoad.Application.HostedInterfaces;
using CognitiveLoad.Application.Sessions;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.ParticipantWeb.Hosted;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;

namespace CognitiveLoad.ArchitectureTests.Hosted;

public class HostedRunnerAuthorizationTests
{
	private readonly HostedSessionTicketService _tickets = new(new EphemeralDataProtectionProvider());
	private sealed class FakeSessionApi(SessionPlanView plan) : IHostedSessionApiClient
	{

		#region Публічні методи

		/// <summary>
		/// Повертає план проходження інтерфейсів і завдань.
		/// </summary>
		public Task<SessionPlanView> GetPlanAsync(HostedSessionTicket ticket, CancellationToken cancellationToken)
		{
			return Task.FromResult(plan);
		}

		#endregion
	}


	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Valid_cookie_authorizes_only_matching_Hosted_execution_and_registered_template».
	/// </summary>
	[Fact]
	public async Task Valid_cookie_authorizes_only_matching_Hosted_execution_and_registered_template()
	{
		var executionId = Guid.NewGuid();
		var service = Service(Plan(Hosted(executionId)));
		var context = ContextWithTicket();
		var result = await service.AuthorizeAsync(context, executionId, default);
		Assert.True(result.IsSuccess);
		Assert.Equal(HostedTemplateRenderer.CognitiveLoadDemoV1, result.Template!.Renderer);
	}

	/// <summary>
	/// Перевіряє сценарій «Missing_cookie_wrong_execution_and_External_delivery_are_rejected».
	/// </summary>
	[Fact]
	public async Task Missing_cookie_wrong_execution_and_External_delivery_are_rejected()
	{
		var executionId = Guid.NewGuid();
		var hostedService = Service(Plan(Hosted(executionId)));
		var externalService = Service(Plan(External(executionId)));
		Assert.Equal(HostedRunnerFailure.Unauthorized, (await hostedService.AuthorizeAsync(new DefaultHttpContext(),
			executionId, default)).Failure);
		Assert.Equal(HostedRunnerFailure.NotFound, (await hostedService.AuthorizeAsync(ContextWithTicket(),
			Guid.NewGuid(), default)).Failure);
		Assert.Equal(HostedRunnerFailure.WrongDeliveryMode, (await externalService.AuthorizeAsync(ContextWithTicket(),
			executionId, default)).Failure);
	}

	/// <summary>
	/// Перевіряє сценарій «Completed_execution_and_unknown_template_are_rejected».
	/// </summary>
	[Fact]
	public async Task Completed_execution_and_unknown_template_are_rejected()
	{
		var executionId = Guid.NewGuid();
		var completed = Hosted(executionId)with
		{
			Status = InterfaceExecutionStatus.Completed
		};
		var unknown = Hosted(executionId)with
		{
			HostedTemplateKey = "unknown-template"
		};
		Assert.Equal(HostedRunnerFailure.ExecutionUnavailable, (await Service(Plan(completed))
			.AuthorizeAsync(ContextWithTicket(),
			executionId, default)).Failure);
		Assert.Equal(HostedRunnerFailure.UnsupportedTemplate, (await Service(Plan(unknown))
			.AuthorizeAsync(ContextWithTicket(),
			executionId, default)).Failure);
	}

	#endregion


	#region Приватні методи

	private HostedRunnerAuthorizationService Service(SessionPlanView plan)
	{
		return new(_tickets, new FakeSessionApi(plan), new HostedTemplateRegistry());
	}

	private DefaultHttpContext ContextWithTicket()
	{
		var context = new DefaultHttpContext();
		var result1 = Guid.NewGuid();
		var result2 = DateTimeOffset.UtcNow.AddHours(1);
		var ticket = new HostedSessionTicket(result1, "valid-session-token", result2);
		context.Request.Headers.Cookie = $"{HostedSessionTicketService.CookieName}={_tickets.Protect(ticket)}";
		return context;
	}

	private static SessionPlanView Plan(SessionInterfaceExecutionView execution)
	{
		return new(Guid.NewGuid(), "P-ABCDEFGH", GazeTrackingPolicy.Disabled, SessionStatus.InProgress,
			DateTimeOffset.UtcNow, null, null, [execution]);
	}

	private static SessionInterfaceExecutionView Hosted(Guid id)
	{
		return new(id, Guid.NewGuid(), "Hosted", InterfaceDeliveryMode.Hosted, null, $"/run/{id:D}",
			HostedTemplateRegistry.CognitiveLoadDemoV1Key, "v1", 1, InterfaceExecutionStatus.Pending, null, null, []);
	}

	private static SessionInterfaceExecutionView External(Guid id)
	{
		return new(id, Guid.NewGuid(), "External", InterfaceDeliveryMode.External, "https://example.test", null, null,
			"v1", 1, InterfaceExecutionStatus.Pending, null, null, []);
	}

	#endregion
}
