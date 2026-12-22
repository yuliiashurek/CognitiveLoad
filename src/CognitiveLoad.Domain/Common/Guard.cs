namespace CognitiveLoad.Domain.Common;

internal static class Guard
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє та нормалізує обов'язкове текстове значення.
	/// </summary>
	public static string Required(string? value, string fieldName, int maxLength)
	{
		var normalized = value?.Trim();
		if (string.IsNullOrWhiteSpace(normalized))
		{
			throw new DomainRuleViolationException($"{fieldName} is required.");
		}

		if (normalized.Length > maxLength)
		{
			throw new DomainRuleViolationException($"{fieldName} cannot exceed {maxLength} characters.");
		}

		return normalized;
	}

	/// <summary>
	/// Нормалізує необов'язкове текстове значення та перевіряє його довжину.
	/// </summary>
	public static string? Optional(string? value, string fieldName, int maxLength)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return null;
		}

		var normalized = value.Trim();
		if (normalized.Length > maxLength)
		{
			throw new DomainRuleViolationException($"{fieldName} cannot exceed {maxLength} characters.");
		}

		return normalized;
	}

	/// <summary>
	/// Перевіряє, чи є числове значення додатним.
	/// </summary>
	public static int Positive(int value, string fieldName)
	{
		if (value <= 0)
		{
			throw new DomainRuleViolationException($"{fieldName} must be greater than zero.");
		}

		return value;
	}

	/// <summary>
	/// Перевіряє коректність ідентифікатора.
	/// </summary>
	public static Guid Identifier(Guid value, string fieldName)
	{
		if (value == Guid.Empty)
		{
			throw new DomainRuleViolationException($"{fieldName} cannot be empty.");
		}

		return value;
	}

	/// <summary>
	/// Перевіряє хронологічний порядок двох моментів часу.
	/// </summary>
	public static void Chronological(DateTimeOffset earlier, DateTimeOffset later, string laterFieldName)
	{
		if (later < earlier)
		{
			throw new DomainRuleViolationException($"{laterFieldName} cannot be earlier than {earlier:O}.");
		}
	}

	#endregion
}
