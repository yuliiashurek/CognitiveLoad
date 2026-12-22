using System.Text.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace CognitiveLoad.ParticipantWeb.Hosted;

public record HostedSessionTicket(Guid SessionId, string Token, DateTimeOffset ExpiresAt);
public class HostedSessionTicketService(IDataProtectionProvider dataProtectionProvider)
{
	public const string CookieName = "CognitiveLoad.HostedSession";
	private readonly IDataProtector _protector = dataProtectionProvider.CreateProtector("CognitiveLoad.ParticipantWeb.HostedSession.v1");

	#region Публічні методи

	/// <summary>
	/// Створює захищене представлення даних доступу.
	/// </summary>
	public string Protect(HostedSessionTicket ticket)
	{
		return _protector.Protect(JsonSerializer.Serialize(ticket));
	}

	/// <summary>
	/// Відновлює та перевіряє захищені дані доступу.
	/// </summary>
	public HostedSessionTicket? Unprotect(string? protectedValue)
	{
		if (string.IsNullOrWhiteSpace(protectedValue))
		{
			return null;
		}

		try
		{
			var ticket = JsonSerializer.Deserialize<HostedSessionTicket>(_protector.Unprotect(protectedValue));
			return ticket is null || ticket.SessionId == Guid.Empty || string.IsNullOrWhiteSpace(ticket.Token)
				|| ticket.ExpiresAt <= DateTimeOffset.UtcNow ? null : ticket;
		}
		catch (Exception exception)when (exception is CryptographicException or JsonException)
		{
			return null;
		}
	}

	#endregion
}
