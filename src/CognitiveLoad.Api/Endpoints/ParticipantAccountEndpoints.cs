using System.Security.Claims;
using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Api.Endpoints;

public static class ParticipantAccountEndpoints
{
    public static void MapParticipantAccountEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/account").RequireAuthorization().RequireRateLimiting("accounts");
        group.MapGet("/invitations", async (ClaimsPrincipal user, CognitiveLoadDbContext db) =>
        {
            var account = (await db.Users.FindAsync(Id(user)))!;
            var invitations = await (from invitation in db.Set<Invitation>()
                join sender in db.Users on invitation.AdministratorId equals sender.Id
                where invitation.Email == account.NormalizedEmail && invitation.Status == "Pending" && invitation.ExpiresAt > DateTimeOffset.UtcNow && !sender.IsDeleted
                orderby invitation.CreatedAt descending
                select new { invitation.Id, invitation.Email, invitation.ExpiresAt, invitedBy = sender.DisplayName, experiment = db.Experiments.Where(x => x.Id == invitation.ExperimentId).Select(x => x.Title).FirstOrDefault() }).ToArrayAsync();
            return Results.Ok(invitations);
        });
        group.MapPost("/invitations/{id:guid}/accept", async (Guid id, ClaimsPrincipal user, CognitiveLoadDbContext db) =>
        {
            var account = (await db.Users.FindAsync(Id(user)))!;
            if (await db.Set<ParticipantProfile>().FindAsync(account.Id) is null) return Results.BadRequest(new { message = "Спочатку заповніть профіль учасника." });
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var invitation = await db.Set<Invitation>().SingleOrDefaultAsync(x => x.Id == id && x.Email == account.NormalizedEmail);
            if (invitation is null) return Results.NotFound();
            if (invitation.Status == "Accepted" && invitation.RecipientId == account.Id) return Results.Ok(new { message = "Запрошення вже прийнято." });
            if (invitation.Status != "Pending" || invitation.ExpiresAt <= DateTimeOffset.UtcNow) return AccountEndpoints.InvalidLink();
            if (invitation.ExperimentId is Guid experimentId && !await db.Experiments.AnyAsync(x => x.Id == experimentId && x.Status == ExperimentStatus.Published && EF.Property<Guid?>(x, "OwnerAccountId") == invitation.AdministratorId)) return Results.BadRequest(new { message = "Експеримент більше не доступний." });
            if (!await db.Set<AdministratorParticipant>().AnyAsync(x => x.AdministratorId == invitation.AdministratorId && x.ParticipantId == account.Id)) db.Add(new AdministratorParticipant { AdministratorId = invitation.AdministratorId, ParticipantId = account.Id });
            if (invitation.ExperimentId is Guid assigned && !await db.Set<ExperimentAssignment>().AnyAsync(x => x.ExperimentId == assigned && x.ParticipantId == account.Id)) db.Add(new ExperimentAssignment { ExperimentId = assigned, ParticipantId = account.Id });
            invitation.Status = "Accepted"; invitation.AcceptedAt = DateTimeOffset.UtcNow; invitation.RecipientId = account.Id;
            await db.SaveChangesAsync(); await tx.CommitAsync(); return Results.Ok(new { message = "Запрошення прийнято." });
        }).RequireAuthorization("Participant").AddEndpointFilter(async (context, next) =>
        {
            for (var attempt = 0; ; attempt++) try { return await next(context); }
                catch (Exception e) when (attempt < 2 && e.GetBaseException() is Npgsql.PostgresException { SqlState: "40001" }) { context.HttpContext.RequestServices.GetRequiredService<CognitiveLoadDbContext>().ChangeTracker.Clear(); }
        });
        group.MapPost("/invitations/{id:guid}/decline", async (Guid id, ClaimsPrincipal user, CognitiveLoadDbContext db) =>
        {
            var account = (await db.Users.FindAsync(Id(user)))!;
            var invitation = await db.Set<Invitation>().SingleOrDefaultAsync(x => x.Id == id && x.Email == account.NormalizedEmail && x.Status == "Pending");
            if (invitation is null) return Results.NotFound(); invitation.Status = "Cancelled"; invitation.TokenVersion = Guid.NewGuid(); await db.SaveChangesAsync(); return Results.Ok(new { message = "Запрошення відхилено." });
        });
        group.MapGet("/experiments", async (ClaimsPrincipal user, CognitiveLoadDbContext db) =>
        {
            var id = Id(user);
            var items = await (from experiment in db.Experiments
                where (experiment.IsPublic && experiment.Status == ExperimentStatus.Published) || db.Set<ExperimentAssignment>().Any(x => x.ParticipantId == id && x.ExperimentId == experiment.Id)
                orderby experiment.CreatedAt descending
                select new { experiment.Id, experiment.Title, experiment.Status, experiment.IsPublic, experiment.AllowRepeatParticipation,
                    mine = db.Set<ExperimentAssignment>().Any(x => x.ParticipantId == id && x.ExperimentId == experiment.Id),
                    selfEnrolled = db.Set<ExperimentAssignment>().Any(x => x.ParticipantId == id && x.ExperimentId == experiment.Id && x.IsSelfEnrolled),
                    invitedBy = db.Users.Where(x => x.Id == EF.Property<Guid?>(experiment, "OwnerAccountId")).Select(x => x.DisplayName).FirstOrDefault(),
                    completed = db.Sessions.Any(s => EF.Property<Guid?>(s, "AccountId") == id && !s.IsVerification && s.Status == SessionStatus.Completed && db.ExperimentAccessLinks.Any(link => link.Id == s.ExperimentAccessLinkId && link.ExperimentId == experiment.Id)) }).ToArrayAsync();
            var profile = await db.Set<ParticipantProfile>().FindAsync(id);
            var audiences = await db.Set<ExperimentAudience>().AsNoTracking().ToDictionaryAsync(x => x.ExperimentId);
            return Results.Ok(items.Where(x => x.mine || (profile is not null && (!audiences.TryGetValue(x.Id, out var audience) || audience.Matches(profile)))));
        }).RequireAuthorization("Participant");
        group.MapPost("/experiments/{id:guid}/enter", async (Guid id, ClaimsPrincipal user, CognitiveLoadDbContext db, IAccessTokenService tokens, IReferenceSetupService references) =>
        {
            var participant = Id(user); if (await db.Set<ParticipantProfile>().FindAsync(participant) is null) return Results.BadRequest(new { message = "Спочатку заповніть свій профіль." });
            var experiment = await db.Experiments.SingleOrDefaultAsync(x => x.Id == id && x.Status == ExperimentStatus.Published && (x.IsPublic || db.Set<ExperimentAssignment>().Any(a => a.ParticipantId == participant && a.ExperimentId == id)));
            if (experiment is null) return Results.NotFound();
            if (!await db.Set<ExperimentAssignment>().AnyAsync(x => x.ExperimentId == id && x.ParticipantId == participant)) {
                var audience = await db.Set<ExperimentAudience>().FindAsync(id);
                if (audience is not null && !audience.Matches((await db.Set<ParticipantProfile>().FindAsync(participant))!)) return Results.NotFound();
            }
            if (!experiment.AllowRepeatParticipation && await Completed(db, participant, id)) return Results.BadRequest(new { message = "Ви вже пройшли цей експеримент. Повторне проходження вимкнене." });
            await references.EnsureExperimentReadyAsync(id, default);
            if (!await db.Set<ExperimentAssignment>().AnyAsync(a => a.ParticipantId == participant && a.ExperimentId == id)) db.Add(new ExperimentAssignment { ExperimentId = id, ParticipantId = participant, IsSelfEnrolled = true });
            var raw = tokens.Generate(); var link = experiment.IssueAccessLink(tokens.Hash(raw), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(2));
            db.Add(link); db.Entry(link).Property<Guid?>("AccountId").CurrentValue = participant; await db.SaveChangesAsync();
            return Results.Ok(new { accessToken = raw });
        }).RequireAuthorization("Participant");
    }
    internal static Task<bool> Completed(CognitiveLoadDbContext db, Guid account, Guid experiment) => db.Sessions.AnyAsync(s => EF.Property<Guid?>(s, "AccountId") == account && !s.IsVerification && s.Status == SessionStatus.Completed && db.ExperimentAccessLinks.Any(link => link.Id == s.ExperimentAccessLinkId && link.ExperimentId == experiment));
    static Guid Id(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
