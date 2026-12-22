using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CognitiveLoad.AdminWeb.Pages;

public sealed class WorkloadModelsModel(IHttpClientFactory clients) : PageModel
{
	public ModelVersion[] Versions { get; private set; } = [];

	public sealed record ModelVersion(Guid Id, int MetricCount, string FeatureVersion, string Status,
		Guid? PreviousVersionId, DateTimeOffset CreatedAt, string Reason, string ValidationJson, string ModelJson,
		int ProcessedPassages, int TrainingPassages);

	#region Публічні методи

	/// <summary>
	/// Готує дані для відображення сторінки.
	/// </summary>
	public async Task OnGetAsync(CancellationToken ct)
	{
		Versions = await clients.CreateClient("CognitiveLoadApi")
			.GetFromJsonAsync<ModelVersion[]>("api/admin/workload-models",
			ct) ?? [];
	}

	/// <summary>
	/// Обробляє операцію «Status» для оцінювання навантаження.
	/// </summary>
	public static string Status(string status)
	{
		return status switch
		{
			"Active" => "Застосована",
			"Superseded" => "Попередня",
			"LegacyPreserved" => "Архів абсолютного часу",
			_ => "Не застосована"
		};
	}

	#endregion
}
