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

	#region Публічні методи

	/// <summary>
	/// Реєструє маршрути HTTP-запитів для відповідних операцій застосунку.
	/// </summary>
	public static IEndpointRouteBuilder MapAdminExperimentEndpoints(this IEndpointRouteBuilder endpoints)
	{
		var group = endpoints.MapGroup("/api/admin/experiments").WithTags("Admin Experiments")
			.RequireAuthorization("Administrator");
		endpoints.MapGet("/api/admin/workload-models", HistoryAsync).RequireAuthorization("Administrator");
		group.MapPost("/", CreateAsync);
		group.MapPost("/definition", ApplyAsync);
		group.MapPost("/{experimentId:guid}/definition/preview", PreviewAsync);
		group.MapPost("/{experimentId:guid}/definition", Apply2Async);
		group.MapGet("/", ListAsync);
		group.MapGet("/{experimentId:guid}", GetAsync).WithName("GetExperimentById");
		group.MapPut("/{experimentId:guid}", UpdateAsync);
		group.MapDelete("/{experimentId:guid}", DeleteAsync);
		group.MapPost("/{experimentId:guid}/interfaces", AddInterfaceAsync);
		group.MapPut("/{experimentId:guid}/interfaces/{interfaceId:guid}", UpdateInterfaceAsync);
		group.MapPut("/{experimentId:guid}/gaze-policy", SetGazePolicyAsync);
		group.MapPut("/{experimentId:guid}/assessment-policy", SetAssessmentPolicyAsync);
		group.MapPost("/{experimentId:guid}/interfaces/{interfaceId:guid}/tasks", AddTaskAsync);
		group.MapPut("/{experimentId:guid}/tasks/{taskId:guid}/presentation", ReviseTaskPresentationAsync);
		group.MapPost("/{experimentId:guid}/tasks/{taskId:guid}/steps", AddTaskStepAsync);
		group.MapPut("/{experimentId:guid}/tasks/{taskId:guid}/steps/{stepId:guid}", UpdateTaskStepAsync);
		group.MapDelete("/{experimentId:guid}/tasks/{taskId:guid}/steps/{stepId:guid}", DeleteTaskStepAsync);
		group.MapPost("/{experimentId:guid}/publish", PublishAsync);
		group.MapPost("/{experimentId:guid}/access-links", CreateAccessLinkAsync);
		group.MapPost("/{experimentId:guid}/close", CloseAsync);
		endpoints.MapGet("/api/admin/tasks/{taskId:guid}/reference", Get2Async);
		endpoints.MapPost("/api/admin/tasks/{taskId:guid}/reference", RecordAsync);
		endpoints.MapPost("/api/admin/tasks/{taskId:guid}/reference/from-execution/{taskExecutionId:guid}",
			RecordFromExecutionAsync);
		endpoints.MapPost("/api/admin/tasks/{taskId:guid}/reference/{referenceId:guid}/confirm", ConfirmAsync);
		endpoints.MapGet("/api/admin/hosted-templates", HandleRequest).WithTags("Admin Experiments");
		return endpoints;
	}

	#endregion


	#region Приватні методи

	private static async Task<IResult> CreateAsync(CreateExperimentRequest request, IExperimentService service,
		CancellationToken cancellationToken)
	{
		RequestValidator.Validate(request);
		var result = await service.CreateAsync(new CreateExperimentCommand(request.Title, request.Description,
			request.IsPilot, request.RequiresPostTaskAssessment, request.IsPublic, request.AllowRepeatParticipation),
				cancellationToken);
		return Results.CreatedAtRoute("GetExperimentById", new { experimentId = result.Id }, result);
	}

	private static async Task<IResult> GetAsync(Guid experimentId, IExperimentService service,
		CancellationToken cancellationToken)
	{
		return Results.Ok(await service.GetAsync(experimentId, cancellationToken));
	}

	private static async Task<IResult> ListAsync(IExperimentService service, CancellationToken cancellationToken)
	{
		return Results.Ok(await service.ListAsync(cancellationToken));
	}

	private static async Task<IResult> UpdateAsync(Guid experimentId, UpdateExperimentRequest request,
		IExperimentService service, CancellationToken cancellationToken)
	{
		RequestValidator.Validate(request);
		if (!Enum.IsDefined(request.GazeTrackingPolicy) || !Enum.IsDefined(request.PostTaskAssessmentPolicy))
		{
			throw new RequestValidationException(new Dictionary<string,
				string[]> { [nameof(request.GazeTrackingPolicy)] = ["Unknown experiment policy."] });
		}

		return Results.Ok(await service.UpdateAsync(experimentId, new UpdateExperimentCommand(request.Title,
			request.Description, request.GazeTrackingPolicy, request.PostTaskAssessmentPolicy, request.IsPublic,
			request.AllowRepeatParticipation), cancellationToken));
	}

	private static async Task<IResult> DeleteAsync(Guid experimentId, IExperimentService service,
		CancellationToken cancellationToken)
	{
		await service.DeleteAsync(experimentId, cancellationToken);
		return Results.NoContent();
	}

	private static async Task<IResult> AddInterfaceAsync(Guid experimentId, AddExperimentInterfaceRequest request,
		IExperimentService service, CancellationToken cancellationToken)
	{
		RequestValidator.Validate(request);
		var deliveryMode = request.DeliveryMode ?? InterfaceDeliveryMode.External;
		if (!Enum.IsDefined(deliveryMode))
		{
			throw new RequestValidationException(new Dictionary<string,
				string[]> { [nameof(request.DeliveryMode)] = ["Unknown interface delivery mode."] });
		}

		var result = await service.AddInterfaceAsync(experimentId, new AddExperimentInterfaceCommand(request.Name,
			request.Description, deliveryMode, request.StartUrl, request.HostedTemplateKey, request.VersionLabel,
			request.DefaultPresentationOrder, request.ConditionCode, request.AllowedOrigin, request.TrackingEnabled),
				cancellationToken);
		return Results.Ok(result);
	}

	private static async Task<IResult> AddTaskAsync(Guid experimentId, Guid interfaceId,
		AddExperimentTaskRequest request, IExperimentService service, CancellationToken cancellationToken)
	{
		RequestValidator.Validate(request);
		if (!Enum.IsDefined(request.CompletionMode) || !Enum.IsDefined(request.InstructionMode))
		{
			throw new RequestValidationException(new Dictionary<string,
				string[]> { [nameof(request.CompletionMode)] = ["Unknown task completion mode."] });
		}

		ValidateJsonShape(request.ReferenceStateRouteJson, JsonValueKind.Array,
			nameof(request.ReferenceStateRouteJson));
		ValidateJsonShape(request.ExpectedResultJson, JsonValueKind.Object, nameof(request.ExpectedResultJson));
		ValidateJsonShape(request.CompletionRuleJson, JsonValueKind.Object, nameof(request.CompletionRuleJson));
		ValidateJsonShape(request.SignificantActionsJson, JsonValueKind.Array, nameof(request.SignificantActionsJson));
		ValidateJsonShape(request.ErrorDefinitionsJson, JsonValueKind.Array, nameof(request.ErrorDefinitionsJson));
		if (!Enum.IsDefined(request.CompletionRuleType))
		{
			throw new RequestValidationException(new Dictionary<string,
				string[]> { [nameof(request.CompletionRuleType)] = ["Unknown completion rule type."] });
		}

		var result = await service.AddTaskAsync(experimentId, interfaceId, new AddExperimentTaskCommand(request.Title,
			request.Instructions, request.DefaultPresentationOrder, request.CompletionMode,
			request.ReferenceMeaningfulActionCount, request.ReferenceMousePathLength, request.InactivityThresholdMs,
			request.IncludeOutOfAppInInactivity, request.MinorErrorWeight, request.MajorErrorWeight,
			request.CriticalErrorWeight, request.GazeBoundaryHysteresis, request.GazeMinimumStableDurationMs,
			request.ReferenceStateRouteJson, request.ExpectedResultJson, request.MetricAlgorithmVersion,
			request.TaskKey, request.CompletionRuleType, request.CompletionRuleJson, request.SignificantActionsJson,
			request.ErrorDefinitionsJson, request.InstructionMode), cancellationToken);
		return Results.Ok(result);
	}

	private static async Task<IResult> AddTaskStepAsync(Guid experimentId, Guid taskId,
		UpsertExperimentTaskStepRequest request, IExperimentService service, CancellationToken ct)
	{
		RequestValidator.Validate(request);
		return Results.Ok(await service.AddTaskStepAsync(experimentId, taskId,
			new UpsertExperimentTaskStepCommand(request.Order,
			request.Instruction, request.IsRequired), ct));
	}

	private static async Task<IResult> ReviseTaskPresentationAsync(Guid experimentId, Guid taskId,
		ReviseExperimentTaskPresentationRequest request, IExperimentService service, CancellationToken ct)
	{
		RequestValidator.Validate(request);
		if (MatchesReviseTaskPresentationCondition(request))
		{
			throw new RequestValidationException(new Dictionary<string,
				string[]> { [nameof(request.Steps)] = ["Every existing step requires one valid text value."] });
		}

		return Results.Ok(await service.ReviseTaskPresentationAsync(experimentId, taskId,
			new ReviseExperimentTaskPresentationCommand(request.Title, request.Instructions,
			request.Steps.ToDictionary(GetId,
			GetInstruction)), ct));
	}

	private static async Task<IResult> UpdateTaskStepAsync(Guid experimentId, Guid taskId, Guid stepId,
		UpsertExperimentTaskStepRequest request, IExperimentService service, CancellationToken ct)
	{
		RequestValidator.Validate(request);
		return Results.Ok(await service.UpdateTaskStepAsync(experimentId, taskId, stepId,
			new UpsertExperimentTaskStepCommand(request.Order,
			request.Instruction, request.IsRequired), ct));
	}

	private static async Task<IResult> DeleteTaskStepAsync(Guid experimentId, Guid taskId, Guid stepId,
		IExperimentService service, CancellationToken ct)
	{
		return Results.Ok(await service.DeleteTaskStepAsync(experimentId, taskId, stepId, ct));
	}

	private static async Task<IResult> UpdateInterfaceAsync(Guid experimentId, Guid interfaceId,
		AddExperimentInterfaceRequest request, IExperimentService service, CancellationToken cancellationToken)
	{
		RequestValidator.Validate(request);
		var deliveryMode = request.DeliveryMode ?? InterfaceDeliveryMode.External;
		if (!Enum.IsDefined(deliveryMode))
		{
			throw new RequestValidationException(new Dictionary<string,
				string[]> { [nameof(request.DeliveryMode)] = ["Unknown interface delivery mode."] });
		}

		return Results.Ok(await service.UpdateInterfaceAsync(experimentId, interfaceId,
			new AddExperimentInterfaceCommand(request.Name,
			request.Description, deliveryMode, request.StartUrl, request.HostedTemplateKey, request.VersionLabel,
			request.DefaultPresentationOrder, null, request.AllowedOrigin, request.TrackingEnabled),
				cancellationToken));
	}

	private static async Task<IResult> PublishAsync(Guid experimentId, IExperimentService service,
		CancellationToken cancellationToken)
	{
		return Results.Ok(await service.PublishAsync(experimentId, cancellationToken));
	}

	private static async Task<IResult> SetGazePolicyAsync(Guid experimentId, SetGazePolicyRequest request,
		IExperimentService service, CancellationToken cancellationToken)
	{
		if (!Enum.IsDefined(request.Policy))
		{
			throw new RequestValidationException(new Dictionary<string,
				string[]> { [nameof(request.Policy)] = ["Unknown gaze tracking policy."] });
		}

		return Results.Ok(await service.SetGazeTrackingPolicyAsync(experimentId,
			new SetGazeTrackingPolicyCommand(request.Policy), cancellationToken));
	}

	private static async Task<IResult> SetAssessmentPolicyAsync(Guid experimentId, SetAssessmentPolicyRequest request,
		IExperimentService service, CancellationToken cancellationToken)
	{
		if (!Enum.IsDefined(request.Policy))
		{
			throw new RequestValidationException(new Dictionary<string,
				string[]> { [nameof(request.Policy)] = ["Unknown assessment policy."] });
		}

		return Results.Ok(await service.SetPostTaskAssessmentPolicyAsync(experimentId,
			new SetPostTaskAssessmentPolicyCommand(request.Policy), cancellationToken));
	}

	private static async Task<IResult> CreateAccessLinkAsync(Guid experimentId, CreateAccessLinkRequest request,
		IExperimentService service, CancellationToken cancellationToken)
	{
		var result = await service.CreateAccessLinkAsync(experimentId, new CreateAccessLinkCommand(request.ExpiresAt,
			request.IsVerification), cancellationToken);
		return Results.Created($"/api/admin/experiments/{experimentId}/access-links/{result.Id}", result);
	}

	private static async Task<IResult> CloseAsync(Guid experimentId, IExperimentService service,
		CancellationToken cancellationToken)
	{
		return Results.Ok(await service.CloseAsync(experimentId, cancellationToken));
	}

	private static void ValidateJsonShape(string json, JsonValueKind expected, string field)
	{
		try
		{
			using var document = JsonDocument.Parse(json);
			if (document.RootElement.ValueKind == expected)
			{
				return;
			}
		}
		catch (JsonException)
		{
		}

		throw new RequestValidationException(new Dictionary<string,
			string[]> { [field] = [$"A valid JSON {expected.ToString().ToLowerInvariant()} is required."] });
	}

	private static bool AnyReviseTaskPresentation(ReviseExperimentTaskStepTextRequest step)
	{
		return step.Id == Guid.Empty || string.IsNullOrWhiteSpace(step.Instruction)
			|| step.Instruction.Length > ExperimentTaskStep.InstructionMaxLength;
	}

	private static Guid GetId(ReviseExperimentTaskStepTextRequest step)
	{
		return step.Id;
	}

	private static bool MatchesReviseTaskPresentationCondition(ReviseExperimentTaskPresentationRequest request)
	{
		return request.Steps.Count == 0 || request.Steps.Any(AnyReviseTaskPresentation)
			|| request.Steps.Select(GetId).Distinct().Count() != request.Steps.Count;
	}

	private static string GetInstruction(ReviseExperimentTaskStepTextRequest step)
	{
		return step.Instruction;
	}

	private static async Task<IResult> HistoryAsync(System.Security.Claims.ClaimsPrincipal user,
		Application.Analytics.IWorkloadTrainingService training, CancellationToken ct)
	{
		return Results.Ok(await training.HistoryAsync(Guid.Parse(user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value),
			ct));
	}

	private static async Task<IResult> ApplyAsync(ApplyDefinitionRequest request,
		System.Security.Claims.ClaimsPrincipal user, IExperimentDefinitionService service, CancellationToken ct)
	{
		var result1 = await service.ApplyAsync(null, request, user, ct);
		return result1.ToHttpResult();
	}

	private static async Task<IResult> PreviewAsync(Guid experimentId, ExperimentDefinition request,
		System.Security.Claims.ClaimsPrincipal user, IExperimentDefinitionService service, CancellationToken ct)
	{
		var result2 = await service.PreviewAsync(experimentId, request, user, ct);
		return result2.ToHttpResult();
	}

	private static async Task<IResult> Apply2Async(Guid experimentId, ApplyDefinitionRequest request,
		System.Security.Claims.ClaimsPrincipal user, IExperimentDefinitionService service, CancellationToken ct)
	{
		var result3 = await service.ApplyAsync(experimentId, request, user, ct);
		return result3.ToHttpResult();
	}

	private static Task<ReferenceSetupView> Get2Async(Guid taskId, IReferenceSetupService service, CancellationToken ct)
	{
		return service.GetAsync(taskId, ct);
	}

	private static Task<ReferenceSetupView> RecordAsync(Guid taskId, RecordReferenceCommand command,
		IReferenceSetupService service, CancellationToken ct)
	{
		return service.RecordAsync(taskId, command, ct);
	}

	private static Task<ReferenceSetupView> RecordFromExecutionAsync(Guid taskId, Guid taskExecutionId,
		IReferenceSetupService service, CancellationToken ct)
	{
		return service.RecordFromExecutionAsync(taskId, taskExecutionId, ct);
	}

	private static Task<ReferenceSetupView> ConfirmAsync(Guid taskId, Guid referenceId, IReferenceSetupService service,
		CancellationToken ct)
	{
		return service.ConfirmAsync(taskId, referenceId, ct);
	}

	private static IResult HandleRequest(IHostedTemplateRegistry registry)
	{
		return Results.Ok(registry.List());
	}

	#endregion
}

internal record CreateExperimentRequest([property: Required, StringLength(Experiment.TitleMaxLength,
	MinimumLength = 1)] string Title,
	[property: StringLength(Experiment.DescriptionMaxLength)] string? Description, bool IsPilot = false,
	bool RequiresPostTaskAssessment = false, bool IsPublic = false, bool AllowRepeatParticipation = false);
internal sealed record UpdateExperimentRequest([property: Required, StringLength(Experiment.TitleMaxLength,
	MinimumLength = 1)] string Title,
	[property: StringLength(Experiment.DescriptionMaxLength)] string? Description,
	[property: JsonConverter(typeof(JsonStringEnumConverter))] GazeTrackingPolicy GazeTrackingPolicy,
	[property: JsonConverter(typeof(JsonStringEnumConverter))] PostTaskAssessmentPolicy PostTaskAssessmentPolicy,
	bool IsPublic = false, bool AllowRepeatParticipation = false);
internal sealed record AddExperimentInterfaceRequest([property: Required,
	StringLength(ExperimentInterface.NameMaxLength, MinimumLength = 1)] string Name,
	[property: StringLength(ExperimentInterface.DescriptionMaxLength)] string? Description,
	[property: JsonConverter(typeof(JsonStringEnumConverter))] InterfaceDeliveryMode? DeliveryMode,
	[property: StringLength(ExperimentInterface.StartUrlMaxLength)] string? StartUrl,
	[property: StringLength(ExperimentInterface.HostedTemplateKeyMaxLength)] string? HostedTemplateKey,
	[property: Required, StringLength(ExperimentInterface.VersionLabelMaxLength,
		MinimumLength = 1)] string VersionLabel,
	[property: Range(1, int.MaxValue)] int DefaultPresentationOrder,
	[property: StringLength(40)] string? ConditionCode = null,
	[property: StringLength(ExperimentInterface.AllowedOriginMaxLength)] string? AllowedOrigin = null,
	bool TrackingEnabled = true);
internal sealed record AddExperimentTaskRequest([property: Required, StringLength(ExperimentTask.TitleMaxLength,
	MinimumLength = 1)] string Title,
	[property: Required, StringLength(ExperimentTask.InstructionsMaxLength, MinimumLength = 1)] string Instructions,
	[property: Range(1, int.MaxValue)] int DefaultPresentationOrder, TaskCompletionMode CompletionMode,
	[property: Range(0, int.MaxValue)] int? ReferenceMeaningfulActionCount = null,
	[property: Range(0, double.MaxValue)] double? ReferenceMousePathLength = null,
	[property: Range(1, int.MaxValue)] int InactivityThresholdMs = 3000, bool IncludeOutOfAppInInactivity = false,
	[property: Range(1, int.MaxValue)] int MinorErrorWeight = 1,
	[property: Range(1, int.MaxValue)] int MajorErrorWeight = 2,
	[property: Range(1, int.MaxValue)] int CriticalErrorWeight = 3,
	[property: Range(0, 0.499999999)] double GazeBoundaryHysteresis = 0.03,
	[property: Range(0, int.MaxValue)] int GazeMinimumStableDurationMs = 150,
	[property: Required, StringLength(ExperimentTask.ConfigurationJsonMaxLength,
		MinimumLength = 2)] string ReferenceStateRouteJson = "[]",
	[property: Required, StringLength(ExperimentTask.ConfigurationJsonMaxLength,
		MinimumLength = 2)] string ExpectedResultJson = "{}",
	[property: Required, StringLength(40, MinimumLength = 1)] string MetricAlgorithmVersion = "1.0",
	[property: StringLength(80)] string? TaskKey = null,
	[property: JsonConverter(typeof(JsonStringEnumConverter))] TaskCompletionRuleType CompletionRuleType = TaskCompletionRuleType.Manual,
	[property: Required, StringLength(ExperimentTask.ConfigurationJsonMaxLength,
		MinimumLength = 2)] string CompletionRuleJson = "{}",
	[property: Required, StringLength(ExperimentTask.ConfigurationJsonMaxLength,
		MinimumLength = 2)] string SignificantActionsJson = "[]",
	[property: Required, StringLength(ExperimentTask.ConfigurationJsonMaxLength,
		MinimumLength = 2)] string ErrorDefinitionsJson = "[]",
	[property: JsonConverter(typeof(JsonStringEnumConverter))] TaskInstructionMode InstructionMode = TaskInstructionMode.FullTask);
internal sealed record UpsertExperimentTaskStepRequest([property: Range(1, int.MaxValue)] int Order,
	[property: Required, StringLength(ExperimentTaskStep.InstructionMaxLength, MinimumLength = 1)] string Instruction,
	bool IsRequired = true);
internal sealed record ReviseExperimentTaskPresentationRequest([property: Required,
	StringLength(ExperimentTask.TitleMaxLength, MinimumLength = 1)] string Title,
	[property: Required, StringLength(ExperimentTask.InstructionsMaxLength, MinimumLength = 1)] string Instructions,
	[property: Required, MinLength(1)] IReadOnlyList<ReviseExperimentTaskStepTextRequest> Steps);
internal record ReviseExperimentTaskStepTextRequest(Guid Id, string Instruction);
internal record CreateAccessLinkRequest(DateTimeOffset? ExpiresAt, bool IsVerification = false);
internal record SetGazePolicyRequest([property: JsonConverter(typeof(JsonStringEnumConverter))] GazeTrackingPolicy Policy);
internal record SetAssessmentPolicyRequest([property: JsonConverter(typeof(JsonStringEnumConverter))] PostTaskAssessmentPolicy Policy);
