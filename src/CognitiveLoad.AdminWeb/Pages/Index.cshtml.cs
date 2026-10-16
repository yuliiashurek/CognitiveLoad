using System.ComponentModel.DataAnnotations;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using CognitiveLoad.Contracts;

namespace CognitiveLoad.AdminWeb.Pages;

public sealed class IndexModel(
    IHttpClientFactory clients,
    IWebHostEnvironment environment,
    IConfiguration configuration) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "view")]
    public string? CurrentView { get; set; }

    [BindProperty(SupportsGet = true)]
    public Guid? ExperimentId { get; set; }

    [BindProperty(SupportsGet = true, Name = "focus")]
    public bool FocusedView { get; set; }

    [BindProperty]
    public AddInterfaceInput Input { get; set; } = new();

    public IReadOnlyList<HostedTemplateOption> HostedTemplates { get; private set; } = [];
    public IReadOnlyList<MetricsReviewSummaryView> RecentMetrics { get; private set; } = [];
    public IReadOnlyList<ExperimentListItem> Experiments { get; private set; } = [];
    public IReadOnlyList<ExperimentDashboardRow> ExperimentRows { get; private set; } = [];
    public AdminExperimentView? SelectedExperiment { get; private set; }
    public ExperimentDatasetPreview? SelectedDataset { get; private set; }
    public IReadOnlyList<AdminReferenceView> SelectedReferences { get; private set; } = [];
    public bool IsDevelopment => environment.IsDevelopment();

    public string? ResultMessage { get; private set; }
    public string? ParticipantLink { get; private set; }

    [BindProperty]
    public DemoExperimentInput Demo { get; set; } = new();

    [BindProperty]
    public SurveyPilotExperimentInput SurveyPilot { get; set; } = new();

    [BindProperty]
    public ExternalExperimentInput External { get; set; } = new();

    [BindProperty]
    public EditExperimentInput EditExperiment { get; set; } = new();

    [BindProperty]
    public EditTaskPresentationInput EditTask { get; set; } = new();

    public string ParticipantBase => configuration["ParticipantWeb:BaseUrl"]?.TrimEnd('/') ?? "https://localhost:7016";

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        await LoadTemplatesAsync(cancellationToken);
        if (CurrentView == "edit" && SelectedExperiment is not null)
        {
            EditExperiment = new EditExperimentInput
            {
                Id = SelectedExperiment.Id,
                Title = SelectedExperiment.Title,
                Description = SelectedExperiment.Description,
                GazeTrackingPolicy = SelectedExperiment.GazeTrackingPolicy switch { 3 => "Required", 2 => "Optional", _ => "Disabled" },
                PostTaskAssessmentPolicy = SelectedExperiment.PostTaskAssessmentPolicy == 2 ? "AfterEachTask" : "Disabled",
                IsPublic = SelectedExperiment.IsPublic, AllowRepeatParticipation = SelectedExperiment.AllowRepeatParticipation
            };
        }
    }

    public async Task<IActionResult> OnPostUpdateExperimentAsync(CancellationToken cancellationToken)
    {
        RemoveModelState(nameof(Input));
        RemoveModelState(nameof(Demo));
        RemoveModelState(nameof(SurveyPilot));
        RemoveModelState(nameof(External));
        if (!ModelState.IsValid)
        {
            CurrentView = "edit";
            ExperimentId = EditExperiment.Id;
            await LoadTemplatesAsync(cancellationToken);
            return Page();
        }

        using var response = await clients.CreateClient("CognitiveLoadApi").PutAsJsonAsync(
            $"api/admin/experiments/{EditExperiment.Id:D}",
            new
            {
                EditExperiment.Title,
                EditExperiment.Description,
                EditExperiment.GazeTrackingPolicy,
                EditExperiment.PostTaskAssessmentPolicy, EditExperiment.IsPublic, EditExperiment.AllowRepeatParticipation
            },
            cancellationToken);
        if (response.IsSuccessStatusCode)
            return Redirect($"/?experimentId={EditExperiment.Id:D}&focus=true");

        CurrentView = "edit";
        ExperimentId = EditExperiment.Id;
        await LoadTemplatesAsync(cancellationToken);
        var problem = await response.Content.ReadFromJsonAsync<ProblemView>(cancellationToken);
        ModelState.AddModelError(string.Empty, problem?.Detail ?? $"API returned HTTP {(int)response.StatusCode}.");
        return Page();
    }

    public async Task<IActionResult> OnPostDeleteExperimentAsync(Guid experimentId, CancellationToken cancellationToken)
    {
        using var response = await clients.CreateClient("CognitiveLoadApi")
            .DeleteAsync($"api/admin/experiments/{experimentId:D}", cancellationToken);
        if (response.IsSuccessStatusCode) return Redirect("/");

        await LoadTemplatesAsync(cancellationToken);
        var problem = await response.Content.ReadFromJsonAsync<ProblemView>(cancellationToken);
        ModelState.AddModelError(string.Empty, problem?.Detail ?? $"API returned HTTP {(int)response.StatusCode}.");
        return Page();
    }

    public async Task<IActionResult> OnPostUpdateTaskPresentationAsync(CancellationToken cancellationToken)
    {
        RemoveModelState(nameof(Input));
        RemoveModelState(nameof(Demo));
        RemoveModelState(nameof(SurveyPilot));
        RemoveModelState(nameof(External));
        RemoveModelState(nameof(EditExperiment));
        EditTask.Steps = EditTask.Steps.Where(step => step.Id != Guid.Empty).ToList();
        if (!ModelState.IsValid)
        {
            ExperimentId = EditTask.ExperimentId;
            await LoadTemplatesAsync(cancellationToken);
            return Page();
        }
        using var response = await clients.CreateClient("CognitiveLoadApi").PutAsJsonAsync(
            $"api/admin/experiments/{EditTask.ExperimentId:D}/tasks/{EditTask.TaskId:D}/presentation",
            new { EditTask.Title, EditTask.Instructions, Steps = EditTask.Steps.Select(step => new { step.Id, step.Instruction }) },
            cancellationToken);
        if (response.IsSuccessStatusCode)
            return Redirect($"/?experimentId={EditTask.ExperimentId:D}");
        ExperimentId = EditTask.ExperimentId;
        await LoadTemplatesAsync(cancellationToken);
        var problem = await response.Content.ReadFromJsonAsync<ProblemView>(cancellationToken);
        ModelState.AddModelError(string.Empty, problem?.Detail ?? $"API returned HTTP {(int)response.StatusCode}.");
        return Page();
    }

    public async Task<IActionResult> OnPostOpenRunAsync(Guid experimentId, bool verification, CancellationToken cancellationToken)
    {
        using var response = await clients.CreateClient("CognitiveLoadApi").PostAsJsonAsync(
            $"api/admin/experiments/{experimentId:D}/access-links",
            new { ExpiresAt = (DateTimeOffset?)null, IsVerification = verification }, cancellationToken);
        if (response.IsSuccessStatusCode)
        {
            var access = await response.Content.ReadFromJsonAsync<AccessLinkView>(cancellationToken);
            return Redirect($"{ParticipantBase}/join?mode={(verification ? "reference" : "participant")}&experimentId={experimentId:D}#access={access!.RawToken}");
        }
        ExperimentId = experimentId;
        await LoadTemplatesAsync(cancellationToken);
        var problem = await response.Content.ReadFromJsonAsync<ProblemView>(cancellationToken);
        ModelState.AddModelError(string.Empty, problem?.Detail ?? $"API returned HTTP {(int)response.StatusCode}.");
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        await LoadTemplatesAsync(cancellationToken);
        RemoveModelState(nameof(Demo));
        RemoveModelState(nameof(SurveyPilot));
        RemoveModelState(nameof(External));
        if (!ModelState.IsValid) return Page();

        var body = new
            {
                Input.Name,
                Input.Description,
                Input.DeliveryMode,
                StartUrl = Input.DeliveryMode == "External" ? Input.StartUrl : null,
                HostedTemplateKey = Input.DeliveryMode == "Hosted" ? Input.HostedTemplateKey : null,
                AllowedOrigin = Input.DeliveryMode == "External" ? Input.AllowedOrigin : null,
                Input.TrackingEnabled,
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

    public async Task<IActionResult> OnPostCreateExternalAsync(CancellationToken cancellationToken)
    {
        await LoadTemplatesAsync(cancellationToken);
        ModelState.Clear();
        if (!Uri.TryCreate(External.StartUrl, UriKind.Absolute, out var startUri)
            || startUri.Scheme is not ("http" or "https"))
            ModelState.AddModelError("External.StartUrl", "Вкажіть абсолютний HTTP(S) URL.");
        External.Steps = External.Steps.Where(step => !string.IsNullOrWhiteSpace(step)).Select(step => step.Trim()).ToList();
        if (External.Steps.Count == 0) ModelState.AddModelError("External.Steps", "Додайте хоча б один пункт завдання.");
        if (!new[] { "FullTask", "StepByStep" }.Contains(External.InstructionMode))
            ModelState.AddModelError("External.InstructionMode", "Оберіть коректний режим інструкції.");
        var variants = new List<ExternalVariantInput>
        {
            new() { Name = External.DisplayName, StartUrl = External.StartUrl, Instructions = External.Instructions,
                TaskTitle = External.TaskTitle, AllowedOrigin = External.AllowedOrigin, InstructionMode = External.InstructionMode, StepsText = string.Join('\n', External.Steps) }
        };
        if (External.Comparison)
        {
            variants.AddRange(External.Variants);
            if (variants.Count > 5) ModelState.AddModelError(string.Empty, "Максимум 5 інтерфейсів.");
            if (variants.Count < 2) ModelState.AddModelError(string.Empty, "Додайте щонайменше два варіанти.");
        }
        if (string.IsNullOrWhiteSpace(External.Title) || External.Title.Length > 200)
            ModelState.AddModelError(string.Empty, "Вкажіть назву експерименту до 200 символів.");
        foreach (var variant in variants)
        {
            if (string.IsNullOrWhiteSpace(variant.TaskTitle) || variant.TaskTitle.Length > 200 || variant.InstructionMode is not ("FullTask" or "StepByStep")
                || string.IsNullOrWhiteSpace(variant.Name) || variant.Name.Length > 200
                || !Uri.TryCreate(variant.StartUrl, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https")
                || string.IsNullOrWhiteSpace(variant.Instructions) || variant.Instructions.Length > 8000
                || variant.Steps.Length == 0 || variant.Steps.Any(s => s.Length > 2000))
                ModelState.AddModelError(string.Empty, "Для кожного варіанта заповніть назву, HTTP(S) посилання, інструкцію та пункти (до 2000 символів кожен).");
        }
        if (variants.Select(v => v.Name?.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != variants.Count)
            ModelState.AddModelError(string.Empty, "Назви варіантів мають бути різними.");
        if (!ModelState.IsValid) return Page();

        var client = clients.CreateClient("CognitiveLoadApi");
        Guid? createdExperimentId = null;
        try
        {
            var experiment = await PostAsync<ExperimentSetupView>(client, "api/admin/experiments", new
            {
                External.Title,
                External.Description,
                IsPilot = false,
                IsPublic = External.IsPublic, AllowRepeatParticipation = External.AllowRepeatParticipation,
                RequiresPostTaskAssessment = External.ResearchDatasetMode
            }, cancellationToken);
            createdExperimentId = experiment.Id;
            await PutAsync(client, $"api/admin/experiments/{experiment.Id:D}/gaze-policy", new { Policy = External.GazePolicy }, cancellationToken);
            await PutAsync(client, $"api/admin/experiments/{experiment.Id:D}/assessment-policy", new { Policy = External.ResearchDatasetMode ? "AfterEachTask" : "Disabled" }, cancellationToken);
            for (var variantIndex = 0; variantIndex < variants.Count; variantIndex++)
            {
            var variant = variants[variantIndex];
            var withInterface = await PostAsync<ExperimentSetupView>(client, $"api/admin/experiments/{experiment.Id:D}/interfaces", new
            {
                Name = variant.Name.Trim(),
                Description = "Зовнішній web-сайт без proxy або iframe.",
                DeliveryMode = "External",
                StartUrl = variant.StartUrl,
                AllowedOrigin = !string.IsNullOrWhiteSpace(variant.AllowedOrigin)
                    ? variant.AllowedOrigin.Trim().TrimEnd('/') : new Uri(variant.StartUrl).GetLeftPart(UriPartial.Authority),
                HostedTemplateKey = (string?)null,
                TrackingEnabled = true,
                VersionLabel = "external-v1",
                DefaultPresentationOrder = variantIndex + 1,
                ConditionCode = External.Comparison ? $"V{variantIndex + 1}" : null
            }, cancellationToken);
            var interfaceId = withInterface.Interfaces.Last().Id;
            var withTask = await PostAsync<ExperimentSetupView>(client, $"api/admin/experiments/{experiment.Id:D}/interfaces/{interfaceId:D}/tasks", new
            {
                Title = variant.TaskTitle,
                Instructions = variant.Instructions,
                DefaultPresentationOrder = 1,
                CompletionMode = 2,
                CompletionRuleType = "Manual",
                CompletionRuleJson = "{}",
                SignificantActionsJson = "[]",
                ErrorDefinitionsJson = "[]",
                InstructionMode = variant.InstructionMode
            }, cancellationToken);
            var taskId = withTask.Interfaces.Single(i => i.Id == interfaceId).Tasks.Single().Id;
            for (var index = 0; index < variant.Steps.Length; index++)
                await PostAsync<ExperimentSetupView>(client, $"api/admin/experiments/{experiment.Id:D}/tasks/{taskId:D}/steps", new
                    { Order = index + 1, Instruction = variant.Steps[index], IsRequired = true }, cancellationToken);
            }
            await PostAsync<ExperimentSetupView>(client, $"api/admin/experiments/{experiment.Id:D}/publish", new { }, cancellationToken);
            return Redirect($"/PilotSetup?experimentId={experiment.Id:D}");
        }
        catch (Exception error)
        {
            if (createdExperimentId is { } experimentId)
            {
                try { _ = await client.DeleteAsync($"api/admin/experiments/{experimentId:D}", cancellationToken); }
                catch { /* Preserve the original creation error. */ }
            }
            ModelState.AddModelError(string.Empty, error.Message);
        }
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
            var experiment = await PostAsync<ExperimentSetupView>(client, "api/admin/experiments", new { Demo.Title, Demo.Description, Demo.IsPublic, Demo.AllowRepeatParticipation }, cancellationToken);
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
                IsPublic = SurveyPilot.IsPublic, AllowRepeatParticipation = SurveyPilot.AllowRepeatParticipation,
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
                IsPublic = SurveyPilot.IsPublic, AllowRepeatParticipation = SurveyPilot.AllowRepeatParticipation,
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
            var validation = problem?.Errors?.SelectMany(item => item.Value.Select(message => $"{item.Key}: {message}"));
            var validationMessage = validation is null ? null : string.Join(" ", validation);
            throw new InvalidOperationException(!string.IsNullOrWhiteSpace(validationMessage)
                ? validationMessage
                : problem?.Detail ?? $"API returned HTTP {(int)response.StatusCode}.");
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

        var detailTasks = Experiments.Select(async summary =>
        {
            try
            {
                return await client.GetFromJsonAsync<AdminExperimentView>($"api/admin/experiments/{summary.Id:D}", cancellationToken);
            }
            catch (HttpRequestException)
            {
                return null;
            }
        });
        var details = (await Task.WhenAll(detailTasks)).Where(item => item is not null).Cast<AdminExperimentView>().ToArray();
        ExperimentRows = Experiments.Select(summary =>
        {
            var detail = details.FirstOrDefault(item => item.Id == summary.Id);
            var modes = detail?.Interfaces.Select(item => item.DeliveryMode).Distinct().ToArray() ?? [];
            var deliveryMode = modes.Length switch
            {
                0 => "—",
                1 when modes[0] == 1 => "External",
                1 when modes[0] == 2 => "Hosted",
                _ => "Mixed"
            };
            return new ExperimentDashboardRow(summary.Id, summary.Title, summary.Status,
                detail?.IsPilot == true ? "A/B пілот" : summary.InterfaceCount > 1 ? "Порівняння" : "Дослідження",
                deliveryMode, summary.InterfaceCount,
                detail?.Interfaces.Sum(item => item.Tasks.Count) ?? 0,
                summary.CreatedAt);
        }).ToArray();

        if (CurrentView == "create" || Experiments.Count == 0) return;
        ExperimentId ??= Experiments[0].Id;
        SelectedExperiment = details.FirstOrDefault(item => item.Id == ExperimentId);
        if (SelectedExperiment is null) return;

        using var datasetResponse = await client.GetAsync(
            $"api/admin/experiments/{SelectedExperiment.Id:D}/dataset?population=All", cancellationToken);
        if (datasetResponse.IsSuccessStatusCode)
            SelectedDataset = await datasetResponse.Content.ReadFromJsonAsync<ExperimentDatasetPreview>(cancellationToken);

        var taskIds = SelectedExperiment.Interfaces.SelectMany(item => item.Tasks).Select(item => item.Id).ToArray();
        var referenceTasks = taskIds.Select(async taskId =>
        {
            try
            {
                return await client.GetFromJsonAsync<AdminReferenceView>($"api/admin/tasks/{taskId:D}/reference", cancellationToken);
            }
            catch (HttpRequestException)
            {
                return null;
            }
        });
        SelectedReferences = (await Task.WhenAll(referenceTasks))
            .Where(item => item is not null).Cast<AdminReferenceView>().ToArray();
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

    [StringLength(2048)]
    public string? AllowedOrigin { get; set; }

    public bool TrackingEnabled { get; set; } = true;

    [Required, StringLength(100)]
    public string VersionLabel { get; set; } = "v1";

    [Range(1, int.MaxValue)]
    public int DefaultPresentationOrder { get; set; } = 1;
}

public sealed class EditExperimentInput
{
    public bool IsPublic { get; set; }
    public bool AllowRepeatParticipation { get; set; }
    [Required]
    public Guid Id { get; set; }

    [Required, StringLength(200)]
    public string Title { get; set; } = string.Empty;

    [StringLength(4000)]
    public string? Description { get; set; }

    [Required]
    public string GazeTrackingPolicy { get; set; } = "Disabled";

    [Required]
    public string PostTaskAssessmentPolicy { get; set; } = "Disabled";
}

public sealed class EditTaskPresentationInput
{
    [Required] public Guid ExperimentId { get; set; }
    [Required] public Guid TaskId { get; set; }
    [Required, StringLength(200)] public string Title { get; set; } = string.Empty;
    [Required, StringLength(8000)] public string Instructions { get; set; } = string.Empty;
    public List<EditTaskStepTextInput> Steps { get; set; } = [];
}
public sealed class EditTaskStepTextInput
{
    [Required] public Guid Id { get; set; }
    [Required, StringLength(2000)] public string Instruction { get; set; } = string.Empty;
}

public sealed record HostedTemplateOption(string Key, string DisplayName, string Version);
public sealed record ProblemView(string? Detail, IReadOnlyDictionary<string, string[]>? Errors = null);
public sealed class DemoExperimentInput
{
    public bool IsPublic { get; set; }
    public bool AllowRepeatParticipation { get; set; }
    [Required, StringLength(300)] public string Title { get; set; } = "Дослідження взаємодії з вебінтерфейсом";
    [StringLength(4000)] public string? Description { get; set; } = "Виконайте коротке завдання, поки система фіксує privacy-safe взаємодії та приблизний напрямок погляду.";
    [Required] public string GazePolicy { get; set; } = "Required";
}
public sealed class SurveyPilotExperimentInput
{
    public bool IsPublic { get; set; }
    public bool AllowRepeatParticipation { get; set; }
    [Required, StringLength(300)] public string Title { get; set; } = "Пілот A/B — Конструктор анкет";
    [Required, StringLength(4000)] public string Instructions { get; set; } = "Створіть анкету “Оцінка сервісу” з високим пріоритетом. Анкета має бути активною протягом 7 днів, а відповіді — анонімними. Додайте обов’язкове питання “Наскільки ви задоволені сервісом?” зі шкалою від 1 до 5. Додайте необов’язкове текстове питання “Що варто покращити?”. Збережіть анкету.";
    [Required] public string GazePolicy { get; set; } = "Required";
}
public sealed class ExternalExperimentInput
{
    public bool Comparison { get; set; }
    public List<ExternalVariantInput> Variants { get; set; } = [];
    public bool IsPublic { get; set; }
    public bool AllowRepeatParticipation { get; set; }
    [Required, StringLength(200)] public string Title { get; set; } = "External Website experiment";
    [StringLength(4000)] public string? Description { get; set; }
    [Required, StringLength(200)] public string DisplayName { get; set; } = "Тестований web-сайт";
    [Required, StringLength(2048)] public string StartUrl { get; set; } = "https://example.org/";
    [StringLength(2048)] public string? AllowedOrigin { get; set; }
    [Required, StringLength(200)] public string TaskTitle { get; set; } = "Виконайте завдання на сайті";
    [Required, StringLength(8000)] public string Instructions { get; set; } = "Виконайте вказану дію на зовнішньому сайті.";
    [Required] public string InstructionMode { get; set; } = "FullTask";
    public List<string> Steps { get; set; } = ["Виконайте перший пункт завдання."];
    [Required] public string GazePolicy { get; set; } = "Optional";
    public bool ResearchDatasetMode { get; set; } = true;
}
public sealed class ExternalVariantInput
{
    public string TaskTitle { get; set; } = "Виконайте завдання на сайті";
    public string? AllowedOrigin { get; set; }
    public string InstructionMode { get; set; } = "FullTask";
    public string Name { get; set; } = "";
    public string StartUrl { get; set; } = "";
    public string Instructions { get; set; } = "";
    public string StepsText { get; set; } = "";
    public string[] Steps => (StepsText ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
}
public sealed record ExperimentSetupView(Guid Id, IReadOnlyList<InterfaceSetupView> Interfaces);
public sealed record InterfaceSetupView(Guid Id, IReadOnlyList<TaskSetupView> Tasks);
public sealed record TaskSetupView(Guid Id);
public sealed record AccessLinkView(string RawToken);
public sealed record ExperimentListItem(Guid Id, string Title, int Status, DateTimeOffset CreatedAt, int InterfaceCount);
public sealed record ExperimentDashboardRow(Guid Id, string Title, int Status, string Type,
    string DeliveryMode, int InterfaceCount, int TaskCount, DateTimeOffset CreatedAt);

public sealed class AdminExperimentView
{
    public bool IsPublic { get; set; }
    public bool AllowRepeatParticipation { get; set; }
    public Guid Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string? Description { get; init; }
    public int Status { get; init; }
    public int GazeTrackingPolicy { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? PublishedAt { get; init; }
    public IReadOnlyList<AdminInterfaceView> Interfaces { get; init; } = [];
    public bool IsPilot { get; init; }
    public int PostTaskAssessmentPolicy { get; init; }
}

public sealed class AdminInterfaceView
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public int DeliveryMode { get; init; }
    public string? StartUrl { get; init; }
    public string VersionLabel { get; init; } = string.Empty;
    public string? ConditionCode { get; init; }
    public string? Description { get; init; }
    public string? HostedTemplateKey { get; init; }
    public string? AllowedOrigin { get; init; }
    public bool TrackingEnabled { get; init; }
    public int DefaultPresentationOrder { get; init; }
    public IReadOnlyList<AdminTaskView> Tasks { get; init; } = [];
}

public sealed class AdminTaskView
{
    public Guid Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Instructions { get; init; } = string.Empty;
    public int InstructionMode { get; init; } = 1;
    public int DefaultPresentationOrder { get; init; }
    public int CompletionMode { get; init; }
    public string? TaskKey { get; init; }
    public int InactivityThresholdMs { get; init; }
    public string MetricAlgorithmVersion { get; init; } = string.Empty;
    public int CompletionRuleType { get; init; }
    public IReadOnlyList<AdminTaskStepView> Steps { get; init; } = [];
}
public sealed record AdminTaskStepView(Guid Id, int Order, string Instruction, bool IsRequired);

public sealed class AdminReferenceView
{
    public Guid ExperimentTaskId { get; init; }
    public Guid? ReferenceExecutionId { get; init; }
    public bool Ready { get; init; }
    public string Status { get; init; } = string.Empty;
    public int? ReferenceActionCount { get; init; }
    public double? ReferenceMousePathLength { get; init; }
    public IReadOnlyList<AdminReferenceStepStatusView> StepStatuses { get; init; } = [];
}
public sealed record AdminReferenceStepStatusView(Guid TaskStepId, int Order, string Instruction,
    string Status, int ReadyPathCount, bool HasConfirmedSignature);
