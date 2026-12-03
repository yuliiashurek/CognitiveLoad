using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CognitiveLoad.Application.Analytics;
using CognitiveLoad.Application.Datasets;
using CognitiveLoad.Application.HostedInterfaces;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Metrics;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Infrastructure.Metrics;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

internal static class DemonstrationPresentation
{
    private const string Marker = "synthetic-demonstration-2026-11-v1";
    private static Guid Id(string key) => new(SHA256.HashData(Encoding.UTF8.GetBytes(Marker + ":" + key)).AsSpan(0, 16));
    private static readonly string[] Titles = ["Опрацювання звернень клієнтів", "Створення анкети зворотного зв’язку",
        "Редагування реквізитів заявки", "Налаштування анкети для навчального курсу"];

    internal static Task<List<Experiment>> FindExperimentsAsync(CognitiveLoadDbContext db)
    {
        var groups = Enumerable.Range(0, 3).Select(i => Id("group-" + i)).ToArray();
        return db.Experiments.AsSplitQuery().Include(x => x.Interfaces).ThenInclude(x => x.Tasks).ThenInclude(x => x.Steps)
            .Where(x => Titles.Contains(x.Title) && db.Set<ExperimentGroupAssignment>()
                .Any(a => a.ExperimentId == x.Id && groups.Contains(a.GroupId))).ToListAsync();
    }

    internal static async Task ExportAnalyticsAsync(CognitiveLoadDbContext db)
    {
        var experiment = (await FindExperimentsAsync(db)).Single(x => x.Title == Titles[1]);
        var datasets = (IExperimentDatasetService)Activator.CreateInstance(typeof(TaskMetricService).Assembly
            .GetType("CognitiveLoad.Infrastructure.Datasets.ExperimentDatasetService")!, db)!;
        var data = await datasets.GetAsync(experiment.Id, DatasetPopulation.Normal, default);
        Directory.CreateDirectory("artifacts/analysis");
        await File.WriteAllTextAsync("artifacts/analysis/demo-step-analytics.json", JsonSerializer.Serialize(data.Rows));
        Console.WriteLine($"Exported {data.Rows.Count} passages and {data.Rows.Sum(x => x.Steps.Count)} step measurements.");
    }

    internal static async Task InspectStepChartAsync(CognitiveLoadDbContext db)
    {
        var datasets = (IExperimentDatasetService)Activator.CreateInstance(typeof(TaskMetricService).Assembly
            .GetType("CognitiveLoad.Infrastructure.Datasets.ExperimentDatasetService")!, db)!;
        var experiments = await db.Experiments.AsNoTracking().Where(x => x.Title.Contains("звіт")).ToListAsync();
        foreach (var experiment in experiments)
        {
            var dataset = await datasets.GetAsync(experiment.Id, DatasetPopulation.Normal, default);
            var rows = dataset.Rows.Where(x => !x.TechnicalFailure && x.TaskResult == "Success").ToArray();
            Console.WriteLine(JsonSerializer.Serialize(new { experiment.Title, Interfaces = rows.GroupBy(x => x.InterfaceName).Select(g => new
            {
                Interface = g.Key, Steps = g.SelectMany(x => x.Steps).GroupBy(x => new { x.Order, x.Instruction }).Select(s => new
                {
                    s.Key.Order, s.Key.Instruction, Count = s.Count(), Missing = s.Count(x => x.DurationMs == null),
                    Zero = s.Count(x => x.DurationMs == 0), MeanSeconds = s.Select(x => x.DurationMs / 1000).Average()
                })
            }) }));
        }
    }

    internal static async Task RunAsync(CognitiveLoadDbContext db)
    {
        var experiments = await FindExperimentsAsync(db);
        if (experiments.Count != 4) throw new InvalidOperationException("The original demonstration batch was not found.");
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7810223)");
        var descriptions = new[]
        {
            "Порівняння єдиної форми та вкладок під час опрацювання звернень клієнтів.",
            "Порівняння двох способів розміщення налаштувань у конструкторі анкет.",
            "Оцінювання навантаження під час перевірки та редагування реквізитів заявки.",
            "Дослідження зручності налаштування анкети оцінювання навчального курсу."
        };
        foreach (var experiment in experiments)
            db.Entry(experiment).Property(x => x.Description).CurrentValue = descriptions[Array.IndexOf(Titles, experiment.Title)];
        var groupIds = Enumerable.Range(0, 3).Select(i => Id("group-" + i)).ToArray();
        var groups = await db.Set<ParticipantGroup>().Where(x => groupIds.Contains(x.Id)).ToListAsync();
        var groupDescriptions = new[] { "Працівники, які регулярно опрацьовують звернення клієнтів.",
            "Студенти, які використовують онлайн-форми та навчальні сервіси.", "Фахівці з аналізу даних і технічних напрямів." };
        for (var i = 0; i < groupIds.Length; i++) groups.Single(x => x.Id == groupIds[i]).Description = groupDescriptions[i];
        var publicIds = new[] { 0, 2, 4, 6, 8, 10 }.Select(i => Id("person-" + i)).ToArray();
        foreach (var profile in await db.Set<ParticipantProfile>().Where(x => publicIds.Contains(x.AccountId)).ToListAsync())
        {
            profile.IsPublic = true;
            profile.AllowExperimentInvitations = false;
        }

        var referenceCount = 0;
        foreach (var experiment in experiments.Where(x => x.Status != ExperimentStatus.Draft))
        {
            var owner = db.Entry(experiment).Property<Guid?>("OwnerAccountId").CurrentValue!.Value;
            var link = await db.ExperimentAccessLinks.Where(x => x.ExperimentId == experiment.Id).OrderBy(x => x.CreatedAt).FirstAsync();
            foreach (var variant in experiment.Interfaces)
            foreach (var task in variant.Tasks)
            {
                var survey = SurveyReferenceProtocol.IsSurvey(variant.HostedTemplateKey);
                var instructions = survey ? new[] { "Налаштувати загальні параметри анкети", "Додати та налаштувати запитання", "Перевірити й зберегти анкету" }
                    : new[] { "Знайти та відкрити звернення", "Змінити пріоритет і категорію", "Перевірити й зберегти зміни" };
                if (task.Steps.Count == 0)
                {
                    for (var i = 0; i < instructions.Length; i++)
                    {
                        var step = (ExperimentTaskStep)Activator.CreateInstance(typeof(ExperimentTaskStep),
                            BindingFlags.Instance | BindingFlags.NonPublic, null, [task.Id, i + 1, instructions[i], true], null)!;
                        db.Add(step);
                    }
                    db.ChangeTracker.DetectChanges();
                }
                var steps = task.Steps.OrderBy(x => x.Order).ToArray();
                if (steps.Length != 3) throw new InvalidOperationException("Unexpected demonstration steps.");
                if (survey)
                {
                    db.Entry(task).Property(x => x.ExpectedResultJson).CurrentValue = SurveyReferenceProtocol.ExpectedFinalState;
                    db.Entry(task).Property(x => x.ReferenceStateRouteJson).CurrentValue = JsonSerializer.Serialize(SurveyReferenceProtocol.NavigationStates);
                }
                var recordedAt = experiment.CreatedAt.AddDays(2);
                var reference = await db.ReferenceExecutions.SingleOrDefaultAsync(x => x.ExperimentTaskId == task.Id);
                if (reference is null)
                {
                    reference = ReferenceExecution.Record(task.Id, variant.HostedTemplateKey!, survey
                        ? SurveyReferenceProtocol.ArtifactVersion(variant.VersionLabel) : variant.VersionLabel + "|measurement-2",
                        task.ExpectedResultJson, task.ExpectedResultJson,
                        JsonSerializer.Serialize(new[] { "open", "edit", "save" }),
                        JsonSerializer.Serialize(survey ? SurveyReferenceProtocol.NavigationStates : ["RequestList", "RequestEdit", "TaskCompleted"]),
                        "[{\"x\":0.1,\"y\":0.2},{\"x\":0.8,\"y\":0.7}]", 12, 5, 8000,
                        MouseCoordinateSystem.NormalizedViewport, 1440, 900, 1, recordedAt);
                    reference.Confirm(recordedAt.AddSeconds(110));
                    db.Add(reference);
                    referenceCount++;
                }
                var paths = new List<ReferenceStepPath>();
                var referenceDurations = new[] { 25000d, 55000d, 30000d };
                var refClock = recordedAt;
                foreach (var step in steps)
                {
                    var path = await db.ReferenceStepPaths.SingleOrDefaultAsync(x => x.ReferenceExecutionId == reference.Id && x.ExperimentTaskStepId == step.Id);
                    if (path is null)
                    {
                        path = ReferenceStepPath.Start(reference.Id, step.Id, 1, refClock);
                        refClock = refClock.AddMilliseconds(referenceDurations[step.Order - 1]);
                        path.Finish("[{\"action\":\"open\"},{\"action\":\"edit\"},{\"action\":\"save\"}]", 4,
                            referenceDurations[step.Order - 1], refClock, true);
                        path.Confirm();
                        db.Add(path);
                        var signature = TaskStepCompletionSignature.Propose(step.Id, 1,
                            "{\"kind\":\"reviewed-result\",\"schemaVersion\":2}", 1, recordedAt.AddSeconds(110));
                        signature.Confirm(recordedAt.AddSeconds(110));
                        db.Add(signature);
                    }
                    paths.Add(path);
                }
                var referenceCode = "P-REF" + Id("reference-" + task.Id).ToString("N")[..10].ToUpperInvariant();
                if (!await db.Participants.AnyAsync(x => x.AnonymousCode == referenceCode))
                {
                    var session = Session.Start(link.Id, referenceCode, recordedAt, true);
                    var execution = session.ScheduleInterface(variant.Id, 1, [new TaskPresentation(task.Id, 1)]);
                    var run = execution.TaskExecutions.Single();
                    session.StartInterface(execution.Id, recordedAt);
                    session.StartTask(execution.Id, run.Id, recordedAt);
                    session.CompleteTask(execution.Id, run.Id, recordedAt.AddSeconds(110), TaskResultValidity.Success, task.ExpectedResultJson);
                    session.CompleteInterface(execution.Id, recordedAt.AddSeconds(110));
                    session.Complete(recordedAt.AddSeconds(110));
                    db.Add(session);
                    db.Entry(session).Property<Guid?>("AccountId").CurrentValue = owner;
                    db.Entry(session).Property<bool>("TrainingEligible").CurrentValue = false;
                    db.Add(new TaskMetricResult
                    {
                        SessionTaskExecutionId = run.Id, AlgorithmVersion = task.MetricAlgorithmVersion,
                        CalculatedAt = recordedAt.AddSeconds(110), TaskCompletionTimeMs = 110000, TaskSuccess = true,
                        MeaningfulActionCount = 12, WeightedErrorRate = 0, InteractionOverhead = 0,
                        InactivityRatio = 0, StateVisitCount = 3, UniqueStateCount = 3, RevisitRate = 0,
                        ActualMousePathLength = 8000, ActualMousePathLengthNormalized = 5, RelativeMousePathLength = 0,
                        InputsJson = JsonSerializer.Serialize(new { Source = Marker, ReferenceExecutionId = reference.Id, ReferenceActiveTimeMs = 110000 })
                    });
                }
                var taskExecutions = await db.SessionTaskExecutions.Where(x => x.ExperimentTaskId == task.Id).ToListAsync();
                var ids = taskExecutions.Select(x => x.Id).ToArray();
                foreach (var metric in await db.TaskMetricResults.Where(x => ids.Contains(x.SessionTaskExecutionId)).ToListAsync())
                {
                    var input = JsonNode.Parse(metric.InputsJson)!.AsObject();
                    if (input["Source"]?.GetValue<string>() != Marker) throw new InvalidOperationException("Unexpected metric source.");
                    if (input["VariationVersion"] is not null) continue;
                    input["ReferenceExecutionId"] = reference.Id;
                    var parts = new List<object>();
                    var total = metric.TaskCompletionTimeMs!.Value;
                    var weights = new[] { .23 - variant.DefaultPresentationOrder * .015,
                        .47 + variant.DefaultPresentationOrder * .025, .30 - variant.DefaultPresentationOrder * .01 };
                    var durations = new[] { Math.Round(total * weights[0]), Math.Round(total * weights[1]), 0d };
                    durations[2] = total - durations[0] - durations[1];
                    var actionCounts = new[] { metric.MeaningfulActionCount / 3, metric.MeaningfulActionCount / 3, 0 };
                    actionCounts[2] = metric.MeaningfulActionCount - actionCounts[0] - actionCounts[1];
                    foreach (var step in steps)
                    {
                        var index = step.Order - 1;
                        parts.Add(new
                        {
                            StepId = step.Id, step.Order, step.Instruction, ReferencePathId = paths[index].Id, PathIndex = 1,
                            Similarity = .91 + index * .02, ReferenceActions = 4, ActualActions = actionCounts[index],
                            ReferenceMousePath = 5d / 3, ActualMousePath = metric.ActualMousePathLengthNormalized / 3,
                            InteractionOverhead = (actionCounts[index] - 4d) / 4, RelativeMousePath = metric.RelativeMousePathLength,
                            DurationMs = durations[index], Status = !metric.TaskSuccess && index == 2 ? "failed" : "matched", ReferenceActiveTimeMs = referenceDurations[index]
                        });
                        var stepResult = await db.SessionTaskStepResults.SingleOrDefaultAsync(x => x.SessionTaskExecutionId == metric.SessionTaskExecutionId && x.ExperimentTaskStepId == step.Id);
                        var outcome = !metric.TaskSuccess && index == 2 ? StepOutcomeStatus.Failed : StepOutcomeStatus.Succeeded;
                        if (stepResult is null)
                            db.Add(SessionTaskStepResult.Create(metric.SessionTaskExecutionId, step.Id, outcome,
                                paths[index].Id, .91 + index * .02, 0, 0, "[]", taskExecutions.Single(x => x.Id == metric.SessionTaskExecutionId).FinishedAt!.Value));
                        else db.Entry(stepResult).Property(x => x.Status).CurrentValue = outcome;
                    }
                    input["StepReferences"] = JsonSerializer.SerializeToNode(parts);
                    db.Entry(metric).Property(x => x.InputsJson).CurrentValue = input.ToJsonString();
                }
            }
        }
        await db.SaveChangesAsync();
        var datasets = (IExperimentDatasetService)Activator.CreateInstance(typeof(TaskMetricService).Assembly
            .GetType("CognitiveLoad.Infrastructure.Datasets.ExperimentDatasetService")!, db)!;
        var scored = 0;
        var stepMeasurements = 0;
        foreach (var experiment in experiments)
        {
            var dataset = await datasets.GetAsync(experiment.Id, DatasetPopulation.Normal, default);
            scored += dataset.Rows.Count(x => x.IntegralIndex.HasValue);
            stepMeasurements += dataset.Rows.Sum(x => x.Steps.Count);
        }
        if (scored != 30 || stepMeasurements < 90) throw new InvalidOperationException("Reference and step data verification failed.");
        var taskIds = experiments.SelectMany(x => x.Interfaces).SelectMany(x => x.Tasks).Select(x => x.Id).ToArray();
        var verifiedReferences = await db.ReferenceExecutions.CountAsync(x => taskIds.Contains(x.ExperimentTaskId) && x.ConfirmedAt != null);
        var verifiedPublic = await db.Set<ParticipantProfile>().CountAsync(x => publicIds.Contains(x.AccountId) && x.IsPublic);
        if (verifiedReferences != 5 || verifiedPublic != 6) throw new InvalidOperationException("Presentation verification failed.");
        await transaction.CommitAsync();
        Console.WriteLine(JsonSerializer.Serialize(new { ReferenceExecutionsAdded = referenceCount,
            PublicParticipants = publicIds.Length, CalculatedScores = scored, StepMeasurements = stepMeasurements }));
    }
}
