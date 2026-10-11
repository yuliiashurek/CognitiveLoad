using CognitiveLoad.Api.Errors;
using Microsoft.EntityFrameworkCore;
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

    private static async Task<IResult> StartSessionAsync(
        HttpRequest request,
        StartSessionRequest body,
        IParticipantSessionService service,
        CognitiveLoad.Infrastructure.Persistence.CognitiveLoadDbContext db,
        CognitiveLoad.Application.Experiments.IAccessTokenService tokens,
        CancellationToken cancellationToken)
    {
        var raw = GetRawToken(request);
        var hash = tokens.Hash(raw);
        var link = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleOrDefaultAsync(db.ExperimentAccessLinks.Where(x => x.TokenHash == hash), cancellationToken);
        var account = Guid.TryParse(request.HttpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var accountId) ? (Guid?)accountId : null;
        var bound = link is null ? null : db.Entry(link).Property<Guid?>("AccountId").CurrentValue;
        if (link is { IsVerification: true }) {
            var owner = await db.Experiments.Where(x => x.Id == link.ExperimentId).Select(x => EF.Property<Guid?>(x, "OwnerAccountId")).SingleAsync(cancellationToken);
            if (!request.HttpContext.User.IsInRole("Administrator") || owner != account) return Results.Json(new { message="Еталон доступний тільки адміністратору цього експерименту." }, statusCode:403);
        }
        if (link is { IsVerification:false } && await db.Set<CognitiveLoad.Infrastructure.Security.ExperimentAudience>().FindAsync([link.ExperimentId],cancellationToken) is { } audience) {
            if (account is null || !request.HttpContext.User.IsInRole("Participant")) return Results.Unauthorized();
            var profile = await db.Set<CognitiveLoad.Infrastructure.Security.ParticipantProfile>().FindAsync([account.Value],cancellationToken);
            var experiment = await db.Experiments.FindAsync([link.ExperimentId],cancellationToken);
            if (profile is null || (!await db.Set<CognitiveLoad.Infrastructure.Security.ExperimentAssignment>().AnyAsync(x=>x.ExperimentId==link.ExperimentId && x.ParticipantId==account.Value,cancellationToken) && !(experiment!.IsPublic && audience.Matches(profile)))) return Results.Json(new {message="Це тестування доступне лише запрошеним учасникам або профілям, що відповідають умовам."},statusCode:403);
        }
        if (bound is not null && (bound != account || !request.HttpContext.User.IsInRole("Participant"))) return Results.Unauthorized();
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
        if (account is Guid participant && request.HttpContext.User.IsInRole("Participant") && link is { IsVerification: false })
        {
            if (await db.Set<CognitiveLoad.Infrastructure.Security.ParticipantProfile>().FindAsync([participant], cancellationToken) is null) return Results.BadRequest(new { message = "Спочатку заповніть профіль учасника." });
            var experiment = await db.Experiments.FindAsync([link.ExperimentId], cancellationToken);
            var key = BitConverter.ToInt64(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(participant + ":" + link.ExperimentId)), 0);
            await Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.ExecuteSqlInterpolatedAsync(db.Database, $"SELECT pg_advisory_xact_lock({key})", cancellationToken);
            if (experiment is { AllowRepeatParticipation: false } && await ParticipantAccountEndpoints.Completed(db, participant, link.ExperimentId)) return Results.BadRequest(new { message = "Повторне проходження цього експерименту вимкнене." });
        }
        var result = await service.StartAsync(
            raw,
            new StartSessionCommand(body.InterfacePresentationOrder),
            cancellationToken);
        await tx.CommitAsync(cancellationToken);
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

    private static Task<IResult> CompleteTaskAsync(Guid sessionId, Guid interfaceExecutionId, Guid taskExecutionId, HttpRequest request, IParticipantSessionService service, CancellationToken ct) =>
        CompleteTaskWithStateAsync(sessionId, interfaceExecutionId, taskExecutionId, request, service, ct);

    private static async Task<IResult> CompleteTaskWithStateAsync(Guid sessionId, Guid interfaceExecutionId, Guid taskExecutionId, HttpRequest request, IParticipantSessionService service, CancellationToken ct)
    {
        string? finalStateJson = null;
        if (request.ContentLength is > 0 || (request.ContentLength is null && request.ContentType?.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) == true))
        {
            if (request.ContentLength > 16_384)
                throw new RequestValidationException(new Dictionary<string, string[]> { ["finalState"] = ["Final state is too large."] });
            using var document = await System.Text.Json.JsonDocument.ParseAsync(request.Body, cancellationToken: ct);
            if (document.RootElement.TryGetProperty("finalState", out var finalState))
                finalStateJson = finalState.GetRawText();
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
