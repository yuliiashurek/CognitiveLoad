using System.ComponentModel.DataAnnotations;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CognitiveLoad.Application.Sessions;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.ParticipantWeb.Hosted;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CognitiveLoad.ParticipantWeb.Pages;

public sealed class AssessmentModel(HostedSessionTicketService tickets, IHostedSessionApiClient sessions,
	IHttpClientFactory clients) : PageModel
{
	[BindProperty(SupportsGet = true)]
	public Guid TaskExecutionId { get; set; }

	[BindProperty]
	public AnswersInput Answers { get; set; } = new();
	public string? Error { get; private set; }
	public string TaskTitle { get; private set; } = "Завдання";

	public sealed class AnswersInput
	{
		[Required, Range(0, 100)]
		public int? MentalDemand { get; set; }

		[Required, Range(0, 100)]
		public int? PhysicalDemand { get; set; }

		[Required, Range(0, 100)]
		public int? TemporalDemand { get; set; }

		[Required, Range(0, 100)]
		public int? Performance { get; set; }

		[Required, Range(0, 100)]
		public int? Effort { get; set; }

		[Required, Range(0, 100)]
		public int? Frustration { get; set; }
	}


	#region Публічні методи

	/// <summary>
	/// Готує дані для відображення сторінки.
	/// </summary>
	public async Task<IActionResult> OnGetAsync(CancellationToken ct)
	{
		var context = await LoadAsync(ct);
		if (context is null)
		{
			return Unauthorized();
		}

		return Page();
	}

	/// <summary>
	/// Обробляє надсилання форми сторінки.
	/// </summary>
	public async Task<IActionResult> OnPostAsync(CancellationToken ct)
	{
		var context = await LoadAsync(ct);
		if (context is null)
		{
			return Unauthorized();
		}

		if (!ModelState.IsValid)
		{
			return Page();
		}

		try
		{
			using var assessment = await SendAsync(context.Value.Ticket,
				$"api/public/sessions/{context.Value.Ticket.SessionId:D}/tasks/{TaskExecutionId:D}/raw-nasa-tlx",
				JsonContent.Create(Answers), ct);
			if (!assessment.IsSuccessStatusCode)
			{
				throw new InvalidOperationException("Не вдалося зберегти відповіді. Перевірте всі шість шкал і повторіть.");
			}

			if (context.Value.Execution.Status == InterfaceExecutionStatus.InProgress)
			{
				using var completed = await SendAsync(context.Value.Ticket,
					$"api/public/sessions/{context.Value.Ticket.SessionId:D}/interfaces/{context.Value.Execution.ExecutionId:D}/complete",
					JsonContent.Create(new { }), ct);
				if (!completed.IsSuccessStatusCode)
				{
					throw new InvalidOperationException("Анкету збережено, але не вдалося завершити цю частину експерименту. Натисніть ще раз.");
				}
			}

			var plan = await sessions.GetPlanAsync(context.Value.Ticket, ct);
			if (plan.Status == SessionStatus.InProgress && plan.Interfaces.All(AllOnPost))
			{
				using var completedSession = await SendAsync(context.Value.Ticket,
					$"api/public/sessions/{context.Value.Ticket.SessionId:D}/complete", JsonContent.Create(new { }),
						ct);
				if (!completedSession.IsSuccessStatusCode)
				{
					throw new InvalidOperationException("Анкету збережено, але Session ще не завершено. Повторіть дію.");
				}
			}

			return Redirect(plan.Interfaces.All(AllOnPost) ? "/" : "/join");
		}
		catch (Exception exception)
		{
			Error = exception.Message;
			return Page();
		}
	}

	#endregion


	#region Приватні методи

	private async Task<(HostedSessionTicket Ticket,
		SessionInterfaceExecutionView Execution)?> LoadAsync(CancellationToken ct)
	{
		if (TaskExecutionId == Guid.Empty)
		{
			return null;
		}

		var ticket = tickets.Unprotect(Request.Cookies[HostedSessionTicketService.CookieName]);
		if (ticket is null)
		{
			return null;
		}

		var plan = await sessions.GetPlanAsync(ticket, ct);
		if (!plan.RequiresPostTaskAssessment)
		{
			return null;
		}

		var execution = plan.Interfaces.SingleOrDefault(SingleOrDefaultLoad);
		if (execution is null)
		{
			return null;
		}

		TaskTitle = execution.Tasks.Single(SingleLoad).Title;
		return (ticket, execution);
	}

	private Task<HttpResponseMessage> SendAsync(HostedSessionTicket ticket, string path, HttpContent content,
		CancellationToken ct)
	{
		var request = new HttpRequestMessage(HttpMethod.Post, path)
		{
			Content = content
		};
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ticket.Token);
		return clients.CreateClient("CognitiveLoadApi").SendAsync(request, ct);
	}

	private bool AllOnPost(SessionInterfaceExecutionView item)
	{
		return item.Status is not (InterfaceExecutionStatus.Pending or InterfaceExecutionStatus.InProgress);
	}

	private bool SingleOrDefaultLoad(SessionInterfaceExecutionView item)
	{
		return item.Tasks.Any(task => task.ExecutionId == TaskExecutionId
			&& task.Status == TaskExecutionStatus.Completed);
	}

	private bool SingleLoad(SessionTaskExecutionView item)
	{
		return item.ExecutionId == TaskExecutionId;
	}

	#endregion
}
