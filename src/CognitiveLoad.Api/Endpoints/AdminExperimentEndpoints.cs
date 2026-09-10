using System.ComponentModel.DataAnnotations;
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
            new CreateExperimentCommand(request.Title, request.Description),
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
                request.DefaultPresentationOrder),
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

        var result = await service.AddTaskAsync(
            experimentId,
            interfaceId,
            new AddExperimentTaskCommand(
                request.Title,
                request.Instructions,
                request.DefaultPresentationOrder,
                request.CompletionMode),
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
            new CreateAccessLinkCommand(request.ExpiresAt),
            cancellationToken);
        return Results.Created($"/api/admin/experiments/{experimentId}/access-links/{result.Id}", result);
    }

    private static async Task<IResult> CloseAsync(
        Guid experimentId,
        IExperimentService service,
        CancellationToken cancellationToken) =>
        Results.Ok(await service.CloseAsync(experimentId, cancellationToken));
}

internal sealed record CreateExperimentRequest(
    [property: Required, StringLength(Experiment.TitleMaxLength, MinimumLength = 1)] string Title,
    [property: StringLength(Experiment.DescriptionMaxLength)] string? Description);

internal sealed record AddExperimentInterfaceRequest(
    [property: Required, StringLength(ExperimentInterface.NameMaxLength, MinimumLength = 1)] string Name,
    [property: StringLength(ExperimentInterface.DescriptionMaxLength)] string? Description,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] InterfaceDeliveryMode? DeliveryMode,
    [property: StringLength(ExperimentInterface.StartUrlMaxLength)] string? StartUrl,
    [property: StringLength(ExperimentInterface.HostedTemplateKeyMaxLength)] string? HostedTemplateKey,
    [property: Required, StringLength(ExperimentInterface.VersionLabelMaxLength, MinimumLength = 1)] string VersionLabel,
    [property: Range(1, int.MaxValue)] int DefaultPresentationOrder);

internal sealed record AddExperimentTaskRequest(
    [property: Required, StringLength(ExperimentTask.TitleMaxLength, MinimumLength = 1)] string Title,
    [property: Required, StringLength(ExperimentTask.InstructionsMaxLength, MinimumLength = 1)] string Instructions,
    [property: Range(1, int.MaxValue)] int DefaultPresentationOrder,
    TaskCompletionMode CompletionMode);

internal sealed record CreateAccessLinkRequest(DateTimeOffset? ExpiresAt);
internal sealed record SetGazePolicyRequest(
    [property: JsonConverter(typeof(JsonStringEnumConverter))] GazeTrackingPolicy Policy);
