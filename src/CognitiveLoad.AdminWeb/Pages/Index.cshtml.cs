using System.ComponentModel.DataAnnotations;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using CognitiveLoad.Contracts;

namespace CognitiveLoad.AdminWeb.Pages;

public sealed class IndexModel(IHttpClientFactory clients, IWebHostEnvironment environment) : PageModel
{
    [BindProperty]
    public AddInterfaceInput Input { get; set; } = new();

    public IReadOnlyList<HostedTemplateOption> HostedTemplates { get; private set; } = [];
    public IReadOnlyList<MetricsReviewSummaryView> RecentMetrics { get; private set; } = [];
    public IReadOnlyList<ExperimentListItem> Experiments { get; private set; } = [];
    public bool IsDevelopment => environment.IsDevelopment();

    public string? ResultMessage { get; private set; }
    public string? ParticipantLink { get; private set; }

    [BindProperty]
    public DemoExperimentInput Demo { get; set; } = new();

    [BindProperty]
    public SurveyPilotExperimentInput SurveyPilot { get; set; } = new();

    public async Task OnGetAsync(CancellationToken cancellationToken) =>
        await LoadTemplatesAsync(cancellationToken);

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        await LoadTemplatesAsync(cancellationToken);
        RemoveModelState(nameof(Demo));
        RemoveModelState(nameof(SurveyPilot));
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

    public async Task<IActionResult> OnPostCreateMetricDemoAsync(CancellationToken cancellationToken)
    {
        if (!environment.IsDevelopment()) return NotFound();
        await LoadTemplatesAsync(cancellationToken);
        ModelState.Clear();
        var client = clients.CreateClient("CognitiveLoadApi");
        try
        {
            var experiment = await PostAsync<ExperimentSetupView>(client, "api/admin/experiments", new
            {
                Title = "Перевірка розрахунку метрик",
                Description = "Контрольний Development experiment для ручної перевірки восьми кандидатних показників."
            }, cancellationToken);
            await PutAsync(client, $"api/admin/experiments/{experiment.Id:D}/gaze-policy", new { Policy = "Required" }, cancellationToken);
            var withInterface = await PostAsync<ExperimentSetupView>(client, $"api/admin/experiments/{experiment.Id:D}/interfaces", new
            {
                Name = "Обробка заявки", Description = "Локальний контрольований інтерфейс для verification метрик.",
                DeliveryMode = "Hosted", StartUrl = (string?)null, HostedTemplateKey = "metric-verification-v1", VersionLabel = "1.0.0", DefaultPresentationOrder = 1
            }, cancellationToken);
            var interfaceId = withInterface.Interfaces.Single().Id;
            await PostAsync<ExperimentSetupView>(client, $"api/admin/experiments/{experiment.Id:D}/interfaces/{interfaceId:D}/tasks", new
            {
                Title = "Обробіть заявку A-104",
                Instructions = "Знайдіть заявку A-104. Відкрийте її, установіть пріоритет “High”, категорію “Technical”, увімкніть “Потребує перевірки”, введіть у поле коментаря текст “Перевірено”, прокрутіть сторінку вниз і збережіть заявку.",
                DefaultPresentationOrder = 1, CompletionMode = 1,
                ReferenceMeaningfulActionCount = 6, ReferenceMousePathLength = 1000.0, InactivityThresholdMs = 3000,
                ReferenceStateRouteJson = "[\"RequestList\",\"RequestEdit\",\"TaskCompleted\"]",
                ExpectedResultJson = "{\"request\":\"A-104\",\"priority\":\"High\",\"category\":\"Technical\",\"requiresReview\":true,\"comment\":\"Перевірено\",\"referenceMousePathNote\":\"TEST REFERENCE VALUE\"}",
                MetricAlgorithmVersion = "1.0"
            }, cancellationToken);
            await PostAsync<ExperimentSetupView>(client, $"api/admin/experiments/{experiment.Id:D}/publish", new { }, cancellationToken);
            var access = await PostAsync<AccessLinkView>(client, $"api/admin/experiments/{experiment.Id:D}/access-links", new { ExpiresAt = (DateTimeOffset?)null }, cancellationToken);
            var participantBase = HttpContext.RequestServices.GetRequiredService<IConfiguration>()["ParticipantWeb:BaseUrl"]?.TrimEnd('/') ?? "https://localhost:7016";
            ParticipantLink = $"{participantBase}/join#access={access.RawToken}";
            ResultMessage = "Контрольний experiment створено. Після проходження відкрийте Metrics Review нижче.";
        }
        catch (Exception error) { ModelState.AddModelError(string.Empty, error.Message); }
        return Page();
    }

    public async Task<IActionResult> OnPostCreatePilotAsync(CancellationToken cancellationToken)
    {
        await LoadTemplatesAsync(cancellationToken);
        ModelState.Clear();
        var client = clients.CreateClient("CognitiveLoadApi");
        const string instructions = "Знайдіть заявку A-104. Відкрийте її, установіть пріоритет “High”, категорію “Technical”, увімкніть “Потребує перевірки”, введіть у поле коментаря “Перевірено” та збережіть заявку.";
        const string expected = "{\"request\":\"A-104\",\"priority\":\"High\",\"category\":\"Technical\",\"requiresReview\":true,\"comment\":\"Перевірено\"}";
        try
        {
            var experiment = await PostAsync<ExperimentSetupView>(client, "api/admin/experiments", new
            {
                Title = "Пілотне дослідження обробки заявки A-104",
                Description = "Дві умови виконання одного завдання. Порядок збалансований між учасниками.",
                IsPilot = true,
                RequiresPostTaskAssessment = true
            }, cancellationToken);
            await PutAsync(client, $"api/admin/experiments/{experiment.Id:D}/gaze-policy", new { Policy = "Required" }, cancellationToken);
            var conditions = new[]
            {
                new { Code = "A", Name = "Інтерфейс 1", Template = "request-processing-a-v1", Order = 1,
                    ReferenceActions = 6, ReferenceMouse = 1000.0,
                    Route = "[\"RequestList\",\"RequestEdit\",\"TaskCompleted\"]" },
                new { Code = "B", Name = "Інтерфейс 2", Template = "request-processing-b-v1", Order = 2,
                    ReferenceActions = 8, ReferenceMouse = 1900.0,
                    Route = "[\"RequestList\",\"RequestEdit\",\"RequestPriorityTab\",\"RequestCategoryTab\",\"RequestReviewTab\",\"TaskCompleted\"]" }
            };
            foreach (var condition in conditions)
            {
                var updated = await PostAsync<ExperimentSetupView>(client,
                    $"api/admin/experiments/{experiment.Id:D}/interfaces", new
                    {
                        condition.Name, Description = "Контрольована умова обробки заявки.",
                        DeliveryMode = "Hosted", StartUrl = (string?)null,
                        HostedTemplateKey = condition.Template, VersionLabel = "1.0.0",
                        DefaultPresentationOrder = condition.Order, ConditionCode = condition.Code
                    }, cancellationToken);
                var interfaceId = updated.Interfaces.Single(item => item.Id != Guid.Empty
                    && !experiment.Interfaces.Any(previous => previous.Id == item.Id)).Id;
                experiment = updated;
                await PostAsync<ExperimentSetupView>(client,
                    $"api/admin/experiments/{experiment.Id:D}/interfaces/{interfaceId:D}/tasks", new
                    {
                        Title = "Обробіть заявку A-104", Instructions = instructions,
                        TaskKey = "request-a104-update-v1", DefaultPresentationOrder = 1, CompletionMode = 1,
                        ReferenceMeaningfulActionCount = condition.ReferenceActions,
                        ReferenceMousePathLength = condition.ReferenceMouse,
                        InactivityThresholdMs = 3000,
                        ReferenceStateRouteJson = condition.Route,
                        ExpectedResultJson = expected,
                        MetricAlgorithmVersion = "1.0"
                    }, cancellationToken);
            }
            await PostAsync<ExperimentSetupView>(client, $"api/admin/experiments/{experiment.Id:D}/publish", new { }, cancellationToken);
            var access = await PostAsync<AccessLinkView>(client,
                $"api/admin/experiments/{experiment.Id:D}/access-links", new { ExpiresAt = (DateTimeOffset?)null }, cancellationToken);
            var participantBase = HttpContext.RequestServices.GetRequiredService<IConfiguration>()["ParticipantWeb:BaseUrl"]?.TrimEnd('/') ?? "https://localhost:7016";
            ParticipantLink = $"{participantBase}/join#access={access.RawToken}";
            ResultMessage = $"Пілот A/B створено. Dataset: /ExperimentDataset?experimentId={experiment.Id:D}. Reference mouse paths — попередні pilot values, їх потрібно окремо валідувати.";
        }
        catch (Exception error) { ModelState.AddModelError(string.Empty, error.Message); }
        return Page();
    }

    public async Task<IActionResult> OnPostCreateSurveyPilotAsync(CancellationToken ct)
    {
        await LoadTemplatesAsync(ct);
        ModelState.Clear();
        if (string.IsNullOrWhiteSpace(SurveyPilot.Title))
            ModelState.AddModelError("SurveyPilot.Title", "Вкажіть назву експерименту.");
        if (string.IsNullOrWhiteSpace(SurveyPilot.Instructions))
            ModelState.AddModelError("SurveyPilot.Instructions", "Вкажіть текст завдання для учасника.");
        if (!new[] { "Disabled", "Optional", "Required" }.Contains(SurveyPilot.GazePolicy, StringComparer.Ordinal))
            ModelState.AddModelError("SurveyPilot.GazePolicy", "Оберіть коректну політику відстеження погляду.");
        if (!ModelState.IsValid) return Page();
        var client = clients.CreateClient("CognitiveLoadApi");
        const string expected = "{\"title\":\"Оцінка сервісу\",\"priority\":\"High\",\"durationDays\":7,\"anonymous\":true,\"status\":\"Active\",\"questions\":[{\"text\":\"Наскільки ви задоволені сервісом?\",\"type\":\"Rating\",\"min\":1,\"max\":5,\"required\":true},{\"text\":\"Що варто покращити?\",\"type\":\"Text\",\"required\":false}]}";
        try
        {
            var experiment = await PostAsync<ExperimentSetupView>(client, "api/admin/experiments", new {
                SurveyPilot.Title, Description = "Два варіанти одного завдання з окремими еталонними проходженнями.",
                IsPilot = true, RequiresPostTaskAssessment = true
            }, ct);
            await PutAsync(client, $"api/admin/experiments/{experiment.Id:D}/gaze-policy", new { Policy = SurveyPilot.GazePolicy }, ct);
            foreach (var variant in new[] { (Code: "A", Key: "survey-builder-a-v1", Order: 1), (Code: "B", Key: "survey-builder-b-v1", Order: 2) })
            {
                var updated = await PostAsync<ExperimentSetupView>(client, $"api/admin/experiments/{experiment.Id:D}/interfaces", new {
                    Name = $"Конструктор анкет {variant.Code}", Description = "Контрольована Hosted умова створення анкети.",
                    DeliveryMode = "Hosted", StartUrl = (string?)null, HostedTemplateKey = variant.Key,
                    VersionLabel = "1.0.0", DefaultPresentationOrder = variant.Order, ConditionCode = variant.Code
                }, ct);
                var interfaceId = updated.Interfaces.Single(item => !experiment.Interfaces.Any(previous => previous.Id == item.Id)).Id;
                experiment = updated;
                await PostAsync<ExperimentSetupView>(client, $"api/admin/experiments/{experiment.Id:D}/interfaces/{interfaceId:D}/tasks", new {
                    Title = "Створіть анкету «Оцінка сервісу»", SurveyPilot.Instructions,
                    TaskKey = "survey-service-rating-v1", DefaultPresentationOrder = 1, CompletionMode = 1,
                    InactivityThresholdMs = 2000, ReferenceStateRouteJson = "[\"GeneralSettings\",\"QuestionsList\",\"QuestionEditor\",\"AdvancedSettings\",\"Preview\"]",
                    ExpectedResultJson = expected, MetricAlgorithmVersion = "1.0"
                }, ct);
            }
            await PostAsync<ExperimentSetupView>(client, $"api/admin/experiments/{experiment.Id:D}/publish", new { }, ct);
            return Redirect($"/PilotSetup?experimentId={experiment.Id:D}");
        }
        catch (Exception error) { ModelState.AddModelError(string.Empty, error.Message); return Page(); }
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
        var client = clients.CreateClient("CognitiveLoadApi");
        HostedTemplates = await client
            .GetFromJsonAsync<HostedTemplateOption[]>("api/admin/hosted-templates", cancellationToken)
            ?? [];
        RecentMetrics = await client.GetFromJsonAsync<MetricsReviewSummaryView[]>("api/admin/metrics/recent?limit=20", cancellationToken) ?? [];
        Experiments = await client.GetFromJsonAsync<ExperimentListItem[]>("api/admin/experiments", cancellationToken) ?? [];
    }

    public string StatusName(int status) => status switch
    {
        1 => "Чернетка",
        2 => "Опублікований",
        3 => "Закритий",
        4 => "Архівний",
        _ => "Невідомий"
    };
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
public sealed class SurveyPilotExperimentInput
{
    [Required, StringLength(300)] public string Title { get; set; } = "Пілот A/B — Конструктор анкет";
    [Required, StringLength(4000)] public string Instructions { get; set; } = "Створіть анкету “Оцінка сервісу” з високим пріоритетом. Анкета має бути активною протягом 7 днів, а відповіді — анонімними. Додайте обов’язкове питання “Наскільки ви задоволені сервісом?” зі шкалою від 1 до 5. Додайте необов’язкове текстове питання “Що варто покращити?”. Збережіть анкету.";
    [Required] public string GazePolicy { get; set; } = "Required";
}
public sealed record ExperimentSetupView(Guid Id, IReadOnlyList<InterfaceSetupView> Interfaces);
public sealed record InterfaceSetupView(Guid Id);
public sealed record AccessLinkView(string RawToken);
public sealed record ExperimentListItem(Guid Id, string Title, int Status);
