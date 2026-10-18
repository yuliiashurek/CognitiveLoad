using System.Text.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace CognitiveLoad.ParticipantWeb.Hosted;

public sealed record HostedSessionTicket(Guid SessionId, string Token, DateTimeOffset ExpiresAt);

public sealed class HostedSessionTicketService(IDataProtectionProvider dataProtectionProvider)
{
    public const string CookieName = "CognitiveLoad.HostedSession";
    private readonly IDataProtector _protector = dataProtectionProvider.CreateProtector(
        "CognitiveLoad.ParticipantWeb.HostedSession.v1");

    public string Protect(HostedSessionTicket ticket) =>
        _protector.Protect(JsonSerializer.Serialize(ticket));

    public HostedSessionTicket? Unprotect(string? protectedValue)
    {
        if (string.IsNullOrWhiteSpace(protectedValue))
            return null;

        try
        {
            var ticket = JsonSerializer.Deserialize<HostedSessionTicket>(
                _protector.Unprotect(protectedValue));
            return ticket is null || ticket.SessionId == Guid.Empty
                || string.IsNullOrWhiteSpace(ticket.Token)
                || ticket.ExpiresAt <= DateTimeOffset.UtcNow
                    ? null
                    : ticket;
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException)
        {
            return null;
        }
    }
}
