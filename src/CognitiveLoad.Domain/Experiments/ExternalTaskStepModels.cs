using CognitiveLoad.Domain.Common;

namespace CognitiveLoad.Domain.Experiments;

public enum TaskInstructionMode : short
{
	FullTask = 1,
	StepByStep = 2
}

public enum ReferencePathStatus : short
{
	Recording = 1,
	AwaitingConfirmation = 2,
	Ready = 3,
	Stale = 4,
	Cancelled = 5
}

public enum ReferenceCheckpointType : short
{
	Start = 1,
	Completion = 2
}

public enum CompletionSignatureStatus : short
{
	Proposed = 1,
	Confirmed = 2,
	Stale = 3
}

public enum StepOutcomeStatus : short
{
	Pending = 1,
	Succeeded = 2,
	Failed = 3,
	Abandoned = 4
}

public class ExperimentTaskStep : Entity
{
	public const int InstructionMaxLength = 2000;
	public Guid ExperimentTaskId { get; private set; }
	public int Order { get; private set; }
	public string Instruction { get; private set; } = "";
	public bool IsRequired { get; private set; }


	#region Внутрішні методи

	internal ExperimentTaskStep(Guid taskId, int order, string instruction, bool isRequired) : base(Guid.NewGuid())
	{
		ExperimentTaskId = Guard.Identifier(taskId, nameof(taskId));
		Order = Guard.Positive(order, nameof(order));
		Instruction = Guard.Required(instruction, nameof(instruction), InstructionMaxLength);
		IsRequired = isRequired;
	}

	internal void Update(int order, string instruction, bool isRequired)
	{
		Order = Guard.Positive(order, nameof(order));
		Instruction = Guard.Required(instruction, nameof(instruction), InstructionMaxLength);
		IsRequired = isRequired;
	}

	internal void ReviseInstruction(string instruction)
	{
		Instruction = Guard.Required(instruction, nameof(instruction), InstructionMaxLength);
	}

	#endregion


	#region Приватні методи

	private ExperimentTaskStep()
	{
	}

	#endregion
}

public sealed class ReferenceStepPath : Entity
{
	public Guid ReferenceExecutionId { get; private set; }
	public Guid ExperimentTaskStepId { get; private set; }
	public int PathIndex { get; private set; }
	public ReferencePathStatus Status { get; private set; }
	public DateTimeOffset StartedAt { get; private set; }
	public DateTimeOffset? FinishedAt { get; private set; }
	public string SemanticActionsJson { get; private set; } = "[]";
	public int MeaningfulActionCount { get; private set; }
	public double DurationMs { get; private set; }
	public double? ActiveDurationMs { get; private set; }


	#region Публічні методи

	/// <summary>
	/// Розпочинає виконання еталонного проходження.
	/// </summary>
	public static ReferenceStepPath Start(Guid referenceExecutionId, Guid taskStepId, int pathIndex, DateTimeOffset at)
	{
		return new(referenceExecutionId, taskStepId, pathIndex, at);
	}

	/// <summary>
	/// Завершує поточну операцію еталонного проходження.
	/// </summary>
	public void Finish(string semanticActionsJson, int meaningfulActionCount, double durationMs, DateTimeOffset at,
		bool activeTimeValidated = false)
	{
		if (Status != ReferencePathStatus.Recording)
		{
			throw new DomainRuleViolationException("Only a recording path can be finished.");
		}

		if (meaningfulActionCount < 0 || !double.IsFinite(durationMs) || durationMs < 0)
		{
			throw new DomainRuleViolationException("Reference path statistics are invalid.");
		}

		SemanticActionsJson = Guard.Required(semanticActionsJson, nameof(semanticActionsJson), 200_000);
		MeaningfulActionCount = meaningfulActionCount;
		DurationMs = durationMs;
		ActiveDurationMs = activeTimeValidated && durationMs > 0 ? durationMs : null;
		FinishedAt = at;
		Status = ReferencePathStatus.AwaitingConfirmation;
	}

	/// <summary>
	/// Підтверджує готовність запису до використання.
	/// </summary>
	public void Confirm()
	{
		Status = Status == ReferencePathStatus.AwaitingConfirmation ? ReferencePathStatus.Ready : throw new DomainRuleViolationException("Only a completed reference path can be confirmed.");
	}

	#endregion


	#region Приватні методи

	private ReferenceStepPath()
	{
	}

	private ReferenceStepPath(Guid referenceExecutionId, Guid taskStepId, int pathIndex,
		DateTimeOffset startedAt) : base(Guid.NewGuid())
	{
		ReferenceExecutionId = Guard.Identifier(referenceExecutionId, nameof(referenceExecutionId));
		ExperimentTaskStepId = Guard.Identifier(taskStepId, nameof(taskStepId));
		PathIndex = Guard.Positive(pathIndex, nameof(pathIndex));
		Status = ReferencePathStatus.Recording;
		StartedAt = startedAt;
	}

	#endregion
}

public class ReferenceCheckpoint : Entity
{
	public Guid ReferenceStepPathId { get; private set; }
	public ReferenceCheckpointType Type { get; private set; }
	public int Sequence { get; private set; }
	public DateTimeOffset CapturedAt { get; private set; }
	public string Origin { get; private set; } = "";
	public string PathName { get; private set; } = "";
	public string? PageTitle { get; private set; }
	public int ViewportWidth { get; private set; }
	public int ViewportHeight { get; private set; }
	public double DevicePixelRatio { get; private set; }
	public double ScrollX { get; private set; }
	public double ScrollY { get; private set; }
	public string StructuralStateJson { get; private set; } = "{}";
	public string SemanticStateJson { get; private set; } = "{}";
	public string ArtifactVersion { get; private set; } = "external-checkpoint-v1";


	#region Публічні методи

	/// <summary>
	/// Зберігає вимірювання та стан еталонного проходження.
	/// </summary>
	public static ReferenceCheckpoint Capture(Guid pathId, ReferenceCheckpointType type, int sequence,
		DateTimeOffset capturedAt, string origin, string pathName, string? pageTitle, int viewportWidth,
		int viewportHeight, double devicePixelRatio, double scrollX, double scrollY, string structuralStateJson,
		string semanticStateJson, string artifactVersion = "external-checkpoint-v1")
	{
		return new(pathId, type, sequence, capturedAt, origin, pathName, pageTitle, viewportWidth, viewportHeight,
			devicePixelRatio, scrollX, scrollY, structuralStateJson, semanticStateJson, artifactVersion);
	}

	#endregion


	#region Приватні методи

	private ReferenceCheckpoint()
	{
	}

	private ReferenceCheckpoint(Guid pathId, ReferenceCheckpointType type, int sequence, DateTimeOffset capturedAt,
		string origin, string pathName, string? pageTitle, int viewportWidth, int viewportHeight,
		double devicePixelRatio, double scrollX, double scrollY, string structuralStateJson, string semanticStateJson,
		string artifactVersion) : base(Guid.NewGuid())
	{
		ReferenceStepPathId = Guard.Identifier(pathId, nameof(pathId));
		if (!Enum.IsDefined(type))
		{
			throw new DomainRuleViolationException("Unknown checkpoint type.");
		}

		Type = type;
		Sequence = Guard.Positive(sequence, nameof(sequence));
		CapturedAt = capturedAt;
		Origin = Guard.Required(origin, nameof(origin), 2048);
		PathName = Guard.Required(pathName, nameof(pathName), 2048);
		PageTitle = Guard.Optional(pageTitle, nameof(pageTitle), 500);
		if (viewportWidth <= 0 || viewportHeight <= 0 || !double.IsFinite(devicePixelRatio) || devicePixelRatio <= 0)
		{
			throw new DomainRuleViolationException("Checkpoint viewport metadata is invalid.");
		}

		ViewportWidth = viewportWidth;
		ViewportHeight = viewportHeight;
		DevicePixelRatio = devicePixelRatio;
		ScrollX = scrollX;
		ScrollY = scrollY;
		StructuralStateJson = Guard.Required(structuralStateJson, nameof(structuralStateJson), 500_000);
		SemanticStateJson = Guard.Required(semanticStateJson, nameof(semanticStateJson), 200_000);
		ArtifactVersion = Guard.Required(artifactVersion, nameof(artifactVersion), 40);
	}

	#endregion
}

public class TaskStepCompletionSignature : Entity
{
	public Guid ExperimentTaskStepId { get; private set; }
	public int Version { get; private set; }
	public string RuleJson { get; private set; } = "{}";
	public double Confidence { get; private set; }
	public CompletionSignatureStatus Status { get; private set; }
	public DateTimeOffset CreatedAt { get; private set; }
	public DateTimeOffset? ConfirmedAt { get; private set; }


	#region Публічні методи

	/// <summary>
	/// Формує початковий варіант поточного компонента.
	/// </summary>
	public static TaskStepCompletionSignature Propose(Guid stepId, int version, string ruleJson, double confidence,
		DateTimeOffset at)
	{
		return new(stepId, version, ruleJson, confidence, CompletionSignatureStatus.Proposed, at);
	}

	/// <summary>
	/// Підтверджує готовність запису до використання.
	/// </summary>
	public void Confirm(DateTimeOffset at)
	{
		Status = CompletionSignatureStatus.Confirmed;
		ConfirmedAt = at;
	}

	#endregion


	#region Приватні методи

	private TaskStepCompletionSignature()
	{
	}

	private TaskStepCompletionSignature(Guid stepId, int version, string ruleJson, double confidence,
		CompletionSignatureStatus status, DateTimeOffset createdAt) : base(Guid.NewGuid())
	{
		ExperimentTaskStepId = Guard.Identifier(stepId, nameof(stepId));
		Version = Guard.Positive(version, nameof(version));
		RuleJson = Guard.Required(ruleJson, nameof(ruleJson), 200_000);
		if (!double.IsFinite(confidence) || confidence is < 0 or > 1)
		{
			throw new DomainRuleViolationException("Signature confidence must be in [0,1].");
		}

		Confidence = confidence;
		Status = status;
		CreatedAt = createdAt;
	}

	#endregion
}

public sealed class SessionTaskStepResult : Entity
{
	public Guid SessionTaskExecutionId { get; private set; }
	public Guid ExperimentTaskStepId { get; private set; }
	public StepOutcomeStatus Status { get; private set; }
	public Guid? ClosestReferenceStepPathId { get; private set; }
	public double? PathSimilarity { get; private set; }
	public int FailedCompletionAttempts { get; private set; }
	public int AutomaticErrorSeverity { get; private set; }
	public string ActualSemanticPathJson { get; private set; } = "[]";
	public DateTimeOffset EvaluatedAt { get; private set; }


	#region Публічні методи

	/// <summary>
	/// Створює новий об'єкт проходження.
	/// </summary>
	public static SessionTaskStepResult Create(Guid taskExecutionId, Guid stepId, StepOutcomeStatus status,
		Guid? closestPathId, double? similarity, int failedAttempts, int severity, string actualPathJson,
		DateTimeOffset evaluatedAt)
	{
		return new(taskExecutionId, stepId, status, closestPathId, similarity, failedAttempts, severity, actualPathJson,
			evaluatedAt);
	}

	#endregion


	#region Приватні методи

	private SessionTaskStepResult()
	{
	}

	private SessionTaskStepResult(Guid taskExecutionId, Guid stepId, StepOutcomeStatus status, Guid? closestPathId,
		double? similarity, int failedAttempts, int severity, string actualPathJson,
			DateTimeOffset evaluatedAt) : base(Guid.NewGuid())
	{
		SessionTaskExecutionId = Guard.Identifier(taskExecutionId, nameof(taskExecutionId));
		ExperimentTaskStepId = Guard.Identifier(stepId, nameof(stepId));
		Status = status;
		ClosestReferenceStepPathId = closestPathId;
		PathSimilarity = similarity;
		FailedCompletionAttempts = failedAttempts;
		AutomaticErrorSeverity = severity;
		ActualSemanticPathJson = Guard.Required(actualPathJson, nameof(actualPathJson), 200_000);
		EvaluatedAt = evaluatedAt;
	}

	#endregion
}
