using System.Text.RegularExpressions;
using CognitiveLoad.Domain.Common;

namespace CognitiveLoad.Domain.Sessions;

public sealed partial class Participant : Entity
{
    public const int AnonymousCodeMaxLength = 23;

    private Participant()
    {
    }

    private Participant(Guid id, string anonymousCode, DateTimeOffset createdAt)
        : base(id)
    {
        AnonymousCode = NormalizeAnonymousCode(anonymousCode);
        CreatedAt = createdAt;
    }

    public string AnonymousCode { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    internal static Participant Create(string anonymousCode, DateTimeOffset createdAt)
    {
        return new Participant(Guid.NewGuid(), anonymousCode, createdAt);
    }

    private static string NormalizeAnonymousCode(string anonymousCode)
    {
        var normalized = Guard.Required(
            anonymousCode,
            nameof(AnonymousCode),
            AnonymousCodeMaxLength).ToUpperInvariant();

        if (!AnonymousCodePattern().IsMatch(normalized))
        {
            throw new DomainRuleViolationException(
                "AnonymousCode must use the format P- followed by 8 to 20 uppercase letters or digits.");
        }

        return normalized;
    }

    [GeneratedRegex("^P-[A-Z0-9]{8,20}$", RegexOptions.CultureInvariant)]
    private static partial Regex AnonymousCodePattern();
}
