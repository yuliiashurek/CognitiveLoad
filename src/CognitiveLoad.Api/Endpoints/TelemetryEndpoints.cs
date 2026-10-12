using static CognitiveLoad.Api.Mapping.TransportMapping;
using CognitiveLoad.Application.Telemetry;
using CognitiveLoad.Contracts;
using Microsoft.AspNetCore.RateLimiting;
namespace CognitiveLoad.Api.Endpoints;

internal sealed class SessionCredentialFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var id = Guid.Parse(context.HttpContext.Request.RouteValues["sessionId"]!.ToString()!);
        var service = context.HttpContext.RequestServices.GetRequiredService<ISessionAccess>();
        return await service.ExecuteAuthorizedAsync(id, TelemetryEndpoints.Token(context.HttpContext.Request),
            async () => await next(context), context.HttpContext.RequestAborted);
    }
}

internal static class TelemetryEndpoints
{
    internal static string Token(HttpRequest request)
    {
        var value = request.Headers.Authorization.ToString();
        return value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) && value.Length <= 136 ? value[7..] : "";
    }

    public static void MapTelemetryEndpoints(this IEndpointRouteBuilder routes)
    {
        var participant = routes.MapGroup("/api/public/sessions/{sessionId:guid}").AddEndpointFilter<SessionCredentialFilter>();
        participant.MapGet("/telemetry-streams", async (Guid sessionId, ITelemetryService service, CancellationToken ct) => Results.Ok((await service.ListAsync(sessionId, ct)).Select(ToContract)));
        participant.MapGet("/interfaces/{executionId:guid}/latest-gaze", async (Guid sessionId, Guid executionId,
            ITelemetryService service, CancellationToken ct) =>
        {
            var gaze = await service.LatestGazeAsync(sessionId, executionId, ct);
            return gaze is null ? Results.NoContent() : Results.Ok(ToContract(gaze));
        });
        participant.MapPost("/interfaces/{executionId:guid}/telemetry-streams", async (Guid sessionId, Guid executionId, StreamRegistration body, ITelemetryService service, CancellationToken ct) =>
            Results.Ok(ToContract(await service.RegisterAsync(sessionId, executionId, ToApplication(body), ct))));
        participant.MapPost("/telemetry-streams/{streamId:guid}/credentials", async (Guid sessionId, Guid streamId, ITelemetryService service, CancellationToken ct) =>
            Results.Ok(ToContract(await service.RotateAsync(sessionId, streamId, ct))));
        participant.MapPost("/interfaces/{executionId:guid}/telemetry-stop", async (Guid sessionId, Guid executionId, ITelemetryService service, CancellationToken ct) => {
            await service.RequestStopAsync(sessionId, executionId, ct); return Results.Ok(new { stopRequested = true });
        });

        var producer = routes.MapGroup("/api/telemetry/streams/{streamId:guid}").RequireRateLimiting("telemetry");
        producer.MapPost("/heartbeat", async (Guid streamId, HttpRequest request, ITelemetryService service, CancellationToken ct) =>
            Results.Ok(ToContract(await service.HeartbeatAsync(streamId, Token(request), ct))));
        producer.MapPost("/epochs", async (Guid streamId, HttpRequest request, EpochRegistration body, ITelemetryService service, CancellationToken ct) => {
            await service.RegisterEpochAsync(streamId, Token(request), ToApplication(body), ct); return Results.Ok(new { registered = true });
        });
        producer.MapPost("/clock-probes", async (Guid streamId, HttpRequest request, ClockProbeRequest body, ITelemetryService service, CancellationToken ct) =>
            Results.Ok(ToContract(await service.ProbeAsync(streamId, Token(request), ToApplication(body), ct))));
        producer.MapPost("/clock-probes/{probeId:guid}/ack", async (Guid streamId, Guid probeId, HttpRequest request, ClockProbeAck body, ITelemetryService service, CancellationToken ct) => {
            await service.AckProbeAsync(streamId, probeId, Token(request), ToApplication(body), ct); return Results.Ok(new { acknowledged = true });
        });
        producer.MapPost("/calibration-runs", async (Guid streamId, HttpRequest request, CalibrationArtifact body, ITelemetryService service, CancellationToken ct) => {
            await service.RegisterCalibrationAsync(streamId, Token(request), ToApplication(body), ct); return Results.Ok(new { calibrationRunId = body.Id });
        });
        producer.MapPost("/browser-batches", async (Guid streamId, HttpRequest request, BrowserBatch body, ITelemetryService service, CancellationToken ct) =>
            Results.Ok(ToContract(await service.BrowserAsync(streamId, Token(request), ToApplication(body), ct))));
        producer.MapPost("/dom-feature-batches", async (Guid streamId, HttpRequest request, DomFeatureSnapshotBatch body, ITelemetryService service, CancellationToken ct) =>
            Results.Ok(ToContract(await service.DomFeaturesAsync(streamId, Token(request), ToApplication(body), ct))));
        producer.MapPost("/gaze-batches", async (Guid streamId, HttpRequest request, GazeBatch body, ITelemetryService service, CancellationToken ct) =>
            Results.Ok(ToContract(await service.GazeAsync(streamId, Token(request), ToApplication(body), ct))));
        producer.MapPost("/seal", async (Guid streamId, HttpRequest request, SealRequest body, ITelemetryService service, CancellationToken ct) =>
            Results.Ok(ToContract(await service.SealAsync(streamId, Token(request), ToApplication(body), ct))));
    }
}
