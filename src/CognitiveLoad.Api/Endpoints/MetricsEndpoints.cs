using static CognitiveLoad.Api.Mapping.TransportMapping;
using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Application.Models;

namespace CognitiveLoad.Api.Endpoints;

internal static class MetricsEndpoints
{
    public static IEndpointRouteBuilder MapMetricsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/admin/metrics").WithTags("Metrics Review").RequireAuthorization("Administrator");
        group.MapGet("/recent", async (int limit, ITaskMetricService service, CancellationToken ct) =>
            Results.Ok((await service.ListRecentAsync(limit == 0 ? 20 : limit, ct)).Select(ToContract)));
        group.MapGet("/task-executions/{taskExecutionId:guid}", async (
            Guid taskExecutionId, int page, int pageSize, string? eventType, string? logicalStateId,
            bool errorsOnly, bool mouseEvents, bool gazeEvents, bool focusEvents, ITaskMetricService service, CancellationToken ct) =>
            Results.Ok(ToContract(await service.GetReviewAsync(taskExecutionId,
                new MetricsReviewQuery(page == 0 ? 1 : page, pageSize == 0 ? 100 : pageSize,
                    eventType, logicalStateId, errorsOnly, mouseEvents, gazeEvents, focusEvents), ct))));
        group.MapPost("/task-executions/{taskExecutionId:guid}/calculate", async (
            Guid taskExecutionId, ITaskMetricService service, CancellationToken ct) =>
        {
            await service.CalculateAsync(taskExecutionId, ct);
            return Results.NoContent();
        });
        return endpoints;
    }
}
