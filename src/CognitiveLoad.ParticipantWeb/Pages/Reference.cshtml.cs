using System.Net.Http.Json;
using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Application.HostedInterfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CognitiveLoad.ParticipantWeb.Pages;

public sealed class ReferenceModel(IHttpClientFactory clients, IConfiguration configuration) : PageModel
{
	[BindProperty(SupportsGet = true)]
	public Guid TaskId { get; set; }

	[BindProperty(SupportsGet = true)]
	public Guid? NextTaskId { get; set; }
	public ReferenceSetupView? Setup { get; private set; }
	public string ApiBaseUrl => Request.Scheme + "://" + Request.Host;
	public string AdminBaseUrl => configuration["AdminWeb:BaseUrl"]?.TrimEnd('/') ?? "https://localhost:7073";
	public string CompletionUrl => NextTaskId.HasValue ? $"/reference/{NextTaskId.Value:D}" : $"{AdminBaseUrl}/PilotSetup?experimentId={Setup?.ExperimentId:D}";
	public string CompletionLabel => NextTaskId.HasValue ? "Перейти до еталону B" : "Повернутися до підготовки";
	public string? Error { get; private set; }


	#region Публічні методи

	/// <summary>
	/// Готує дані для відображення сторінки.
	/// </summary>
	public async Task<IActionResult> OnGetAsync(CancellationToken ct)
	{
		if (TaskId == Guid.Empty)
		{
			return NotFound();
		}

		using var response = await clients.CreateClient("CognitiveLoadApi")
			.GetAsync($"api/admin/tasks/{TaskId:D}/reference",
			ct);
		if (!response.IsSuccessStatusCode)
		{
			Error = "Еталонне завдання не знайдено.";
			return Page();
		}

		Setup = await response.Content.ReadFromJsonAsync<ReferenceSetupView>(ct);
		if (Setup is null || !SurveyReferenceProtocol.IsSurvey(Setup.HostedTemplateKey))
		{
			Error = "Еталонний запис доступний лише для Hosted конструктора анкет.";
			return Page();
		}

		return Page();
	}

	#endregion
}
