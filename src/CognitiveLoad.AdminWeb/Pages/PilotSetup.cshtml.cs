using System.Net.Http.Json;
using CognitiveLoad.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CognitiveLoad.AdminWeb.Pages;

public class PilotSetupModel(IHttpClientFactory clients, IConfiguration configuration) : PageModel
{
	[BindProperty(SupportsGet = true)]
	public Guid ExperimentId { get; set; }
	public PilotExperiment? Experiment { get; private set; }
	public ExperimentDatasetPreview? Dataset { get; private set; }
	public List<PilotReference> References { get; } = [];
	public string? Link { get; private set; }
	public string? Error { get; private set; }
	public string ParticipantBase => configuration["ParticipantWeb:BaseUrl"]?.TrimEnd('/') ?? "https://localhost:7016";
	public string GazePolicyName => Experiment?.GazeTrackingPolicy switch
	{
		1 => "Вимкнене",
		2 => "Необов’язкове",
		3 => "Обов’язкове",
		_ => "-"
	};


	#region Публічні методи

	/// <summary>
	/// Готує дані для відображення сторінки.
	/// </summary>
	public async Task<IActionResult> OnGetAsync(CancellationToken ct)
	{
		if (ExperimentId == Guid.Empty)
		{
			return NotFound();
		}

		var client = clients.CreateClient("CognitiveLoadApi");
		Experiment = await client.GetFromJsonAsync<PilotExperiment>($"api/admin/experiments/{ExperimentId:D}", ct);
		if (Experiment is null)
		{
			return NotFound();
		}

		foreach (var definition in Experiment.Interfaces)
		{
			foreach (var task in definition.Tasks)
			{
				var setup = await client.GetFromJsonAsync<PilotReference>($"api/admin/tasks/{task.Id:D}/reference", ct);
				if (setup is not null)
				{
					References.Add(setup with { ConditionCode = definition.ConditionCode });
				}
			}
		}

		Dataset = await client.GetFromJsonAsync<ExperimentDatasetPreview>($"api/admin/experiments/{ExperimentId:D}/dataset?population=All",
			ct);
		return Page();
	}

	/// <summary>
	/// Створює посилання доступу до експерименту.
	/// </summary>
	public async Task<IActionResult> OnPostCreateLinkAsync(bool verification, Guid? interfaceId, CancellationToken ct)
	{
		var client = clients.CreateClient("CognitiveLoadApi");
		using var response = await client.PostAsJsonAsync($"api/admin/experiments/{ExperimentId:D}/access-links",
			new { ExpiresAt = (DateTimeOffset? )null, IsVerification = verification }, ct);
		if (response.IsSuccessStatusCode)
		{
			var access = await response.Content.ReadFromJsonAsync<PilotAccessLink>(ct);
			var selection = verification && interfaceId.HasValue ? $"&interfaceId={interfaceId.Value:D}" : "";
			return Redirect($"{ParticipantBase}/join?mode={(verification ? "reference" : "participant")}&experimentId={ExperimentId:D}{selection}#access={access!.RawToken}");
		}
		else
		{
			var problem = await response.Content.ReadFromJsonAsync<PilotProblem>(ct);
			Error = problem?.Detail ?? $"Не вдалося створити посилання HTTP {(int)response.StatusCode}.";
		}

		await OnGetAsync(ct);
		return Page();
	}

	/// <summary>
	/// Підтверджує вибране еталонне проходження.
	/// </summary>
	public async Task<IActionResult> OnPostConfirmReferenceAsync(Guid taskId, Guid referenceId, CancellationToken ct)
	{
		var client = clients.CreateClient("CognitiveLoadApi");
		using var response = await client.PostAsJsonAsync($"api/admin/tasks/{taskId:D}/reference/{referenceId:D}/confirm",
			new { }, ct);
		if (!response.IsSuccessStatusCode)
		{
			var problem = await response.Content.ReadFromJsonAsync<PilotProblem>(ct);
			Error = problem?.Detail ?? "Не вдалося підтвердити еталон.";
		}

		await OnGetAsync(ct);
		return Page();
	}

	#endregion
}

public record PilotExperiment(Guid Id, string Title, string? Description, int Status, int GazeTrackingPolicy,
	IReadOnlyList<PilotInterface> Interfaces, bool IsPilot, bool RequiresPostTaskAssessment);
public record PilotInterface(Guid Id, string Name, string? ConditionCode, string? HostedTemplateKey,
	string VersionLabel, IReadOnlyList<PilotTask> Tasks, int DeliveryMode, string? StartUrl, string? AllowedOrigin,
	bool TrackingEnabled);
public record PilotTask(Guid Id, string Title, string Instructions, string? TaskKey, int InstructionMode,
	IReadOnlyList<PilotTaskStep> Steps);
public record PilotTaskStep(Guid Id, int Order, string Instruction, bool IsRequired);
public sealed record PilotReference(Guid ExperimentTaskId, string? ConditionCode, string Status, bool Ready,
	string InterfaceVersion, string ReferenceProtocolVersion, bool ExpectedFinalStateConfigured,
	bool SignificantActionsConfigured, bool ErrorRulesConfigured, bool NavigationStatesConfigured,
	int InactivityThresholdMs, Guid? ReferenceExecutionId, int? ReferenceActionCount, double? ReferenceMousePathLength,
	string? MouseCoordinateSystem, double? RawMousePathLength, int? ViewportWidth, int? ViewportHeight,
	double? DevicePixelRatio, DateTimeOffset? RecordedAt, DateTimeOffset? ConfirmedAt,
	IReadOnlyList<string> SignificantActionSequence, IReadOnlyList<string> NavigationSequence,
	IReadOnlyList<PilotReferenceStepStatus>? StepStatuses);
public record PilotReferenceStepStatus(Guid TaskStepId, int Order, string Instruction, string Status,
	int ReadyPathCount, bool HasConfirmedSignature);
public sealed record PilotAccessLink(string RawToken);
public record PilotProblem(string? Detail);
