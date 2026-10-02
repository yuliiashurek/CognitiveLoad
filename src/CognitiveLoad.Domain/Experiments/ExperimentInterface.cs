using CognitiveLoad.Domain.Common;

namespace CognitiveLoad.Domain.Experiments;

public sealed class ExperimentInterface : Entity
{
    public const int NameMaxLength = 200;
    public const int DescriptionMaxLength = 4000;
    public const int StartUrlMaxLength = 2048;
    public const int HostedTemplateKeyMaxLength = 100;
    public const int AllowedOriginMaxLength = 2048;
    public const int VersionLabelMaxLength = 100;

    private readonly List<ExperimentTask> _tasks = [];

    private ExperimentInterface()
    {
    }

    private ExperimentInterface(
        Guid id,
        Guid experimentId,
        string name,
        string? description,
        InterfaceDeliveryMode deliveryMode,
        string? startUrl,
        string? hostedTemplateKey,
        string? allowedOrigin,
        bool trackingEnabled,
        string versionLabel,
        int defaultPresentationOrder)
        : base(id)
    {
        ExperimentId = Guard.Identifier(experimentId, nameof(ExperimentId));
        Name = Guard.Required(name, nameof(Name), NameMaxLength);
        Description = Guard.Optional(description, nameof(Description), DescriptionMaxLength);
        DeliveryMode = deliveryMode;
        (StartUrl, HostedTemplateKey, AllowedOrigin) = ValidateDelivery(deliveryMode, startUrl, hostedTemplateKey, allowedOrigin);
        TrackingEnabled = trackingEnabled;
        VersionLabel = Guard.Required(versionLabel, nameof(VersionLabel), VersionLabelMaxLength);
        DefaultPresentationOrder = Guard.Positive(
            defaultPresentationOrder,
            nameof(DefaultPresentationOrder));
    }

    public Guid ExperimentId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public InterfaceDeliveryMode DeliveryMode { get; private set; } = InterfaceDeliveryMode.External;

    public string? StartUrl { get; private set; }

    public string? HostedTemplateKey { get; private set; }

    public string? AllowedOrigin { get; private set; }

    public bool TrackingEnabled { get; private set; } = true;

    public string VersionLabel { get; private set; } = string.Empty;
    public string? ConditionCode { get; private set; }

    internal void SetConditionCode(string code)
    {
        var value = Guard.Required(code, nameof(ConditionCode), 40);
        if (!System.Text.RegularExpressions.Regex.IsMatch(value, "^[A-Za-z0-9][A-Za-z0-9_-]*$"))
            throw new DomainRuleViolationException("ConditionCode must be an identifier.");
        ConditionCode = value;
    }

    public int DefaultPresentationOrder { get; private set; }

    public IReadOnlyCollection<ExperimentTask> Tasks => _tasks.AsReadOnly();

    internal static ExperimentInterface Create(
        Guid experimentId,
        string name,
        string? description,
        InterfaceDeliveryMode deliveryMode,
        string? startUrl,
        string? hostedTemplateKey,
        string versionLabel,
        int defaultPresentationOrder,
        string? allowedOrigin = null,
        bool trackingEnabled = true)
    {
        return new ExperimentInterface(
            Guid.NewGuid(),
            experimentId,
            name,
            description,
            deliveryMode,
            startUrl,
            hostedTemplateKey,
            allowedOrigin,
            trackingEnabled,
            versionLabel,
            defaultPresentationOrder);
    }

    internal ExperimentTask AddTask(
        string title,
        string instructions,
        int defaultPresentationOrder,
        TaskCompletionMode completionMode,
        int? referenceMeaningfulActionCount = null,
        double? referenceMousePathLength = null,
        int inactivityThresholdMs = 3000,
        bool includeOutOfAppInInactivity = false,
        int minorErrorWeight = 1,
        int majorErrorWeight = 2,
        int criticalErrorWeight = 3,
        double gazeBoundaryHysteresis = 0.03,
        int gazeMinimumStableDurationMs = 150,
        string referenceStateRouteJson = "[]",
        string expectedResultJson = "{}",
        string metricAlgorithmVersion = "1.0",
        TaskCompletionRuleType completionRuleType = TaskCompletionRuleType.Manual,
        string completionRuleJson = "{}",
        string significantActionsJson = "[]",
        string errorDefinitionsJson = "[]",
        TaskInstructionMode instructionMode = TaskInstructionMode.FullTask)
    {
        var order = Guard.Positive(defaultPresentationOrder, nameof(defaultPresentationOrder));
        if (_tasks.Any(task => task.DefaultPresentationOrder == order))
        {
            throw new DomainRuleViolationException(
                $"Task presentation order {order} is already used for this interface.");
        }

        var task = ExperimentTask.Create(
            Id,
            title,
            instructions,
            order,
            completionMode,
            referenceMeaningfulActionCount,
            referenceMousePathLength,
            inactivityThresholdMs,
            includeOutOfAppInInactivity,
            minorErrorWeight,
            majorErrorWeight,
            criticalErrorWeight,
            gazeBoundaryHysteresis,
            gazeMinimumStableDurationMs,
            referenceStateRouteJson,
            expectedResultJson,
            metricAlgorithmVersion,
            completionRuleType,
            completionRuleJson,
            significantActionsJson,
            errorDefinitionsJson,
            instructionMode);

        _tasks.Add(task);
        return task;
    }

    internal void UpdateDefinition(
        string name,
        string? description,
        InterfaceDeliveryMode deliveryMode,
        string? startUrl,
        string? hostedTemplateKey,
        string versionLabel,
        int defaultPresentationOrder,
        string? allowedOrigin = null,
        bool trackingEnabled = true)
    {
        Name = Guard.Required(name, nameof(Name), NameMaxLength);
        Description = Guard.Optional(description, nameof(Description), DescriptionMaxLength);
        DeliveryMode = deliveryMode;
        (StartUrl, HostedTemplateKey, AllowedOrigin) = ValidateDelivery(deliveryMode, startUrl, hostedTemplateKey, allowedOrigin);
        TrackingEnabled = trackingEnabled;
        VersionLabel = Guard.Required(versionLabel, nameof(VersionLabel), VersionLabelMaxLength);
        DefaultPresentationOrder = Guard.Positive(defaultPresentationOrder, nameof(DefaultPresentationOrder));
    }

    private static string ValidateAbsoluteUrl(string startUrl)
    {
        var value = Guard.Required(startUrl, nameof(StartUrl), StartUrlMaxLength);
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new DomainRuleViolationException(
                "StartUrl must be an absolute HTTP or HTTPS URL.");
        }

        return value;
    }

    private static (string? StartUrl, string? HostedTemplateKey, string? AllowedOrigin) ValidateDelivery(
        InterfaceDeliveryMode deliveryMode,
        string? startUrl,
        string? hostedTemplateKey,
        string? allowedOrigin)
    {
        return deliveryMode switch
        {
            InterfaceDeliveryMode.External when hostedTemplateKey is not null =>
                throw new DomainRuleViolationException(
                    "An external interface cannot reference a hosted template."),
            InterfaceDeliveryMode.External => ValidateExternal(startUrl, allowedOrigin),
            InterfaceDeliveryMode.Hosted when startUrl is not null =>
                throw new DomainRuleViolationException(
                    "A hosted interface cannot define an external StartUrl."),
            InterfaceDeliveryMode.Hosted when allowedOrigin is not null =>
                throw new DomainRuleViolationException("A hosted interface cannot define an allowed external origin."),
            InterfaceDeliveryMode.Hosted => (null, ValidateHostedTemplateKey(hostedTemplateKey), null),
            _ => throw new DomainRuleViolationException("Unsupported interface delivery mode.")
        };
    }

    private static (string StartUrl, string? HostedTemplateKey, string AllowedOrigin) ValidateExternal(
        string? startUrl,
        string? allowedOrigin)
    {
        var url = ValidateAbsoluteUrl(startUrl ?? string.Empty);
        var startUri = new Uri(url, UriKind.Absolute);
        var origin = string.IsNullOrWhiteSpace(allowedOrigin)
            ? startUri.GetLeftPart(UriPartial.Authority)
            : Guard.Required(allowedOrigin, nameof(AllowedOrigin), AllowedOriginMaxLength);
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var originUri)
            || (originUri.Scheme != Uri.UriSchemeHttp && originUri.Scheme != Uri.UriSchemeHttps)
            || originUri.AbsolutePath != "/" || !string.IsNullOrEmpty(originUri.Query)
            || !string.IsNullOrEmpty(originUri.Fragment)
            || !string.Equals(originUri.GetLeftPart(UriPartial.Authority), origin.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
            throw new DomainRuleViolationException("AllowedOrigin must be an HTTP(S) origin without a path, query or fragment.");
        if (!string.Equals(startUri.GetLeftPart(UriPartial.Authority), origin.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
            throw new DomainRuleViolationException("StartUrl must belong to AllowedOrigin.");
        return (url, null, origin.TrimEnd('/'));
    }

    private static string ValidateHostedTemplateKey(string? hostedTemplateKey)
    {
        var value = Guard.Required(
            hostedTemplateKey ?? string.Empty,
            nameof(HostedTemplateKey),
            HostedTemplateKeyMaxLength);

        if (!System.Text.RegularExpressions.Regex.IsMatch(value, "^[a-z0-9][a-z0-9-]*$"))
        {
            throw new DomainRuleViolationException(
                "HostedTemplateKey may contain only lowercase letters, digits and hyphens.");
        }

        return value;
    }
}
