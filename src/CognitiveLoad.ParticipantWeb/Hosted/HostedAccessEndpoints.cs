namespace CognitiveLoad.ParticipantWeb.Hosted;

public static class HostedAccessEndpoints
{
    public static IEndpointRouteBuilder MapHostedAccessEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/hosted/access", BootstrapAsync);
        endpoints.MapGet("/api/hosted/session-credential", RestoreAsync);
        return endpoints;
    }

    private static async Task<IResult> BootstrapAsync(
        HostedAccessRequest request,
        HttpContext context,
        IHostedSessionApiClient sessions,
        HostedSessionTicketService tickets,
        CancellationToken cancellationToken)
    {
        if (request.SessionId == Guid.Empty
            || string.IsNullOrWhiteSpace(request.SessionAccessToken)
            || request.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            return Results.BadRequest(new { error = "A valid participant Session credential is required." });
        }

        var ticket = new HostedSessionTicket(
            request.SessionId,
            request.SessionAccessToken,
            request.ExpiresAt);
        try
        {
            await sessions.GetPlanAsync(ticket, cancellationToken);
        }
        catch (HostedSessionApiException exception)
        {
            return Results.Problem(
                statusCode: (int)exception.StatusCode,
                detail: exception.Message);
        }

        context.Response.Cookies.Append(
            HostedSessionTicketService.CookieName,
            tickets.Protect(ticket),
            new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                IsEssential = true,
                Expires = ticket.ExpiresAt,
                Path = "/"
            });
        return Results.NoContent();
    }

    private static async Task<IResult> RestoreAsync(
        HttpContext context,
        IHostedSessionApiClient sessions,
        HostedSessionTicketService tickets,
        CancellationToken cancellationToken)
    {
        var ticket = tickets.Unprotect(context.Request.Cookies[HostedSessionTicketService.CookieName]);
        if (ticket is null)
            return Results.Unauthorized();

        try
        {
            await sessions.GetPlanAsync(ticket, cancellationToken);
        }
        catch (HostedSessionApiException exception)
        {
            return Results.Problem(
                statusCode: (int)exception.StatusCode,
                detail: exception.Message);
        }

        return Results.Ok(new HostedCredentialResponse(
            ticket.SessionId,
            ticket.Token,
            ticket.ExpiresAt));
    }
}

public sealed record HostedAccessRequest(
    Guid SessionId,
    string SessionAccessToken,
    DateTimeOffset ExpiresAt);

public sealed record HostedCredentialResponse(
    Guid SessionId,
    string SessionAccessToken,
    DateTimeOffset ExpiresAt);
