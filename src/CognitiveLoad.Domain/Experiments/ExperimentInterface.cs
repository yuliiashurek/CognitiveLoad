using CognitiveLoad.Domain.Common;

namespace CognitiveLoad.Domain.Experiments;

public sealed class ExperimentInterface : Entity
{
    public const int NameMaxLength = 200;
    public const int DescriptionMaxLength = 4000;
    public const int StartUrlMaxLength = 2048;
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
        string startUrl,
        string versionLabel,
        int defaultPresentationOrder)
        : base(id)
    {
        ExperimentId = Guard.Identifier(experimentId, nameof(ExperimentId));
        Name = Guard.Required(name, nameof(Name), NameMaxLength);
        Description = Guard.Optional(description, nameof(Description), DescriptionMaxLength);
        StartUrl = ValidateAbsoluteUrl(startUrl);
        VersionLabel = Guard.Required(versionLabel, nameof(VersionLabel), VersionLabelMaxLength);
        DefaultPresentationOrder = Guard.Positive(
            defaultPresentationOrder,
            nameof(DefaultPresentationOrder));
    }

    public Guid ExperimentId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public string StartUrl { get; private set; } = string.Empty;

    public string VersionLabel { get; private set; } = string.Empty;

    public int DefaultPresentationOrder { get; private set; }

    public IReadOnlyCollection<ExperimentTask> Tasks => _tasks.AsReadOnly();

    internal static ExperimentInterface Create(
        Guid experimentId,
        string name,
        string? description,
        string startUrl,
        string versionLabel,
        int defaultPresentationOrder)
    {
        return new ExperimentInterface(
            Guid.NewGuid(),
            experimentId,
            name,
            description,
            startUrl,
            versionLabel,
            defaultPresentationOrder);
    }

    internal ExperimentTask AddTask(
        string title,
        string instructions,
        int defaultPresentationOrder,
        TaskCompletionMode completionMode)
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
            completionMode);

        _tasks.Add(task);
        return task;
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
}
