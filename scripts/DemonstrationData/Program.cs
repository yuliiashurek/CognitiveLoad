using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CognitiveLoad.Application.HostedInterfaces;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Metrics;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

const string marker = "synthetic-demonstration-2026-11-v1";
var apply = args.Contains("--apply");
var verify = args.Contains("--verify");
var now = DateTimeOffset.UtcNow;
var origin = now.AddDays(-18);
Guid Id(string key) => new(SHA256.HashData(Encoding.UTF8.GetBytes(marker + ":" + key)).AsSpan(0, 16));

var people = new (string First, string Last, string Email, int Age, string Activity, string Gender)[]
{
    ("Олена", "Ковальчук", "olena.kovalchuk", 29, "management", "female"),
    ("Андрій", "Мельниченко", "andrii.melnychenko", 34, "services", "male"),
    ("Марія", "Левченко", "mariia.levchenko", 26, "services", "female"),
    ("Дмитро", "Бондаренко", "dmytro.bondarenko", 31, "management", "male"),
    ("Софія", "Романюк", "sofiia.romaniuk", 22, "student", "female"),
    ("Назар", "Ткаченко", "nazar.tkachenko", 23, "student", "male"),
    ("Ірина", "Савчук", "iryna.savchuk", 24, "student", "female"),
    ("Максим", "Поліщук", "maksym.polishchuk", 21, "student", "male"),
    ("Катерина", "Мороз", "kateryna.moroz", 28, "it", "female"),
    ("Олексій", "Кравченко", "oleksii.kravchenko", 37, "finance", "male"),
    ("Вікторія", "Петренко", "viktoriia.petrenko", 32, "it", "female"),
    ("Тарас", "Олійник", "taras.oliinyk", 40, "engineering", "male")
};
var groupNames = new[] { "Фахівці служби підтримки", "Студенти магістратури", "Аналітики та інженери" };
var scenarios = new[]
{
    new Scenario("Опрацювання звернень клієнтів", "Знайдіть звернення A-104, змініть його пріоритет і категорію та збережіть результат.",
        ["Єдина форма звернення", "Вкладки звернення"], [HostedTemplateRegistry.RequestProcessingAV1Key, HostedTemplateRegistry.RequestProcessingBV1Key], 0, 6),
    new Scenario("Створення анкети зворотного зв’язку", "Створіть анкету зворотного зв’язку та налаштуйте параметри запитань за інструкцією.",
        ["Параметри у двох колонках", "Параметри у вкладках"], [SurveyReferenceProtocol.VariantAKey, SurveyReferenceProtocol.VariantBKey], 1, 6),
    new Scenario("Редагування реквізитів заявки", "Відкрийте заявку A-104, перевірте реквізити, задайте категорію та збережіть зміни.",
        ["Картка заявки"], [HostedTemplateRegistry.RequestProcessingAV1Key], 2, 4),
    new Scenario("Налаштування анкети для навчального курсу", "Створіть анкету оцінювання навчального курсу та налаштуйте обов’язкові запитання.",
        ["Налаштування у формі", "Налаштування у вкладках"], [SurveyReferenceProtocol.VariantAKey, SurveyReferenceProtocol.VariantBKey], 1, 0)
};

CognitiveLoadDbContext? db = null;
Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction = null;
Guid owner = Guid.Empty;
try
{
    if (apply || verify || args.Contains("--inspect") || args.Contains("--enhance") || args.Contains("--presentation") || args.Contains("--export-analytics") || args.Contains("--inspect-step-chart") || args.Contains("--vary-passages") || args.Contains("--balance-demo"))
    {
        using var config = JsonDocument.Parse(File.ReadAllText("src/CognitiveLoad.Api/appsettings.json"));
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__CognitiveLoadDatabase")
            ?? config.RootElement.GetProperty("ConnectionStrings").GetProperty("CognitiveLoadDatabase").GetString()!;
        var builder = new NpgsqlConnectionStringBuilder(connection) { Timeout = 5, CommandTimeout = 15 };
        db = new(new DbContextOptionsBuilder<CognitiveLoadDbContext>().UseNpgsql(builder.ConnectionString).Options);
        await db.Database.OpenConnectionAsync();
        if (args.Contains("--balance-demo"))
        {
            await DemonstrationVariation.BalanceAssessmentsAsync(db);
            return;
        }
        if (args.Contains("--vary-passages"))
        {
            await DemonstrationVariation.RunAsync(db);
            return;
        }
        if (args.Contains("--inspect-step-chart"))
        {
            await DemonstrationPresentation.InspectStepChartAsync(db);
            return;
        }
        if (args.Contains("--export-analytics"))
        {
            await DemonstrationPresentation.ExportAnalyticsAsync(db);
            return;
        }
        if (args.Contains("--presentation"))
        {
            await DemonstrationPresentation.RunAsync(db);
            return;
        }
        if (args.Contains("--inspect") || args.Contains("--enhance"))
        {
            await DemonstrationMaintenance.RunAsync(db, args.Contains("--enhance"));
            return;
        }
        if (verify)
        {
            var experimentIds = (await DemonstrationPresentation.FindExperimentsAsync(db)).Select(x => x.Id).ToArray();
            var linkIds = db.ExperimentAccessLinks.Where(x => experimentIds.Contains(x.ExperimentId)).Select(x => x.Id);
            var demoSessions = await db.Sessions.Where(x => linkIds.Contains(x.ExperimentAccessLinkId) && !x.IsVerification).ToArrayAsync();
            var ids = demoSessions.Select(x => x.Id).ToArray();
            var interfaceIds = db.SessionInterfaceExecutions.Where(x => ids.Contains(x.SessionId)).Select(x => x.Id);
            var taskIds = db.SessionTaskExecutions.Where(x => interfaceIds.Contains(x.SessionInterfaceExecutionId)).Select(x => x.Id);
            var accountIds = Enumerable.Range(0, people.Length).Select(i => Id("person-" + i)).ToArray();
            var groupIds = Enumerable.Range(0, groupNames.Length).Select(i => Id("group-" + i)).ToArray();
            var counts = new
            {
                Participants = await db.Users.CountAsync(x => accountIds.Contains(x.Id)),
                Groups = await db.Set<ParticipantGroup>().CountAsync(x => groupIds.Contains(x.Id)),
                Experiments = experimentIds.Length, Sessions = demoSessions.Length,
                TaskExecutions = await taskIds.CountAsync(),
                Assessments = await db.PostTaskWorkloadAssessments.CountAsync(x => taskIds.Contains(x.SessionTaskExecutionId)),
                Metrics = await db.TaskMetricResults.CountAsync(x => taskIds.Contains(x.SessionTaskExecutionId)),
                ExcludedFromTraining = demoSessions.All(x => !db.Entry(x).Property<bool>("TrainingEligible").CurrentValue)
            };
            var enhancementCode = "P-" + Id("enhanced-single-0").ToString("N")[..12].ToUpperInvariant();
            var enhanced = await db.Participants.AnyAsync(x => x.AnonymousCode == enhancementCode);
            if (counts.Participants != 12 || counts.Groups != 3 || counts.Experiments != 4 || counts.Sessions != (enhanced ? 21 : 18)
                || counts.TaskExecutions != (enhanced ? 35 : 32) || counts.Assessments != (enhanced ? 30 : 27)
                || counts.Metrics != (enhanced ? 31 : 28) || !counts.ExcludedFromTraining)
                throw new InvalidOperationException("Demonstration data verification failed.");
            Console.WriteLine(JsonSerializer.Serialize(counts, new JsonSerializerOptions { WriteIndented = true }));
            return;
        }
        transaction = await db.Database.BeginTransactionAsync();
        // The marker and all entities are committed together. Re-running never alters existing data.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7810223)");
        var markerId = Id("group-0");
        if (await db.Set<ParticipantGroup>().AnyAsync(x => x.Id == markerId))
        {
            Console.WriteLine("Демонстраційні записи вже існують. Нічого не змінено.");
            return;
        }
        var ownerIndex = Array.IndexOf(args, "--owner");
        owner = ownerIndex >= 0 ? Guid.Parse(args[ownerIndex + 1])
            : await db.Experiments.Where(x => EF.Property<Guid?>(x, "OwnerAccountId") != null)
                .GroupBy(x => EF.Property<Guid?>(x, "OwnerAccountId"))
                .OrderByDescending(x => x.Count()).Select(x => x.Key!.Value).FirstAsync();
        if (!await db.Users.AnyAsync(x => x.Id == owner && !x.IsDeleted))
            throw new InvalidOperationException("Власника експериментів не знайдено.");
    }

    var accounts = people.Select((p, i) => new Account
    {
        Id = Id("person-" + i), FirstName = p.First, LastName = p.Last, DisplayName = $"{p.First} {p.Last}",
        Email = p.Email + "@participants.invalid", UserName = p.Email + "@participants.invalid",
        NormalizedEmail = (p.Email + "@participants.invalid").ToUpperInvariant(),
        NormalizedUserName = (p.Email + "@participants.invalid").ToUpperInvariant(),
        CreatedAt = origin.AddDays(-3), UpdatedAt = origin, SecurityStamp = Guid.NewGuid().ToString(),
        LockoutEnabled = true, LockoutEnd = DateTimeOffset.MaxValue
    }).ToArray();
    var profiles = people.Select((p, i) => new ParticipantProfile
    {
        AccountId = accounts[i].Id, Age = p.Age, AgeUpdatedAt = origin, Activity = p.Activity,
        Gender = p.Gender, ComputerExperience = i % 3 == 0 ? "intermediate" : "advanced",
        WebFrequency = "daily", IsPublic = false, AllowExperimentInvitations = false
    }).ToArray();
    var groups = groupNames.Select((name, i) => new ParticipantGroup
    {
        Id = Id("group-" + i), AdministratorId = owner, Name = name,
        NormalizedName = name.ToUpperInvariant(), Description = $"Учасники групи «{name}».", CreatedAt = origin
    }).ToArray();
    db?.AddRange(accounts);
    db?.AddRange(profiles);
    db?.AddRange(groups);
    for (var p = 0; p < people.Length; p++)
    {
        db?.Add(new IdentityUserRole<Guid> { UserId = accounts[p].Id, RoleId = Guid.Parse("bc471e4a-677d-432a-8a64-920dca025002") });
        db?.Add(new AdministratorParticipant { AdministratorId = owner, ParticipantId = accounts[p].Id, CreatedAt = origin });
        db?.Add(new ParticipantGroupMember { GroupId = groups[p / 4].Id, ParticipantId = accounts[p].Id });
    }

    var sessions = new List<Session>();
    var metrics = new List<TaskMetricResult>();
    var assessments = new List<PostTaskWorkloadAssessment>();
    var experiments = new List<Experiment>();
    for (var e = 0; e < scenarios.Length; e++)
    {
        var scenario = scenarios[e];
        var experiment = Experiment.Create(scenario.Title, scenario.Instruction, origin, requiresPostTaskAssessment: true);
        experiment.SetParticipationPolicy(false, false);
        for (var v = 0; v < scenario.Names.Length; v++)
        {
            var variant = experiment.AddInterface(scenario.Names[v], null, InterfaceDeliveryMode.Hosted, null,
                scenario.Templates[v], "1.0.0", v + 1, ((char)('A' + v)).ToString());
            experiment.AddTask(variant.Id, scenario.Title, scenario.Instruction, 1, TaskCompletionMode.ClientSignal,
                referenceMeaningfulActionCount: 12, referenceMousePathLength: 5, taskKey: "primary-task");
        }
        experiments.Add(experiment);
        db?.Add(experiment);
        if (db != null) db.Entry(experiment).Property<Guid?>("OwnerAccountId").CurrentValue = owner;
        db?.Add(new ExperimentGroupAssignment { ExperimentId = experiment.Id, GroupId = groups[scenario.Group].Id, CreatedAt = origin });
        if (e == 3) continue; // A draft demonstrates preparation without publishing a fictitious study.
        experiment.Publish(origin.AddDays(1));
        var link = experiment.IssueAccessLink(SHA256.HashData(RandomNumberGenerator.GetBytes(32)), origin.AddDays(1));
        if (db != null) db.Entry(link).Property<Guid?>("AccountId").CurrentValue = owner;
        var count = scenario.Completed + (e == 0 ? 2 : 0);
        for (var p = 0; p < count; p++)
        {
            var person = (scenario.Group * 4 + p) % people.Length;
            db?.Add(new ExperimentAssignment { ExperimentId = experiment.Id, ParticipantId = accounts[person].Id, CreatedAt = origin.AddDays(1) });
            var started = origin.AddDays(3 + p + e).AddMinutes(15 * p);
            var session = Session.Start(link.Id, "P-" + Id($"passage-{e}-{p}").ToString("N")[..12].ToUpperInvariant(), started);
            var variants = experiment.Interfaces.OrderBy(x => x.DefaultPresentationOrder).ToArray();
            if (p % 2 == 1) Array.Reverse(variants);
            for (var v = 0; v < variants.Length; v++)
                session.ScheduleInterface(variants[v].Id, v + 1, variants[v].Tasks.Select(t => new TaskPresentation(t.Id, 1)));
            db?.Add(session);
            if (db != null)
            {
                db.Entry(session).Property<Guid?>("AccountId").CurrentValue = accounts[person].Id;
                db.Entry(session).Property<string>("ParticipantProfileSnapshot").CurrentValue = JsonSerializer.Serialize(profiles[person]);
                db.Entry(session).Property<bool>("TrainingEligible").CurrentValue = false;
            }
            sessions.Add(session);
            var clock = started;
            foreach (var execution in session.InterfaceExecutions.OrderBy(x => x.PresentationOrder))
            {
                var task = execution.TaskExecutions.Single();
                session.StartInterface(execution.Id, clock);
                session.StartTask(execution.Id, task.Id, clock);
                if (p >= scenario.Completed)
                {
                    if (p > scenario.Completed) session.Abandon(clock.AddMinutes(3));
                    break;
                }
                var condition = experiment.Interfaces.Single(x => x.Id == execution.ExperimentInterfaceId).DefaultPresentationOrder - 1;
                var seconds = 135 + p * 19 + condition * 34 + e * 12;
                var failed = e == 2 && p == 3;
                clock = clock.AddSeconds(seconds);
                if (failed) session.FailTask(execution.Id, task.Id, clock);
                else session.CompleteTask(execution.Id, task.Id, clock, TaskResultValidity.Success,
                    JsonSerializer.Serialize(new { synthetic = true, source = marker }));
                var actions = 16 + p + condition * 3;
                var errors = p % 3 + (failed ? 3 : 0);
                var visits = 8 + p + condition;
                var unique = 7;
                var inactivity = .08 + p * .018 + condition * .025;
                var mouse = 7.2 + p * .5 + condition * 1.2;
                metrics.Add(new TaskMetricResult
                {
                    SessionTaskExecutionId = task.Id, AlgorithmVersion = experiment.Interfaces.SelectMany(x => x.Tasks)
                        .Single(x => x.Id == task.ExperimentTaskId).MetricAlgorithmVersion, CalculatedAt = clock,
                    TaskCompletionTimeMs = seconds * 1000, TaskSuccess = !failed, MeaningfulActionCount = actions,
                    WeightedErrorSum = errors, WeightedErrorRate = (double)errors / actions,
                    StateVisitCount = visits, UniqueStateCount = unique, RevisitRate = (double)(visits - unique) / visits,
                    InteractionOverhead = (actions - 12) / 12d, InactivityRatio = inactivity,
                    TotalInactivityMs = inactivity * seconds * 1000,
                    ActualMousePathLength = mouse * 1600, ActualMousePathLengthNormalized = mouse,
                    RelativeMousePathLength = (mouse - 5) / 5,
                    InputsJson = JsonSerializer.Serialize(new
                    {
                        Synthetic = true, Source = marker, ReferenceActiveTimeMs = 110000,
                        ReferenceMeaningfulActions = 12, ReferenceMousePath = 5,
                        ReferenceMouseCoordinateSystem = "viewport-diagonal", ViewportWidth = 1440, ViewportHeight = 900,
                        DevicePixelRatio = 1, ContextPolicyVersion = 2, RevisitEligibleForAnalysis = true
                    })
                });
                if (!failed)
                {
                    var demand = 30 + p * 5 + condition * 10 + e * 3;
                    assessments.Add(PostTaskWorkloadAssessment.Create(task.Id, demand + 5, 10 + p * 2,
                        demand - 5, 15 + p * 3, demand + 10, 15 + p * 4 + condition * 5, clock.AddSeconds(45)));
                }
                session.CompleteInterface(execution.Id, clock.AddSeconds(50));
                clock = clock.AddSeconds(75);
            }
            if (p < scenario.Completed) session.Complete(clock);
        }
        if (e == 2) experiment.Close(origin.AddDays(16));
    }
    db?.AddRange(metrics);
    db?.AddRange(assessments);
    if (sessions.Any(s => s.InterfaceExecutions.SelectMany(i => i.TaskExecutions)
        .Any(t => t.FinishedAt < t.StartedAt))) throw new InvalidOperationException("Invalid demonstration chronology.");
    if (db != null)
    {
        db.ChangeTracker.DetectChanges();
        if (db.ChangeTracker.Entries().Any(x => x.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Demonstration seed must only insert new entities.");
        await db.SaveChangesAsync();
        await transaction!.CommitAsync();
    }
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        Applied = apply, Source = marker, Participants = accounts.Length, Groups = groups.Length,
        Experiments = experiments.Count, Sessions = sessions.Count,
        TaskExecutions = sessions.Sum(s => s.InterfaceExecutions.Sum(i => i.TaskExecutions.Count)),
        CompletedSessions = sessions.Count(s => s.Status == SessionStatus.Completed),
        Assessments = assessments.Count, Metrics = metrics.Count, TrainingEligible = false
    }, new JsonSerializerOptions { WriteIndented = true }));
}
catch (Exception error)
{
    Console.Error.WriteLine($"Не вдалося додати демонстраційні дані ({error.GetType().Name}). Транзакцію не застосовано.");
    Environment.ExitCode = 1;
}
finally
{
    if (transaction != null) await transaction.DisposeAsync();
    if (db != null) await db.DisposeAsync();
}

record Scenario(string Title, string Instruction, string[] Names, string[] Templates, int Group, int Completed);
