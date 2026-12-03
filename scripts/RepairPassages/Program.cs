using System.Text.Json;
using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Application.Datasets;
using CognitiveLoad.Application.HostedInterfaces;
using CognitiveLoad.Infrastructure.Metrics;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Domain.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;

var apply = args.Contains("--apply");
var population = args.Contains("--verification") ? DatasetPopulation.Verification : DatasetPopulation.Normal;
var idsIndex = Array.IndexOf(args, "--ids");
var requested = idsIndex >= 0 ? args[idsIndex + 1].Split(',').Select(Guid.Parse).ToHashSet() : null;
var owner = Guid.Parse("0b13b9da-20fa-41da-a25d-1488c524590a");
using var config = JsonDocument.Parse(File.ReadAllText("src/CognitiveLoad.Api/appsettings.json"));
var connection = config.RootElement.GetProperty("ConnectionStrings").GetProperty("CognitiveLoadDatabase").GetString()!;
CognitiveLoadDbContext Open() => new(
	new DbContextOptionsBuilder<CognitiveLoadDbContext>().UseNpgsql(connection).Options);
IExperimentDatasetService Dataset(CognitiveLoadDbContext db) => (IExperimentDatasetService)Activator.CreateInstance(
	typeof(TaskMetricService).Assembly.GetType("CognitiveLoad.Infrastructure.Datasets.ExperimentDatasetService")!, db)!;
await using var initial = Open();
var experiments = await initial.Experiments.AsNoTracking().Where(e => EF.Property<Guid?>(e, "OwnerAccountId") == owner).ToListAsync();
if (args.Contains("--export"))
{
	var export = new List<CognitiveLoad.Application.Models.ExperimentDatasetRow>();
	foreach (var experiment in experiments)
		export.AddRange((await Dataset(initial).GetAsync(experiment.Id, DatasetPopulation.All, default)).Rows);
	await File.WriteAllTextAsync("artifacts/analysis/current-index-dataset.json", JsonSerializer.Serialize(export));
	Console.WriteLine($"Exported {export.Count} rows.");
	return;
}
var completed = (await initial.SessionTaskExecutions.AsNoTracking().Where(
	t => t.Status == TaskExecutionStatus.Completed).Select(t => t.Id).ToListAsync()).ToHashSet();
var report = new List<object>();
int repaired = 0, existing = 0, incomplete = 0, unresolved = 0;
foreach (var experiment in experiments)
{
	var dataset = await Dataset(initial).GetAsync(experiment.Id, population, default);
	foreach (var row in dataset.Rows)
	{
		if (requested is not null && !requested.Contains(row.SessionTaskExecutionId))
		{
			continue;
		}
		if (!completed.Contains(row.SessionTaskExecutionId))
		{
			incomplete++;
			continue;
		}
		if (row.IntegralIndex.HasValue)
		{
			existing++;
			continue;
		}
		var id = row.SessionTaskExecutionId;
		if (!apply)
		{
			unresolved++;
			Console.WriteLine($"MISSING {experiment.Title}: {row.AnonymousCode}: {row.IntegralIndexStatus}");
			continue;
		}
		await using var db = Open();
		await using var transaction = await db.Database.BeginTransactionAsync();
		try
		{
			var definition = await db.ExperimentInterfaces.AsNoTracking().SingleAsync(
				x => x.Id == row.ExperimentInterfaceId);
			var artifact = definition.HostedTemplateKey ?? $"external:{definition.AllowedOrigin}";
			var version = SurveyReferenceProtocol.IsSurvey(definition.HostedTemplateKey)
				? SurveyReferenceProtocol.ArtifactVersion(definition.VersionLabel) : definition.VersionLabel + "|measurement-2";
			Guid? referenceId = null;
			if (row.InteractionOverhead is null || row.RelativeMousePathLength is null)
			{
				referenceId = await db.ReferenceExecutions.AsNoTracking().Where(
					r => r.ExperimentTaskId == row.ExperimentTaskId
				&& r.ConfirmedAt != null && r.HostedTemplateKey == artifact && r.InterfaceVersion == version)
				.OrderByDescending(r => r.ConfirmedAt).Select(r => (Guid?)r.Id).FirstOrDefaultAsync();
			}
			var corrected = await db.Database.ExecuteSqlInterpolatedAsync($"""
                with points as (
                    select id,coalesce((payload->>'normalizedX')::float,(payload->>'clientX')::float/nullif((payload->>'viewportWidth')::float,0)) x,
                        coalesce((payload->>'normalizedY')::float,(payload->>'clientY')::float/nullif((payload->>'viewportHeight')::float,0)) y
                    from browser_telemetry_events where session_task_execution_id={id} and event_type='pointer')
                update browser_telemetry_events e set payload=payload||jsonb_build_object(
                    'coordinateRepairOriginal',coalesce(payload->'coordinateRepairOriginal',jsonb_build_object('normalizedX',payload->'normalizedX','normalizedY',payload->'normalizedY')),
                    'coordinateRepairPolicy','recorded-viewport-edge-0.01-v1','normalizedX',greatest(0,least(1,p.x)),'normalizedY',greatest(0,least(1,p.y)))
                from points p where p.id=e.id and p.x between -0.01 and 1.01 and p.y between -0.01 and 1.01
                    and (payload->>'normalizedX' is null or payload->>'normalizedY' is null or p.x not between 0 and 1 or p.y not between 0 and 1);
                """);
			await db.Database.ExecuteSqlInterpolatedAsync($"""
                update browser_telemetry_events e set content_hash=encode(sha256(convert_to((to_jsonb(e)-'content_hash')::text,'UTF8')),'hex')
                where session_task_execution_id={id} and payload ? 'coordinateRepairOriginal';
                """);
			await db.Database.ExecuteSqlInterpolatedAsync($"""
                update task_metric_results set inputs_json=inputs_json-'ContextPolicyVersion' where session_task_execution_id={id};
                """);
			await new TaskMetricService(db, new MetricCalculator(), TimeProvider.System, new HttpContextAccessor()).CalculateAsync(
				id, default, referenceId);
			var after = (await Dataset(db).GetAsync(experiment.Id, population, default)).Rows.Single(
				r => r.SessionTaskExecutionId == id);
			if (after.IntegralIndex is null)
			{
				await transaction.RollbackAsync();
				unresolved++;
				report.Add(new
				{
					experiment = experiment.Title,
					code = row.AnonymousCode,
					id,
					status = after.IntegralIndexStatus,
					note = after.IntegralIndexNote
				});
				Console.WriteLine($"UNRESOLVED {row.AnonymousCode}: {after.IntegralIndexStatus}");
				continue;
			}
			await transaction.CommitAsync();
			repaired++;
			report.Add(new
			{
				experiment = experiment.Title,
				code = row.AnonymousCode,
				id,
				status = "repaired",
				score = after.IntegralIndex,
				tlx = after.RawNasaTlxScore,
				difference = after.IntegralIndexDifference,
				corrected,
				referenceId
			});
			Console.WriteLine($"REPAIRED {row.AnonymousCode}: {after.IntegralIndex:F2}, corrected {corrected}");
		}
		catch (Exception ex)
		{
			await transaction.RollbackAsync();
			unresolved++;
			report.Add(new
			{
				experiment = experiment.Title,
				code = row.AnonymousCode,
				id,
				status = "repair-error",
				reason = ex.GetType().Name
			});
			Console.WriteLine($"UNRESOLVED {row.AnonymousCode}: {ex.GetType().Name}: {ex.Message}");
		}
	}
}
Console.WriteLine(
	$"Existing {existing}; repaired {repaired}; incomplete skipped {incomplete}; unresolved {unresolved}.");
if (apply)
{
	await File.WriteAllTextAsync($"artifacts/analysis/{population}-passage-repair.json", JsonSerializer.Serialize(new
	{
		existing,
		repaired,
		incomplete,
		unresolved,
		report
	}, new JsonSerializerOptions { WriteIndented = true }));
}
