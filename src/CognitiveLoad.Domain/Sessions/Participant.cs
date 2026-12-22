using System.Text.RegularExpressions;
using CognitiveLoad.Domain.Common;

namespace CognitiveLoad.Domain.Sessions;

public sealed partial class Participant : Entity
{
	public const int AnonymousCodeMaxLength = 23;
	public string AnonymousCode { get; private set; } = string.Empty;
	public DateTimeOffset CreatedAt { get; private set; }


	#region Внутрішні методи

	internal static Participant Create(string anonymousCode, DateTimeOffset createdAt)
	{
		var result = Guid.NewGuid();
		return new Participant(result, anonymousCode, createdAt);
	}

	#endregion


	#region Приватні методи

	private Participant()
	{
	}

	private Participant(Guid id, string anonymousCode, DateTimeOffset createdAt) : base(id)
	{
		AnonymousCode = NormalizeAnonymousCode(anonymousCode);
		CreatedAt = createdAt;
	}

	private static string NormalizeAnonymousCode(string anonymousCode)
	{
		var normalized = Guard.Required(anonymousCode, nameof(AnonymousCode), AnonymousCodeMaxLength)
			.ToUpperInvariant();
		if (!AnonymousCodePattern().IsMatch(normalized))
		{
			throw new DomainRuleViolationException("AnonymousCode must use the format P- followed by 8 to 20 uppercase letters or digits.");
		}

		return normalized;
	}

	[GeneratedRegex("^P-[A-Z0-9]{8,20}$", RegexOptions.CultureInvariant)]
	private static partial Regex AnonymousCodePattern();

	#endregion
}
