namespace CognitiveLoad.AdminWeb.Pages;

public sealed class AdminReferenceView
{
	public Guid ExperimentTaskId
	{
		get; init;
	}
	public Guid? ReferenceExecutionId
	{
		get; init;
	}
	public bool Ready
	{
		get; init;
	}
	public string Status { get; init; } = string.Empty;
	public int? ReferenceActionCount
	{
		get; init;
	}
	public double? ReferenceMousePathLength
	{
		get; init;
	}
	private IReadOnlyList<AdminReferenceStepStatusView> _stepStatuses = [];
	public IReadOnlyList<AdminReferenceStepStatusView> StepStatuses
	{
		get => _stepStatuses;
		init => _stepStatuses = value ?? [];
	}
}
public sealed record AdminReferenceStepStatusView(Guid TaskStepId, int Order, string Instruction, string Status,
	int ReadyPathCount, bool HasConfirmedSignature);
