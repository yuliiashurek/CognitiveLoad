using static CognitiveLoad.Api.Mapping.TransportMapping;
using CognitiveLoad.Application.Datasets;

namespace CognitiveLoad.Api.Endpoints;

internal static class ExperimentDatasetEndpoints
{

	#region Публічні методи

	/// <summary>
	/// Реєструє маршрути HTTP-запитів для відповідних операцій застосунку.
	/// </summary>
	public static IEndpointRouteBuilder MapExperimentDatasetEndpoints(this IEndpointRouteBuilder endpoints)
	{
		var group = endpoints.MapGroup("/api/admin/experiments/{experimentId:guid}/dataset")
			.WithTags("Experiment Dataset").RequireAuthorization("Administrator");
		group.MapGet("/", GetAsync);
		group.MapGet("/csv", ExportCsvAsync);
		return endpoints;
	}

	#endregion


	#region Приватні методи

	// Фільтр запиту; порожнє значення означає всі записи.
	private static DatasetPopulation ReadPop(string? value)
	{
		return Enum.TryParse<DatasetPopulation>(value ?? "All", ignoreCase: true, out var result)
			&& Enum.IsDefined(result) ? result : throw new ArgumentException("population must be All, Pilot, Main, Normal, or Verification.");
	}

	private static async Task<IResult> GetAsync(Guid experimentId, string? population,
		IExperimentDatasetService service, CancellationToken ct)
	{
		return Results.Ok(ToContract(await service.GetAsync(experimentId, ReadPop(population), ct)));
	}

	private static async Task<IResult> ExportCsvAsync(Guid experimentId, string? population, Guid[]? executionIds,
		IExperimentDatasetService service, CancellationToken ct)
	{
		return Results.File(await service.ExportCsvAsync(experimentId, ReadPop(population), ct, executionIds),
			"text/csv; charset=utf-8", $"experiment-{experimentId:D}-dataset.csv");
	}

	#endregion
}
