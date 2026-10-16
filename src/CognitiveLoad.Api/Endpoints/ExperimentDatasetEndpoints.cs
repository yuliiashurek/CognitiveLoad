using static CognitiveLoad.Api.Mapping.TransportMapping;
using CognitiveLoad.Application.Datasets;

namespace CognitiveLoad.Api.Endpoints;

internal static class ExperimentDatasetEndpoints
{
    public static IEndpointRouteBuilder MapExperimentDatasetEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/admin/experiments/{experimentId:guid}/dataset")
            .WithTags("Experiment Dataset").RequireAuthorization("Administrator");
        group.MapGet("/", async (Guid experimentId, string? population,
            IExperimentDatasetService service, CancellationToken ct) =>
            Results.Ok(ToContract(await service.GetAsync(experimentId, Parse(population), ct))));
        group.MapGet("/csv", async (Guid experimentId, string? population, [Microsoft.AspNetCore.Mvc.FromQuery] Guid[]? executionIds,
            IExperimentDatasetService service, CancellationToken ct) =>
            Results.File(await service.ExportCsvAsync(experimentId, Parse(population), ct, executionIds),
                "text/csv; charset=utf-8", $"experiment-{experimentId:D}-dataset.csv"));
        return endpoints;
    }

    private static DatasetPopulation Parse(string? value) =>
        Enum.TryParse<DatasetPopulation>(value ?? "All", ignoreCase: true, out var result)
            && Enum.IsDefined(result)
            ? result : throw new ArgumentException("population must be All, Pilot, Main, Normal, or Verification.");
}
