using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.Application.Experiments;

public sealed record CreateExperimentCommand(string Title, string? Description, bool IsPilot = false,
	bool RequiresPostTaskAssessment = false, bool IsPublic = false, bool AllowRepeatParticipation = false);
public record UpdateExperimentCommand(string Title, string? Description, GazeTrackingPolicy GazeTrackingPolicy,
	PostTaskAssessmentPolicy PostTaskAssessmentPolicy, bool IsPublic = false, bool AllowRepeatParticipation = false);
public record AddExperimentInterfaceCommand(string Name, string? Description, InterfaceDeliveryMode DeliveryMode,
	string? StartUrl, string? HostedTemplateKey, string VersionLabel, int DefaultPresentationOrder,
	string? ConditionCode = null, string? AllowedOrigin = null, bool TrackingEnabled = true);
public sealed record AddExperimentTaskCommand(string Title, string Instructions, int DefaultPresentationOrder,
	TaskCompletionMode CompletionMode, int? ReferenceMeaningfulActionCount = null,
	double? ReferenceMousePathLength = null, int InactivityThresholdMs = 3000, bool IncludeOutOfAppInInactivity = false,
	int MinorErrorWeight = 1, int MajorErrorWeight = 2, int CriticalErrorWeight = 3,
	double GazeBoundaryHysteresis = 0.03, int GazeMinimumStableDurationMs = 150, string ReferenceStateRouteJson = "[]",
	string ExpectedResultJson = "{}", string MetricAlgorithmVersion = "1.0", string? TaskKey = null,
	TaskCompletionRuleType CompletionRuleType = TaskCompletionRuleType.Manual, string CompletionRuleJson = "{}",
	string SignificantActionsJson = "[]", string ErrorDefinitionsJson = "[]",
	TaskInstructionMode InstructionMode = TaskInstructionMode.FullTask);
public record UpsertExperimentTaskStepCommand(int Order, string Instruction, bool IsRequired = true);
public record ExperimentTaskStepView(Guid Id, int Order, string Instruction, bool IsRequired);
public sealed record ReviseExperimentTaskPresentationCommand(string Title, string Instructions,
	IReadOnlyDictionary<Guid, string> StepInstructions);
public record CreateAccessLinkCommand(DateTimeOffset? ExpiresAt, bool IsVerification = false);
public sealed record SetGazeTrackingPolicyCommand(GazeTrackingPolicy Policy);
public sealed record SetPostTaskAssessmentPolicyCommand(PostTaskAssessmentPolicy Policy);
public record ExperimentTaskView(Guid Id, string Title, string Instructions, int DefaultPresentationOrder,
	TaskCompletionMode CompletionMode, int? ReferenceMeaningfulActionCount, double? ReferenceMousePathLength,
	int InactivityThresholdMs, bool IncludeOutOfAppInInactivity, int MinorErrorWeight, int MajorErrorWeight,
	int CriticalErrorWeight, double GazeBoundaryHysteresis, int GazeMinimumStableDurationMs,
	string ReferenceStateRouteJson, string ExpectedResultJson, string MetricAlgorithmVersion, string? TaskKey,
	TaskCompletionRuleType CompletionRuleType, string CompletionRuleJson, string SignificantActionsJson,
	string ErrorDefinitionsJson, TaskInstructionMode InstructionMode, IReadOnlyList<ExperimentTaskStepView> Steps);
public record ExperimentInterfaceView(Guid Id, string Name, string? Description,
	InterfaceDeliveryMode DeliveryMode, string? StartUrl, string? HostedTemplateKey, string VersionLabel,
	int DefaultPresentationOrder, IReadOnlyList<ExperimentTaskView> Tasks, string? ConditionCode, string? AllowedOrigin,
	bool TrackingEnabled);
public sealed record ExperimentView(Guid Id, string Title, string? Description, ExperimentStatus Status,
	GazeTrackingPolicy GazeTrackingPolicy, DateTimeOffset CreatedAt, DateTimeOffset? PublishedAt,
	DateTimeOffset? ClosedAt, IReadOnlyList<ExperimentInterfaceView> Interfaces, bool IsPilot,
	bool RequiresPostTaskAssessment, PostTaskAssessmentPolicy PostTaskAssessmentPolicy, bool IsPublic = false,
	bool AllowRepeatParticipation = false);
public sealed record ExperimentSummaryView(Guid Id, string Title, ExperimentStatus Status, DateTimeOffset CreatedAt,
	int InterfaceCount, int TaskCount = 0, string DeliveryMode = "-");
public record CreatedAccessLinkView(Guid Id, Guid ExperimentId, string RawToken, DateTimeOffset CreatedAt,
	DateTimeOffset? ExpiresAt, bool IsVerification = false);
internal static class ExperimentMappings
{

	#region Публічні методи

	/// <summary>
	/// Формує подання експерименту з упорядкованими інтерфейсами, завданнями та кроками.
	/// </summary>
	public static ExperimentView ToView(this Experiment experiment)
	{
		var interfaces = new List<ExperimentInterfaceView>();
		var orderedInterfaces = experiment.Interfaces.OrderBy(GetDefaultPresentationOrder);
		foreach (var experimentInterface in orderedInterfaces)
		{
			var view = CreateInterfaceView(experimentInterface);
			interfaces.Add(view);
		}

		return new ExperimentView(experiment.Id, experiment.Title, experiment.Description, experiment.Status,
			experiment.GazeTrackingPolicy, experiment.CreatedAt, experiment.PublishedAt, experiment.ClosedAt,
			interfaces.ToArray(), experiment.IsPilot, experiment.RequiresPostTaskAssessment,
			experiment.PostTaskAssessmentPolicy, experiment.IsPublic, experiment.AllowRepeatParticipation);
	}

	#endregion


	#region Приватні методи

	private static int GetDefaultPresentationOrder(ExperimentInterface item)
	{
		return item.DefaultPresentationOrder;
	}

	private static int GetTaskOrder(ExperimentTask task)
	{
		return task.DefaultPresentationOrder;
	}

	private static int GetStepOrder(ExperimentTaskStep step)
	{
		return step.Order;
	}

	private static ExperimentInterfaceView CreateInterfaceView(ExperimentInterface item)
	{
		var tasks = new List<ExperimentTaskView>();
		var orderedTasks = item.Tasks.OrderBy(GetTaskOrder);
		foreach (var task in orderedTasks)
		{
			var view = CreateTaskView(task);
			tasks.Add(view);
		}

		return new ExperimentInterfaceView(item.Id, item.Name, item.Description, item.DeliveryMode, item.StartUrl,
			item.HostedTemplateKey, item.VersionLabel, item.DefaultPresentationOrder, tasks.ToArray(),
			item.ConditionCode, item.AllowedOrigin, item.TrackingEnabled);
	}

	private static ExperimentTaskView CreateTaskView(ExperimentTask task)
	{
		var steps = new List<ExperimentTaskStepView>();
		var orderedSteps = task.Steps.OrderBy(GetStepOrder);
		foreach (var step in orderedSteps)
		{
			var view = new ExperimentTaskStepView(step.Id, step.Order, step.Instruction, step.IsRequired);
			steps.Add(view);
		}

		return new ExperimentTaskView(task.Id, task.Title, task.Instructions, task.DefaultPresentationOrder,
			task.CompletionMode, task.ReferenceMeaningfulActionCount, task.ReferenceMousePathLength,
			task.InactivityThresholdMs, task.IncludeOutOfAppInInactivity, task.MinorErrorWeight, task.MajorErrorWeight,
			task.CriticalErrorWeight, task.GazeBoundaryHysteresis, task.GazeMinimumStableDurationMs,
			task.ReferenceStateRouteJson, task.ExpectedResultJson, task.MetricAlgorithmVersion, task.TaskKey,
			task.CompletionRuleType, task.CompletionRuleJson, task.SignificantActionsJson, task.ErrorDefinitionsJson,
			task.InstructionMode, steps.ToArray());
	}

	#endregion
}
