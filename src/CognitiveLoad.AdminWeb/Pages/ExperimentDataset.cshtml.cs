using System.Net.Http.Json;
using CognitiveLoad.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CognitiveLoad.AdminWeb.Pages;

public class ExperimentDatasetModel(IHttpClientFactory clients) : PageModel
{
	[BindProperty(SupportsGet = true)]
	public Guid ExperimentId { get; set; }

	[BindProperty(SupportsGet = true)]
	public string Population { get; set; } = "All";

	[BindProperty(SupportsGet = true)]
	public Guid[] ExecutionIds { get; set; } = [];
	public ExperimentDatasetPreview? Dataset { get; private set; }
	public string? Error { get; private set; }


	#region Публічні методи

	/// <summary>
	/// Готує дані для відображення сторінки.
	/// </summary>
	public async Task OnGetAsync(CancellationToken ct)
	{
		if (ExperimentId == Guid.Empty)
		{
			Error = "Оберіть Experiment.";
			return;
		}

		if (Population is not ("All" or "Pilot" or "Main" or "Normal" or "Verification"))
		{
			Error = "Невідомий фільтр.";
			return;
		}

		using var response = await clients.CreateClient("CognitiveLoadApi")
			.GetAsync($"api/admin/experiments/{ExperimentId:D}/dataset?population={Population}",
			ct);
		if (response.IsSuccessStatusCode)
		{
			Dataset = await response.Content.ReadFromJsonAsync<ExperimentDatasetPreview>(ct);
		}
		else
		{
			Error = $"Не вдалося завантажити dataset: HTTP {(int)response.StatusCode}.";
		}
	}

	/// <summary>
	/// Експортує результати вибраного експерименту.
	/// </summary>
	public async Task<IActionResult> OnGetExportAsync(CancellationToken ct)
	{
		if (ExperimentId == Guid.Empty || Population is not ("All" or "Pilot" or "Main" or "Normal" or "Verification"))
		{
			return BadRequest();
		}

		using var response = await clients.CreateClient("CognitiveLoadApi")
			.GetAsync($"api/admin/experiments/{ExperimentId:D}/dataset/csv?population={Population}{string.Concat(ExecutionIds.Distinct()
			.Select(SelectOnGetExport))}",
			ct);
		if (!response.IsSuccessStatusCode)
		{
			return StatusCode((int)response.StatusCode);
		}

		return File(await response.Content.ReadAsByteArrayAsync(ct), "text/csv; charset=utf-8",
			$"experiment-{ExperimentId:D}-dataset.csv");
	}

	#endregion


	#region Приватні методи

	private string SelectOnGetExport(Guid id)
	{
		return $"&executionIds={id:D}";
	}

	#endregion
}
