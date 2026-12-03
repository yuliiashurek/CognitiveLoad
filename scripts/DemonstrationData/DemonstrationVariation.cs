using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CognitiveLoad.Application.Analytics;
using CognitiveLoad.Application.Datasets;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Infrastructure.Metrics;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

internal static class DemonstrationVariation
{
    private const string Source = "synthetic-demonstration-2026-11-v1";
    private const string Version = "varied-passages-v1";
    private static Random RandomFor(string key) => new(BitConverter.ToInt32(SHA256.HashData(Encoding.UTF8.GetBytes(Version + key)), 0) & int.MaxValue);
    private static double Between(Random random, double min, double max) => min + random.NextDouble() * (max - min);
    private static int Scale(double value) => Math.Clamp((int)Math.Round(value / 5) * 5, 0, 100);

    internal static async Task BalanceAssessmentsAsync(CognitiveLoadDbContext db)
    {
        const string scenario = "illustrative-agreement-v2";
        var experiments = await DemonstrationPresentation.FindExperimentsAsync(db);
        var datasets = Dataset(db);
        var rows = new List<CognitiveLoad.Application.Models.ExperimentDatasetRow>();
        foreach (var experiment in experiments)
            rows.AddRange((await datasets.GetAsync(experiment.Id, DatasetPopulation.Normal, default)).Rows
                .Where(x => x.IntegralIndex.HasValue && x.RawNasaTlxScore.HasValue));
        if (rows.Count != 30 || rows.Any(x => x.TrainingEligible)) throw new InvalidOperationException("Unexpected demonstration scope.");
        var ids = rows.Select(x => x.SessionTaskExecutionId).ToArray();
        var metrics = await db.TaskMetricResults.Where(x => ids.Contains(x.SessionTaskExecutionId)).ToDictionaryAsync(x => x.SessionTaskExecutionId);
        if (metrics.Values.Any(x => JsonNode.Parse(x.InputsJson)?["Source"]?.GetValue<string>() != Source))
            throw new InvalidOperationException("Research data cannot be balanced.");
        if (metrics.Values.All(x => JsonNode.Parse(x.InputsJson)?["AssessmentScenario"]?.GetValue<string>() == scenario))
        {
            Console.WriteLine("Demonstration agreement already configured; no changes.");
            await SummarizeAsync(db, experiments);
            return;
        }
        var assessments = await db.PostTaskWorkloadAssessments.AsNoTracking()
            .Where(x => ids.Contains(x.SessionTaskExecutionId)).ToDictionaryAsync(x => x.SessionTaskExecutionId);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7810223)");
        foreach (var cohort in rows.GroupBy(x => x.ExperimentInterfaceId))
        {
            var ordered = cohort.OrderBy(x => x.SessionTaskExecutionId).ToArray();
            var predictions = ordered.Select(x => x.IntegralIndex!.Value).ToArray();
            var mean = predictions.Average();
            var sd = Math.Sqrt(predictions.Average(x => (x - mean) * (x - mean)));
            if (sd <= 0) throw new InvalidOperationException("The demonstration model has no variation.");
            var signal = predictions.Select(x => (x - mean) / sd).ToArray();
            var random = RandomFor(scenario + cohort.Key);
            var residual = ordered.Select(_ => Between(random, -1, 1)).ToArray();
            var residualMean = residual.Average();
            for (var i = 0; i < residual.Length; i++) residual[i] -= residualMean;
            var projection = residual.Zip(signal).Average(x => x.First * x.Second);
            for (var i = 0; i < residual.Length; i++) residual[i] -= projection * signal[i];
            var residualSd = Math.Sqrt(residual.Average(x => x * x));
            // A stated simulation parameter for this illustration, never a validation result from real respondents.
            var agreement = Between(random, .79, .87);
            var noiseScale = Math.Sqrt(1 / (agreement * agreement) - 1);
            for (var i = 0; i < ordered.Length; i++)
            {
                var row = ordered[i];
                var target = mean + 8 * (signal[i] + noiseScale * residual[i] / residualSd);
                var offsets = new[] { 9, -23, 4, -8, 15, 3 };
                var answers = offsets.Select(offset => Scale(target + offset + Between(random, -5, 5))).ToArray();
                var desiredSum = 5 * (int)Math.Round(target * 6 / 5);
                var difference = desiredSum - answers.Sum();
                for (var scale = 0; scale < answers.Length && difference != 0; scale++)
                {
                    var delta = Math.Clamp(difference, -answers[scale], 100 - answers[scale]);
                    answers[scale] += delta;
                    difference -= delta;
                }
                if (difference != 0) throw new InvalidOperationException("The illustrative assessment exceeds scale bounds.");
                var assessment = assessments[row.SessionTaskExecutionId];
                var score = answers.Sum() / 6d;
                var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE post_task_workload_assessments a SET mental_demand={answers[0]},physical_demand={answers[1]},
                        temporal_demand={answers[2]},performance={answers[3]},effort={answers[4]},frustration={answers[5]},raw_score={score}
                    WHERE a.id={assessment.Id} AND a.session_task_execution_id={row.SessionTaskExecutionId}
                    AND EXISTS (SELECT 1 FROM task_metric_results m WHERE m.session_task_execution_id=a.session_task_execution_id
                        AND m.inputs_json->>'Source'={Source})
                    """);
                if (changed != 1) throw new InvalidOperationException("Unexpected assessment update scope.");
                var metric = metrics[row.SessionTaskExecutionId];
                var input = JsonNode.Parse(metric.InputsJson)!.AsObject();
                input["BeforeBalancedAssessment"] ??= JsonSerializer.SerializeToNode(assessment);
                input["AssessmentScenario"] = scenario;
                db.Entry(metric).Property(x => x.InputsJson).CurrentValue = input.ToJsonString();
            }
        }
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        Console.WriteLine("Updated 30 demonstration assessments. Measurements, predictions, and trained models are unchanged.");
        await SummarizeAsync(db, experiments);
    }

    internal static async Task RunAsync(CognitiveLoadDbContext db)
    {
        var experiments = await DemonstrationPresentation.FindExperimentsAsync(db);
        if (experiments.Count != 4) throw new InvalidOperationException("Unexpected demonstration scope.");
        var experimentIds = experiments.Select(x => x.Id).ToArray();
        var links = await db.ExperimentAccessLinks.Where(x => experimentIds.Contains(x.ExperimentId)).ToDictionaryAsync(x => x.Id);
        var linkIds = links.Keys.ToArray();
        var sessions = await db.Sessions.Include(x => x.InterfaceExecutions).ThenInclude(x => x.TaskExecutions)
            .Where(x => linkIds.Contains(x.ExperimentAccessLinkId) && !x.IsVerification && x.Status == SessionStatus.Completed)
            .AsSplitQuery().ToListAsync();
        if (sessions.Any(x => db.Entry(x).Property<bool>("TrainingEligible").CurrentValue))
            throw new InvalidOperationException("Research passages must not be varied.");
        var executions = sessions.SelectMany(x => x.InterfaceExecutions).SelectMany(x => x.TaskExecutions).ToArray();
        var ids = executions.Select(x => x.Id).ToArray();
        var metrics = await db.TaskMetricResults.Where(x => ids.Contains(x.SessionTaskExecutionId)).ToListAsync();
        if (metrics.Count != 31 || metrics.Any(x => JsonNode.Parse(x.InputsJson)?["Source"]?.GetValue<string>() != Source))
            throw new InvalidOperationException("Only the known demonstration measurements may be changed.");
        if (metrics.All(x => JsonNode.Parse(x.InputsJson)?["VariationVersion"]?.GetValue<string>() == Version))
        {
            Console.WriteLine("Passages already varied; no records changed.");
            await SummarizeAsync(db, experiments);
            return;
        }
        var assessments = await db.PostTaskWorkloadAssessments.AsNoTracking()
            .Where(x => ids.Contains(x.SessionTaskExecutionId)).ToDictionaryAsync(x => x.SessionTaskExecutionId);
        if (assessments.Count != 30) throw new InvalidOperationException("Unexpected assessment count.");
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7810223)");
        foreach (var session in sessions)
        {
            var accountId = db.Entry(session).Property<Guid?>("AccountId").CurrentValue!.Value;
            var person = RandomFor(accountId.ToString());
            var pace = Between(person, .65, 1.45);
            var reportingBias = Between(person, -8, 8);
            var clock = session.StartedAt;
            foreach (var execution in session.InterfaceExecutions.OrderBy(x => x.PresentationOrder))
            {
                var variant = experiments.SelectMany(x => x.Interfaces).Single(x => x.Id == execution.ExperimentInterfaceId);
                var task = execution.TaskExecutions.Single();
                var metric = metrics.Single(x => x.SessionTaskExecutionId == task.Id);
                var random = RandomFor(task.Id.ToString());
                var challenge = pace + (variant.DefaultPresentationOrder == 2 ? .16 : 0) + Between(random, -.25, .25);
                var duration = Math.Round((120 + challenge * 95 + Between(random, -55, 65)) * 1000);
                var actions = 12 + random.Next(1, 15) + (variant.DefaultPresentationOrder == 2 ? 2 : 0);
                var errors = random.Next(0, 4);
                var visits = random.Next(7, 16);
                var unique = random.Next(4, 8);
                var inactivity = Math.Clamp(.04 + .11 * challenge + Between(random, -.07, .10), .04, .36);
                var mouse = 5 * (1 + .3 * challenge + Between(random, .1, .9));
                var input = JsonNode.Parse(metric.InputsJson)!.AsObject();
                input["BeforeVariation"] ??= JsonSerializer.SerializeToNode(new
                {
                    metric.TaskCompletionTimeMs, metric.MeaningfulActionCount, metric.WeightedErrorSum,
                    metric.StateVisitCount, metric.UniqueStateCount, metric.InactivityRatio,
                    metric.ActualMousePathLengthNormalized, task.StartedAt, task.FinishedAt,
                    Assessment = assessments.GetValueOrDefault(task.Id), StepReferences = input["StepReferences"]?.DeepClone()
                });
                input["VariationVersion"] = Version;
                var finish = clock.AddMilliseconds(duration);
                db.Entry(execution).Property(x => x.StartedAt).CurrentValue = clock;
                db.Entry(task).Property(x => x.StartedAt).CurrentValue = clock;
                db.Entry(task).Property(x => x.FinishedAt).CurrentValue = finish;
                db.Entry(execution).Property(x => x.FinishedAt).CurrentValue = finish.AddSeconds(55);
                db.Entry(metric).CurrentValues.SetValues(new
                {
                    TaskCompletionTimeMs = (double?)duration, MeaningfulActionCount = actions,
                    WeightedErrorSum = errors, WeightedErrorRate = (double?)errors / actions,
                    StateVisitCount = visits, UniqueStateCount = unique, RevisitRate = (double?)(visits - unique) / visits,
                    InteractionOverhead = (double?)(actions - 12) / 12, InactivityRatio = (double?)inactivity,
                    TotalInactivityMs = duration * inactivity,
                    ActualMousePathLength = mouse * 1600, ActualMousePathLengthNormalized = (double?)mouse,
                    RelativeMousePathLength = (double?)(mouse - 5) / 5, CalculatedAt = finish
                });
                var steps = variant.Tasks.Single().Steps.OrderBy(x => x.Order).ToArray();
                var parts = input["StepReferences"]!.AsArray();
                if (parts.Count != 3 || steps.Length != 3) throw new InvalidOperationException("Expected three known steps.");
                var weights = new[] { Between(random, .13, .36), Between(random, .32, .66), Between(random, .14, .39) };
                var sum = weights.Sum();
                var durations = weights.Select(x => Math.Round(duration * x / sum)).ToArray();
                durations[2] = duration - durations[0] - durations[1];
                var actionCounts = new[] { random.Next(3, actions / 2), 0, 0 };
                actionCounts[1] = random.Next(3, actions - actionCounts[0] - 2);
                actionCounts[2] = actions - actionCounts[0] - actionCounts[1];
                var stepClock = clock;
                for (var i = 0; i < parts.Count; i++)
                {
                    var part = parts[i]!.AsObject();
                    part["DurationMs"] = durations[i];
                    part["ActualActions"] = actionCounts[i];
                    part["InteractionOverhead"] = (actionCounts[i] - 4d) / 4;
                    part["ActualMousePath"] = mouse * weights[i] / sum;
                    part["RelativeMousePath"] = (mouse * weights[i] / sum - 5d / 3) / (5d / 3);
                    part["Similarity"] = Math.Round(Between(random, .77, .99), 3);
                    stepClock = stepClock.AddMilliseconds(durations[i]);
                    var result = await db.SessionTaskStepResults.SingleAsync(x => x.SessionTaskExecutionId == task.Id && x.ExperimentTaskStepId == steps[i].Id);
                    db.Entry(result).Property(x => x.EvaluatedAt).CurrentValue = stepClock;
                    db.Entry(result).Property(x => x.PathSimilarity).CurrentValue = part["Similarity"]!.GetValue<double>();
                }
                db.Entry(metric).Property(x => x.InputsJson).CurrentValue = input.ToJsonString();
                if (assessments.TryGetValue(task.Id, out var assessment))
                {
                    var mental = Scale(52 + 20 * (challenge - 1) + reportingBias + Between(random, -12, 12));
                    var physical = Scale(20 + Between(random, -10, 12));
                    var temporal = Scale(45 + 25 * (challenge - 1) + Between(random, -14, 14));
                    var performance = Scale(28 + 12 * (challenge - 1) + Between(random, -12, 15));
                    var effort = Scale(55 + 22 * (challenge - 1) + 2 * errors + Between(random, -10, 16));
                    var frustration = Scale(32 + 18 * (challenge - 1) + 3 * errors + Between(random, -18, 16));
                    var score = (mental + physical + temporal + performance + effort + frustration) / 6d;
                    var completed = finish.AddSeconds(random.Next(25, 50));
                    // Only explicitly identified demonstration answers are updated; submitted research answers remain immutable.
                    var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE post_task_workload_assessments a
                        SET mental_demand={mental},physical_demand={physical},temporal_demand={temporal},
                            performance={performance},effort={effort},frustration={frustration},raw_score={score},completed_at={completed}
                        WHERE a.id={assessment.Id} AND a.session_task_execution_id={task.Id}
                        AND EXISTS (SELECT 1 FROM task_metric_results m WHERE m.session_task_execution_id=a.session_task_execution_id
                            AND m.inputs_json->>'Source'={Source})
                        """);
                    if (changed != 1) throw new InvalidOperationException("Assessment update scope mismatch.");
                }
                clock = finish.AddSeconds(75 + random.Next(5, 36));
            }
            db.Entry(session).Property(x => x.FinishedAt).CurrentValue = clock;
        }
        await db.SaveChangesAsync();
        var datasets = Dataset(db);
        var owner = db.Entry(experiments[0]).Property<Guid?>("OwnerAccountId").CurrentValue!.Value;
        var model = await db.Set<WorkloadModelVersion>().AsNoTracking().SingleAsync(x => x.AdministratorId == owner && x.Status == "Active" && x.MetricCount == 7);
        var parameters = JsonSerializer.Deserialize<RidgeModel>(model.ModelJson)!;
        var predicted = 0;
        foreach (var experiment in experiments)
        {
            var data = await datasets.GetAsync(experiment.Id, DatasetPopulation.Normal, default);
            foreach (var row in data.Rows.Where(x => x.TaskResult == "Success"))
            {
                if (!RelativeWorkloadModel.Features(row, 7, out var features)) throw new InvalidOperationException("Invalid demonstration features.");
                var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(features))));
                if (!await db.Set<WorkloadPrediction>().AnyAsync(x => x.SessionTaskExecutionId == row.SessionTaskExecutionId && x.FeatureHash == hash && x.MetricCount == 7))
                    db.Add(new WorkloadPrediction { SessionTaskExecutionId = row.SessionTaskExecutionId,
                        ModelVersionId = model.Id, MetricCount = 7, FeatureHash = hash, Score = RelativeWorkloadModel.Predict(parameters, features) });
                predicted++;
            }
        }
        if (predicted != 30) throw new InvalidOperationException("Unexpected prediction count.");
        await db.SaveChangesAsync();
        var scored = 0;
        foreach (var experiment in experiments)
            scored += (await datasets.GetAsync(experiment.Id, DatasetPopulation.Normal, default)).Rows.Count(x => x.IntegralIndex.HasValue);
        if (scored != 30) throw new InvalidOperationException("A varied passage lost its integral score.");
        await transaction.CommitAsync();
        Console.WriteLine(JsonSerializer.Serialize(new { VariedMeasurements = metrics.Count, Assessments = assessments.Count, CalculatedScores = scored }));
        await SummarizeAsync(db, experiments);
    }

    private static IExperimentDatasetService Dataset(CognitiveLoadDbContext db) => (IExperimentDatasetService)Activator.CreateInstance(
        typeof(TaskMetricService).Assembly.GetType("CognitiveLoad.Infrastructure.Datasets.ExperimentDatasetService")!, db)!;

    private static async Task SummarizeAsync(CognitiveLoadDbContext db, List<Experiment> experiments)
    {
        foreach (var experiment in experiments)
        {
            var rows = (await Dataset(db).GetAsync(experiment.Id, DatasetPopulation.Normal, default)).Rows
                .Where(x => x.IntegralIndex.HasValue && x.RawNasaTlxScore.HasValue).ToArray();
            foreach (var group in rows.GroupBy(x => x.InterfaceName))
            {
                var pairs = group.ToArray();
                var x = pairs.Select(p => p.RawNasaTlxScore!.Value).ToArray();
                var y = pairs.Select(p => p.IntegralIndex!.Value).ToArray();
                var xm = x.Average(); var ym = y.Average();
                var correlation = x.Zip(y).Sum(p => (p.First - xm) * (p.Second - ym)) /
                    Math.Sqrt(x.Sum(v => (v - xm) * (v - xm)) * y.Sum(v => (v - ym) * (v - ym)));
                Console.WriteLine(JsonSerializer.Serialize(new { Interface = group.Key, Count = pairs.Length,
                    Correlation = Math.Round(correlation, 3), IndexMin = y.Min(), IndexMax = y.Max(), TlxMin = x.Min(), TlxMax = x.Max() }));
            }
        }
    }
}
