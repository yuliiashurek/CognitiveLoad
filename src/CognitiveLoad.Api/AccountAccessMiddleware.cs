using System.Security.Claims;
using CognitiveLoad.Application.Accounts;

using Microsoft.AspNetCore.Antiforgery;

namespace CognitiveLoad.Api;

public sealed class AccountAccessMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext c, IAccountAccessService access, IAntiforgery antiforgery)
    {
        var path = c.Request.Path.Value ?? "";
        if (c.User.Identity?.IsAuthenticated == true && c.User.IsInRole("Participant") && path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
        {
            var allowed = new[] { "/api/account/csrf", "/api/account/me", "/api/account/activities", "/api/account/destinations", "/api/account/profile", "/api/account/login", "/api/account/logout", "/api/account/password", "/api/account/delete" };
            if (!allowed.Contains(path.TrimEnd('/'), StringComparer.OrdinalIgnoreCase) && !await access.HasProfileAsync(Guid.Parse(c.User.FindFirstValue(ClaimTypes.NameIdentifier)!), c.RequestAborted))
            {
                c.Response.StatusCode = 403;
                await c.Response.WriteAsJsonAsync(new { code = "profile_required", message = "Заповніть профіль учасника, перш ніж продовжити.", profileUrl = "/Account?screen=profile" });
                return;
            }
        }
        if (path.StartsWith("/api/account",StringComparison.OrdinalIgnoreCase) || path.StartsWith("/api/admin",StringComparison.OrdinalIgnoreCase) || path.StartsWith("/api/invitations",StringComparison.OrdinalIgnoreCase)) { c.Response.Headers.CacheControl = "no-store"; c.Response.Headers["Referrer-Policy"] = "no-referrer"; }
        if ((path.StartsWith("/api/account",StringComparison.OrdinalIgnoreCase) || path.StartsWith("/api/admin",StringComparison.OrdinalIgnoreCase) || path.StartsWith("/api/invitations",StringComparison.OrdinalIgnoreCase)) && c.Request.Method is not ("GET" or "HEAD" or "OPTIONS"))
        {
            try { await antiforgery.ValidateRequestAsync(c); } catch (AntiforgeryValidationException) { c.Response.StatusCode = 400; await c.Response.WriteAsJsonAsync(new { message = "Оновіть сторінку та повторіть дію." }); return; }
        }
        if (path.StartsWith("/api/admin",StringComparison.OrdinalIgnoreCase))
        {
            if (c.User.Identity?.IsAuthenticated != true) { c.Response.StatusCode = 401; return; }
            if (!c.User.IsInRole("Administrator")) { c.Response.StatusCode = 403; return; }
            var owner = Guid.Parse(c.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            Guid? RouteId(string key) => c.Request.RouteValues.TryGetValue(key,out var value) && Guid.TryParse(value?.ToString(),out var id) ? id : null;
            if(!await access.OwnsResourcesAsync(owner,RouteId("experimentId"),RouteId("taskId"),RouteId("taskExecutionId"),c.RequestAborted)) { c.Response.StatusCode=404; return; }

        }
        await next(c);
    }
}
