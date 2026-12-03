using System.Security.Cryptography;
using System.Text.Json;
using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Application.Models;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Domain.Telemetry;
using CognitiveLoad.Infrastructure.Experiments;
using CognitiveLoad.Infrastructure.Metrics;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Application.Datasets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.IntegrationTests;

public sealed class ClosestReferenceMetricsTests
{
	[Fact]
	public async Task Stored_metrics_use_longer_matching_path_and_ignore_references_confirmed_after_session_start()
	{
		await using var database = await TestDatabase.StartAsync();
		await using var db = new CognitiveLoadDbContext(new DbContextOptionsBuilder<CognitiveLoadDbContext>()
			.UseNpgsql(database.Connection).Options);
		await db.Database.MigrateAsync();
		var at = DateTimeOffset.UtcNow.AddHours(-1);
		var experiment = Experiment.Create("Closest reference integration", null, at);
		var definition = experiment.AddInterface("Site", null, "https://example.org", "1", 1);
		var task = experiment.AddTask(definition.Id, "Task", "Instruction", 1, TaskCompletionMode.ManualConfirmation);
		var step = experiment.AddTaskStep(task.Id, 1, "Complete the task");
		experiment.Publish(at.AddSeconds(1));
		var link = experiment.IssueAccessLink(RandomNumberGenerator.GetBytes(32), at.AddSeconds(1));
		Session SessionAt(string code, int second)
		{
			var session = Session.Start(link.Id, code, at.AddSeconds(second));
			var execution = session.ScheduleInterface(definition.Id, 1, [new TaskPresentation(task.Id, 1)]);
			session.StartInterface(execution.Id, at.AddSeconds(second));
			session.StartTask(execution.Id, execution.TaskExecutions.Single().Id, at.AddSeconds(second));
			return session;
		}
		var source = SessionAt("P-REFCLOSEST", 2);
		var actual = SessionAt("P-ACTUALCLOSEST", 100);
		ReferenceExecution Reference(int second) => ReferenceExecution.Record(task.Id, "external:https://example.org",
			"1|measurement-2", "{}", "{}", "[\"button-click\"]", "[\"page\"]", "[]", 3, .1, 100,
			MouseCoordinateSystem.NormalizedViewport, 1000, 1000, 1, at.AddSeconds(second));
		var reference = Reference(60); reference.Confirm(at.AddSeconds(61));
		var future = Reference(106); future.Confirm(at.AddSeconds(107));
		string Actions(string targets) => JsonSerializer.Serialize(targets.Select(x =>
			new { action = "button-click", targetKey = new string(x, 64) }));
		ReferenceStepPath Path(ReferenceExecution parent, int index, string targets, int end)
		{
			var path = ReferenceStepPath.Start(parent.Id, step.Id, index, at.AddSeconds(end));
			path.Finish(Actions(targets), targets.Length, index == 2 ? 2000 : 1000, at.AddSeconds(end), activeTimeValidated: true);
			path.Confirm();
			return path;
		}
		var shortest = Path(reference, 1, "abc", 20);
		var longer = Path(reference, 2, "defgh", 40);
		var unavailable = Path(future, 1, "defgh", 106);
		db.AddRange(experiment, source, actual, reference, future, shortest, longer, unavailable);

		void AddEvents(Session session, bool isReference)
		{
			var execution = session.InterfaceExecutions.Single();
			var taskExecution = execution.TaskExecutions.Single();
			var stream = new TelemetryStream(Guid.NewGuid(), session.Id, execution.Id, ProducerType.Browser,
				"test", session.StartedAt);
			stream.Activate(session.StartedAt);
			var epoch = new TelemetryClockEpoch { Id = Guid.NewGuid(), TelemetryStreamId = stream.Id,
				Kind = "test", ClientWallClockAt = session.StartedAt, ServerReceivedAt = session.StartedAt };
			db.AddRange(stream, epoch);
			long sequence = 0;
			var document = Guid.NewGuid();
			void Add(double second, string type, object payload)
			{
				stream.Accept(++sequence);
				db.Add(new BrowserTelemetryEvent { Id = Guid.NewGuid(), TelemetryStreamId = stream.Id,
					SessionTaskExecutionId = taskExecution.Id, ClockEpochId = epoch.Id, DocumentInstanceId = document,
					SequenceNumber = sequence, ClientWallClockAt = at.AddSeconds(second), SchemaVersion = 1,
					ServerReceivedAt = at.AddSeconds(second), ContentHash = new string('a', 64),
					EventType = type, Payload = JsonSerializer.Serialize(payload) });
			}
			void Point(double second, double x, int index) => Add(second, "pointer", new
			{
				stepId = step.Id, pathIndex = index, clientX = x * 1000, clientY = 100, normalizedX = x,
				normalizedY = .1, viewportWidth = 1000, viewportHeight = 1000, devicePixelRatio = 1
			});
			Add(isReference ? 2 : 100, "document-start", new { kind = "measurement-2" });
			if (isReference)
			{
				Point(10, .1, 1); Point(10.1, .2, 1);
				Add(20, "state-changed", new { kind = "reference-step-checkpoint", stepId = step.Id, pathIndex = 1 });
				Point(30, .1, 2); Point(30.1, .4, 2);
				Add(40, "state-changed", new { kind = "reference-step-checkpoint", stepId = step.Id, pathIndex = 2 });
			}
			else
			{
				Point(101, .1, 1); Point(101.1, .4, 1);
				foreach (var target in "defgh")
				{
					Add(102, "meaningful-interaction", new { stepId = step.Id, action = "button-click",
						targetKey = new string(target, 64) });
				}
				Add(105, "state-changed", new { kind = "participant-step-completed", stepId = step.Id,
					durationMs = 5000, semanticActions = JsonSerializer.Deserialize<JsonElement>(Actions("defgh")) });
			}
			var end = at.AddSeconds(isReference ? 50 : 110);
			session.CompleteTask(execution.Id, taskExecution.Id, end, TaskResultValidity.Success);
			stream.RequestStop(end); stream.Seal(sequence, false, end, 0);
		}
		AddEvents(source, true); AddEvents(actual, false);
		await db.SaveChangesAsync();
		var id = actual.InterfaceExecutions.Single().TaskExecutions.Single().Id;
		Assert.True(await new ReferenceSetupService(db, TimeProvider.System).EvaluateParticipantExecutionAsync(id, default));
		var service = new TaskMetricService(db, new MetricCalculator(), TimeProvider.System, new HttpContextAccessor());
		await service.CalculateAsync(id, default);
		var metric = await db.TaskMetricResults.SingleAsync(x => x.SessionTaskExecutionId == id);
		Assert.Equal(0, metric.InteractionOverhead);
		Assert.Equal(0, metric.RelativeMousePathLength!.Value, 10);
		using var saved = JsonDocument.Parse(metric.InputsJson);
		Assert.Equal(reference.Id, saved.RootElement.GetProperty("ReferenceExecutionId").GetGuid());
		Assert.Equal(5, saved.RootElement.GetProperty("ReferenceMeaningfulActions").GetInt32());
		Assert.Equal(2000, saved.RootElement.GetProperty("ReferenceActiveTimeMs").GetDouble());
		Assert.Equal(longer.Id, saved.RootElement.GetProperty("StepReferences")[0].GetProperty("ReferencePathId").GetGuid());
		Assert.Equal(longer.Id, (await db.SessionTaskStepResults.SingleAsync(x => x.SessionTaskExecutionId == id)).ClosestReferenceStepPathId);
		var review = await service.GetReviewAsync(id, new MetricsReviewQuery(), default);
		Assert.Equal(2, Assert.Single(review.StepReferences!).PathIndex);
		var calculatedAt = metric.CalculatedAt;
		await service.CalculateAsync(id, default);
		Assert.Equal(calculatedAt, metric.CalculatedAt);
		actual.CompleteInterface(actual.InterfaceExecutions.Single().Id, at.AddSeconds(111));
		await db.SaveChangesAsync();
		var services = new ServiceCollection();
		CognitiveLoad.Infrastructure.DependencyInjection.AddInfrastructure(services,
			new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { ["ConnectionStrings:CognitiveLoadDatabase"]=database.Connection }).Build());
		await using var provider=services.BuildServiceProvider();await using var scope=provider.CreateAsyncScope();
		var dataset=await scope.ServiceProvider.GetRequiredService<IExperimentDatasetService>().GetAsync(experiment.Id,DatasetPopulation.All,default);
		var row=dataset.Rows.Single(x=>x.SessionTaskExecutionId==id);
		Assert.Equal(2000,row.ReferenceActiveTimeMs);Assert.Equal(5,row.RelativeTaskCompletionTime);
	}
}
