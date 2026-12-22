using CognitiveLoad.Domain.Common;

namespace CognitiveLoad.Domain.Sessions;

public sealed record TaskPresentation
{
	public Guid ExperimentTaskId { get; }
	public int PresentationOrder { get; }


	#region Публічні методи

	public TaskPresentation(Guid experimentTaskId, int presentationOrder)
	{
		ExperimentTaskId = Guard.Identifier(experimentTaskId, nameof(ExperimentTaskId));
		PresentationOrder = Guard.Positive(presentationOrder, nameof(PresentationOrder));
	}

	#endregion
}
