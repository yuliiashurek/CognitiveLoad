using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CognitiveLoad.AdminWeb.Pages;

public sealed class WorkloadModelsModel(IHttpClientFactory clients) : PageModel
{
	public ModelVersion[] Versions { get; private set; } = [];
	public async Task OnGetAsync(CancellationToken ct) => Versions =
		await clients.CreateClient("CognitiveLoadApi").GetFromJsonAsync<ModelVersion[]>("api/admin/workload-models", ct) ?? [];
	public sealed record ModelVersion(Guid Id, int MetricCount, string FeatureVersion, string Status, Guid? PreviousVersionId,
		DateTimeOffset CreatedAt, string Reason, string ValidationJson, string ModelJson, int ProcessedPassages, int TrainingPassages);
	public static string Status(string status) => status switch { "Active" => "Застосована", "Superseded" => "Попередня",
		"LegacyPreserved" => "Архів абсолютного часу", _ => "Не застосована" };
}
