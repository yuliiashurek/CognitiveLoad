using System.Text.Json;
using CognitiveLoad.Application.Common;
using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Application.HostedInterfaces;
using CognitiveLoad.Domain.Common;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Experiments;

public class ReferenceSetupService(CognitiveLoadDbContext db, TimeProvider clock) : IReferenceSetupService
{
	private sealed record StepCapture(Guid StepId, int PathIndex, DateTimeOffset At, string BeforeJson,
		string AfterJson, string ActionsJson, string SignatureJson, double DurationMs, bool ActiveTimeValidated);

	#region Публічні методи

	/// <summary>
	/// Повертає кроки завдання для поточного проходження.
	/// </summary>
	public async Task<IReadOnlyDictionary<Guid,
		IReadOnlyList<ExternalTaskStepRuntimeView>>> GetRuntimeStepsAsync(IReadOnlyCollection<Guid> taskIds,
		CancellationToken ct)
	{
		if (taskIds.Count == 0)
		{
			return new Dictionary<Guid, IReadOnlyList<ExternalTaskStepRuntimeView>>();
		}

		var steps = await db.ExperimentTaskSteps.AsNoTracking().Where(x => taskIds.Contains(x.ExperimentTaskId))
			.OrderBy(x => x.Order).ToListAsync(ct);
		var stepIdsSource = steps;
		System.ArgumentNullException.ThrowIfNull(stepIdsSource, "source");
		var stepIdsItems = new List<Guid>();
		foreach (var item in stepIdsSource)
		{
			var selectedItem = item.Id;
			stepIdsItems.Add(selectedItem);
		}

		var stepIds = stepIdsItems.ToArray();
		var signatures = await db.TaskStepCompletionSignatures.AsNoTracking()
			.Where(x => stepIds.Contains(x.ExperimentTaskStepId) && x.Status == CompletionSignatureStatus.Confirmed)
			.OrderByDescending(x => x.Version).ToListAsync(ct);
		var latest = signatures.GroupBy(GetExperimentTaskStepId).ToDictionary(GetKey, ToDictionaryGetRuntimeSteps);
		return steps.GroupBy(GetExperimentTaskId).ToDictionary(GetKey2,
			x => (IReadOnlyList<ExternalTaskStepRuntimeView>)x.Select(step =>
		{
			latest.TryGetValue(step.Id, out var signature);
			if (signature is not null && !ExternalResultRules.IsUsable(signature.RuleJson))
			{
				signature = null;
			}

			return new ExternalTaskStepRuntimeView(step.Id, step.Order, step.Instruction, step.IsRequired,
				signature?.RuleJson, signature?.Version, signature?.Confidence);
		}).ToArray());
	}

	/// <summary>
	/// Перевіряє результат проходження учасника.
	/// </summary>
	public async Task<bool?> EvaluateParticipantExecutionAsync(Guid sessionTaskExecutionId, CancellationToken ct)
	{
		var execution = await db.SessionTaskExecutions.AsNoTracking()
			.SingleOrDefaultAsync(x => x.Id == sessionTaskExecutionId,
			ct) ?? throw new ResourceNotFoundException("Task execution was not found.");
		var steps = await db.ExperimentTaskSteps.AsNoTracking()
			.Where(x => x.ExperimentTaskId == execution.ExperimentTaskId).OrderBy(x => x.Order).ToListAsync(ct);
		if (steps.Count == 0)
		{
			return null;
		}

		if (await db.SessionTaskStepResults.AnyAsync(x => x.SessionTaskExecutionId == sessionTaskExecutionId, ct))
		{
			return await db.SessionTaskStepResults.Where(x => x.SessionTaskExecutionId == sessionTaskExecutionId)
				.AllAsync(x => x.Status == StepOutcomeStatus.Succeeded,
				ct);
		}

		var events = await db.Set<CognitiveLoad.Domain.Telemetry.BrowserTelemetryEvent>().AsNoTracking()
			.Where(x => x.SessionTaskExecutionId == sessionTaskExecutionId).OrderBy(x => x.SequenceNumber)
			.ToListAsync(ct);
		var success = new Dictionary<Guid, string>();
		var failures = new Dictionary<Guid, int>();
		var sessionStart = await db.SessionInterfaceExecutions.AsNoTracking()
			.Where(x => x.Id == execution.SessionInterfaceExecutionId).Join(db.Sessions, x => x.SessionId, s => s.Id,
			(x,
			s) => s.StartedAt).SingleAsync(ct);
		var(_, definition) = await DefinitionAsync(execution.ExperimentTaskId, ct);
		var artifactKey = ArtifactKey(definition);
		var artifactVersion = ArtifactVersion(definition);
		var referenceId = await db.ReferenceExecutions.AsNoTracking()
			.Where(x => x.ExperimentTaskId == execution.ExperimentTaskId && x.ConfirmedAt <= sessionStart
			&& x.HostedTemplateKey == artifactKey && x.InterfaceVersion == artifactVersion)
			.OrderByDescending(x => x.ConfirmedAt).ThenByDescending(x => x.RecordedAt).ThenBy(x => x.Id)
			.Select(x => (Guid? )x.Id).FirstOrDefaultAsync(ct);
		foreach (var telemetryEvent in events.Where(WhereEvaluateParticipantExecution))
		{
			try
			{
				using var document = JsonDocument.Parse(telemetryEvent.Payload);
				var root = document.RootElement;
				if (!root.TryGetProperty("stepId", out var stepValue) || !Guid.TryParse(stepValue.GetString(),
					out var stepId))
				{
					continue;
				}

				var kind = JsonText(root, "kind");
				if (kind == "participant-step-completed")
				{
					success[stepId] = root.TryGetProperty("semanticActions",
						out var actions) ? actions.GetRawText() : "[]";
				}
				else if (kind is "failed-completion-attempt" or "verification-unconfirmed")
				{
					failures[stepId] = failures.GetValueOrDefault(stepId) + 1;
				}
			}
			catch (JsonException)
			{
			}
		}

		foreach (var step in steps)
		{
			var succeeded = success.TryGetValue(step.Id, out var actualJson);
			actualJson ??= "[]";
			var referencePaths = await db.ReferenceStepPaths.AsNoTracking()
				.Where(x => x.ExperimentTaskStepId == step.Id && x.ReferenceExecutionId == referenceId
				&& x.Status == ReferencePathStatus.Ready).ToListAsync(ct);
			var closest = ReferencePathMatcher.Closest(referencePaths, actualJson);
			var failedAttempts = failures.GetValueOrDefault(step.Id);
			var unknown = !succeeded && failedAttempts == 0;
			// Відсутність спостереження про завершення не є доказом критичної помилки учасника.
			var severity = events.Where(e => e.EventType == "error" && JsonText(e.Payload,
				"stepId") == step.Id.ToString()).Select(SelectEvaluateParticipantExecution).DefaultIfEmpty(0).Max();
			severity = Math.Max(severity, failedAttempts >= 3 ? 2 : failedAttempts > 0 ? 1 : 0);
			db.SessionTaskStepResults.Add(SessionTaskStepResult.Create(sessionTaskExecutionId, step.Id,
				succeeded ? StepOutcomeStatus.Succeeded : unknown ? StepOutcomeStatus.Pending : StepOutcomeStatus.Failed,
				closest?.Path.Id, closest?.Similarity, failedAttempts, severity, actualJson, clock.GetUtcNow()));
		}

		await db.SaveChangesAsync(ct);
		return steps.Where(GetIsRequired).All(x => success.ContainsKey(x.Id));
	}

	/// <summary>
	/// Створює еталон на основі записаного проходження.
	/// </summary>
	public async Task<ReferenceSetupView> RecordFromExecutionAsync(Guid taskId, Guid sessionTaskExecutionId,
		CancellationToken ct)
	{
		var execution = await db.SessionTaskExecutions.AsNoTracking()
			.SingleOrDefaultAsync(x => x.Id == sessionTaskExecutionId && x.ExperimentTaskId == taskId,
			ct) ?? throw new ResourceNotFoundException("Completed task execution was not found for this task.");
		if (execution.Status != CognitiveLoad.Domain.Sessions.TaskExecutionStatus.Completed)
		{
			throw new DomainRuleViolationException("Only a completed execution can become a reference.");
		}

		var interfaceExecution = await db.SessionInterfaceExecutions.AsNoTracking()
			.SingleAsync(x => x.Id == execution.SessionInterfaceExecutionId,
			ct);
		var session = await db.Sessions.AsNoTracking().SingleAsync(x => x.Id == interfaceExecution.SessionId, ct);
		if (!session.IsVerification)
		{
			throw new DomainRuleViolationException("Only a verification/researcher execution can become a reference.");
		}

		var events = await db.Set<CognitiveLoad.Domain.Telemetry.BrowserTelemetryEvent>().AsNoTracking()
			.Where(x => x.SessionTaskExecutionId == sessionTaskExecutionId).OrderBy(x => x.ClientWallClockAt)
			.ThenBy(x => x.SequenceNumber).ToListAsync(ct);
		// Числовий еталон утворює один перевірений шлях для кожного кроку. Альтернативні записи
		// використовуються для перевірки результату, але не збільшують еталонну кількість дій і довжину шляху.
		var stepIds = await db.ExperimentTaskSteps.Where(x => x.ExperimentTaskId == taskId).Select(x => x.Id)
			.ToArrayAsync(ct);
		var checkpoints = events.Where(WhereRecordFromExecution).Select(x =>
		{
			using var doc = JsonDocument.Parse(x.Payload);
			var root = doc.RootElement;
			if (JsonText(root, "kind") != "reference-step-checkpoint" || !Guid.TryParse(JsonText(root, "stepId"),
				out var stepId) || !stepIds.Contains(stepId) || !root.TryGetProperty("semanticActions",
				out var semantic))
			{
				return null;
			}

			var ended = DateTimeOffset.TryParse(JsonText(root, "resultObservedAt"),
				out var at) ? at : x.ClientWallClockAt;
			var actions = semantic.EnumerateArray().Select(action => JsonText(action,
				"action") ?? "configured-action").ToArray();
			return new
			{
				StepId = stepId,
				Ended = ended,
				Started = ended.AddMilliseconds(-JsonNumber(root, "durationMs")),
				Actions = actions
			};
		}).Where(x => x is not null).Select(x => x!).GroupBy(x => x.StepId)
			.Select(group => group.OrderBy(x => x.Actions.Length).ThenBy(x => x.Ended).First()).ToArray();
		var actionsSource = events;
		System.ArgumentNullException.ThrowIfNull(actionsSource, "source");
		var actionsItems = new List<string>();
		foreach (var item2 in actionsSource)
		{
			if (!(item2.EventType == "meaningful-interaction"))
			{
				continue;
			}

			var selectedItem2 = JsonText(item2.Payload, "action") ?? "configured-action";
			actionsItems.Add(selectedItem2);
		}

		var actions = actionsItems.ToArray();
		if (checkpoints.Length > 0)
		{
			actions = checkpoints.OrderBy(x => x.Started).SelectMany(x => x.Actions).ToArray();
		}

		if (actions.Length == 0)
		{
			actions = ExternalReferenceActions.LegacyClicks(events).Select(SelectRecordFromExecution).ToArray();
		}

		if (actions.Length == 0)
		{
			throw new DomainRuleViolationException("Configure significant action selectors and repeat the researcher execution before recording a reference.");
		}

		var navigation = events.Where(WhereRecordFromExecution2).Select(SelectRecordFromExecution2)
			.Where(WhereRecordFromExecution3).Cast<string>().ToArray();
		if (navigation.Length == 0)
		{
			navigation = ["external-task"];
		}

		var interruptionsSource = events;
		System.ArgumentNullException.ThrowIfNull(interruptionsSource, "source");
		var interruptionsItems = new List<Domain.Telemetry.BrowserTelemetryEvent>();
		foreach (var item3 in interruptionsSource)
		{
			if (!(item3.EventType is "focus-lost" or "pointer-leave" or "document-stop" or "viewport-change"))
			{
				continue;
			}

			interruptionsItems.Add(item3);
		}

		var interruptions = interruptionsItems.ToArray();
		DateTimeOffset? previousPointerAt = null;
		Guid? previousDocument = null;
		var pointerEvents = events.Where(x => x.EventType == "pointer" && (checkpoints.Length == 0
			|| checkpoints.Any(c => x.ClientWallClockAt >= c.Started && x.ClientWallClockAt <= c.Ended))).Select(x =>
		{
			using var document = JsonDocument.Parse(x.Payload);
			var root = document.RootElement;
			var interrupted = previousPointerAt.HasValue && (previousDocument != x.DocumentInstanceId
				|| (checkpoints.Length > 0 && !checkpoints.Any(c => previousPointerAt.Value >= c.Started
				&& x.ClientWallClockAt <= c.Ended))
				|| interruptions.Any(e => e.ClientWallClockAt > previousPointerAt.Value
				&& e.ClientWallClockAt <= x.ClientWallClockAt
				&& e.EventType is "focus-lost" or "pointer-leave" or "document-stop" or "viewport-change"));
			previousPointerAt = x.ClientWallClockAt;
			previousDocument = x.DocumentInstanceId;
			var result = JsonNumber(root, "clientX");
			var result1 = JsonNumber(root, "clientY");
			var result2 = JsonNumber(root, "normalizedX");
			var result3 = JsonNumber(root, "normalizedY");
			var result4 = JsonNumber(root, "viewportWidth");
			var result5 = JsonNumber(root, "viewportHeight");
			var result6 = JsonNumber(root, "devicePixelRatio", 1);
			return new ReferenceMousePoint(result, result1, result2, result3, result4, result5, result6,
				(x.ClientWallClockAt - events[0].ClientWallClockAt).TotalMilliseconds, interrupted);
		}).ToArray();
		var view = await RecordAsync(taskId,
			new RecordReferenceCommand(execution.FinalStateJson ?? "{\"completed\":true}",
			actions, navigation, pointerEvents), ct);
		await PersistExternalStepArtifactsAsync(taskId, view.ReferenceExecutionId!.Value, events, ct);
		return view;
	}

	/// <summary>
	/// Повертає дані еталонного проходження.
	/// </summary>
	public async Task<ReferenceSetupView> GetAsync(Guid taskId, CancellationToken ct)
	{
		var(task, definition) = await DefinitionAsync(taskId, ct);
		var reference = await db.ReferenceExecutions.AsNoTracking().Where(x => x.ExperimentTaskId == taskId)
			.OrderByDescending(x => x.RecordedAt).FirstOrDefaultAsync(ct);
		var view = View(task, definition, reference);
		if (definition.DeliveryMode != InterfaceDeliveryMode.External)
		{
			return view with
			{
				StepStatuses = []
			};
		}

		var steps = await db.ExperimentTaskSteps.AsNoTracking().Where(x => x.ExperimentTaskId == taskId)
			.OrderBy(x => x.Order).ToListAsync(ct);
		var statuses = new List<ExternalReferenceStepStatusView>();
		foreach (var step in steps)
		{
			var pathCount = await db.ReferenceStepPaths.AsNoTracking()
				.CountAsync(x => x.ExperimentTaskStepId == step.Id
				&& x.ReferenceExecutionId == (reference == null ? Guid.Empty : reference.Id)
				&& x.Status == ReferencePathStatus.Ready,
				ct);
			var latestSignature = await db.TaskStepCompletionSignatures.AsNoTracking()
				.Where(x => x.ExperimentTaskStepId == step.Id).OrderByDescending(x => x.Version)
				.FirstOrDefaultAsync(ct);
			var signature = reference is not null && latestSignature is not null
				&& latestSignature.CreatedAt >= reference.RecordedAt
				&& latestSignature.Status == CompletionSignatureStatus.Confirmed
				&& ExternalResultRules.IsUsable(latestSignature.RuleJson);
			var hasRecorded = await db.ReferenceStepPaths.AsNoTracking()
				.AnyAsync(x => x.ExperimentTaskStepId == step.Id
				&& x.ReferenceExecutionId == (reference == null ? Guid.Empty : reference.Id),
				ct);
			statuses.Add(new(step.Id, step.Order, step.Instruction,
				pathCount > 0 && signature ? "Ready" : hasRecorded ? "Awaiting confirmation" : "Missing", pathCount,
				signature));
		}

		var ready = view.Ready && statuses.All(AllGet);
		return view with
		{
			StepStatuses = statuses,
			Ready = ready,
			Status = !ready && view.Ready ? "Потрібна перевірка умов результату" : view.Status
		};
	}

	/// <summary>
	/// Зберігає вимірювання та стан еталонного проходження.
	/// </summary>
	public async Task<ReferenceSetupView> RecordAsync(Guid taskId, RecordReferenceCommand command, CancellationToken ct)
	{
		var(task, definition) = await DefinitionAsync(taskId, ct);
		var survey = SurveyReferenceProtocol.IsSurvey(definition.HostedTemplateKey);
		if (definition.DeliveryMode == InterfaceDeliveryMode.Hosted && !survey)
		{
			throw new DomainRuleViolationException("Reference recording is not configured for this Hosted template.");
		}

		if (survey && !SurveyReferenceProtocol.MatchesExpected(task.ExpectedResultJson, command.ActualFinalStateJson))
		{
			throw new DomainRuleViolationException("The recorded final state does not match the expected task result.");
		}

		if (MatchesRecordCondition(command, survey))
		{
			throw new DomainRuleViolationException("Reference actions contain an unknown or invalid semantic action.");
		}

		if (MatchesRecordCondition2(command, survey))
		{
			throw new DomainRuleViolationException("Reference navigation contains an unknown logical state.");
		}

		if (MatchesRecordCondition3(command))
		{
			throw new DomainRuleViolationException("A bounded numeric mouse trajectory is required.");
		}

		double rawDistance = 0, normalizedDistance = 0;
		for (var i = 1; i < command.MouseTrajectory.Count; i++)
		{
			var previous = command.MouseTrajectory[i - 1];
			var current = command.MouseTrajectory[i];
			if (current.OffsetMs < previous.OffsetMs)
			{
				throw new DomainRuleViolationException("Reference mouse timestamps must be monotonic.");
			}

			if (MatchesRecordCondition4(current, previous))
			{
				continue;
			}

			rawDistance += Math.Sqrt(Math.Pow(current.X - previous.X, 2) + Math.Pow(current.Y - previous.Y, 2));
			normalizedDistance += Math.Sqrt(Math.Pow(current.NormalizedX - previous.NormalizedX,
				2) + Math.Pow(current.NormalizedY - previous.NormalizedY,
				2));
		}

		if (MatchesRecordCondition5(rawDistance, normalizedDistance))
		{
			throw new DomainRuleViolationException("Move the pointer while recording the reference execution.");
		}

		var firstPoint = command.MouseTrajectory[0];
		var reference = ReferenceExecution.Record(task.Id, ArtifactKey(definition), ArtifactVersion(definition),
			task.ExpectedResultJson, command.ActualFinalStateJson, JsonSerializer.Serialize(command.SignificantActions),
			JsonSerializer.Serialize(command.NavigationStates), JsonSerializer.Serialize(command.MouseTrajectory),
			command.SignificantActions.Count, normalizedDistance, rawDistance, MouseCoordinateSystem.NormalizedViewport,
			checked((int)Math.Round(firstPoint.ViewportWidth)), checked((int)Math.Round(firstPoint.ViewportHeight)),
			firstPoint.DevicePixelRatio, clock.GetUtcNow());
		db.ReferenceExecutions.Add(reference);
		await db.SaveChangesAsync(ct);
		return View(task, definition, reference);
	}

	/// <summary>
	/// Підтверджує готовність запису до використання.
	/// </summary>
	public async Task<ReferenceSetupView> ConfirmAsync(Guid taskId, Guid referenceExecutionId, CancellationToken ct)
	{
		var(task, definition) = await DefinitionAsync(taskId, ct);
		var reference = await db.ReferenceExecutions.SingleOrDefaultAsync(x => x.Id == referenceExecutionId
			&& x.ExperimentTaskId == taskId,
			ct) ?? throw new ResourceNotFoundException("Reference execution was not found for this task.");
		if (!MatchesDefinition(task, definition, reference))
		{
			throw new DomainRuleViolationException("Reference execution is stale for the current task/interface version.");
		}

		if (await db.ReferenceExecutions.AnyAsync(x => x.ExperimentTaskId == taskId
			&& x.RecordedAt > reference.RecordedAt,
			ct))
		{
			throw new DomainRuleViolationException("A newer reference execution was recorded; review that one instead.");
		}

		var paths = await db.ReferenceStepPaths.Where(x => x.ReferenceExecutionId == referenceExecutionId)
			.ToListAsync(ct);
		var stepIds = paths.Select(GetExperimentTaskStepId2).Distinct().ToArray();
		var proposed = await db.TaskStepCompletionSignatures.Where(x => stepIds.Contains(x.ExperimentTaskStepId)
			&& x.CreatedAt >= reference.RecordedAt).OrderByDescending(x => x.Version).ToListAsync(ct);
		if (definition.DeliveryMode == InterfaceDeliveryMode.External)
		{
			var required = await db.ExperimentTaskSteps.Where(x => x.ExperimentTaskId == taskId).Select(x => x.Id)
				.ToArrayAsync(ct);
			if (required.Any(id => !stepIds.Contains(id) || !proposed.Any(x => x.ExperimentTaskStepId == id
				&& ExternalResultRules.IsReviewed(x.RuleJson))))
			{
				throw new DomainRuleViolationException("Кожен пункт потребує записаного шляху та перевіреної умови результату. Старі або неповні знімки потрібно записати повторно.");
			}
		}

		reference.Confirm(clock.GetUtcNow());
		foreach (var path in paths.Where(WhereConfirm))
		{
			path.Confirm();
		}

		foreach (var signature in proposed.GroupBy(GetExperimentTaskStepId).Select(ToDictionaryGetRuntimeSteps))
		{
			if (signature.Status == CompletionSignatureStatus.Proposed)
			{
				signature.Confirm(clock.GetUtcNow());
			}
		}

		await db.SaveChangesAsync(ct);
		return View(task, definition, reference);
	}

	/// <summary>
	/// Перевіряє готовність експерименту до публікації.
	/// </summary>
	public async Task EnsureExperimentReadyAsync(Guid experimentId, CancellationToken ct)
	{
		var experiment = await db.Experiments.AsNoTracking().SingleAsync(x => x.Id == experimentId, ct);
		var definitions = await db.ExperimentInterfaces.AsNoTracking().Where(x => x.ExperimentId == experimentId
			&& (x.HostedTemplateKey == SurveyReferenceProtocol.VariantAKey
			|| x.HostedTemplateKey == SurveyReferenceProtocol.VariantBKey)).ToListAsync(ct);
		if (MatchesEnsureExperimentReadyCondition(experiment, definitions))
		{
			throw new DomainRuleViolationException("Survey pilot requires one A and one B interface.");
		}

		foreach (var definition in definitions)
		{
			var taskIds = await db.ExperimentTasks.AsNoTracking()
				.Where(x => x.ExperimentInterfaceId == definition.Id).Select(x => x.Id).ToListAsync(ct);
			if (taskIds.Count != 1)
			{
				throw new DomainRuleViolationException("Each survey variant requires exactly one task.");
			}

			foreach (var taskId in taskIds)
			{
				var setup = await GetAsync(taskId, ct);
				if (!setup.Ready)
				{
					throw new DomainRuleViolationException($"Reference setup is incomplete for task '{taskId}'. Record and confirm it before issuing an access link.");
				}
			}
		}

		var externalTaskIds = await (
			from task in db.ExperimentTasks.AsNoTracking()join definition in db.ExperimentInterfaces.AsNoTracking()on task.ExperimentInterfaceId equals definition.Id
			where definition.ExperimentId == experimentId && definition.DeliveryMode == InterfaceDeliveryMode.External
			select task.Id).ToArrayAsync(ct);
		foreach (var taskId in externalTaskIds)
		{
			var setup = await GetAsync(taskId, ct);
			var stepIds = await db.ExperimentTaskSteps.AsNoTracking().Where(x => x.ExperimentTaskId == taskId)
				.Select(x => x.Id).ToArrayAsync(ct);
			// Попередні описи зовнішніх інтерфейсів без окремих кроків зберігають початкову поведінку.
			// Новий сценарій адміністрування завжди створює кроки та проходить наведені нижче перевірки.
			if (stepIds.Length == 0)
			{
				continue;
			}

			if (!setup.Ready)
			{
				throw new DomainRuleViolationException("Еталон потребує повного запису й підтверджених умов результату для всіх пунктів.");
			}

			foreach (var stepId in stepIds)
			{
				var readyPath = await db.ReferenceStepPaths.AsNoTracking()
					.AnyAsync(x => x.ExperimentTaskStepId == stepId && x.Status == ReferencePathStatus.Ready,
					ct);
				var signature = await db.TaskStepCompletionSignatures.AsNoTracking()
					.AnyAsync(x => x.ExperimentTaskStepId == stepId && x.Status == CompletionSignatureStatus.Confirmed,
					ct);
				if (!readyPath || !signature)
				{
					throw new DomainRuleViolationException($"External task step '{stepId}' needs a confirmed reference path and completion signature.");
				}
			}
		}
	}

	#endregion


	#region Внутрішні методи

	internal static string CommonSignature(IReadOnlyList<string> rules)
	{
		return ExternalResultRules.Alternatives(rules);
	}

	#endregion


	#region Приватні методи

	private async Task<(ExperimentTask Task, ExperimentInterface Definition)> DefinitionAsync(Guid taskId,
		CancellationToken ct)
	{
		var task = await db.ExperimentTasks.AsNoTracking().SingleOrDefaultAsync(x => x.Id == taskId,
			ct) ?? throw new ResourceNotFoundException("Task was not found.");
		var definition = await db.ExperimentInterfaces.AsNoTracking()
			.SingleAsync(x => x.Id == task.ExperimentInterfaceId,
			ct);
		return (task, definition);
	}

	private static bool MatchesDefinition(ExperimentTask task, ExperimentInterface definition,
		ReferenceExecution reference)
	{
		return reference.HostedTemplateKey == ArtifactKey(definition)
			&& reference.InterfaceVersion == ArtifactVersion(definition)
			&& (!SurveyReferenceProtocol.IsSurvey(definition.HostedTemplateKey)
			|| SurveyReferenceProtocol.MatchesExpected(task.ExpectedResultJson,
			reference.ExpectedResultJson))
				&& reference.MouseCoordinateSystem == MouseCoordinateSystem.NormalizedViewport;
	}

	private static ReferenceSetupView View(ExperimentTask task, ExperimentInterface definition,
		ReferenceExecution? reference)
	{
		var survey = SurveyReferenceProtocol.IsSurvey(definition.HostedTemplateKey);
		var external = definition.DeliveryMode == InterfaceDeliveryMode.External;
		var expected = external || survey
			&& SurveyReferenceProtocol.MatchesExpected(SurveyReferenceProtocol.ExpectedFinalState,
			task.ExpectedResultJson);
		var navigationConfigured = external || survey && task.ReferenceStateRouteJson.Contains("GeneralSettings",
			StringComparison.Ordinal) && task.ReferenceStateRouteJson.Contains("QuestionsList",
			StringComparison.Ordinal);
		var current = reference is not null && MatchesDefinition(task, definition, reference);
		var ready = expected && (external || survey) && current && reference!.ConfirmedAt.HasValue
			&& reference.ActionCount > 0 && reference.MousePathLength > 0 && task.InactivityThresholdMs > 0
			&& navigationConfigured;
		var status = ready ? "Ready" : reference is null ? "Missing" : !current ? "Stale" : reference.ConfirmedAt is null ? "Recorded - awaiting confirmation" : "Incomplete";
		return new(definition.ExperimentId, task.Id, definition.Id, task.Title, task.Instructions,
			definition.HostedTemplateKey ?? ArtifactKey(definition), definition.VersionLabel,
			survey ? SurveyReferenceProtocol.Version : "external-reference-1.0", task.ExpectedResultJson, expected,
			external || survey, external || survey, navigationConfigured, task.InactivityThresholdMs, ready, status,
			reference?.Id, reference?.ActionCount, reference?.MousePathLength,
			reference?.MouseCoordinateSystem.ToString(), reference?.RawMousePathLength, reference?.ViewportWidth,
			reference?.ViewportHeight, reference?.DevicePixelRatio, reference?.RecordedAt, reference?.ConfirmedAt,
			reference is null ? [] : JsonSerializer.Deserialize<string[]>(reference.ActionsJson) ?? [],
			reference is null ? [] : JsonSerializer.Deserialize<string[]>(reference.NavigationJson) ?? [],
			reference?.ActualResultJson);
	}

	private static string ArtifactKey(ExperimentInterface definition)
	{
		return definition.HostedTemplateKey ?? $"external:{definition.AllowedOrigin}";
	}

	private static string ArtifactVersion(ExperimentInterface definition)
	{
		return SurveyReferenceProtocol.IsSurvey(definition.HostedTemplateKey) ? SurveyReferenceProtocol.ArtifactVersion(definition.VersionLabel) : definition.VersionLabel + "|measurement-2";
	}

	private static string? JsonText(string json, string property)
	{
		using var document = JsonDocument.Parse(json);
		return document.RootElement.TryGetProperty(property, out var value)
			&& value.ValueKind == JsonValueKind.String ? value.GetString() : null;
	}

	private static double JsonNumber(JsonElement root, string property, double fallback = 0)
	{
		return root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number
			&& value.TryGetDouble(out var number) ? number : fallback;
	}

	private async Task PersistExternalStepArtifactsAsync(Guid taskId, Guid referenceExecutionId,
		IReadOnlyCollection<CognitiveLoad.Domain.Telemetry.BrowserTelemetryEvent> events, CancellationToken ct)
	{
		var stepIds = await db.ExperimentTaskSteps.AsNoTracking().Where(x => x.ExperimentTaskId == taskId)
			.Select(x => x.Id).ToArrayAsync(ct);
		if (stepIds.Length == 0)
		{
			return;
		}

		var captures = new List<StepCapture>();
		var legacyClicks = ExternalReferenceActions.LegacyClicks(events);
		foreach (var telemetryEvent in events.Where(WhereRecordFromExecution))
		{
			try
			{
				using var document = JsonDocument.Parse(telemetryEvent.Payload);
				var root = document.RootElement;
				if (JsonText(root, "kind") != "reference-step-checkpoint" || !root.TryGetProperty("stepId",
					out var stepValue) || !Guid.TryParse(stepValue.GetString(),
					out var stepId) || !stepIds.Contains(stepId) || !root.TryGetProperty("before",
					out var before) || !root.TryGetProperty("after",
					out var after))
				{
					continue;
				}

				var pathIndex = root.TryGetProperty("pathIndex", out var pathValue)
					&& pathValue.TryGetInt32(out var index) ? index : 1;
				var actionsJson = root.TryGetProperty("semanticActions",
					out var actionValue) ? actionValue.GetRawText() : "[]";
				var signatureJson = root.TryGetProperty("detectedSignature", out var detected)
					&& detected.TryGetProperty("rule",
					out var rule) ? rule.GetRawText() : "{}";
				var durationMs = JsonNumber(root, "durationMs");
				if (actionsJson == "[]" && legacyClicks.Count > 0)
				{
					actionsJson = JsonSerializer.Serialize(legacyClicks.Where(click => click.ClientWallClockAt >= telemetryEvent.ClientWallClockAt.AddMilliseconds(-durationMs)
						&& click.ClientWallClockAt <= telemetryEvent.ClientWallClockAt)
						.Select(_ => new { action = "control-click" }));
				}

				captures.Add(new StepCapture(stepId, pathIndex, telemetryEvent.ClientWallClockAt,
					before.GetRawText(), after.GetRawText(), actionsJson, signatureJson, durationMs, JsonText(root,
					"timingPolicy") == "active-reference-v2"));
			}
			catch (JsonException)
			{
			}
		}

		foreach (var capture in captures.GroupBy(x => new { x.StepId, x.PathIndex }).Select(x => x.Last()))
		{
			var path = ReferenceStepPath.Start(referenceExecutionId, capture.StepId, capture.PathIndex, capture.At);
			var actionCount = JsonDocument.Parse(capture.ActionsJson).RootElement.GetArrayLength();
			path.Finish(capture.ActionsJson, actionCount, capture.DurationMs, capture.At, capture.ActiveTimeValidated);
			db.ReferenceStepPaths.Add(path);
			db.ReferenceCheckpoints.Add(CreateCheckpoint(path.Id, ReferenceCheckpointType.Start, 1, capture.At,
				capture.BeforeJson));
			db.ReferenceCheckpoints.Add(CreateCheckpoint(path.Id, ReferenceCheckpointType.Completion, 2, capture.At,
				capture.AfterJson));
		}

		foreach (var group in captures.GroupBy(GetStepId))
		{
			var commonRule = CommonSignature(group.Select(GetSignatureJson).ToArray());
			var version = await db.TaskStepCompletionSignatures.Where(x => x.ExperimentTaskStepId == group.Key)
				.Select(x => (int? )x.Version).MaxAsync(ct) ?? 0;
			db.TaskStepCompletionSignatures.Add(TaskStepCompletionSignature.Propose(group.Key, version + 1, commonRule,
				0, clock.GetUtcNow()));
		// Єдиний запис не дає підстав визначати статистичну впевненість.
		}

		await db.SaveChangesAsync(ct);
	}

	private static ReferenceCheckpoint CreateCheckpoint(Guid pathId, ReferenceCheckpointType type, int sequence,
		DateTimeOffset at, string stateJson)
	{
		using var document = JsonDocument.Parse(stateJson);
		var root = document.RootElement;
		var viewport = root.GetProperty("viewport");
		var scroll = root.GetProperty("scroll");
		return ReferenceCheckpoint.Capture(pathId, type, sequence, at, JsonText(root,
			"origin") ?? "https://invalid.local", JsonText(root,
			"pathname") ?? "/", JsonText(root,
			"title"), viewport.GetProperty("width").GetInt32(), viewport.GetProperty("height").GetInt32(),
				viewport.GetProperty("devicePixelRatio").GetDouble(), scroll.GetProperty("x").GetDouble(),
				scroll.GetProperty("y").GetDouble(), stateJson, root.TryGetProperty("semantic",
			out var semantic) ? semantic.GetRawText() : "{}");
	}

	private static string? JsonText(JsonElement root, string property)
	{
		return root.TryGetProperty(property, out var value)
			&& value.ValueKind == JsonValueKind.String ? value.GetString() : null;
	}

	private Guid GetExperimentTaskStepId(TaskStepCompletionSignature x)
	{
		return x.ExperimentTaskStepId;
	}

	private Guid GetKey(IGrouping<Guid, TaskStepCompletionSignature> x)
	{
		return x.Key;
	}

	private TaskStepCompletionSignature ToDictionaryGetRuntimeSteps(IGrouping<Guid, TaskStepCompletionSignature> x)
	{
		return x.First();
	}

	private Guid GetExperimentTaskId(ExperimentTaskStep x)
	{
		return x.ExperimentTaskId;
	}

	private Guid GetKey2(IGrouping<Guid, ExperimentTaskStep> x)
	{
		return x.Key;
	}

	private bool WhereEvaluateParticipantExecution(Domain.Telemetry.BrowserTelemetryEvent x)
	{
		return x.EventType is "state-changed" or "error";
	}

	private int SelectEvaluateParticipantExecution(Domain.Telemetry.BrowserTelemetryEvent e)
	{
		return JsonText(e.Payload, "severity") switch
		{
			"Critical" => 3,
			"Major" => 2,
			"Minor" => 1,
			_ => 0
		};
	}

	private bool GetIsRequired(ExperimentTaskStep x)
	{
		return x.IsRequired;
	}

	private bool WhereRecordFromExecution(Domain.Telemetry.BrowserTelemetryEvent x)
	{
		return x.EventType == "state-changed";
	}

	private string SelectRecordFromExecution(Domain.Telemetry.BrowserTelemetryEvent _)
	{
		return "control-click";
	}

	private bool WhereRecordFromExecution2(Domain.Telemetry.BrowserTelemetryEvent x)
	{
		return x.EventType is "state-changed" or "page-navigation";
	}

	private string? SelectRecordFromExecution2(Domain.Telemetry.BrowserTelemetryEvent x)
	{
		return JsonText(x.Payload, x.EventType == "state-changed" ? "logicalStateId" : "pageKey");
	}

	private bool WhereRecordFromExecution3(string? x)
	{
		return !string.IsNullOrWhiteSpace(x);
	}

	private bool AllGet(ExternalReferenceStepStatusView x)
	{
		return x.HasConfirmedSignature && x.ReadyPathCount > 0;
	}

	private bool MatchesRecordCondition(RecordReferenceCommand command, bool survey)
	{
		return command.SignificantActions.Count is < 1 or > 500
			|| command.SignificantActions.Any(x => string.IsNullOrWhiteSpace(x) || x.Length > 200 || (survey
			&& !SurveyReferenceProtocol.SignificantActions.Contains(x)));
	}

	private bool MatchesRecordCondition2(RecordReferenceCommand command, bool survey)
	{
		return command.NavigationStates.Count is < 1 or > 500
			|| command.NavigationStates.Any(x => string.IsNullOrWhiteSpace(x) || x.Length > 256 || (survey
			&& !SurveyReferenceProtocol.NavigationStates.Contains(x)));
	}

	private bool AnyRecord(ReferenceMousePoint x)
	{
		return !double.IsFinite(x.X) || !double.IsFinite(x.Y) || !double.IsFinite(x.NormalizedX)
			|| x.NormalizedX is < 0 or > 1 || !double.IsFinite(x.NormalizedY) || x.NormalizedY is < 0 or > 1
			|| !double.IsFinite(x.ViewportWidth) || x.ViewportWidth <= 0 || !double.IsFinite(x.ViewportHeight)
			|| x.ViewportHeight <= 0 || !double.IsFinite(x.DevicePixelRatio) || x.DevicePixelRatio <= 0
			|| !double.IsFinite(x.OffsetMs) || x.OffsetMs < 0
			|| Math.Abs(x.NormalizedX - x.X / x.ViewportWidth) > 0.001
			|| Math.Abs(x.NormalizedY - x.Y / x.ViewportHeight) > 0.001;
	}

	private bool MatchesRecordCondition3(RecordReferenceCommand command)
	{
		return command.MouseTrajectory.Count is < 2 or > 20_000 || command.MouseTrajectory.Any(AnyRecord);
	}

	private bool MatchesRecordCondition4(ReferenceMousePoint current, ReferenceMousePoint previous)
	{
		return current.BreakBefore || current.OffsetMs - previous.OffsetMs > 2000
			|| current.ViewportWidth != previous.ViewportWidth || current.ViewportHeight != previous.ViewportHeight
			|| current.DevicePixelRatio != previous.DevicePixelRatio;
	}

	private bool MatchesRecordCondition5(double rawDistance, double normalizedDistance)
	{
		return !double.IsFinite(rawDistance) || rawDistance <= 0 || !double.IsFinite(normalizedDistance)
			|| normalizedDistance <= 0;
	}

	private Guid GetExperimentTaskStepId2(ReferenceStepPath x)
	{
		return x.ExperimentTaskStepId;
	}

	private bool WhereConfirm(ReferenceStepPath x)
	{
		return x.Status == ReferencePathStatus.AwaitingConfirmation;
	}

	private string? GetHostedTemplateKey(ExperimentInterface x)
	{
		return x.HostedTemplateKey;
	}

	private bool MatchesEnsureExperimentReadyCondition(Experiment experiment, List<ExperimentInterface> definitions)
	{
		return experiment.IsPilot && definitions.Count > 0 && (definitions.Count != 2
			|| definitions.Select(GetHostedTemplateKey).Distinct().Count() != 2);
	}

	private Guid GetStepId(StepCapture x)
	{
		return x.StepId;
	}

	private string GetSignatureJson(StepCapture x)
	{
		return x.SignatureJson;
	}

	#endregion
}
