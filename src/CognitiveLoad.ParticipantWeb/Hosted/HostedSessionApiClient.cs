using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CognitiveLoad.Application.Sessions;

namespace CognitiveLoad.ParticipantWeb.Hosted;

public sealed class HostedSessionApiException(HttpStatusCode statusCode, string message)
    : Exception(message)
{
    public HttpStatusCode StatusCode { get; } = statusCode;
}

public interface IHostedSessionApiClient
{
    Task<SessionPlanView> GetPlanAsync(
        HostedSessionTicket ticket,
        CancellationToken cancellationToken);
}

public sealed class HostedSessionApiClient(IHttpClientFactory clients) : IHostedSessionApiClient
{
    public async Task<SessionPlanView> GetPlanAsync(
        HostedSessionTicket ticket,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"api/public/sessions/{ticket.SessionId:D}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ticket.Token);
        using var response = await clients.CreateClient("CognitiveLoadApi")
            .SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HostedSessionApiException(
                response.StatusCode,
                response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                    ? "The participant Session credential is invalid or expired."
                    : "The participant Session could not be loaded.");
        }

        return await response.Content.ReadFromJsonAsync<SessionPlanView>(cancellationToken)
            ?? throw new HostedSessionApiException(
                HttpStatusCode.BadGateway,
                "The Session API returned an empty response.");
    }
}
