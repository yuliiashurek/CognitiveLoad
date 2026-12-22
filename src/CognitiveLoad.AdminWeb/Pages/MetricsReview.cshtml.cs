using CognitiveLoad.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CognitiveLoad.AdminWeb.Pages;

public sealed class MetricsReviewModel(IHttpClientFactory clients) : PageModel
{
	[BindProperty(SupportsGet = true)]
	public Guid TaskExecutionId { get; set; }

	[BindProperty(SupportsGet = true)]
	public string? EventType { get; set; }

	[BindProperty(SupportsGet = true)]
	public string? LogicalStateId { get; set; }

	[BindProperty(SupportsGet = true)]
	public bool ErrorsOnly { get; set; }

	[BindProperty(SupportsGet = true)]
	public bool MouseEvents { get; set; }

	[BindProperty(SupportsGet = true)]
	public bool GazeEvents { get; set; }

	[BindProperty(SupportsGet = true)]
	public bool FocusEvents { get; set; }

	[BindProperty(SupportsGet = true)]
	public int PageNumber { get; set; } = 1;
	public MetricsReviewView? Review { get; private set; }
	public string? Error { get; private set; }


	#region Публічні методи

	/// <summary>
	/// Формує адресу сторінки з потрібними параметрами.
	/// </summary>
	public string PageUrl(int pageNumber)
	{
		var values = new Dictionary<string, string?>
		{
			["taskExecutionId"] = TaskExecutionId.ToString("D"),
			["pageNumber"] = Math.Max(1, pageNumber).ToString(),
			["eventType"] = EventType,
			["logicalStateId"] = LogicalStateId,
			["errorsOnly"] = ErrorsOnly ? "true" : null,
			["mouseEvents"] = MouseEvents ? "true" : null,
			["gazeEvents"] = GazeEvents ? "true" : null,
			["focusEvents"] = FocusEvents ? "true" : null
		};
		return QueryString.Create(values.Where(WherePageUrl)!).ToUriComponent();
	}

	/// <summary>
	/// Готує дані для відображення сторінки.
	/// </summary>
	public async Task OnGetAsync(CancellationToken ct)
	{
		if (TaskExecutionId == Guid.Empty)
		{
			Error = "Вкажіть SessionTaskExecution ID.";
			return;
		}

		var url = $"api/admin/metrics/task-executions/{TaskExecutionId:D}?page={Math.Max(1,
			PageNumber)}&pageSize=100&errorsOnly={ErrorsOnly.ToString()
			.ToLowerInvariant()}&mouseEvents={MouseEvents.ToString()
			.ToLowerInvariant()}&gazeEvents={GazeEvents.ToString()
			.ToLowerInvariant()}&focusEvents={FocusEvents.ToString().ToLowerInvariant()}";
		if (!string.IsNullOrWhiteSpace(EventType))
		{
			url += $"&eventType={Uri.EscapeDataString(EventType)}";
		}

		if (!string.IsNullOrWhiteSpace(LogicalStateId))
		{
			url += $"&logicalStateId={Uri.EscapeDataString(LogicalStateId)}";
		}

		using var response = await clients.CreateClient("CognitiveLoadApi").GetAsync(url, ct);
		if (response.IsSuccessStatusCode)
		{
			Review = await response.Content.ReadFromJsonAsync<MetricsReviewView>(ct);
		}
		else
		{
			Error = (await response.Content.ReadFromJsonAsync<ProblemView>(ct))?.Detail ?? $"API returned HTTP {(int)response.StatusCode}.";
		}
	}

	/// <summary>
	/// Використовує вибране проходження як еталон.
	/// </summary>
	public async Task<IActionResult> OnPostUseAsReferenceAsync(Guid experimentTaskId, CancellationToken ct)
	{
		if (TaskExecutionId == Guid.Empty || experimentTaskId == Guid.Empty)
		{
			return BadRequest();
		}

		var client = clients.CreateClient("CognitiveLoadApi");
		using var recorded = await client.PostAsync($"api/admin/tasks/{experimentTaskId:D}/reference/from-execution/{TaskExecutionId:D}",
			null, ct);
		if (!recorded.IsSuccessStatusCode)
		{
			Error = (await recorded.Content.ReadFromJsonAsync<ProblemView>(ct))?.Detail ?? $"Reference recording failed with HTTP {(int)recorded.StatusCode}.";
			await OnGetAsync(ct);
			return Page();
		}

		var reference = await recorded.Content.ReadFromJsonAsync<ReferencePromotionView>(ct);
		using var confirmed = await client.PostAsync($"api/admin/tasks/{experimentTaskId:D}/reference/{reference!.ReferenceExecutionId:D}/confirm",
			null, ct);
		if (!confirmed.IsSuccessStatusCode)
		{
			Error = (await confirmed.Content.ReadFromJsonAsync<ProblemView>(ct))?.Detail ?? "Reference confirmation failed.";
			await OnGetAsync(ct);
			return Page();
		}

		return Redirect($"/PilotSetup?experimentId={reference.ExperimentId:D}");
	}

	#endregion


	#region Приватні методи

	private bool WherePageUrl(KeyValuePair<string, string?> x)
	{
		return x.Value is not null;
	}

	#endregion
}

public sealed record ReferencePromotionView(Guid ExperimentId, Guid? ReferenceExecutionId);
