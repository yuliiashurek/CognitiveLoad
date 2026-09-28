using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CognitiveLoad.AdminWeb.Pages;

public sealed class PilotSetupModel(IHttpClientFactory clients, IConfiguration configuration) : PageModel
{
    [BindProperty(SupportsGet = true)] public Guid ExperimentId { get; set; }
    public PilotExperiment? Experiment { get; private set; }
    public List<PilotReference> References { get; } = [];
    public string? Link { get; private set; }
    public string? Error { get; private set; }
    public string ParticipantBase => configuration["ParticipantWeb:BaseUrl"]?.TrimEnd('/') ?? "https://localhost:7016";

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (ExperimentId == Guid.Empty) return NotFound();
        var client = clients.CreateClient("CognitiveLoadApi");
        Experiment = await client.GetFromJsonAsync<PilotExperiment>($"api/admin/experiments/{ExperimentId:D}", ct);
        if (Experiment is null) return NotFound();
        foreach (var definition in Experiment.Interfaces.Where(x => x.HostedTemplateKey?.StartsWith("survey-builder-", StringComparison.Ordinal) == true))
            foreach (var task in definition.Tasks)
            {
                var setup = await client.GetFromJsonAsync<PilotReference>($"api/admin/tasks/{task.Id:D}/reference", ct);
                if (setup is not null) References.Add(setup with { ConditionCode = definition.ConditionCode });
            }
        return Page();
    }

    public async Task<IActionResult> OnPostCreateLinkAsync(bool verification, CancellationToken ct)
    {
        var client = clients.CreateClient("CognitiveLoadApi");
        using var response = await client.PostAsJsonAsync($"api/admin/experiments/{ExperimentId:D}/access-links", new { ExpiresAt = (DateTimeOffset?)null, IsVerification = verification }, ct);
        if (response.IsSuccessStatusCode)
        {
            var access = await response.Content.ReadFromJsonAsync<PilotAccessLink>(ct);
            Link = $"{ParticipantBase}/join#access={access!.RawToken}";
        }
        else
        {
            var problem = await response.Content.ReadFromJsonAsync<PilotProblem>(ct);
            Error = problem?.Detail ?? $"Не вдалося створити посилання: HTTP {(int)response.StatusCode}.";
        }
        await OnGetAsync(ct);
        return Page();
    }
}

public sealed record PilotExperiment(Guid Id, string Title, IReadOnlyList<PilotInterface> Interfaces);
public sealed record PilotInterface(Guid Id, string? ConditionCode, string? HostedTemplateKey, IReadOnlyList<PilotTask> Tasks);
public sealed record PilotTask(Guid Id, string Title);
public sealed record PilotReference(Guid ExperimentTaskId, string? ConditionCode, string Status, bool Ready,
    bool ExpectedFinalStateConfigured, bool SignificantActionsConfigured, bool ErrorRulesConfigured,
    bool NavigationStatesConfigured, int InactivityThresholdMs, Guid? ReferenceExecutionId,
    int? ReferenceActionCount, double? ReferenceMousePathLength, string? MouseCoordinateSystem,
    double? RawMousePathLength, int? ViewportWidth, int? ViewportHeight, double? DevicePixelRatio,
    DateTimeOffset? RecordedAt,
    DateTimeOffset? ConfirmedAt, IReadOnlyList<string> SignificantActionSequence,
    IReadOnlyList<string> NavigationSequence);
public sealed record PilotAccessLink(string RawToken);
public sealed record PilotProblem(string? Detail);
