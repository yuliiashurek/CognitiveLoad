using System.Security.Claims;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Antiforgery;

namespace CognitiveLoad.Api;

public sealed class AccountAccessMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext c, CognitiveLoadDbContext db, IAntiforgery antiforgery)
    {
        var path = c.Request.Path.Value ?? "";
        if (c.User.Identity?.IsAuthenticated == true && c.User.IsInRole("Participant") && path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
        {
            var allowed = new[] { "/api/account/csrf", "/api/account/me", "/api/account/activities", "/api/account/destinations", "/api/account/profile", "/api/account/login", "/api/account/logout", "/api/account/password", "/api/account/delete" };
            if (!allowed.Contains(path.TrimEnd('/'), StringComparer.OrdinalIgnoreCase) && !await db.Set<CognitiveLoad.Infrastructure.Security.ParticipantProfile>().AnyAsync(x => x.AccountId == Guid.Parse(c.User.FindFirstValue(ClaimTypes.NameIdentifier)!)))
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
            var experiments = new List<Guid?>();
            if (c.Request.RouteValues.TryGetValue("experimentId", out var e) && Guid.TryParse(e?.ToString(), out var eid)) experiments.Add(eid);
            if (c.Request.RouteValues.TryGetValue("taskId", out var t) && Guid.TryParse(t?.ToString(), out var tid)) experiments.Add(await db.ExperimentTasks.Where(x => x.Id == tid).Join(db.ExperimentInterfaces, x => x.ExperimentInterfaceId, x => x.Id, (task, i) => (Guid?)i.ExperimentId).SingleOrDefaultAsync());
            if (c.Request.RouteValues.TryGetValue("taskExecutionId", out var te) && Guid.TryParse(te?.ToString(), out var teid)) experiments.Add(await db.SessionTaskExecutions.Where(x => x.Id == teid).Join(db.ExperimentTasks, x => x.ExperimentTaskId, x => x.Id, (x, task) => task).Join(db.ExperimentInterfaces, x => x.ExperimentInterfaceId, x => x.Id, (task, i) => (Guid?)i.ExperimentId).SingleOrDefaultAsync());
            foreach (var experiment in experiments) if (experiment is null || !await db.Experiments.AnyAsync(x => x.Id == experiment && EF.Property<Guid?>(x, "OwnerAccountId") == owner)) { c.Response.StatusCode = 404; return; }
        }
        await next(c);
    }
}
