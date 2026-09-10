using CognitiveLoad.Domain.Common;

namespace CognitiveLoad.Domain.Experiments;

public sealed class Experiment : Entity, IAggregateRoot
{
    public const int TitleMaxLength = 200;
    public const int DescriptionMaxLength = 4000;

    private readonly List<ExperimentInterface> _interfaces = [];
    private readonly List<ExperimentAccessLink> _accessLinks = [];

    private Experiment()
    {
    }

    private Experiment(
        Guid id,
        string title,
        string? description,
        DateTimeOffset createdAt)
        : base(id)
    {
        Title = Guard.Required(title, nameof(Title), TitleMaxLength);
        Description = Guard.Optional(description, nameof(Description), DescriptionMaxLength);
        CreatedAt = createdAt;
        Status = ExperimentStatus.Draft;
    }

    public string Title { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public ExperimentStatus Status { get; private set; }

    public GazeTrackingPolicy GazeTrackingPolicy { get; private set; } = GazeTrackingPolicy.Disabled;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public IReadOnlyCollection<ExperimentInterface> Interfaces => _interfaces.AsReadOnly();

    public IReadOnlyCollection<ExperimentAccessLink> AccessLinks => _accessLinks.AsReadOnly();

    public static Experiment Create(
        string title,
        string? description,
        DateTimeOffset createdAt)
    {
        return new Experiment(Guid.NewGuid(), title, description, createdAt);
    }

    public void UpdateDetails(string title, string? description)
    {
        EnsureDraft();
        Title = Guard.Required(title, nameof(Title), TitleMaxLength);
        Description = Guard.Optional(description, nameof(Description), DescriptionMaxLength);
    }

    public void SetGazeTrackingPolicy(GazeTrackingPolicy policy)
    {
        EnsureDraft();
        if (!Enum.IsDefined(policy))
        {
            throw new DomainRuleViolationException("Unknown gaze tracking policy.");
        }
        GazeTrackingPolicy = policy;
    }

    public ExperimentInterface AddInterface(
        string name,
        string? description,
        string startUrl,
        string versionLabel,
        int defaultPresentationOrder)
    {
        return AddInterface(
            name,
            description,
            InterfaceDeliveryMode.External,
            startUrl,
            null,
            versionLabel,
            defaultPresentationOrder);
    }

    public ExperimentInterface AddInterface(
        string name,
        string? description,
        InterfaceDeliveryMode deliveryMode,
        string? startUrl,
        string? hostedTemplateKey,
        string versionLabel,
        int defaultPresentationOrder)
    {
        EnsureDraft();

        var normalizedName = Guard.Required(
            name,
            nameof(ExperimentInterface.Name),
            ExperimentInterface.NameMaxLength);
        var order = Guard.Positive(defaultPresentationOrder, nameof(defaultPresentationOrder));

        if (_interfaces.Any(item => item.DefaultPresentationOrder == order))
        {
            throw new DomainRuleViolationException(
                $"Interface presentation order {order} is already used in this experiment.");
        }

        if (_interfaces.Any(item => string.Equals(
                item.Name,
                normalizedName,
                StringComparison.OrdinalIgnoreCase)))
        {
            throw new DomainRuleViolationException(
                $"Interface name '{normalizedName}' is already used in this experiment.");
        }

        var experimentInterface = ExperimentInterface.Create(
            Id,
            normalizedName,
            description,
            deliveryMode,
            startUrl,
            hostedTemplateKey,
            versionLabel,
            order);

        _interfaces.Add(experimentInterface);
        return experimentInterface;
    }

    public ExperimentTask AddTask(
        Guid experimentInterfaceId,
        string title,
        string instructions,
        int defaultPresentationOrder,
        TaskCompletionMode completionMode)
    {
        EnsureDraft();

        var experimentInterface = _interfaces.SingleOrDefault(item => item.Id == experimentInterfaceId)
            ?? throw new DomainRuleViolationException(
                "The interface does not belong to this experiment.");

        return experimentInterface.AddTask(
            title,
            instructions,
            defaultPresentationOrder,
            completionMode);
    }

    public void UpdateInterface(
        Guid experimentInterfaceId,
        string name,
        string? description,
        InterfaceDeliveryMode deliveryMode,
        string? startUrl,
        string? hostedTemplateKey,
        string versionLabel,
        int defaultPresentationOrder)
    {
        EnsureDraft();
        var definition = _interfaces.SingleOrDefault(item => item.Id == experimentInterfaceId)
            ?? throw new DomainRuleViolationException(
                "The interface does not belong to this experiment.");
        var normalizedName = Guard.Required(
            name,
            nameof(ExperimentInterface.Name),
            ExperimentInterface.NameMaxLength);
        var order = Guard.Positive(defaultPresentationOrder, nameof(defaultPresentationOrder));
        if (_interfaces.Any(item => item.Id != experimentInterfaceId
            && item.DefaultPresentationOrder == order))
        {
            throw new DomainRuleViolationException(
                $"Interface presentation order {order} is already used in this experiment.");
        }
        if (_interfaces.Any(item => item.Id != experimentInterfaceId
            && string.Equals(item.Name, normalizedName, StringComparison.OrdinalIgnoreCase)))
        {
            throw new DomainRuleViolationException(
                $"Interface name '{normalizedName}' is already used in this experiment.");
        }
        definition.UpdateDefinition(
            normalizedName,
            description,
            deliveryMode,
            startUrl,
            hostedTemplateKey,
            versionLabel,
            order);
    }

    public void Publish(DateTimeOffset publishedAt)
    {
        EnsureDraft();

        if (_interfaces.Count == 0)
        {
            throw new DomainRuleViolationException(
                "An experiment must contain at least one interface before publication.");
        }

        if (_interfaces.Any(item => item.Tasks.Count == 0))
        {
            throw new DomainRuleViolationException(
                "Every experiment interface must contain at least one task before publication.");
        }

        Guard.Chronological(CreatedAt, publishedAt, nameof(PublishedAt));
        Status = ExperimentStatus.Published;
        PublishedAt = publishedAt;
    }

    public ExperimentAccessLink IssueAccessLink(
        byte[] tokenHash,
        DateTimeOffset createdAt,
        DateTimeOffset? expiresAt = null)
    {
        if (Status != ExperimentStatus.Published)
        {
            throw new DomainRuleViolationException(
                "Access links can only be issued for a published experiment.");
        }

        if (_accessLinks.Any(item => item.TokenHash.SequenceEqual(tokenHash)))
        {
            throw new DomainRuleViolationException("The access token hash is already registered.");
        }

        var link = ExperimentAccessLink.Create(Id, tokenHash, createdAt, expiresAt);
        _accessLinks.Add(link);
        return link;
    }

    public void Close(DateTimeOffset closedAt)
    {
        if (Status != ExperimentStatus.Published || PublishedAt is null)
        {
            throw new DomainRuleViolationException("Only a published experiment can be closed.");
        }

        Guard.Chronological(PublishedAt.Value, closedAt, nameof(ClosedAt));
        Status = ExperimentStatus.Closed;
        ClosedAt = closedAt;
    }

    public void Archive()
    {
        if (Status != ExperimentStatus.Closed)
        {
            throw new DomainRuleViolationException("Only a closed experiment can be archived.");
        }

        Status = ExperimentStatus.Archived;
    }

    private void EnsureDraft()
    {
        if (Status != ExperimentStatus.Draft)
        {
            throw new DomainRuleViolationException(
                "Published experiment definitions are immutable.");
        }
    }
}
