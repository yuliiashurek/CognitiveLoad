using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CognitiveLoad.Application.Datasets;
using CognitiveLoad.Application.Analytics;
using CognitiveLoad.Application.Models;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Metrics;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Infrastructure.Accounts;
using CognitiveLoad.Infrastructure.Metrics;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

internal static class DemonstrationMaintenance
{
    private const string Marker = "synthetic-demonstration-2026-11-v1";
    private static Guid Id(string key) => new(SHA256.HashData(Encoding.UTF8.GetBytes(Marker + ":" + key)).AsSpan(0, 16));
    internal static async Task RunAsync(CognitiveLoadDbContext db, bool enhance)
    {
        var experiments = await DemonstrationPresentation.FindExperimentsAsync(db);
        var accountIds = Enumerable.Range(0, 12).Select(i => Id("person-" + i)).ToArray();
        var accounts = await db.Users.Where(x => accountIds.Contains(x.Id)).ToListAsync();
        var owners = experiments.Select(x => db.Entry(x).Property<Guid?>("OwnerAccountId").CurrentValue).Distinct().ToArray();
        var versions = await db.Set<WorkloadModelVersion>().Where(x => owners.Contains(x.AdministratorId) && x.Status == "Active")
            .Select(x => new { x.Id, x.MetricCount, x.FeatureVersion }).ToArrayAsync();
        var datasets = (IExperimentDatasetService)Activator.CreateInstance(
            typeof(TaskMetricService).Assembly.GetType("CognitiveLoad.Infrastructure.Datasets.ExperimentDatasetService")!, db)!;
        if (enhance)
        {
            await EnhanceAsync(db, experiments, accounts, datasets);
        }
        Console.WriteLine(JsonSerializer.Serialize(new { ActiveModels = versions,
            Accounts = accounts.Count, Confirmed = accounts.Count(x => x.EmailConfirmed), WithPassword = accounts.Count(x => x.PasswordHash != null) }));
        foreach (var experiment in experiments)
        {
            var dataset = await datasets.GetAsync(experiment.Id, DatasetPopulation.Normal, default);
            Console.WriteLine(JsonSerializer.Serialize(new { experiment.Title,
                Rows = dataset.Rows.Count, WithIndex = dataset.Rows.Count(x => x.IntegralIndex.HasValue),
                Statuses = dataset.Rows.GroupBy(x => x.IntegralIndexStatus).Select(g => new { Status = g.Key, Count = g.Count() }),
                Variants = dataset.Rows.GroupBy(x => x.ExperimentInterfaceId).Select(g => new
                {
                    Name = experiment.Interfaces.Single(x => x.Id == g.Key).Name,
                    Scores = g.Count(x => x.IntegralIndex.HasValue), MeanIndex = g.Select(x => x.IntegralIndex).Average(),
                    MeanTlx = g.Select(x => x.RawNasaTlxScore).Average()
                }) }));
        }
    }

    private static async Task EnhanceAsync(CognitiveLoadDbContext db, List<Experiment> experiments,
        List<Account> accounts, IExperimentDatasetService datasets)
    {
        if (accounts.Count != 12 || experiments.Count != 4)
            throw new InvalidOperationException("Expected the original demonstration batch; refusing to create replacement accounts.");
        var source = await db.Users.AsNoTracking().SingleAsync(x => x.NormalizedEmail == "YULIIASHUREK@GMAIL.COM" && !x.IsDeleted);
        if (string.IsNullOrEmpty(source.PasswordHash)) throw new InvalidOperationException("The source account has no password.");
        var ownerIds = experiments.Select(x => db.Entry(x).Property<Guid?>("OwnerAccountId").CurrentValue).Distinct().ToArray();
        if (ownerIds.Length != 1 || ownerIds[0] != source.Id) throw new InvalidOperationException("Unexpected demonstration owner.");
        var beforeAccountCount = await db.Users.CountAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7810223)");
        var addresses = new[]
        {
            "olenka.sun_29@gmail.com", "andrii.melnychenko@ukr.net", "mariia.levchenko@gmail.com",
            "night.owl_913@outlook.com", "sofiia.romaniuk@i.ua", "nazar_404x@gmail.com",
            "iryna.savchuk@ukr.net", "m.pol_07@outlook.com", "katrin.moon88@gmail.com",
            "lex_krav77@i.ua", "vika.fox_32@ukr.net", "taras.qbit40@gmail.com"
        };
        var changedEmails = 0;
        for (var i = 0; i < addresses.Length; i++)
        {
            var account = accounts.Single(x => x.Id == Id("person-" + i));
            var normalized = addresses[i].ToUpperInvariant();
            if (await db.Users.AnyAsync(x => x.Id != account.Id && x.NormalizedEmail == normalized))
                throw new InvalidOperationException("A demonstration address is already in use.");
            var changed = account.Email != addresses[i] || !account.EmailConfirmed || account.PasswordHash != source.PasswordHash
                || account.LockoutEnd != null || account.AccessFailedCount != 0;
            if (account.Email != addresses[i]) changedEmails++;
            account.Email = account.UserName = addresses[i];
            account.NormalizedEmail = account.NormalizedUserName = normalized;
            // Identity's standard hash is copied inside the DB process; no password or hash is printed or exported.
            account.PasswordHash = source.PasswordHash;
            account.EmailConfirmed = true;
            account.LockoutEnd = null;
            account.AccessFailedCount = 0;
            account.LastMode = "Participant";
            if (changed)
            {
                account.SecurityStamp = Guid.NewGuid().ToString();
                account.ConcurrencyStamp = Guid.NewGuid().ToString();
            }
        }
        var experimentIds = experiments.Select(x => x.Id).ToArray();
        var tasks = experiments.SelectMany(x => x.Interfaces).SelectMany(x => x.Tasks).ToDictionary(x => x.Id);
        var taskIds = tasks.Keys.ToArray();
        var executions = await db.SessionTaskExecutions.Where(x => taskIds.Contains(x.ExperimentTaskId)).ToListAsync();
        var executionIds = executions.Select(x => x.Id).ToArray();
        var oldMetrics = await db.TaskMetricResults.Where(x => executionIds.Contains(x.SessionTaskExecutionId)).ToListAsync();
        foreach (var metric in oldMetrics)
        {
            using var metadata = JsonDocument.Parse(metric.InputsJson);
            if (!metadata.RootElement.TryGetProperty("Source", out var origin) || origin.GetString() != Marker)
                throw new InvalidOperationException("Refusing to change a metric outside the synthetic batch.");
            var definition = tasks[executions.Single(x => x.Id == metric.SessionTaskExecutionId).ExperimentTaskId];
            db.Entry(metric).Property(x => x.AlgorithmVersion).CurrentValue = definition.MetricAlgorithmVersion;
        }

        // Bring the single-interface demonstration above the same five-passages rule as real studies.
        var single = experiments.Single(x => x.Title == "Редагування реквізитів заявки");
        var variant = single.Interfaces.Single();
        var definitionTask = variant.Tasks.Single();
        var access = await db.ExperimentAccessLinks.Where(x => x.ExperimentId == single.Id).OrderBy(x => x.CreatedAt).FirstAsync();
        var addedSessions = 0;
        for (var i = 0; i < 3; i++)
        {
            var code = "P-" + Id("enhanced-single-" + i).ToString("N")[..12].ToUpperInvariant();
            if (await db.Participants.AnyAsync(x => x.AnonymousCode == code)) continue;
            var account = accounts.Single(x => x.Id == Id("person-" + (8 + i)));
            var profile = await db.Set<ParticipantProfile>().SingleAsync(x => x.AccountId == account.Id);
            var started = single.ClosedAt!.Value.AddDays(-1).AddMinutes(i * 35);
            var session = Session.Start(access.Id, code, started);
            var execution = session.ScheduleInterface(variant.Id, 1, [new TaskPresentation(definitionTask.Id, 1)]);
            var task = execution.TaskExecutions.Single();
            var duration = 208000 + i * 17000;
            var finished = started.AddMilliseconds(duration);
            session.StartInterface(execution.Id, started);
            session.StartTask(execution.Id, task.Id, started);
            session.CompleteTask(execution.Id, task.Id, finished, TaskResultValidity.Success,
                JsonSerializer.Serialize(new { synthetic = true, source = Marker }));
            session.CompleteInterface(execution.Id, finished.AddSeconds(50));
            session.Complete(finished.AddSeconds(55));
            db.Add(session);
            db.Entry(session).Property<Guid?>("AccountId").CurrentValue = account.Id;
            db.Entry(session).Property<string>("ParticipantProfileSnapshot").CurrentValue = JsonSerializer.Serialize(profile);
            db.Entry(session).Property<bool>("TrainingEligible").CurrentValue = false;
            var actions = 19 + i;
            var visits = 11 + i;
            var mouse = 8.5 + i * .5;
            var inactivity = .12 + i * .015;
            db.Add(new TaskMetricResult
            {
                SessionTaskExecutionId = task.Id, AlgorithmVersion = definitionTask.MetricAlgorithmVersion,
                CalculatedAt = finished, TaskCompletionTimeMs = duration, TaskSuccess = true,
                MeaningfulActionCount = actions, WeightedErrorSum = i, WeightedErrorRate = (double)i / actions,
                StateVisitCount = visits, UniqueStateCount = 7, RevisitRate = (visits - 7d) / visits,
                InteractionOverhead = (actions - 12d) / 12, InactivityRatio = inactivity,
                TotalInactivityMs = duration * inactivity, ActualMousePathLength = mouse * 1600,
                ActualMousePathLengthNormalized = mouse, RelativeMousePathLength = (mouse - 5) / 5,
                InputsJson = JsonSerializer.Serialize(new
                {
                    Synthetic = true, Source = Marker, ReferenceActiveTimeMs = 110000,
                    ReferenceMeaningfulActions = 12, ReferenceMousePath = 5,
                    ReferenceMouseCoordinateSystem = "viewport-diagonal", ViewportWidth = 1440, ViewportHeight = 900,
                    DevicePixelRatio = 1, ContextPolicyVersion = 2, RevisitEligibleForAnalysis = true
                })
            });
            db.Add(PostTaskWorkloadAssessment.Create(task.Id, 45 + i * 5, 15 + i * 5, 35 + i * 5,
                20 + i * 5, 50 + i * 5, 25 + i * 5, finished.AddSeconds(45)));
            addedSessions++;
        }
        GuardScope(db, accounts.Select(x => x.Id).ToHashSet(), oldMetrics.Select(x => x.Id).ToHashSet());
        await db.SaveChangesAsync();

        var active = await db.Set<WorkloadModelVersion>().AsNoTracking()
            .Where(x => x.AdministratorId == source.Id && x.Status == "Active").ToListAsync();
        if (!active.Any(x => x.MetricCount == 7)) throw new InvalidOperationException("A validated seven-metric model is required.");
        var addedPredictions = 0;
        foreach (var experiment in experiments)
        {
            var dataset = await datasets.GetAsync(experiment.Id, DatasetPopulation.Normal, default);
            foreach (var row in dataset.Rows.Where(x => x.FinishedAt.HasValue && x.IntegralIndexStatus is "awaiting-model" or "insufficient-interface-passages" or "versioned"))
            {
                var model = active.SingleOrDefault(x => x.MetricCount == row.IntegralIndexMetricCount);
                if (model is null || !RelativeWorkloadModel.Features(row, row.IntegralIndexMetricCount, out var features)) continue;
                var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(features))));
                if (await db.Set<WorkloadPrediction>().AnyAsync(x => x.SessionTaskExecutionId == row.SessionTaskExecutionId
                    && x.MetricCount == row.IntegralIndexMetricCount && x.FeatureHash == hash)) continue;
                db.Add(new WorkloadPrediction
                {
                    SessionTaskExecutionId = row.SessionTaskExecutionId, ModelVersionId = model.Id,
                    MetricCount = model.MetricCount, FeatureHash = hash,
                    Score = RelativeWorkloadModel.Predict(JsonSerializer.Deserialize<RidgeModel>(model.ModelJson)!, features)
                });
                addedPredictions++;
            }
        }
        await db.SaveChangesAsync();
        if (await db.Users.CountAsync() != beforeAccountCount) throw new InvalidOperationException("Account count changed unexpectedly.");
        var profileService = new InvitationService(db, null!, null!, null!, null!, null!);
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, source.Id.ToString())], "verification"));
        foreach (var account in accounts)
        {
            if ((await profileService.ByIdProfileAsync(account.Id, principal)).StatusCode != 200)
                throw new InvalidOperationException("A demonstration profile is not accessible.");
            if (account.PasswordHash != source.PasswordHash || !account.EmailConfirmed || account.LockoutEnd != null)
                throw new InvalidOperationException("A demonstration login is not configured.");
        }
        foreach (var experiment in experiments.Where(x => x.Interfaces.Count > 1 && x.Status != ExperimentStatus.Draft))
        {
            var dataset = await datasets.GetAsync(experiment.Id, DatasetPopulation.Normal, default);
            if (dataset.Rows.Count(x => x.IntegralIndex.HasValue) < 12)
                throw new InvalidOperationException("The A/B comparison has insufficient calculated scores.");
        }
        await transaction.CommitAsync();
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            UpdatedExistingAccounts = accounts.Count, ChangedEmails = changedEmails, AddedAccounts = 0,
            ProfilesAccessible = accounts.Count, AddedSessions = addedSessions, AddedPredictions = addedPredictions,
            PasswordMatchesRequestedAccount = true, OriginalResearchDataChanged = false
        }));
    }

    private static void GuardScope(CognitiveLoadDbContext db, HashSet<Guid> accounts, HashSet<Guid> metrics)
    {
        db.ChangeTracker.DetectChanges();
        foreach (var entry in db.ChangeTracker.Entries())
        {
            if (entry.State == EntityState.Deleted) throw new InvalidOperationException("Deletion is not allowed.");
            if (entry.State == EntityState.Modified && !(entry.Entity is Account a && accounts.Contains(a.Id)
                || entry.Entity is TaskMetricResult m && metrics.Contains(m.Id)))
                throw new InvalidOperationException("An entity outside the requested demonstration scope was modified.");
        }
    }
}
