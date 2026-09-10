using System.ComponentModel.DataAnnotations;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CognitiveLoad.AdminWeb.Pages;

public sealed class IndexModel(IHttpClientFactory clients) : PageModel
{
    [BindProperty]
    public AddInterfaceInput Input { get; set; } = new();

    public IReadOnlyList<HostedTemplateOption> HostedTemplates { get; private set; } = [];

    public string? ResultMessage { get; private set; }
    public string? ParticipantLink { get; private set; }

    [BindProperty]
    public DemoExperimentInput Demo { get; set; } = new();

    public async Task OnGetAsync(CancellationToken cancellationToken) =>
        await LoadTemplatesAsync(cancellationToken);

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        await LoadTemplatesAsync(cancellationToken);
        RemoveModelState(nameof(Demo));
        if (!ModelState.IsValid) return Page();

        var body = new
            {
                Input.Name,
                Input.Description,
                Input.DeliveryMode,
                StartUrl = Input.DeliveryMode == "External" ? Input.StartUrl : null,
                HostedTemplateKey = Input.DeliveryMode == "Hosted" ? Input.HostedTemplateKey : null,
                Input.VersionLabel,
                Input.DefaultPresentationOrder
            };
        var path = Input.InterfaceId is null
            ? $"api/admin/experiments/{Input.ExperimentId:D}/interfaces"
            : $"api/admin/experiments/{Input.ExperimentId:D}/interfaces/{Input.InterfaceId:D}";
        using var request = new HttpRequestMessage(
            Input.InterfaceId is null ? HttpMethod.Post : HttpMethod.Put,
            path)
        {
            Content = JsonContent.Create(body)
        };
        using var response = await clients.CreateClient("CognitiveLoadApi")
            .SendAsync(request, cancellationToken);
        if (response.IsSuccessStatusCode)
        {
            ResultMessage = $"{Input.DeliveryMode} interface {(Input.InterfaceId is null ? "added to" : "updated in")} the draft Experiment.";
            ModelState.Clear();
            Input = new();
            return Page();
        }

        var problem = await response.Content.ReadFromJsonAsync<ProblemView>(cancellationToken);
        ModelState.AddModelError(string.Empty, problem?.Detail ?? $"API returned HTTP {(int)response.StatusCode}.");
        return Page();
    }

    public async Task<IActionResult> OnPostCreateDemoAsync(CancellationToken cancellationToken)
    {
        await LoadTemplatesAsync(cancellationToken);
        ModelState.Clear();
        if (string.IsNullOrWhiteSpace(Demo.Title)) ModelState.AddModelError("Demo.Title", "Вкажіть назву experiment.");
        if (!ModelState.IsValid) return Page();
        var client = clients.CreateClient("CognitiveLoadApi");
        try
        {
            var experiment = await PostAsync<ExperimentSetupView>(client, "api/admin/experiments", new { Demo.Title, Demo.Description }, cancellationToken);
            await PutAsync(client, $"api/admin/experiments/{experiment.Id:D}/gaze-policy", new { Policy = Demo.GazePolicy }, cancellationToken);
            var withInterface = await PostAsync<ExperimentSetupView>(client, $"api/admin/experiments/{experiment.Id:D}/interfaces", new
            {
                Name = "Демонстраційний інтерфейс", Description = "Безпечний Hosted interface для перевірки mouse, DOM та gaze telemetry.",
                DeliveryMode = "Hosted", StartUrl = (string?)null, HostedTemplateKey = "cognitive-load-demo-v1", VersionLabel = "v1", DefaultPresentationOrder = 1
            }, cancellationToken);
            var interfaceId = withInterface.Interfaces.Single().Id;
            await PostAsync<ExperimentSetupView>(client, $"api/admin/experiments/{experiment.Id:D}/interfaces/{interfaceId:D}/tasks", new
            {
                Title = "Ознайомтеся з інтерфейсом", Instructions = "Оберіть робоче середовище, змініть тривалість, додайте пункт і прокрутіть сторінку донизу.",
                DefaultPresentationOrder = 1, CompletionMode = 1
            }, cancellationToken);
            await PostAsync<ExperimentSetupView>(client, $"api/admin/experiments/{experiment.Id:D}/publish", new { }, cancellationToken);
            var access = await PostAsync<AccessLinkView>(client, $"api/admin/experiments/{experiment.Id:D}/access-links", new { ExpiresAt = (DateTimeOffset?)null }, cancellationToken);
            var participantBase = HttpContext.RequestServices.GetRequiredService<IConfiguration>()["ParticipantWeb:BaseUrl"]?.TrimEnd('/') ?? "https://localhost:7016";
            ParticipantLink = $"{participantBase}/join#access={access.RawToken}";
            ResultMessage = "Demo experiment створено, опубліковано та готово до проходження.";
        }
        catch (Exception error)
        {
            ModelState.AddModelError(string.Empty, error.Message);
        }
        return Page();
    }

    private void RemoveModelState(string prefix)
    {
        foreach (var key in ModelState.Keys.Where(key => key.Equals(prefix, StringComparison.OrdinalIgnoreCase)
                     || key.StartsWith(prefix + ".", StringComparison.OrdinalIgnoreCase)).ToArray())
            ModelState.Remove(key);
    }

    private static async Task<T> PostAsync<T>(HttpClient client, string path, object body, CancellationToken ct) =>
        await SendAsync<T>(client, new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) }, ct);
    private static async Task PutAsync(HttpClient client, string path, object body, CancellationToken ct) =>
        _ = await SendAsync<ExperimentSetupView>(client, new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body) }, ct);
    private static async Task<T> SendAsync<T>(HttpClient client, HttpRequestMessage request, CancellationToken ct)
    {
        using (request)
        {
            using var response = await client.SendAsync(request, ct);
            if (response.IsSuccessStatusCode) return (await response.Content.ReadFromJsonAsync<T>(ct))!;
            var problem = await response.Content.ReadFromJsonAsync<ProblemView>(ct);
            throw new InvalidOperationException(problem?.Detail ?? $"API returned HTTP {(int)response.StatusCode}.");
        }
    }

    private async Task LoadTemplatesAsync(CancellationToken cancellationToken)
    {
        HostedTemplates = await clients.CreateClient("CognitiveLoadApi")
            .GetFromJsonAsync<HostedTemplateOption[]>("api/admin/hosted-templates", cancellationToken)
            ?? [];
    }
}

public sealed class AddInterfaceInput
{
    [Required]
    public Guid ExperimentId { get; set; }

    public Guid? InterfaceId { get; set; }

    [Required, StringLength(200)]
    public string Name { get; set; } = string.Empty;

    [StringLength(4000)]
    public string? Description { get; set; }

    [Required]
    public string DeliveryMode { get; set; } = "External";

    [StringLength(2048)]
    public string? StartUrl { get; set; }

    [StringLength(100)]
    public string? HostedTemplateKey { get; set; }

    [Required, StringLength(100)]
    public string VersionLabel { get; set; } = "v1";

    [Range(1, int.MaxValue)]
    public int DefaultPresentationOrder { get; set; } = 1;
}

public sealed record HostedTemplateOption(string Key, string DisplayName, string Version);
public sealed record ProblemView(string? Detail);
public sealed class DemoExperimentInput
{
    [Required, StringLength(300)] public string Title { get; set; } = "Дослідження взаємодії з вебінтерфейсом";
    [StringLength(4000)] public string? Description { get; set; } = "Виконайте коротке завдання, поки система фіксує privacy-safe взаємодії та приблизний напрямок погляду.";
    [Required] public string GazePolicy { get; set; } = "Required";
}
public sealed record ExperimentSetupView(Guid Id, IReadOnlyList<InterfaceSetupView> Interfaces);
public sealed record InterfaceSetupView(Guid Id);
public sealed record AccessLinkView(string RawToken);
