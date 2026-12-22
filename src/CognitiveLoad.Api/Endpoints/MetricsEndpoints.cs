using static CognitiveLoad.Api.Mapping.TransportMapping;
using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Application.Models;

namespace CognitiveLoad.Api.Endpoints;

internal static class MetricsEndpoints
{

	#region Публічні методи

	/// <summary>
	/// Реєструє маршрути HTTP-запитів для відповідних операцій застосунку.
	/// </summary>
	public static IEndpointRouteBuilder MapMetricsEndpoints(this IEndpointRouteBuilder endpoints)
	{
		var group = endpoints.MapGroup("/api/admin/metrics").WithTags("Metrics Review")
			.RequireAuthorization("Administrator");
		group.MapGet("/recent", ListRecentAsync);
		group.MapGet("/task-executions/{taskExecutionId:guid}", GetReviewAsync);
		group.MapPost("/task-executions/{taskExecutionId:guid}/calculate", CalculateAsync);
		return endpoints;
	}

	#endregion


	#region Приватні методи

	private static async Task<IResult> ListRecentAsync(int limit, ITaskMetricService service, CancellationToken ct)
	{
		return Results.Ok((await service.ListRecentAsync(limit == 0 ? 20 : limit, ct)).Select(ToContract));
	}

	private static async Task<IResult> GetReviewAsync(Guid taskExecutionId, int page, int pageSize, string? eventType,
		string? logicalStateId, bool errorsOnly, bool mouseEvents, bool gazeEvents, bool focusEvents,
		ITaskMetricService service, CancellationToken ct)
	{
		return Results.Ok(ToContract(await service.GetReviewAsync(taskExecutionId,
			new MetricsReviewQuery(page == 0 ? 1 : page,
			pageSize == 0 ? 100 : pageSize, eventType, logicalStateId, errorsOnly, mouseEvents, gazeEvents,
				focusEvents), ct)));
	}

	private static async Task<IResult> CalculateAsync(Guid taskExecutionId, ITaskMetricService service,
		CancellationToken ct)
	{
		await service.CalculateAsync(taskExecutionId, ct);
		return Results.NoContent();
	}

	#endregion
}
