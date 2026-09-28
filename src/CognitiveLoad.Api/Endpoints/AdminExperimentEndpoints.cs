using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using CognitiveLoad.Api.Errors;
using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Application.HostedInterfaces;
using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.Api.Endpoints;

internal static class AdminExperimentEndpoints
{
    public static IEndpointRouteBuilder MapAdminExperimentEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/admin/experiments").WithTags("Admin Experiments");

        group.MapPost("/", CreateAsync);
        group.MapGet("/", ListAsync);
        group.MapGet("/{experimentId:guid}", GetAsync).WithName("GetExperimentById");
        group.MapPost("/{experimentId:guid}/interfaces", AddInterfaceAsync);
        group.MapPut("/{experimentId:guid}/interfaces/{interfaceId:guid}", UpdateInterfaceAsync);
        group.MapPut("/{experimentId:guid}/gaze-policy", SetGazePolicyAsync);
        group.MapPost("/{experimentId:guid}/interfaces/{interfaceId:guid}/tasks", AddTaskAsync);
        group.MapPost("/{experimentId:guid}/publish", PublishAsync);
        group.MapPost("/{experimentId:guid}/access-links", CreateAccessLinkAsync);
        group.MapPost("/{experimentId:guid}/close", CloseAsync);
        endpoints.MapGet("/api/admin/tasks/{taskId:guid}/reference", (Guid taskId, IReferenceSetupService service, CancellationToken ct) => service.GetAsync(taskId, ct));
        endpoints.MapPost("/api/admin/tasks/{taskId:guid}/reference", (Guid taskId, RecordReferenceCommand command, IReferenceSetupService service, CancellationToken ct) => service.RecordAsync(taskId, command, ct));
        endpoints.MapPost("/api/admin/tasks/{taskId:guid}/reference/{referenceId:guid}/confirm", (Guid taskId, Guid referenceId, IReferenceSetupService service, CancellationToken ct) => service.ConfirmAsync(taskId, referenceId, ct));
        endpoints.MapGet("/api/admin/hosted-templates", (IHostedTemplateRegistry registry) =>
            Results.Ok(registry.List())).WithTags("Admin Experiments");

        return endpoints;
    }

    private static async Task<IResult> CreateAsync(
        CreateExperimentRequest request,
        IExperimentService service,
        CancellationToken cancellationToken)
    {
        RequestValidator.Validate(request);
        var result = await service.CreateAsync(
            new CreateExperimentCommand(request.Title, request.Description, request.IsPilot, request.RequiresPostTaskAssessment),
            cancellationToken);
        return Results.CreatedAtRoute("GetExperimentById", new { experimentId = result.Id }, result);
    }

    private static async Task<IResult> GetAsync(
        Guid experimentId,
        IExperimentService service,
        CancellationToken cancellationToken) =>
        Results.Ok(await service.GetAsync(experimentId, cancellationToken));

    private static async Task<IResult> ListAsync(
        IExperimentService service,
        CancellationToken cancellationToken) =>
        Results.Ok(await service.ListAsync(cancellationToken));

    private static async Task<IResult> AddInterfaceAsync(
        Guid experimentId,
        AddExperimentInterfaceRequest request,
        IExperimentService service,
        CancellationToken cancellationToken)
    {
        RequestValidator.Validate(request);
        var deliveryMode = request.DeliveryMode ?? InterfaceDeliveryMode.External;
        if (!Enum.IsDefined(deliveryMode))
        {
            throw new RequestValidationException(new Dictionary<string, string[]>
            {
                [nameof(request.DeliveryMode)] = ["Unknown interface delivery mode."]
            });
        }

        var result = await service.AddInterfaceAsync(
            experimentId,
            new AddExperimentInterfaceCommand(
                request.Name,
                request.Description,
                deliveryMode,
                request.StartUrl,
                request.HostedTemplateKey,
                request.VersionLabel,
                request.DefaultPresentationOrder,
                request.ConditionCode),
            cancellationToken);
        return Results.Ok(result);
    }

    private static async Task<IResult> AddTaskAsync(
        Guid experimentId,
        Guid interfaceId,
        AddExperimentTaskRequest request,
        IExperimentService service,
        CancellationToken cancellationToken)
    {
        RequestValidator.Validate(request);
        if (!Enum.IsDefined(request.CompletionMode))
        {
            throw new RequestValidationException(new Dictionary<string, string[]>
            {
                [nameof(request.CompletionMode)] = ["Unknown task completion mode."]
            });
        }
        ValidateJsonShape(request.ReferenceStateRouteJson, JsonValueKind.Array, nameof(request.ReferenceStateRouteJson));
        ValidateJsonShape(request.ExpectedResultJson, JsonValueKind.Object, nameof(request.ExpectedResultJson));

        var result = await service.AddTaskAsync(
            experimentId,
            interfaceId,
            new AddExperimentTaskCommand(
                request.Title,
                request.Instructions,
                request.DefaultPresentationOrder,
                request.CompletionMode,
                request.ReferenceMeaningfulActionCount,
                request.ReferenceMousePathLength,
                request.InactivityThresholdMs,
                request.IncludeOutOfAppInInactivity,
                request.MinorErrorWeight,
                request.MajorErrorWeight,
                request.CriticalErrorWeight,
                request.GazeBoundaryHysteresis,
                request.GazeMinimumStableDurationMs,
                request.ReferenceStateRouteJson,
                request.ExpectedResultJson,
                request.MetricAlgorithmVersion,
                request.TaskKey),
            cancellationToken);
        return Results.Ok(result);
    }

    private static async Task<IResult> UpdateInterfaceAsync(
        Guid experimentId,
        Guid interfaceId,
        AddExperimentInterfaceRequest request,
        IExperimentService service,
        CancellationToken cancellationToken)
    {
        RequestValidator.Validate(request);
        var deliveryMode = request.DeliveryMode ?? InterfaceDeliveryMode.External;
        if (!Enum.IsDefined(deliveryMode))
        {
            throw new RequestValidationException(new Dictionary<string, string[]>
            {
                [nameof(request.DeliveryMode)] = ["Unknown interface delivery mode."]
            });
        }
        return Results.Ok(await service.UpdateInterfaceAsync(
            experimentId,
            interfaceId,
            new AddExperimentInterfaceCommand(
                request.Name,
                request.Description,
                deliveryMode,
                request.StartUrl,
                request.HostedTemplateKey,
                request.VersionLabel,
                request.DefaultPresentationOrder),
            cancellationToken));
    }

    private static async Task<IResult> PublishAsync(
        Guid experimentId,
        IExperimentService service,
        CancellationToken cancellationToken) =>
        Results.Ok(await service.PublishAsync(experimentId, cancellationToken));

    private static async Task<IResult> SetGazePolicyAsync(
        Guid experimentId,
        SetGazePolicyRequest request,
        IExperimentService service,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(request.Policy))
        {
            throw new RequestValidationException(new Dictionary<string, string[]>
            {
                [nameof(request.Policy)] = ["Unknown gaze tracking policy."]
            });
        }
        return Results.Ok(await service.SetGazeTrackingPolicyAsync(
            experimentId,
            new SetGazeTrackingPolicyCommand(request.Policy),
            cancellationToken));
    }

    private static async Task<IResult> CreateAccessLinkAsync(
        Guid experimentId,
        CreateAccessLinkRequest request,
        IExperimentService service,
        CancellationToken cancellationToken)
    {
        var result = await service.CreateAccessLinkAsync(
            experimentId,
            new CreateAccessLinkCommand(request.ExpiresAt, request.IsVerification),
            cancellationToken);
        return Results.Created($"/api/admin/experiments/{experimentId}/access-links/{result.Id}", result);
    }

    private static async Task<IResult> CloseAsync(
        Guid experimentId,
        IExperimentService service,
        CancellationToken cancellationToken) =>
        Results.Ok(await service.CloseAsync(experimentId, cancellationToken));

    private static void ValidateJsonShape(string json, JsonValueKind expected, string field)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind == expected) return;
        }
        catch (JsonException) { }
        throw new RequestValidationException(new Dictionary<string, string[]>
        {
            [field] = [$"A valid JSON {expected.ToString().ToLowerInvariant()} is required."]
        });
    }
}

internal sealed record CreateExperimentRequest(
    [property: Required, StringLength(Experiment.TitleMaxLength, MinimumLength = 1)] string Title,
    [property: StringLength(Experiment.DescriptionMaxLength)] string? Description,
    bool IsPilot = false,
    bool RequiresPostTaskAssessment = false);

internal sealed record AddExperimentInterfaceRequest(
    [property: Required, StringLength(ExperimentInterface.NameMaxLength, MinimumLength = 1)] string Name,
    [property: StringLength(ExperimentInterface.DescriptionMaxLength)] string? Description,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] InterfaceDeliveryMode? DeliveryMode,
    [property: StringLength(ExperimentInterface.StartUrlMaxLength)] string? StartUrl,
    [property: StringLength(ExperimentInterface.HostedTemplateKeyMaxLength)] string? HostedTemplateKey,
    [property: Required, StringLength(ExperimentInterface.VersionLabelMaxLength, MinimumLength = 1)] string VersionLabel,
    [property: Range(1, int.MaxValue)] int DefaultPresentationOrder,
    [property: StringLength(40)] string? ConditionCode = null);

internal sealed record AddExperimentTaskRequest(
    [property: Required, StringLength(ExperimentTask.TitleMaxLength, MinimumLength = 1)] string Title,
    [property: Required, StringLength(ExperimentTask.InstructionsMaxLength, MinimumLength = 1)] string Instructions,
    [property: Range(1, int.MaxValue)] int DefaultPresentationOrder,
    TaskCompletionMode CompletionMode,
    [property: Range(0, int.MaxValue)] int? ReferenceMeaningfulActionCount = null,
    [property: Range(0, double.MaxValue)] double? ReferenceMousePathLength = null,
    [property: Range(1, int.MaxValue)] int InactivityThresholdMs = 3000,
    bool IncludeOutOfAppInInactivity = false,
    [property: Range(1, int.MaxValue)] int MinorErrorWeight = 1,
    [property: Range(1, int.MaxValue)] int MajorErrorWeight = 2,
    [property: Range(1, int.MaxValue)] int CriticalErrorWeight = 3,
    [property: Range(0, 0.499999999)] double GazeBoundaryHysteresis = 0.03,
    [property: Range(0, int.MaxValue)] int GazeMinimumStableDurationMs = 150,
    [property: Required, StringLength(ExperimentTask.ConfigurationJsonMaxLength, MinimumLength = 2)] string ReferenceStateRouteJson = "[]",
    [property: Required, StringLength(ExperimentTask.ConfigurationJsonMaxLength, MinimumLength = 2)] string ExpectedResultJson = "{}",
    [property: Required, StringLength(40, MinimumLength = 1)] string MetricAlgorithmVersion = "1.0",
    [property: StringLength(80)] string? TaskKey = null);

internal sealed record CreateAccessLinkRequest(DateTimeOffset? ExpiresAt, bool IsVerification = false);
internal sealed record SetGazePolicyRequest(
    [property: JsonConverter(typeof(JsonStringEnumConverter))] GazeTrackingPolicy Policy);
