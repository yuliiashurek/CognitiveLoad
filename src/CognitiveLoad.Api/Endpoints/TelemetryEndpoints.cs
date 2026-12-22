using static CognitiveLoad.Api.Mapping.TransportMapping;
using CognitiveLoad.Application.Telemetry;
using CognitiveLoad.Contracts;
using Microsoft.AspNetCore.RateLimiting;

namespace CognitiveLoad.Api.Endpoints;

internal class SessionCredentialFilter : IEndpointFilter
{

	#region Публічні методи

	/// <summary>
	/// Обробляє HTTP-запит і передає його наступному компоненту.
	/// </summary>
	public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
	{
		var id = Guid.Parse(context.HttpContext.Request.RouteValues["sessionId"]!.ToString()!);
		var service = context.HttpContext.RequestServices.GetRequiredService<ISessionAccess>();
		return await service.ExecuteAuthorizedAsync(id, TelemetryEndpoints.Token(context.HttpContext.Request),
			async () => await next(context), context.HttpContext.RequestAborted);
	}

	#endregion
}

internal static class TelemetryEndpoints
{

	#region Публічні методи

	/// <summary>
	/// Реєструє маршрути HTTP-запитів для відповідних операцій застосунку.
	/// </summary>
	public static void MapTelemetryEndpoints(this IEndpointRouteBuilder routes)
	{
		var participant = routes.MapGroup("/api/public/sessions/{sessionId:guid}")
			.AddEndpointFilter<SessionCredentialFilter>();
		participant.MapGet("/telemetry-streams", ListAsync);
		participant.MapGet("/interfaces/{executionId:guid}/latest-gaze", LatestGazeAsync);
		participant.MapPost("/interfaces/{executionId:guid}/telemetry-streams", RegisterAsync);
		participant.MapPost("/telemetry-streams/{streamId:guid}/credentials", RotateAsync);
		participant.MapPost("/interfaces/{executionId:guid}/telemetry-stop", RequestStopAsync);
		var producer = routes.MapGroup("/api/telemetry/streams/{streamId:guid}").RequireRateLimiting("telemetry");
		producer.MapPost("/heartbeat", HeartbeatAsync);
		producer.MapPost("/epochs", RegisterEpochAsync);
		producer.MapPost("/clock-probes", ProbeAsync);
		producer.MapPost("/clock-probes/{probeId:guid}/ack", AckProbeAsync);
		producer.MapPost("/calibration-runs", RegisterCalibrationAsync);
		producer.MapPost("/browser-batches", BrowserAsync);
		producer.MapPost("/dom-feature-batches", DomFeaturesAsync);
		producer.MapPost("/gaze-batches", GazeAsync);
		producer.MapPost("/seal", SealAsync);
	}

	#endregion


	#region Внутрішні методи

	internal static string Token(HttpRequest request)
	{
		var value = request.Headers.Authorization.ToString();
		return value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) && value.Length <= 136 ? value[7..] : "";
	}

	#endregion


	#region Приватні методи

	private static async Task<IResult> ListAsync(Guid sessionId, ITelemetryService service, CancellationToken ct)
	{
		return Results.Ok((await service.ListAsync(sessionId, ct)).Select(ToContract));
	}

	private static async Task<IResult> LatestGazeAsync(Guid sessionId, Guid executionId, ITelemetryService service,
		CancellationToken ct)
	{
		var gaze = await service.LatestGazeAsync(sessionId, executionId, ct);
		return gaze is null ? Results.NoContent() : Results.Ok(ToContract(gaze));
	}

	private static async Task<IResult> RegisterAsync(Guid sessionId, Guid executionId, StreamRegistration body,
		ITelemetryService service, CancellationToken ct)
	{
		return Results.Ok(ToContract(await service.RegisterAsync(sessionId, executionId, ToApplication(body), ct)));
	}

	private static async Task<IResult> RotateAsync(Guid sessionId, Guid streamId, ITelemetryService service,
		CancellationToken ct)
	{
		return Results.Ok(ToContract(await service.RotateAsync(sessionId, streamId, ct)));
	}

	private static async Task<IResult> RequestStopAsync(Guid sessionId, Guid executionId, ITelemetryService service,
		CancellationToken ct)
	{
		await service.RequestStopAsync(sessionId, executionId, ct);
		return Results.Ok(new { stopRequested = true });
	}

	private static async Task<IResult> HeartbeatAsync(Guid streamId, HttpRequest request, ITelemetryService service,
		CancellationToken ct)
	{
		return Results.Ok(ToContract(await service.HeartbeatAsync(streamId, Token(request), ct)));
	}

	private static async Task<IResult> RegisterEpochAsync(Guid streamId, HttpRequest request, EpochRegistration body,
		ITelemetryService service, CancellationToken ct)
	{
		await service.RegisterEpochAsync(streamId, Token(request), ToApplication(body), ct);
		return Results.Ok(new { registered = true });
	}

	private static async Task<IResult> ProbeAsync(Guid streamId, HttpRequest request, ClockProbeRequest body,
		ITelemetryService service, CancellationToken ct)
	{
		return Results.Ok(ToContract(await service.ProbeAsync(streamId, Token(request), ToApplication(body), ct)));
	}

	private static async Task<IResult> AckProbeAsync(Guid streamId, Guid probeId, HttpRequest request,
		ClockProbeAck body, ITelemetryService service, CancellationToken ct)
	{
		await service.AckProbeAsync(streamId, probeId, Token(request), ToApplication(body), ct);
		return Results.Ok(new { acknowledged = true });
	}

	private static async Task<IResult> RegisterCalibrationAsync(Guid streamId, HttpRequest request,
		CalibrationArtifact body, ITelemetryService service, CancellationToken ct)
	{
		await service.RegisterCalibrationAsync(streamId, Token(request), ToApplication(body), ct);
		return Results.Ok(new { calibrationRunId = body.Id });
	}

	private static async Task<IResult> BrowserAsync(Guid streamId, HttpRequest request, BrowserBatch body,
		ITelemetryService service, CancellationToken ct)
	{
		return Results.Ok(ToContract(await service.BrowserAsync(streamId, Token(request), ToApplication(body), ct)));
	}

	private static async Task<IResult> DomFeaturesAsync(Guid streamId, HttpRequest request,
		DomFeatureSnapshotBatch body, ITelemetryService service, CancellationToken ct)
	{
		return Results.Ok(ToContract(await service.DomFeaturesAsync(streamId, Token(request), ToApplication(body),
			ct)));
	}

	private static async Task<IResult> GazeAsync(Guid streamId, HttpRequest request, GazeBatch body,
		ITelemetryService service, CancellationToken ct)
	{
		return Results.Ok(ToContract(await service.GazeAsync(streamId, Token(request), ToApplication(body), ct)));
	}

	private static async Task<IResult> SealAsync(Guid streamId, HttpRequest request, SealRequest body,
		ITelemetryService service, CancellationToken ct)
	{
		return Results.Ok(ToContract(await service.SealAsync(streamId, Token(request), ToApplication(body), ct)));
	}

	#endregion
}
