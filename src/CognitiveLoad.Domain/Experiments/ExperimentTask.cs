using CognitiveLoad.Domain.Common;

namespace CognitiveLoad.Domain.Experiments;

public sealed class ExperimentTask : Entity
{
    public const int TitleMaxLength = 200;
    public const int InstructionsMaxLength = 8000;

    private ExperimentTask()
    {
    }

    private ExperimentTask(
        Guid id,
        Guid experimentInterfaceId,
        string title,
        string instructions,
        int defaultPresentationOrder,
        TaskCompletionMode completionMode)
        : base(id)
    {
        if (!Enum.IsDefined(completionMode))
        {
            throw new DomainRuleViolationException("Unknown task completion mode.");
        }

        ExperimentInterfaceId = Guard.Identifier(
            experimentInterfaceId,
            nameof(ExperimentInterfaceId));
        Title = Guard.Required(title, nameof(Title), TitleMaxLength);
        Instructions = Guard.Required(instructions, nameof(Instructions), InstructionsMaxLength);
        DefaultPresentationOrder = Guard.Positive(
            defaultPresentationOrder,
            nameof(DefaultPresentationOrder));
        CompletionMode = completionMode;
    }

    public Guid ExperimentInterfaceId { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public string Instructions { get; private set; } = string.Empty;

    public int DefaultPresentationOrder { get; private set; }

    public TaskCompletionMode CompletionMode { get; private set; }

    internal static ExperimentTask Create(
        Guid experimentInterfaceId,
        string title,
        string instructions,
        int defaultPresentationOrder,
        TaskCompletionMode completionMode)
    {
        return new ExperimentTask(
            Guid.NewGuid(),
            experimentInterfaceId,
            title,
            instructions,
            defaultPresentationOrder,
            completionMode);
    }
}
