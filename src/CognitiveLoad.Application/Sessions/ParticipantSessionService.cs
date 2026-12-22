using CognitiveLoad.Application.Common;
using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Application.HostedInterfaces;

namespace CognitiveLoad.Application.Sessions;

public class ParticipantSessionService(IExperimentRepository experiments, ISessionRepository sessions,
	ISessionFactory sessionFactory, IAccessTokenService accessTokens, IAnonymousCodeGenerator anonymousCodes,
	CognitiveLoad.Application.Telemetry.ISessionAccess sessionAccess, ITaskMetricService metrics,
	IPostTaskAssessmentService assessments, IConditionOrderAssignment conditionOrders,
	IReferenceSetupService referenceSetup, IUnitOfWork unitOfWork, TimeProvider timeProvider,
	CognitiveLoad.Application.Analytics.IWorkloadTrainingSignal? training = null) : IParticipantSessionService
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє право доступу до експерименту.
	/// </summary>
	public async Task<PublicExperimentView> ValidateAccessAsync(string rawToken, CancellationToken cancellationToken)
	{
		var grant = await GetUsableGrantAsync(rawToken, cancellationToken);
		if (!grant.AccessLink.IsVerification)
		{
			await referenceSetup.EnsureExperimentReadyAsync(grant.Experiment.Id, cancellationToken);
		}

		return new PublicExperimentView(grant.Experiment.Id, grant.Experiment.Title, grant.Experiment.Description,
			grant.Experiment.Interfaces.Count,
			grant.AccessLink.IsVerification ? GazeTrackingPolicy.Disabled : grant.Experiment.GazeTrackingPolicy,
			grant.AccessLink.ExpiresAt);
	}

	/// <summary>
	/// Розпочинає виконання проходження.
	/// </summary>
	public async Task<StartedSessionView> StartAsync(string rawToken, StartSessionCommand command,
		CancellationToken cancellationToken)
	{
		var grant = await GetUsableGrantAsync(rawToken, cancellationToken);
		if (!grant.AccessLink.IsVerification)
		{
			await referenceSetup.EnsureExperimentReadyAsync(grant.Experiment.Id, cancellationToken);
		}

		var conditionInterfaces = grant.Experiment.Interfaces.OrderBy(GetDefaultPresentationOrder).ToArray();
		var isCounterbalanced = !grant.AccessLink.IsVerification && conditionInterfaces.Length >= 2
			&& conditionInterfaces.All(AllStart);
		var order = !isCounterbalanced
			&& command.InterfacePresentationOrder is { Count: > 0 } ? command.InterfacePresentationOrder : conditionInterfaces.Select(GetId)
			.ToArray();
		if (isCounterbalanced)
		{
			order = ConditionOrderPlanner.Assign(conditionInterfaces,
				await conditionOrders.NextOrdinalAsync(grant.Experiment.Id,
				cancellationToken));
		}

		var session = sessionFactory.Create(grant.Experiment, grant.AccessLink, anonymousCodes.Generate(), order,
			UtcNow());
		sessions.Add(session);
		var credential = sessionAccess.Issue(session.Id);
		await unitOfWork.SaveChangesAsync(cancellationToken);
		return new StartedSessionView(session.Id, session.Participant.AnonymousCode, session.StartedAt,
			credential.RawToken, credential.ExpiresAt);
	}

	/// <summary>
	/// Повертає план проходження інтерфейсів і завдань.
	/// </summary>
	public async Task<SessionPlanView> GetPlanAsync(Guid sessionId, CancellationToken cancellationToken)
	{
		var session = await GetRequiredSessionAsync(sessionId, cancellationToken);
		return await MapPlanAsync(session, cancellationToken);
	}

	/// <summary>
	/// Розпочинає виконання інтерфейсу.
	/// </summary>
	public Task<SessionPlanView> StartInterfaceAsync(Guid sessionId, Guid interfaceExecutionId,
		CancellationToken cancellationToken)
	{
		return MutateAsync(sessionId, session => session.StartInterface(interfaceExecutionId, UtcNow()),
			cancellationToken);
	}

	/// <summary>
	/// Виконує перехід між станами завдання.
	/// </summary>
	public async Task<SessionPlanView> TransitionTaskAsync(Guid sessionId, Guid interfaceExecutionId,
		Guid taskExecutionId, TaskExecutionTransition transition, CancellationToken cancellationToken,
		string? finalStateJson = null)
	{
		TaskResultValidity? resultValidity = null;
		if (transition == TaskExecutionTransition.Complete)
		{
			var current = await GetRequiredSessionAsync(sessionId, cancellationToken);
			var experiment = await experiments.GetByAccessLinkIdAsync(current.ExperimentAccessLinkId,
				cancellationToken) ?? throw new ResourceNotFoundException("Experiment was not found.");
			var task = experiment.Interfaces.SelectMany(GetTasks)
				.Single(item => item.Id == current.InterfaceExecutions.Single(x => x.Id == interfaceExecutionId)
				.TaskExecutions.Single(x => x.Id == taskExecutionId).ExperimentTaskId);
			var definition = experiment.Interfaces.Single(x => x.Id == task.ExperimentInterfaceId);
			if (definition.DeliveryMode == InterfaceDeliveryMode.External && task.Steps.Count > 0)
			{
				var completedIds = ParseCompletedStepIds(finalStateJson);
				resultValidity = task.Steps.Where(GetIsRequired)
					.All(x => completedIds.Contains(x.Id)) ? TaskResultValidity.Success : TaskResultValidity.IncorrectResult;
			}

			if (SurveyReferenceProtocol.IsSurvey(definition.HostedTemplateKey))
			{
				if (string.IsNullOrWhiteSpace(finalStateJson))
				{
					throw new CognitiveLoad.Domain.Common.DomainRuleViolationException("Survey final state is required.");
				}

				resultValidity = SurveyReferenceProtocol.MatchesExpected(task.ExpectedResultJson,
					finalStateJson) ? TaskResultValidity.Success : TaskResultValidity.IncorrectResult;
			}
		}

		var plan = await MutateAsync(sessionId, session =>
		{
			var now = UtcNow();
			switch (transition)
			{
				case TaskExecutionTransition.Start:
					session.StartTask(interfaceExecutionId, taskExecutionId, now);
					break;
				case TaskExecutionTransition.Complete:
					session.CompleteTask(interfaceExecutionId, taskExecutionId, now, resultValidity, finalStateJson);
					break;
				case TaskExecutionTransition.Fail:
					session.FailTask(interfaceExecutionId, taskExecutionId, now);
					break;
				case TaskExecutionTransition.Skip:
					session.SkipTask(interfaceExecutionId, taskExecutionId, now);
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(transition), transition, null);
			}
		}, cancellationToken);
		if (transition is TaskExecutionTransition.Complete or TaskExecutionTransition.Fail)
		{
			await metrics.CalculateAsync(taskExecutionId, cancellationToken);
		}

		return plan;
	}

	/// <summary>
	/// Завершує виконання інтерфейсу.
	/// </summary>
	public async Task<SessionPlanView> CompleteInterfaceAsync(Guid sessionId, Guid interfaceExecutionId,
		CancellationToken cancellationToken)
	{
		await EnsureRequiredAssessmentsAsync(sessionId, interfaceExecutionId, cancellationToken);
		var plan = await MutateAsync(sessionId, session => session.CompleteInterface(interfaceExecutionId, UtcNow()),
			cancellationToken);
		training?.NotifyDataChanged();
		foreach (var task in plan.Interfaces.Single(item => item.ExecutionId == interfaceExecutionId)
			.Tasks.Where(WhereCompleteInterface))
		{
			if (plan.IsVerification && plan.Interfaces.Single(item => item.ExecutionId == interfaceExecutionId)
				.DeliveryMode == InterfaceDeliveryMode.External && task.Status == TaskExecutionStatus.Completed)
			{
				await referenceSetup.RecordFromExecutionAsync(task.ExperimentTaskId, task.ExecutionId,
					cancellationToken);
			}

			if (!plan.IsVerification)
			{
				await referenceSetup.EvaluateParticipantExecutionAsync(task.ExecutionId, cancellationToken);
			}

			await metrics.CalculateAsync(task.ExecutionId, cancellationToken);
		}

		return plan;
	}

	/// <summary>
	/// Завершує сесію учасника.
	/// </summary>
	public async Task<SessionPlanView> CompleteSessionAsync(Guid sessionId, CancellationToken cancellationToken)
	{
		var session = await GetRequiredSessionAsync(sessionId, cancellationToken);
		foreach (var execution in session.InterfaceExecutions)
		{
			await EnsureRequiredAssessmentsAsync(sessionId, execution.Id, cancellationToken);
		}

		return await MutateAsync(sessionId, HandleCompleteSession, cancellationToken);
	}

	/// <summary>
	/// Фіксує припинення сесії учасником.
	/// </summary>
	public Task<SessionPlanView> AbandonSessionAsync(Guid sessionId, CancellationToken cancellationToken)
	{
		return MutateAsync(sessionId, HandleAbandonSession, cancellationToken);
	}

	#endregion


	#region Приватні методи

	private async Task EnsureRequiredAssessmentsAsync(Guid sessionId, Guid interfaceExecutionId,
		CancellationToken cancellationToken)
	{
		var session = await GetRequiredSessionAsync(sessionId, cancellationToken);
		var experiment = await experiments.GetByAccessLinkIdAsync(session.ExperimentAccessLinkId,
			cancellationToken) ?? throw new ResourceNotFoundException("Experiment was not found.");
		if (session.IsVerification || !experiment.RequiresPostTaskAssessment)
		{
			return;
		}

		var execution = session.InterfaceExecutions.Single(item => item.Id == interfaceExecutionId);
		var completed = await assessments.CompletedTaskIdsAsync(sessionId, cancellationToken);
		if (execution.TaskExecutions.Any(task => task.Status == TaskExecutionStatus.Completed
			&& !completed.Contains(task.Id)))
		{
			throw new CognitiveLoad.Domain.Common.DomainRuleViolationException("Post-task assessment is required before continuing.");
		}
	}

	private async Task<SessionPlanView> MutateAsync(Guid sessionId, Action<Session> mutation,
		CancellationToken cancellationToken)
	{
		var session = await GetRequiredSessionAsync(sessionId, cancellationToken);
		mutation(session);
		await unitOfWork.SaveChangesAsync(cancellationToken);
		return await MapPlanAsync(session, cancellationToken);
	}

	private async Task<AccessLinkGrant> GetUsableGrantAsync(string rawToken, CancellationToken cancellationToken)
	{
		if (string.IsNullOrWhiteSpace(rawToken))
		{
			throw new ResourceNotFoundException("Access link was not found.");
		}

		var grant = await experiments.FindByTokenHashAsync(accessTokens.Hash(rawToken),
			cancellationToken) ?? throw new ResourceNotFoundException("Access link was not found.");
		if (grant.Experiment.Status != ExperimentStatus.Published || !grant.AccessLink.IsUsableAt(UtcNow()))
		{
			throw new PublicAccessUnavailableException("The access link is no longer available.");
		}

		return grant;
	}

	private async Task<Session> GetRequiredSessionAsync(Guid id, CancellationToken cancellationToken)
	{
		return await sessions.GetAsync(id,
			cancellationToken) ?? throw new ResourceNotFoundException($"Session '{id}' was not found.");
	}

	private async Task<SessionPlanView> MapPlanAsync(Session session, CancellationToken cancellationToken)
	{
		var experiment = await experiments.GetByAccessLinkIdAsync(session.ExperimentAccessLinkId,
			cancellationToken) ?? throw new ResourceNotFoundException("The experiment for this session was not found.");
		var interfaces = experiment.Interfaces.ToDictionary(GetId);
		var tasks = experiment.Interfaces.SelectMany(GetTasks).ToDictionary(GetId3);
		var completedAssessments = experiment.RequiresPostTaskAssessment ? await assessments.CompletedTaskIdsAsync(session.Id,
			cancellationToken) : (IReadOnlySet<Guid>)new HashSet<Guid>();
		var runtimeSteps = await referenceSetup.GetRuntimeStepsAsync(tasks.Keys.ToArray(), cancellationToken);
		return new SessionPlanView(session.Id, session.Participant.AnonymousCode,
			session.IsVerification ? GazeTrackingPolicy.Disabled : experiment.GazeTrackingPolicy, session.Status,
			session.StartedAt, session.FinishedAt, session.AbandonedAt,
			session.InterfaceExecutions.OrderBy(GetPresentationOrder).Select(item =>
		{
			var definition = interfaces[item.ExperimentInterfaceId];
			return new SessionInterfaceExecutionView(item.Id, item.ExperimentInterfaceId, definition.Name,
				definition.DeliveryMode,
				definition.DeliveryMode == InterfaceDeliveryMode.External ? definition.StartUrl : null,
				definition.DeliveryMode == InterfaceDeliveryMode.Hosted ? $"/run/{item.Id:D}" : null,
				definition.HostedTemplateKey, definition.VersionLabel, item.PresentationOrder, item.Status,
				item.StartedAt, item.FinishedAt, item.TaskExecutions.OrderBy(task => task.PresentationOrder)
				.Select(task =>
			{
				var taskDefinition = tasks[task.ExperimentTaskId];
				var result = task.Id;
				var result1 = task.ExperimentTaskId;
				var result2 = taskDefinition.Title;
				var result3 = taskDefinition.Instructions;
				var result4 = taskDefinition.CompletionMode;
				var result5 = task.PresentationOrder;
				var result6 = task.Status;
				var result7 = task.StartedAt;
				var result8 = task.FinishedAt;
				var result9 = completedAssessments.Contains(task.Id);
				var result10 = taskDefinition.TaskKey;
				var result11 = task.ResultValidity;
				var result12 = taskDefinition.CompletionRuleType;
				var result13 = taskDefinition.CompletionRuleJson;
				var result14 = taskDefinition.SignificantActionsJson;
				var result15 = taskDefinition.ErrorDefinitionsJson;
				var result16 = taskDefinition.InstructionMode;
				var valueOrDefault = runtimeSteps.GetValueOrDefault(taskDefinition.Id,
					Array.Empty<ExternalTaskStepRuntimeView>());
				return new SessionTaskExecutionView(result, result1, result2, result3, result4, result5, result6,
					result7, result8, result9, result10, result11, result12, result13, result14, result15, result16,
					valueOrDefault);
			}).ToArray(), definition.ConditionCode, definition.AllowedOrigin, definition.TrackingEnabled);
		}).ToArray(), !session.IsVerification && experiment.RequiresPostTaskAssessment, experiment.IsPilot,
			session.IsVerification, experiment.Id, experiment.PostTaskAssessmentPolicy);
	}

	private DateTimeOffset UtcNow()
	{
		return timeProvider.GetUtcNow();
	}

	private static HashSet<Guid> ParseCompletedStepIds(string? json)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			return[];
		}

		try
		{
			using var document = System.Text.Json.JsonDocument.Parse(json);
			if (!document.RootElement.TryGetProperty("completedStepIds", out var values)
				|| values.ValueKind != System.Text.Json.JsonValueKind.Array)
			{
				return[];
			}

			return values.EnumerateArray().Select(SelectParseCompletedStepIds).Where(WhereParseCompletedStepIds)
				.ToHashSet();
		}
		catch (System.Text.Json.JsonException)
		{
			return[];
		}
	}

	private int GetDefaultPresentationOrder(ExperimentInterface item)
	{
		return item.DefaultPresentationOrder;
	}

	private bool AllStart(ExperimentInterface item)
	{
		return item.ConditionCode is not null;
	}

	private Guid GetId(ExperimentInterface item)
	{
		return item.Id;
	}

	private IEnumerable<ExperimentTask> GetTasks(ExperimentInterface item)
	{
		return item.Tasks;
	}

	private bool GetIsRequired(ExperimentTaskStep x)
	{
		return x.IsRequired;
	}

	private bool WhereCompleteInterface(SessionTaskExecutionView item)
	{
		return item.Status is TaskExecutionStatus.Completed or TaskExecutionStatus.Failed;
	}

	private void HandleCompleteSession(Session item)
	{
		item.Complete(UtcNow());
	}

	private void HandleAbandonSession(Session session)
	{
		session.Abandon(UtcNow());
	}

	private Guid GetId3(ExperimentTask item)
	{
		return item.Id;
	}

	private int GetPresentationOrder(SessionInterfaceExecution item)
	{
		return item.PresentationOrder;
	}

	private static Guid SelectParseCompletedStepIds(System.Text.Json.JsonElement x)
	{
		return Guid.TryParse(x.GetString(), out var id) ? id : Guid.Empty;
	}

	private static bool WhereParseCompletedStepIds(Guid x)
	{
		return x != Guid.Empty;
	}

	#endregion
}
