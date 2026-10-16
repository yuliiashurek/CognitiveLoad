using System.Net.Http.Json;
using CognitiveLoad.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CognitiveLoad.AdminWeb.Pages;

public sealed class ExperimentDatasetModel(IHttpClientFactory clients) : PageModel
{
    [BindProperty(SupportsGet = true)] public Guid ExperimentId { get; set; }
    [BindProperty(SupportsGet = true)] public string Population { get; set; } = "All";
    [BindProperty(SupportsGet = true)] public Guid[] ExecutionIds { get; set; } = [];
    public ExperimentDatasetPreview? Dataset { get; private set; }
    public string? Error { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (ExperimentId == Guid.Empty) { Error = "Оберіть Experiment."; return; }
        if (Population is not ("All" or "Pilot" or "Main" or "Normal" or "Verification" or "Synthetic")) { Error = "Невідомий фільтр."; return; }
        using var response = await clients.CreateClient("CognitiveLoadApi").GetAsync(
            $"api/admin/experiments/{ExperimentId:D}/dataset?population={Population}", ct);
        if (response.IsSuccessStatusCode)
            Dataset = await response.Content.ReadFromJsonAsync<ExperimentDatasetPreview>(ct);
        else Error = $"Не вдалося завантажити dataset: HTTP {(int)response.StatusCode}.";
    }

    public async Task<IActionResult> OnGetExportAsync(CancellationToken ct)
    {
        if (ExperimentId == Guid.Empty || Population is not ("All" or "Pilot" or "Main" or "Normal" or "Verification" or "Synthetic")) return BadRequest();
        using var response = await clients.CreateClient("CognitiveLoadApi").GetAsync(
            $"api/admin/experiments/{ExperimentId:D}/dataset/csv?population={Population}{string.Concat(ExecutionIds.Distinct().Select(id => $"&executionIds={id:D}"))}", ct);
        if (!response.IsSuccessStatusCode) return StatusCode((int)response.StatusCode);
        return File(await response.Content.ReadAsByteArrayAsync(ct), "text/csv; charset=utf-8",
            $"experiment-{ExperimentId:D}-dataset.csv");
    }
}
