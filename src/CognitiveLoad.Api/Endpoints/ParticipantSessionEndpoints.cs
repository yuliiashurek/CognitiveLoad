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
        sessions.MapPost("/complete", CompleteSessionAsync);
        sessions.MapPost("/abandon", AbandonSessionAsync);

        return endpoints;
    }

    private static async Task<IResult> ValidateAccessAsync(
        HttpRequest request,
        IParticipantSessionService service,
        CancellationToken cancellationToken) =>
        Results.Ok(await service.ValidateAccessAsync(GetRawToken(request), cancellationToken));

    private static async Task<IResult> StartSessionAsync(
        HttpRequest request,
        StartSessionRequest body,
        IParticipantSessionService service,
        CancellationToken cancellationToken)
    {
        var result = await service.StartAsync(
            GetRawToken(request),
            new StartSessionCommand(body.InterfacePresentationOrder),
            cancellationToken);
        return Results.CreatedAtRoute("GetSessionPlan", new { sessionId = result.SessionId }, result);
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

    private static Task<IResult> CompleteTaskAsync(Guid sessionId, Guid interfaceExecutionId, Guid taskExecutionId, IParticipantSessionService service, CancellationToken ct) =>
        Transition(sessionId, interfaceExecutionId, taskExecutionId, TaskExecutionTransition.Complete, service, ct);

    private static Task<IResult> FailTaskAsync(Guid sessionId, Guid interfaceExecutionId, Guid taskExecutionId, IParticipantSessionService service, CancellationToken ct) =>
        Transition(sessionId, interfaceExecutionId, taskExecutionId, TaskExecutionTransition.Fail, service, ct);

    private static Task<IResult> SkipTaskAsync(Guid sessionId, Guid interfaceExecutionId, Guid taskExecutionId, IParticipantSessionService service, CancellationToken ct) =>
        Transition(sessionId, interfaceExecutionId, taskExecutionId, TaskExecutionTransition.Skip, service, ct);

    private static Task<IResult> CompleteSessionAsync(Guid sessionId, IParticipantSessionService service, CancellationToken ct) =>
        Ok(service.CompleteSessionAsync(sessionId, ct));

    private static Task<IResult> AbandonSessionAsync(Guid sessionId, IParticipantSessionService service, CancellationToken ct) =>
        Ok(service.AbandonSessionAsync(sessionId, ct));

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
