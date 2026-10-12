using CognitiveLoad.Api.Errors;

using CognitiveLoad.Application.Sessions;

namespace CognitiveLoad.Api.Endpoints;

internal static class ParticipantSessionEndpoints
{
    private const string AccessTokenHeader = "X-Experiment-Access-Token";

    public static IEndpointRouteBuilder MapParticipantSessionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var publicGroup = endpoints.MapGroup("/api/public").WithTags("Participant Access");
        publicGroup.MapGet("/access", ValidateAccessAsync);
        publicGroup.MapPost("/sessions", StartSessionAsync);

        var sessions = publicGroup.MapGroup("/sessions/{sessionId:guid}").AddEndpointFilter<SessionCredentialFilter>();
        sessions.MapGet("/", GetPlanAsync).WithName("GetSessionPlan");
        sessions.MapPost("/interfaces/{interfaceExecutionId:guid}/start", StartInterfaceAsync);
        sessions.MapPost("/interfaces/{interfaceExecutionId:guid}/complete", CompleteInterfaceAsync);
        sessions.MapPost("/interfaces/{interfaceExecutionId:guid}/tasks/{taskExecutionId:guid}/start", StartTaskAsync);
        sessions.MapPost("/interfaces/{interfaceExecutionId:guid}/tasks/{taskExecutionId:guid}/complete", CompleteTaskAsync);
        sessions.MapPost("/interfaces/{interfaceExecutionId:guid}/tasks/{taskExecutionId:guid}/fail", FailTaskAsync);
        sessions.MapPost("/interfaces/{interfaceExecutionId:guid}/tasks/{taskExecutionId:guid}/skip", SkipTaskAsync);
        sessions.MapPost("/tasks/{taskExecutionId:guid}/raw-nasa-tlx", SubmitRawNasaTlxAsync);
        sessions.MapPost("/complete", CompleteSessionAsync);
        sessions.MapPost("/abandon", AbandonSessionAsync);

        return endpoints;
    }

    private static async Task<IResult> ValidateAccessAsync(
        HttpRequest request,
        IParticipantSessionService service,
        CancellationToken cancellationToken) =>
        Results.Ok(await service.ValidateAccessAsync(GetRawToken(request), cancellationToken));

    private static async Task<IResult> StartSessionAsync(HttpRequest request,StartSessionRequest body,
        CognitiveLoad.Application.Accounts.ISessionStartService service,CancellationToken cancellationToken)
    {
        var result=await service.StartAsync(GetRawToken(request),new StartSessionCommand(body.InterfacePresentationOrder),request.HttpContext.User,cancellationToken);
        return result.Value is StartedSessionView started
            ? Results.CreatedAtRoute("GetSessionPlan",new { sessionId=started.SessionId },started)
            : result.ToHttpResult();
    }

    private static async Task<IResult> GetPlanAsync(
        Guid sessionId,
        IParticipantSessionService service,
        CancellationToken cancellationToken) =>
        Results.Ok(await service.GetPlanAsync(sessionId, cancellationToken));

    private static Task<IResult> StartInterfaceAsync(Guid sessionId, Guid interfaceExecutionId, IParticipantSessionService service, CancellationToken ct) =>
        Ok(service.StartInterfaceAsync(sessionId, interfaceExecutionId, ct));

    private static Task<IResult> CompleteInterfaceAsync(Guid sessionId, Guid interfaceExecutionId, IParticipantSessionService service, CancellationToken ct) =>
        Ok(service.CompleteInterfaceAsync(sessionId, interfaceExecutionId, ct));

    private static Task<IResult> StartTaskAsync(Guid sessionId, Guid interfaceExecutionId, Guid taskExecutionId, IParticipantSessionService service, CancellationToken ct) =>
        Transition(sessionId, interfaceExecutionId, taskExecutionId, TaskExecutionTransition.Start, service, ct);

    private static Task<IResult> CompleteTaskAsync(Guid sessionId, Guid interfaceExecutionId, Guid taskExecutionId, HttpRequest request, IParticipantSessionService service, CancellationToken ct) =>
        CompleteTaskWithStateAsync(sessionId, interfaceExecutionId, taskExecutionId, request, service, ct);

    private static async Task<IResult> CompleteTaskWithStateAsync(Guid sessionId, Guid interfaceExecutionId, Guid taskExecutionId, HttpRequest request, IParticipantSessionService service, CancellationToken ct)
    {
        string? finalStateJson = null;
        if (request.ContentLength is > 0 || (request.ContentLength is null && request.ContentType?.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) == true))
        {
            if (request.ContentLength > 16_384)
                throw new RequestValidationException(new Dictionary<string, string[]> { ["finalState"] = ["Final state is too large."] });
            // Chunked requests may have Content-Type: application/json but no body.
            // Bound the actual bytes as well as Content-Length before parsing.
            var buffer = new byte[16_385];
            var count = 0;
            while (count < buffer.Length)
            {
                var read = await request.Body.ReadAsync(buffer.AsMemory(count), ct);
                if (read == 0) break;
                count += read;
            }
            if (count > 16_384)
                throw new RequestValidationException(new Dictionary<string, string[]> { ["finalState"] = ["Final state is too large."] });
            if (count > 0)
            {
                try
                {
                    using var document = System.Text.Json.JsonDocument.Parse(buffer.AsMemory(0, count));
                    if (document.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object)
                        throw new System.Text.Json.JsonException("Expected a JSON object.");
                    if (document.RootElement.TryGetProperty("finalState", out var finalState))
                        finalStateJson = finalState.GetRawText();
                }
                catch (System.Text.Json.JsonException)
                {
                    throw new RequestValidationException(new Dictionary<string, string[]> { ["finalState"] = ["Invalid JSON request body."] });
                }
            }
        }
        return Results.Ok(await service.TransitionTaskAsync(sessionId, interfaceExecutionId, taskExecutionId,
            TaskExecutionTransition.Complete, ct, finalStateJson));
    }

    private static Task<IResult> FailTaskAsync(Guid sessionId, Guid interfaceExecutionId, Guid taskExecutionId, IParticipantSessionService service, CancellationToken ct) =>
        Transition(sessionId, interfaceExecutionId, taskExecutionId, TaskExecutionTransition.Fail, service, ct);

    private static Task<IResult> SkipTaskAsync(Guid sessionId, Guid interfaceExecutionId, Guid taskExecutionId, IParticipantSessionService service, CancellationToken ct) =>
        Transition(sessionId, interfaceExecutionId, taskExecutionId, TaskExecutionTransition.Skip, service, ct);

    private static Task<IResult> CompleteSessionAsync(Guid sessionId, IParticipantSessionService service, CancellationToken ct) =>
        Ok(service.CompleteSessionAsync(sessionId, ct));

    private static Task<IResult> AbandonSessionAsync(Guid sessionId, IParticipantSessionService service, CancellationToken ct) =>
        Ok(service.AbandonSessionAsync(sessionId, ct));

    private static async Task<IResult> SubmitRawNasaTlxAsync(Guid sessionId, Guid taskExecutionId,
        RawNasaTlxRequest body, IPostTaskAssessmentService service, CancellationToken ct)
    {
        if (new int?[] { body.MentalDemand, body.PhysicalDemand, body.TemporalDemand, body.Performance,
            body.Effort, body.Frustration }.Any(value => value is null or < 0 or > 100))
            throw new RequestValidationException(new Dictionary<string, string[]>
            {
                ["scales"] = ["All six NASA-TLX scales are required and must be between 0 and 100."]
            });
        var result = await service.SubmitAsync(sessionId, taskExecutionId,
            new(body.MentalDemand!.Value, body.PhysicalDemand!.Value, body.TemporalDemand!.Value,
                body.Performance!.Value, body.Effort!.Value, body.Frustration!.Value), ct);
        return Results.Ok(new { result.Id, result.SessionTaskExecutionId, result.RawScore,
            result.AssessmentType, result.AssessmentVersion, result.CompletedAt });
    }

    private static Task<IResult> Transition(Guid sessionId, Guid interfaceExecutionId, Guid taskExecutionId, TaskExecutionTransition transition, IParticipantSessionService service, CancellationToken ct) =>
        Ok(service.TransitionTaskAsync(sessionId, interfaceExecutionId, taskExecutionId, transition, ct));

    private static async Task<IResult> Ok(Task<SessionPlanView> operation) =>
        Results.Ok(await operation);

    private static string GetRawToken(HttpRequest request)
    {
        var token = request.Headers[AccessTokenHeader].ToString();
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new RequestValidationException(new Dictionary<string, string[]>
            {
                [AccessTokenHeader] = ["The access token header is required."]
            });
        }

        return token;
    }
}

internal sealed record StartSessionRequest(IReadOnlyList<Guid>? InterfacePresentationOrder);
internal sealed record RawNasaTlxRequest(int? MentalDemand, int? PhysicalDemand, int? TemporalDemand,
    int? Performance, int? Effort, int? Frustration);
